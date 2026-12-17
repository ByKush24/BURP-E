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
        private GraphicsBuffer scratch, surfaces;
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
        private readonly Dictionary<Renderer, bool> lodMembership = new();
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
            internal ulong Frame;
        }

        private sealed class WorldData
        {
            internal BurpeReflectionWorld Owner;
            internal TextureHandle Depth, Normals, Traced;
            internal int Width, Height;
            internal bool OctNormals;
            internal Vector4 Eye, Forward, SunDirection, SunColor;
            internal Vector4 AmbientRight, AmbientLeft, AmbientUp, AmbientDown, AmbientFront, AmbientBack;
            internal Matrix4x4 InverseVP;
            internal float Distance, MinimumSmoothness;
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
            TextureHandle traced, int width, int height, float distance, float minimumSmoothness)
        {
            try
            {
                registry = BurpeSceneRegistry.RefreshGameplay();
                cameraMask = camera.camera.cullingMask;
                if (registry.Revision != sceneRevision || lastCameraMask != cameraMask)
                {
                    RefreshInstances();
                    sceneRevision = registry.Revision;
                    lastCameraMask = cameraMask;
                }
                if (instances.Count == 0) { Status = "No eligible meshes for world reflections."; return; }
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
                data.MinimumSmoothness = minimumSmoothness;
                data.OctNormals = Shader.IsKeywordEnabled("_GBUFFER_NORMALS_OCT");
                var cam = camera.camera;
                data.Eye = cam.transform.position;
                data.Eye.w = cam.orthographic ? 1 : 0;
                data.Forward = cam.transform.forward;
                data.InverseVP = (GL.GetGPUProjectionMatrix(camera.GetProjectionMatrix(), true) * camera.GetViewMatrix()).inverse;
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
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (WorldData d, UnsafeGraphContext ctx) =>
                    d.Owner.Dispatch(d, CommandBufferHelpers.GetNativeCommandBuffer(ctx.cmd)));
                Status = $"Selective software triangle tracing active on {instances.Count} renderers.";
            }
            catch (Exception error)
            {
                Status = (error.InnerException ?? error).Message;
                // A failed partial geometry update cannot be used again.
                Dispose();
            }
        }

        private void RefreshInstances()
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

            ulong frame = registry.Revision + 1;
            // The camera mask can change without changing the registry revision.
            foreach (var instance in instances.Values) instance.Frame = 0;

            foreach (var geometry in registry.Geometries.Values)
            {
                if (geometry.Source is not MeshRenderer renderer || !geometry.Mesh ||
                    (cameraMask.value & (1 << geometry.Layer)) == 0 ||
                    (lodMembership.TryGetValue(renderer, out bool highest) && !highest) ||
                    geometry.ShadowMode == ShadowCastingMode.ShadowsOnly) continue;
                var mesh = geometry.Mesh;
                int count = mesh.subMeshCount;
                if (count == 0 || !mesh.HasVertexAttribute(VertexAttribute.Position)) continue;

                var transform = renderer.transform.localToWorldMatrix;
                if (!float.IsFinite(transform.determinant) || transform.determinant == 0) continue;
                var ids = new uint[count];
                var masks = new uint[count];
                var opaque = new bool[count];
                bool eligible = false, triangleMesh = true;
                for (int i = 0; i < count; i++)
                {
                    triangleMesh &= mesh.GetTopology(i) == MeshTopology.Triangles && mesh.GetIndexCount(i) > 0;
                    var surface = i < geometry.Materials.Length ? geometry.Materials[i] : null;
                    if (surface == null || surface.Transparent || surface.AlphaClip ||
                        surface.Kind == BurpeMaterialSnapshot.Model.Unsupported) continue;
                    ids[i] = RegisterMaterial(surface);
                    masks[i] = 1;
                    opaque[i] = true;
                    eligible = true;
                }
                if (!triangleMesh || !eligible) continue;
                // Unity's software builder consumes FP32 positions directly.
                if (mesh.GetVertexAttributeFormat(VertexAttribute.Position) != VertexAttributeFormat.Float32)
                    continue;

                if (instances.TryGetValue(geometry.Id, out var instance))
                {
                    if (instance.Mesh == mesh && ids.AsSpan().SequenceEqual(instance.Materials) &&
                        masks.AsSpan().SequenceEqual(instance.Mask))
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

                add(geometry.Id, mesh, transform, masks, ids, opaque, geometry.RenderingLayers);
                instances[geometry.Id] = new Instance
                    { Mesh = mesh, Transform = transform, Materials = ids, Mask = masks, Frame = frame };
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
                    filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.HideAndDontSave
                };
                if (!atlas.Create()) throw new InvalidOperationException("Unable to allocate reflection material textures.");
                atlasDirty = true;
            }
        }

        private uint RegisterMaterial(BurpeMaterialSnapshot surface)
        {
            bool existing = materialIds.TryGetValue(surface.Material, out uint id);
            if (existing && surface.Same(materialSnapshots[(int)id])) return id;
            surface.GetReflectionSurface(out var tint, out var emission, out var baseMap, out var emissionMap);
            var maps = new Vector4(RegisterTexture(baseMap.Texture), RegisterTexture(emissionMap.Texture), 0, 0);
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
            atlasDirty = true;
            return id;
        }

        private int RegisterTexture(Texture texture)
        {
            if (!texture || texture.dimension != TextureDimension.Tex2D) return -1;
            if (textureIds.TryGetValue(texture, out int index)) return index;
            if (textures.Count >= SystemInfo.maxTextureArraySlices) return -1;
            index = textures.Count;
            textures.Add(texture);
            textureIds.Add(texture, index);
            return index;
        }

        private void Dispatch(WorldData d, CommandBuffer cmd)
        {
            if (atlasDirty)
            {
                for (int i = 0; i < textures.Count; i++)
                    cmd.Blit(textures[i], new RenderTargetIdentifier(atlas, 0, CubemapFace.Unknown, i));
                atlasDirty = false;
            }
            nextFrame();
            if (sceneDirty)
            {
                build(cmd, ref scratch);
                sceneDirty = false;
            }
            bind(cmd, AccelName, shader);
            shader.SetTextureParam(cmd, Shader.PropertyToID("_BurpeWorldResult"), d.Traced);
            shader.SetTextureParam(cmd, Shader.PropertyToID("_BurpeWorldDepth"), d.Depth);
            shader.SetTextureParam(cmd, Shader.PropertyToID("_BurpeWorldNormals"), d.Normals);
            shader.SetTextureParam(cmd, Shader.PropertyToID("_BurpeWorldAtlas"), atlas);
            shader.SetBufferParam(cmd, Shader.PropertyToID("_BurpeWorldSurfaces"), surfaces);
            shader.SetVectorParam(cmd, Shader.PropertyToID("_BurpeWorldEye"), d.Eye);
            shader.SetVectorParam(cmd, Shader.PropertyToID("_BurpeWorldForward"), d.Forward);
            shader.SetVectorParam(cmd, Shader.PropertyToID("_BurpeWorldSunDirection"), d.SunDirection);
            shader.SetVectorParam(cmd, Shader.PropertyToID("_BurpeWorldSunColor"), d.SunColor);
            shader.SetVectorParam(cmd, Shader.PropertyToID("_BurpeAmbientRight"), d.AmbientRight);
            shader.SetVectorParam(cmd, Shader.PropertyToID("_BurpeAmbientLeft"), d.AmbientLeft);
            shader.SetVectorParam(cmd, Shader.PropertyToID("_BurpeAmbientUp"), d.AmbientUp);
            shader.SetVectorParam(cmd, Shader.PropertyToID("_BurpeAmbientDown"), d.AmbientDown);
            shader.SetVectorParam(cmd, Shader.PropertyToID("_BurpeAmbientFront"), d.AmbientFront);
            shader.SetVectorParam(cmd, Shader.PropertyToID("_BurpeAmbientBack"), d.AmbientBack);
            shader.SetFloatParam(cmd, Shader.PropertyToID("_BurpeWorldMinSmoothness"), d.MinimumSmoothness);
            shader.SetMatrixParam(cmd, Shader.PropertyToID("_BurpeWorldInverseVP"), d.InverseVP);
            shader.SetFloatParam(cmd, Shader.PropertyToID("_BurpeWorldDistance"), d.Distance);
            shader.SetIntParam(cmd, Shader.PropertyToID("_BurpeWorldOctNormals"), d.OctNormals ? 1 : 0);
            shader.Dispatch(cmd, scratch, (uint)d.Width, (uint)d.Height, 1);
        }

        public void Dispose()
        {
            shader = null;
            surfaces?.Dispose();
            surfaces = null;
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
