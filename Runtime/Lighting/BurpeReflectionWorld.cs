// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.UnifiedRayTracing;
using UnityEngine.Rendering.Universal;

namespace ByKush.BURPE
{
    internal sealed class BurpeReflectionWorld : IDisposable
    {
        private const string AccelName = "_BurpeWorldScene";
        private const int AtlasSize = 64;
        internal static readonly ProfilingSampler BuildSampler = new("BURP-E software BVH build");
        internal static readonly ProfilingSampler TraversalSampler = new("BURP-E compacted triangle traversal");
        private static readonly Type AdapterType = typeof(RayTracingContext).Assembly.GetType(
            "UnityEngine.Rendering.UnifiedRayTracing.AccelStructAdapter");

        // Unity's geometry pool already uploads indexed meshes and interpolates hit attributes.
        // Its adapter is internal in the pinned Core RP version, so bind its entry points once.
        private delegate void AddMesh(ulong id, Mesh mesh, Matrix4x4 transform,
            Span<uint> masks, Span<uint> materials, Span<bool> opaque, uint renderingLayers);
        private delegate void BuildScene(CommandBuffer cmd, ref GraphicsBuffer scratch);

        private IDisposable adapter;
        private RayTracingContext context;
        private IRayTracingShader shader;
        private GraphicsBuffer scratch, surfaces, unresolved, dispatchArgs;
        private ComputeShader compactShader;
        private int compactKernel;
        private readonly HashSet<ulong> refreshSkins = new();
        private int skinnedCount, cutoutCount, skinTriangles, skinCandidatesCount;
        private bool previousSkinSetting;
        private int previousSkinBudget, previousSubmeshBudget;
        private int previousSkinFrame = -1;
        private RenderTexture atlas;
        private AddMesh add;
        private Action<ulong> remove;
        private Action<ulong, Matrix4x4> update;
        private Action<CommandBuffer, string, IRayTracingShader> bind;
        private BuildScene build;
        private Action nextFrame;
        private BurpeSceneRegistry registry;
        private readonly Dictionary<ulong, Instance> instances = new();
        private readonly List<ulong> removed = new();
        private readonly Dictionary<Material, uint> materialIds = new();
        private readonly Dictionary<Texture, int> textureIds = new();
        private readonly List<Surface> materialData = new() { default };
        private readonly List<BurpeMaterialSnapshot> materialSnapshots = new() { null };
        private bool materialsDirty = true;
        private readonly List<Texture> textures = new();
        private readonly List<uint> textureVersions = new();
        private readonly HashSet<int> textureCopies = new();
        private readonly Dictionary<Renderer, bool> lodMembership = new();
        private readonly List<BurpeSceneRegistry.Geometry> skinCandidates = new();
        // Static batching stores multiple renderers in a single mesh. Submit it
        // once and map each material slot to its actual range in the combined mesh.
        private readonly Dictionary<(Mesh, Matrix4x4, uint), BurpeSceneRegistry.Geometry> batches = new();
        private readonly List<BurpeSceneRegistry.Geometry> contributors = new();
        private readonly HashSet<ulong> selectedSkins = new();
        private ulong sceneRevision = ulong.MaxValue;
        private int lastCameraMask;
        private bool sceneDirty, atlasDirty;
        private LayerMask cameraMask;
        private static readonly Vector3[] AmbientDirections =
            { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        private readonly Color[] ambientSamples = new Color[6];

        private struct Surface
        {
            internal Vector4 Tint, Emission, BaseST, EmissionST;
            internal Vector4 Maps;
        }

        private sealed class Instance
        {
            internal Mesh Mesh;
            internal Matrix4x4 Transform;
            internal uint[] Materials;
            internal uint[] Mask;
            internal bool[] Opaque;
            internal ulong Frame;
            internal uint PoseVersion;
            internal int LastBake;
        }

        private sealed class WorldData
        {
            internal BurpeReflectionWorld Owner;
            internal TextureHandle Depth, Normals, Traced, Directions, Source, Mips;
            internal int Width, Height;
            internal Vector4 Eye, SunDirection, SunColor;
            internal Vector4 AmbientRight, AmbientLeft, AmbientUp, AmbientDown, AmbientFront, AmbientBack;
            internal Matrix4x4 InverseVP, VP, View;
            internal float Distance, ProjectionPixels;
        }

        internal bool Ready => shader != null;
        internal string Status { get; private set; }

        internal BurpeReflectionWorld(ComputeShader computeShader)
        {
            try
            {
                if (!RayTracingContext.IsBackendSupported(RayTracingBackend.Compute) || AdapterType == null)
                    throw new NotSupportedException("Unity's software triangle backend is unavailable.");
                if (!SystemInfo.IsFormatSupported(GraphicsFormat.R16G16B16A16_SFloat, GraphicsFormatUsage.LoadStore))
                    throw new NotSupportedException("Half-float reflection UAVs are unavailable.");

                var resources = new RayTracingResources();
#if UNITY_EDITOR
                resources.Load();
#else
                if (!resources.LoadFromRenderPipelineResources())
                    throw new NotSupportedException("Unity's software BVH resources are missing.");
#endif
                context = new RayTracingContext(RayTracingBackend.Compute, resources);
                var acceleration = context.CreateAccelerationStructure(new AccelerationStructureOptions
                    { buildFlags = BuildFlags.PreferFastBuild });
                try { adapter = (IDisposable)Activator.CreateInstance(AdapterType, acceleration, resources); }
                catch { acceleration.Dispose(); throw; }

                add = Bind<AddMesh>("AddInstance", typeof(ulong), typeof(Mesh), typeof(Matrix4x4),
                    typeof(Span<uint>), typeof(Span<uint>), typeof(Span<bool>), typeof(uint));
                remove = Bind<Action<ulong>>("RemoveInstance", typeof(ulong));
                update = Bind<Action<ulong, Matrix4x4>>("UpdateInstanceTransform", typeof(ulong), typeof(Matrix4x4));
                bind = Bind<Action<CommandBuffer, string, IRayTracingShader>>("Bind",
                    typeof(CommandBuffer), typeof(string), typeof(IRayTracingShader));
                build = Bind<BuildScene>("Build", typeof(CommandBuffer), typeof(GraphicsBuffer).MakeByRefType());
                nextFrame = Bind<Action>("NextFrame");
                compactShader = Resources.Load<ComputeShader>("BurpeReflectionWork");
                if (!compactShader) throw new InvalidOperationException("Reflection query compaction shader is missing.");
                compactKernel = compactShader.FindKernel("Compact");
                dispatchArgs = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments | GraphicsBuffer.Target.Structured, 3, 4);
                dispatchArgs.SetData(new uint[] { 0, 1, 1 });
                shader = context.CreateRayTracingShader(computeShader);
                Status = "Selective software triangle tracing active.";
            }
            catch (Exception error)
            {
                Status = (error.InnerException ?? error).Message;
                Dispose();
            }
        }

        private T Bind<T>(string name, params Type[] parameters) where T : Delegate =>
            (T)AdapterType.GetMethod(name, parameters).CreateDelegate(typeof(T), adapter);

        internal void Record(RenderGraph graph, UniversalCameraData camera, TextureHandle depth, TextureHandle normals,
            TextureHandle traced, TextureHandle directions, TextureHandle source, TextureHandle mips,
            int width, int height, float distance, bool traceSkinned, int skinBudget, int submeshBudget)
        {
            try
            {
                registry = BurpeSceneRegistry.RefreshGameplay();
                cameraMask = camera.camera.cullingMask;
                if (registry.Revision != sceneRevision || lastCameraMask != cameraMask ||
                    traceSkinned != previousSkinSetting || skinBudget != previousSkinBudget ||
                    submeshBudget != previousSubmeshBudget ||
                    (traceSkinned && previousSkinFrame != Time.frameCount && skinCandidatesCount > 0))
                {
                    RefreshInstances(traceSkinned, Mathf.Max(0, skinBudget), Mathf.Max(0, submeshBudget),
                        camera.camera.transform.position);
                    previousSubmeshBudget = submeshBudget;
                    previousSkinBudget = skinBudget;
                    previousSkinSetting = traceSkinned;
                    previousSkinFrame = Time.frameCount;
                    sceneRevision = registry.Revision;
                    lastCameraMask = cameraMask;
                }
                if (instances.Count == 0) { Status = "No eligible meshes for world reflections."; return; }
                int pixelCount = width * height;
                if (unresolved == null || unresolved.count < pixelCount)
                {
                    unresolved?.Dispose();
                    unresolved = new GraphicsBuffer(GraphicsBuffer.Target.Append, pixelCount, sizeof(uint));
                }
                RayTracingHelper.ResizeScratchBufferForTrace(shader, (uint)width, (uint)height, 1, ref scratch);

                using var builder = graph.AddUnsafePass<WorldData>(BurpeReflectionsFeature.WorldSampler.name,
                    out var data, BurpeReflectionsFeature.WorldSampler);
                data.Owner = this;
                data.Depth = depth;
                data.Normals = normals;
                data.Traced = traced;
                data.Width = width;
                data.Height = height;
                data.Distance = distance;
                data.Directions = directions;
                data.Source = source;
                data.Mips = mips;
                var cam = camera.camera;
                data.Eye = cam.transform.position;
                data.Eye.w = cam.orthographic ? 1 : 0;
                var projection = GL.GetGPUProjectionMatrix(camera.GetProjectionMatrix(), true);
                data.View = camera.GetViewMatrix();
                data.VP = projection * data.View;
                data.InverseVP = data.VP.inverse;
                data.ProjectionPixels = Mathf.Abs(projection.m11) * camera.cameraTargetDescriptor.height * .5f;
                var sun = RenderSettings.sun;
                if (!sun || !sun.isActiveAndEnabled || sun.type != LightType.Directional)
                {
                    sun = null;
                    foreach (var light in registry.Lights.Values)
                        if (light.Type == LightType.Directional && (!sun || light.Intensity > sun.intensity))
                            sun = light.Source;
                }
                data.SunDirection = sun ? -sun.transform.forward : Vector3.up;
                data.SunColor = sun ? sun.color.linear * sun.intensity : Color.clear;
                RenderSettings.ambientProbe.Evaluate(AmbientDirections, ambientSamples);
                data.AmbientRight = ambientSamples[0];
                data.AmbientLeft = ambientSamples[1];
                data.AmbientUp = ambientSamples[2];
                data.AmbientDown = ambientSamples[3];
                data.AmbientFront = ambientSamples[4];
                data.AmbientBack = ambientSamples[5];
                builder.UseTexture(depth);
                builder.UseTexture(normals);
                builder.UseTexture(traced, AccessFlags.ReadWrite);
                builder.UseTexture(directions);
                builder.UseTexture(source);
                builder.UseTexture(mips);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (WorldData d, UnsafeGraphContext ctx) =>
                    d.Owner.Dispatch(d, CommandBufferHelpers.GetNativeCommandBuffer(ctx.cmd)));
                Status = $"Software BVH on {instances.Count} mesh instances ({skinnedCount}/{skinCandidatesCount} skinned, {skinTriangles} deformed triangles, {cutoutCount} cutout submeshes).";
            }
            catch (Exception error)
            {
                Status = (error.InnerException ?? error).Message;
                // A failed partial geometry update cannot be used again.
                Dispose();
            }
        }

        private void RefreshInstances(bool traceSkinned, int skinBudget, int submeshBudget, Vector3 cameraPosition)
        {
            lodMembership.Clear();
            foreach (var group in UnityEngine.Object.FindObjectsByType<LODGroup>())
            {
                if (!group.enabled) continue;
                var lods = group.GetLODs();
                for (int i = 0; i < lods.Length; ++i)
                    foreach (var renderer in lods[i].renderers)
                        if (renderer && (i == 0 || !lodMembership.ContainsKey(renderer)))
                            lodMembership[renderer] = i == 0;
            }

            SelectSkins(traceSkinned, skinBudget, submeshBudget, cameraPosition);
            ulong frame = registry.Revision + 1;
            skinnedCount = cutoutCount = 0;
            // The camera mask can change without changing the registry revision.
            foreach (var instance in instances.Values) instance.Frame = 0;

            contributors.Clear();
            batches.Clear();
            foreach (var geometry in registry.Geometries.Values)
            {
                if (geometry.Source is not Renderer renderer || !geometry.Mesh ||
                    (renderer is not MeshRenderer && !selectedSkins.Contains(geometry.Id)) ||
                    (cameraMask.value & (1 << geometry.Layer)) == 0 ||
                    (lodMembership.TryGetValue(renderer, out bool highest) && !highest) ||
                    geometry.ShadowMode == ShadowCastingMode.ShadowsOnly) continue;
                if (!geometry.Batched)
                {
                    contributors.Add(geometry);
                    continue;
                }
                var key = (geometry.Mesh, geometry.LocalToWorld, geometry.RenderingLayers);
                if (!batches.TryGetValue(key, out var batch))
                {
                    batch = new BurpeSceneRegistry.Geometry
                    {
                        Id = geometry.Id, Source = renderer, Mesh = geometry.Mesh,
                        LocalToWorld = geometry.LocalToWorld, RenderingLayers = geometry.RenderingLayers,
                        Materials = new BurpeMaterialSnapshot[geometry.Mesh.subMeshCount]
                    };
                    batches.Add(key,batch);
                    contributors.Add(batch);
                }
                int slots = Mathf.Min(geometry.Materials.Length,batch.Materials.Length - geometry.FirstSubmesh);
                if (slots > 0) Array.Copy(geometry.Materials,0,batch.Materials,geometry.FirstSubmesh,slots);
            }
            foreach (var geometry in contributors)
            {
                var renderer = (Renderer)geometry.Source;
                var mesh = geometry.Mesh;
                int count = mesh.subMeshCount;
                if (count == 0 || !mesh.HasVertexAttribute(VertexAttribute.Position)) continue;

                var transform = renderer is SkinnedMeshRenderer
                    ? renderer.transform.localToWorldMatrix : geometry.LocalToWorld;
                if (!float.IsFinite(transform.determinant) || transform.determinant == 0) continue;
                var ids = new uint[count];
                var masks = new uint[count];
                var opaque = new bool[count];
                bool eligible = false, triangleMesh = true;
                for (int i = 0; i < count; i++)
                {
                    triangleMesh &= mesh.GetTopology(i) == MeshTopology.Triangles && mesh.GetIndexCount(i) > 0;
                    var surface = i < geometry.Materials.Length ? geometry.Materials[i] : null;
                    if (surface == null || surface.Transparent ||
                        surface.Kind == BurpeMaterialSnapshot.Model.Unsupported) continue;
                    ids[i] = RegisterMaterial(surface);
                    if (renderer is SkinnedMeshRenderer) ids[i] |= 0x80000000u;
                    masks[i] = 1;
                    opaque[i] = !surface.AlphaClip;
                    eligible = true;
                }
                if (!triangleMesh || !eligible) continue;
                // Unity's software builder consumes FP32 positions directly.
                if (renderer is MeshRenderer && mesh.GetVertexAttributeFormat(VertexAttribute.Position) != VertexAttributeFormat.Float32)
                    continue;

                uint poseVersion = 0;
                if (renderer is SkinnedMeshRenderer)
                {
                    mesh = geometry.PosedMesh();
                    poseVersion = geometry.Pose.Version;
                    skinnedCount++;
                }
                for (int i = 0; i < count; i++)
                    if (masks[i] != 0 && !opaque[i]) cutoutCount++;

                if (instances.TryGetValue(geometry.Id, out var instance))
                {
                    bool needsBake = instance.PoseVersion != poseVersion && refreshSkins.Contains(geometry.Id);
                    if (!needsBake && instance.Mesh == mesh && ids.AsSpan().SequenceEqual(instance.Materials) &&
                        masks.AsSpan().SequenceEqual(instance.Mask) && opaque.AsSpan().SequenceEqual(instance.Opaque))
                    {
                        if (instance.Transform != transform)
                        {
                            update(geometry.Id, transform);
                            instance.Transform = transform;
                            sceneDirty = true;
                        }
                        instance.Frame = frame;
                        continue;
                    }
                    remove(geometry.Id);
                }

                if (mesh.vertexCount == 0)
                {
                    instances.Remove(geometry.Id);
                    sceneDirty = true;
                    continue;
                }
                add(geometry.Id, mesh, transform, masks, ids, opaque, geometry.RenderingLayers);
                instances[geometry.Id] = new Instance
                    { Mesh = mesh, Transform = transform, Materials = ids, Mask = masks, Opaque = opaque, Frame = frame,
                      PoseVersion = poseVersion, LastBake = Time.frameCount };
                sceneDirty = true;
            }

            removed.Clear();
            foreach (var pair in instances)
                if (pair.Value.Frame != frame) removed.Add(pair.Key);
            foreach (var id in removed)
            {
                remove(id);
                instances.Remove(id);
                sceneDirty = true;
            }

            if (surfaces == null || surfaces.count < materialData.Count)
            {
                surfaces?.Dispose();
                surfaces = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Mathf.NextPowerOfTwo(materialData.Count), 80);
            }
            if (materialsDirty)
            {
                surfaces.SetData(materialData);
                materialsDirty = false;
            }
            int slices = Mathf.Max(1, textures.Count);
            if (!atlas || atlas.volumeDepth < slices)
            {
                CoreUtils.Destroy(atlas);
                atlas = new RenderTexture(AtlasSize, AtlasSize, 0, RenderTextureFormat.ARGBHalf,
                    RenderTextureReadWrite.Linear)
                {
                    name = "BURP-E world reflection material textures",
                    dimension = TextureDimension.Tex2DArray,
                    volumeDepth = slices,
                    wrapMode = TextureWrapMode.Repeat,
                    filterMode = FilterMode.Trilinear,
                    useMipMap = true,
                    autoGenerateMips = false,
                    hideFlags = HideFlags.HideAndDontSave
                };
                if (!atlas.Create()) throw new InvalidOperationException("Unable to allocate reflection material textures.");
                atlasDirty = true;
                for (int i = 0; i < textures.Count; i++) textureCopies.Add(i);
            }
        }

        private void SelectSkins(bool enabled, int budget, int submeshBudget, Vector3 cameraPosition)
        {
            selectedSkins.Clear();
            skinCandidates.Clear();
            skinTriangles = skinCandidatesCount = 0;
            if (!enabled) return;

            foreach (var geometry in registry.Geometries.Values)
            {
                if (geometry.Source is not SkinnedMeshRenderer renderer || !geometry.Mesh ||
                    (cameraMask.value & (1 << geometry.Layer)) == 0 ||
                    (lodMembership.TryGetValue(renderer, out bool highest) && !highest) ||
                    geometry.ShadowMode == ShadowCastingMode.ShadowsOnly) continue;
                bool supported = false;
                foreach (var surface in geometry.Materials)
                    if (surface != null && !surface.Transparent && surface.Kind != BurpeMaterialSnapshot.Model.Unsupported)
                    { supported = true; break; }
                if (supported) skinCandidates.Add(geometry);
            }

            // Budgets throttle rebuilds, never registration. Service the oldest
            // changed pose first and always allow one oversized mesh to progress.
            refreshSkins.Clear();
            int Age(ulong id) => instances.TryGetValue(id,out var entry)
                ? Time.frameCount - entry.LastBake : int.MaxValue;
            skinCandidates.Sort((a,b) =>
            {
                int order = Age(b.Id).CompareTo(Age(a.Id));
                return order != 0 ? order : a.Bounds.SqrDistance(cameraPosition).CompareTo(b.Bounds.SqrDistance(cameraPosition));
            });
            skinCandidatesCount = skinCandidates.Count;
            int submeshes = 0, scheduled = 0;
            foreach (var geometry in skinCandidates)
            {
                selectedSkins.Add(geometry.Id);
                geometry.PosedMesh();
                int triangles = 0;
                for (int i = 0; i < geometry.Mesh.subMeshCount; i++)
                    triangles += (int)(geometry.Mesh.GetIndexCount(i) / 3);
                skinTriangles += triangles;
                if (!instances.TryGetValue(geometry.Id,out var entry) ||
                    entry.PoseVersion == geometry.Pose.Version) continue;
                if (scheduled > 0 && ((submeshBudget > 0 && submeshes + geometry.Mesh.subMeshCount > submeshBudget) ||
                    (budget > 0 && scheduled + triangles > budget))) continue;
                refreshSkins.Add(geometry.Id);
                scheduled += triangles;
                submeshes += geometry.Mesh.subMeshCount;
            }
        }

        private uint RegisterMaterial(BurpeMaterialSnapshot surface)
        {
            bool existing = materialIds.TryGetValue(surface.Material, out uint id);
            if (existing && surface.Same(materialSnapshots[(int)id])) return id;
            surface.GetReflectionSurface(out var tint, out var emission, out var baseMap, out var emissionMap, out float cutoff);
            var maps = new Vector4(RegisterTexture(baseMap.Texture), RegisterTexture(emissionMap.Texture), cutoff, 0);
            var data = new Surface
            {
                Tint = tint, Emission = emission, Maps = maps,
                BaseST = new Vector4(baseMap.Scale.x, baseMap.Scale.y, baseMap.Offset.x, baseMap.Offset.y),
                EmissionST = new Vector4(emissionMap.Scale.x, emissionMap.Scale.y, emissionMap.Offset.x, emissionMap.Offset.y)
            };
            if (existing)
            {
                materialData[(int)id] = data;
                materialSnapshots[(int)id] = surface;
            }
            else
            {
                id = (uint)materialData.Count;
                materialData.Add(data);
                materialSnapshots.Add(surface);
                materialIds.Add(surface.Material, id);
            }
            materialsDirty = true;
            return id;
        }

        private int RegisterTexture(Texture texture)
        {
            if (!texture || texture.dimension != TextureDimension.Tex2D) return -1;
            if (textureIds.TryGetValue(texture, out int index))
            {
                if (textureVersions[index] != texture.updateCount)
                {
                    textureVersions[index] = texture.updateCount;
                    textureCopies.Add(index);
                    atlasDirty = true;
                }
                return index;
            }
            if (textures.Count >= SystemInfo.maxTextureArraySlices) return -1;
            index = textures.Count;
            textures.Add(texture);
            textureVersions.Add(texture.updateCount);
            textureCopies.Add(index);
            atlasDirty = true;
            textureIds.Add(texture, index);
            return index;
        }

        private void Dispatch(WorldData d, CommandBuffer cmd)
        {
            if (atlasDirty)
            {
                foreach (int i in textureCopies)
                    if (textures[i]) cmd.Blit(textures[i], new RenderTargetIdentifier(atlas, 0, CubemapFace.Unknown, i));
                if (textureCopies.Count > 0) cmd.GenerateMips(atlas);
                textureCopies.Clear();
                atlasDirty = false;
            }
            nextFrame();
            if (sceneDirty)
            {
                using (new ProfilingScope(cmd, BuildSampler))
                    build(cmd, ref scratch);
                sceneDirty = false;
            }
            cmd.SetBufferCounterValue(unresolved, 0);
            cmd.SetComputeTextureParam(compactShader, compactKernel, "_ReflectionRoutes", d.Traced);
            cmd.SetComputeBufferParam(compactShader, compactKernel, "_Unresolved", unresolved);
            cmd.DispatchCompute(compactShader, compactKernel, (d.Width + 7) / 8, (d.Height + 7) / 8, 1);
            cmd.CopyCounterValue(unresolved, dispatchArgs, 0);

            bind(cmd, AccelName, shader);
            shader.SetBufferParam(cmd, Shader.PropertyToID("_BurpeUnresolved"), unresolved);
            shader.SetTextureParam(cmd, Shader.PropertyToID("_BurpeWorldDirections"), d.Directions);
            shader.SetTextureParam(cmd, Shader.PropertyToID("_BurpeWorldMips"), d.Mips);
            shader.SetTextureParam(cmd, Shader.PropertyToID("_BurpeWorldSource"), d.Source);
            shader.SetTextureParam(cmd, Shader.PropertyToID("_BurpeWorldResult"), d.Traced);
            shader.SetTextureParam(cmd, Shader.PropertyToID("_BurpeWorldDepth"), d.Depth);
            shader.SetTextureParam(cmd, Shader.PropertyToID("_BurpeWorldNormals"), d.Normals);
            shader.SetTextureParam(cmd, Shader.PropertyToID("_BurpeWorldAtlas"), atlas);
            shader.SetBufferParam(cmd, Shader.PropertyToID("_BurpeWorldSurfaces"), surfaces);
            shader.SetVectorParam(cmd, Shader.PropertyToID("_BurpeWorldEye"), d.Eye);
            shader.SetVectorParam(cmd, Shader.PropertyToID("_BurpeWorldSunDirection"), d.SunDirection);
            shader.SetVectorParam(cmd, Shader.PropertyToID("_BurpeWorldSunColor"), d.SunColor);
            shader.SetVectorParam(cmd, Shader.PropertyToID("_BurpeAmbientRight"), d.AmbientRight);
            shader.SetVectorParam(cmd, Shader.PropertyToID("_BurpeAmbientLeft"), d.AmbientLeft);
            shader.SetVectorParam(cmd, Shader.PropertyToID("_BurpeAmbientUp"), d.AmbientUp);
            shader.SetVectorParam(cmd, Shader.PropertyToID("_BurpeAmbientDown"), d.AmbientDown);
            shader.SetVectorParam(cmd, Shader.PropertyToID("_BurpeAmbientFront"), d.AmbientFront);
            shader.SetVectorParam(cmd, Shader.PropertyToID("_BurpeAmbientBack"), d.AmbientBack);
            shader.SetFloatParam(cmd, Shader.PropertyToID("_BurpeWorldProjectionPixels"), d.ProjectionPixels);
            shader.SetMatrixParam(cmd, Shader.PropertyToID("_BurpeWorldInverseVP"), d.InverseVP);
            shader.SetMatrixParam(cmd, Shader.PropertyToID("_BurpeWorldVP"), d.VP);
            shader.SetMatrixParam(cmd, Shader.PropertyToID("_BurpeWorldView"), d.View);
            shader.SetFloatParam(cmd, Shader.PropertyToID("_BurpeWorldDistance"), d.Distance);
            using (new ProfilingScope(cmd, TraversalSampler))
                shader.Dispatch(cmd, scratch, dispatchArgs);
        }

        public void Dispose()
        {
            shader = null;
            surfaces?.Dispose();
            surfaces = null;
            unresolved?.Dispose();
            unresolved = null;
            dispatchArgs?.Dispose();
            dispatchArgs = null;
            scratch?.Dispose();
            scratch = null;
            CoreUtils.Destroy(atlas);
            atlas = null;
            adapter?.Dispose();
            adapter = null;
            context?.Dispose();
            context = null;
        }
    }
}
