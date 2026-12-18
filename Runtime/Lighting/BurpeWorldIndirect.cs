// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ByKush.BURPE
{
    /// <summary>One directional reflective shadow map and an isolated indirect-only camera render.</summary>
    public sealed partial class BurpeWorldIndirect : IDisposable
    {
        private const int CapturePass=0, IndirectPass=1;
        private static readonly int ViewProjection=Shader.PropertyToID("_BurpeViewProjection");
        private static readonly int Albedo=Shader.PropertyToID("_BurpeDiffuse");
        private static readonly int Emission=Shader.PropertyToID("_BurpeEmission");
        private static readonly int LightDirection=Shader.PropertyToID("_BurpeLightDirection");
        private static readonly int LightColor=Shader.PropertyToID("_BurpeLightColor");
        private static readonly int TexelArea=Shader.PropertyToID("_BurpeTexelArea");
        private static readonly int MapSize=Shader.PropertyToID("_BurpeMapSize");

        private BurpeSceneRegistry registry=new BurpeSceneRegistry();
        private readonly List<Draw> draws=new List<Draw>();
        private readonly MaterialPropertyBlock inputs=new MaterialPropertyBlock();
        private readonly CommandBuffer commands=new CommandBuffer{name="BURP-E World Indirect"};
        private readonly Scene? scope;
        private readonly int mapSize;
        private readonly RenderTargetIdentifier[] mrt=new RenderTargetIdentifier[3];
        private Material material;
        private RenderTexture positions,normals,flux,depth;
        private ulong capturedRevision;
        private bool captured,disposed;

        public string Failure {get;private set;}="";
        public bool LastCaptureRebuilt {get;private set;}
        public int SurfaceDrawCount=>draws.Count;

        private readonly struct Draw
        {
            public readonly Mesh Mesh;
            public readonly Matrix4x4 Transform;
            public readonly Vector4 Diffuse,Emission;
            public readonly int Submesh,Layer;
            public readonly uint RenderingLayers;
            public readonly Bounds Bounds;
            public readonly BurpeMaterialSnapshot Surface;
            public readonly bool Receives;
            public Draw(BurpeSceneRegistry.Geometry geometry,int submesh,Vector4 diffuse,Vector4 emission,bool receives=true)
            {
                Mesh=geometry.PosedMesh();
                Transform=geometry.Source is SkinnedMeshRenderer
                    ? geometry.Source.transform.localToWorldMatrix : geometry.LocalToWorld;
                Layer=geometry.Layer;RenderingLayers=geometry.RenderingLayers;
                Surface=geometry.Materials[submesh];Receives=receives;Bounds=geometry.Bounds;
                Submesh=geometry.FirstSubmesh+submesh;Diffuse=diffuse;Emission=emission;
            }
        }

        public BurpeWorldIndirect(Shader shader,Scene? scope=null,int mapSize=16)
        {
            this.scope=scope;
            this.mapSize=mapSize;
            try
            {
                if(!shader||!shader.isSupported||SystemInfo.supportedRenderTargetCount<3||
                   !SystemInfo.IsFormatSupported(GraphicsFormat.R32G32B32A32_SFloat,GraphicsFormatUsage.Render)||
                   !SystemInfo.IsFormatSupported(GraphicsFormat.R16G16B16A16_SFloat,GraphicsFormatUsage.Render))
                    throw new NotSupportedException("BURP-E needs three float render targets and a supported indirect shader.");
                if(scope.HasValue&&(!scope.Value.IsValid()||!scope.Value.isLoaded))throw new ArgumentException("A loaded scene is required.",nameof(scope));
                if(mapSize<4||mapSize>32)throw new ArgumentOutOfRangeException(nameof(mapSize));
                material=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
                if(material.FindPass("Capture")!=CapturePass||material.FindPass("Indirect")!=IndirectPass)
                    throw new NotSupportedException("BURP-E indirect shader passes are unavailable.");
                positions=CreateTarget("BURP-E light-view positions",RenderTextureFormat.ARGBFloat);
                normals=CreateTarget("BURP-E light-view normals",RenderTextureFormat.ARGBHalf);
                flux=CreateTarget("BURP-E light-view flux",RenderTextureFormat.ARGBHalf);
                depth=CreateTarget("BURP-E light-view depth",RenderTextureFormat.Depth,24);
                mrt[0]=positions;mrt[1]=normals;mrt[2]=flux;
                material.SetTexture("_BurpePositions",positions);
                material.SetTexture("_BurpeNormals",normals);
                material.SetTexture("_BurpeFlux",flux);
                material.SetInt(MapSize,mapSize);
            }
            catch {Dispose();throw;}
        }

        // Call from the main thread outside SRP render passes. No camera targets or renderer
        // settings are changed. The caller owns the separate linear HDR/depth output.
        public bool Render(Camera camera,RenderTexture output)
        {
            if(disposed)throw new ObjectDisposedException(nameof(BurpeWorldIndirect));
            if(!camera||!output||output==camera.targetTexture||output.dimension!=TextureDimension.Tex2D||
                output.depth<16||output.antiAliasing!=1||output.sRGB||
                (output.graphicsFormat!=GraphicsFormat.R16G16B16A16_SFloat&&
                 output.graphicsFormat!=GraphicsFormat.R32G32B32A32_SFloat))
                throw new ArgumentException("A camera and separate linear HDR, depth-backed single-sample output are required.");
            LastCaptureRebuilt=false;
            Failure="";
            var previousTarget=RenderTexture.active;
            commands.Clear();
            try
            {
                if(scope.HasValue&&(!scope.Value.IsValid()||!scope.Value.isLoaded))throw new InvalidOperationException("The capture scene is unloaded.");
                if(!positions.IsCreated()||!normals.IsCreated()||!flux.IsCreated()||!depth.IsCreated())
                {
                    captured=false;
                    if(!EnsureCreated(positions)||!EnsureCreated(normals)||!EnsureCreated(flux)||!EnsureCreated(depth))
                        throw new InvalidOperationException("BURP-E could not restore the capture targets.");
                }
                registry.Refresh(scope);
                bool rebuild=!captured||capturedRevision!=registry.Revision;
                if(rebuild)
                {
                    var bounds=PrepareDraws(-1);
                    if(draws.Count>0)RecordCapture(commands,GetLightFrame(bounds,FindLight()));
                }
                RecordOutputClear(output);
                if(draws.Count>0)
                {
                    var projection=GL.GetGPUProjectionMatrix(camera.nonJitteredProjectionMatrix,true);
                    commands.SetGlobalMatrix(ViewProjection,projection*camera.worldToCameraMatrix);
                    RecordGeometry(commands,IndirectPass,camera.cullingMask);
                }
                Graphics.ExecuteCommandBuffer(commands);
                capturedRevision=registry.Revision;
                captured=true;
                LastCaptureRebuilt=rebuild&&draws.Count>0;
                return true;
            }
            catch(Exception ex)
            {
                Failure=ex.Message;
                captured=false;
                commands.Clear();
                RecordOutputClear(output);
                Graphics.ExecuteCommandBuffer(commands);
                return false;
            }
            finally
            {
                commands.Clear();
                RenderTexture.active=previousTarget;
            }
        }

        private Bounds PrepareDraws(int layers)
        {
            draws.Clear();
            Bounds bounds=default;
            foreach(var geometry in registry.Geometries.Values)
            {
                if((layers&(1<<geometry.Layer))==0)continue;
                if(geometry.State!=BurpeSceneRegistry.GeometryState.MeshCandidate||
                   geometry.ShadowMode==ShadowCastingMode.ShadowsOnly||
                   !geometry.Mesh.HasVertexAttribute(VertexAttribute.Normal))
                    throw new InvalidOperationException($"Unsupported indirect geometry: {geometry.Source.name} ({geometry.State}).");
                if(!IsFinite(geometry.Bounds.min)||!IsFinite(geometry.Bounds.max)||
                   !float.IsFinite(geometry.LocalToWorld.determinant)||geometry.LocalToWorld.determinant==0f)
                    throw new InvalidOperationException($"Invalid indirect geometry bounds or transform: {geometry.Source.name}.");

                if(draws.Count==0)bounds=geometry.Bounds;else bounds.Encapsulate(geometry.Bounds);
                for(int slot=0;slot<geometry.Materials.Length;slot++)
                {
                    var descriptor=geometry.Materials[slot];
                    if(!descriptor.TryGetDiffuseSurface(out var diffuse,out var emission,out var reason))
                        throw new InvalidOperationException($"{geometry.Source.name}, {descriptor.Material.name}: {reason}.");
                    draws.Add(new Draw(geometry,slot,diffuse,emission));
                }
            }
            return bounds;
        }

        private readonly Dictionary<Renderer, bool> lodMembership = new();
        private readonly Plane[] receiverFrustum = new Plane[6];
        private readonly Vector4[] lightPositions = new Vector4[32];
        private readonly Vector4[] lightColors = new Vector4[32];
        private readonly Vector4[] lightDirections = new Vector4[32];
        private readonly Vector4[] lightCones = new Vector4[32];
        private readonly List<BurpeSceneRegistry.LightRecord> localLights = new();
        private Vector3 captureCenter;
        private float captureRadius;
        private Bounds? sampleBounds;

        private void PrepareGameplayDraws(int layers, Bounds bounds)
        {
            draws.Clear();
            lodMembership.Clear();
            sampleBounds = null;
            foreach (var group in UnityEngine.Object.FindObjectsByType<LODGroup>())
            {
                if (!group.enabled) continue;
                var levels = group.GetLODs();
                for (int i = 0; i < levels.Length; i++)
                    foreach (var renderer in levels[i].renderers)
                        if (renderer && (i == 0 || !lodMembership.ContainsKey(renderer)))
                            lodMembership[renderer] = i == 0;
            }

            int skipped = 0;
            foreach (var geometry in registry.Geometries.Values)
            {
                if ((layers & (1 << geometry.Layer)) == 0 || !bounds.Intersects(geometry.Bounds)) continue;
                if (geometry.Source is Renderer renderer &&
                    lodMembership.TryGetValue(renderer, out bool highest) && !highest) continue;
                if (geometry.Source is not (MeshRenderer or SkinnedMeshRenderer) || !geometry.Mesh || !IsFinite(geometry.Bounds.min) ||
                    !IsFinite(geometry.Bounds.max) || !float.IsFinite(geometry.LocalToWorld.determinant) ||
                    geometry.LocalToWorld.determinant == 0)
                {
                    skipped++;
                    continue;
                }

                int slots = Mathf.Min(geometry.Mesh.subMeshCount - geometry.FirstSubmesh, geometry.Materials.Length);
                for (int i = 0; i < slots; i++)
                {
                    if (geometry.Mesh.GetTopology(geometry.FirstSubmesh+i) != MeshTopology.Triangles) { skipped++; continue; }
                    var surface = geometry.Materials[i];
                    if (surface == null || surface.Transparent) continue;
                    bool supported = surface.Kind != BurpeMaterialSnapshot.Model.Unsupported;
                    if (!supported) skipped++;
                    if (!sampleBounds.HasValue) sampleBounds = geometry.Bounds;
                    else { var combined = sampleBounds.Value; combined.Encapsulate(geometry.Bounds); sampleBounds = combined; }
                    draws.Add(new Draw(geometry, i, Vector4.zero, Vector4.zero,
                        supported &&
                        geometry.ShadowMode != ShadowCastingMode.ShadowsOnly));
                }
            }
            SkippedGeometry = skipped;
        }

        internal int SkippedGeometry { get; private set; }

        private BurpeSceneRegistry.LightRecord GatherLights(Vector3 center, int layers, int budget)
        {
            BurpeSceneRegistry.LightRecord main = null;
            localLights.Clear();
            foreach (var light in registry.Lights.Values)
            {
                if ((light.CullingMask & layers) == 0 || light.BakeType == LightmapBakeType.Baked ||
                    !float.IsFinite(light.Intensity) || light.Intensity < 0) continue;
                switch (light.Type)
                {
                    case LightType.Directional:
                        if (main == null || light.Intensity > main.Intensity) main = light;
                        break;
                    case LightType.Point:
                    case LightType.Spot:
                        if (light.Range > .01f && (light.Position - center).sqrMagnitude <=
                            (captureRadius + light.Range) * (captureRadius + light.Range))
                            localLights.Add(light);
                        break;
                }
            }
            localLights.Sort((a, b) => LightScore(b, center).CompareTo(LightScore(a, center)));
            if (localLights.Count > budget) localLights.RemoveRange(budget, localLights.Count - budget);
            return main;
        }

        private static float LightScore(BurpeSceneRegistry.LightRecord light, Vector3 center) =>
            light.Intensity / Mathf.Max(1f, (light.Position - center).sqrMagnitude);

        private static Color LinearColor(BurpeSceneRegistry.LightRecord light) =>
            light.Color.linear * (light.UseTemperature
                ? Mathf.CorrelatedColorTemperatureToRGB(light.Temperature) : Color.white) * light.Intensity;

        private void BindCaptureLights(BurpeSceneRegistry.LightRecord main, Draw draw)
        {
            bool Affects(BurpeSceneRegistry.LightRecord l) => l != null &&
                (l.CullingMask & (1 << draw.Layer)) != 0 && (l.RenderingLayers & draw.RenderingLayers) != 0;
            inputs.SetVector(LightColor, Affects(main) ? LinearColor(main) : Color.clear);
            int count = 0;
            foreach (var light in localLights)
            {
                if (!Affects(light)) continue;
                var position = light.Position;
                lightPositions[count] = new Vector4(position.x, position.y, position.z, 1f / (light.Range * light.Range));
                lightColors[count] = LinearColor(light);
                lightDirections[count] = light.Rotation * Vector3.forward;
                if (light.Type == LightType.Spot)
                {
                    float outer = Mathf.Cos(light.Outer * Mathf.Deg2Rad * .5f);
                    float inner = Mathf.Cos(light.Inner * Mathf.Deg2Rad * .5f);
                    float inverse = 1f / Mathf.Max(.001f, inner - outer);
                    lightCones[count] = new Vector4(inverse, -outer * inverse, 0, 0);
                }
                else lightCones[count] = new Vector4(0, 1, 0, 0);
                count++;
            }
            inputs.SetInteger("_BurpeLocalLightCount", count);
            if (count == 0) return;
            inputs.SetVectorArray("_BurpeLocalPositions", lightPositions);
            inputs.SetVectorArray("_BurpeLocalColors", lightColors);
            inputs.SetVectorArray("_BurpeLocalDirections", lightDirections);
            inputs.SetVectorArray("_BurpeLocalCones", lightCones);
        }

        private static bool IsFinite(Vector3 v)=>float.IsFinite(v.x)&&float.IsFinite(v.y)&&float.IsFinite(v.z);

        private BurpeSceneRegistry.LightRecord FindLight(int layers=-1)
        {
            BurpeSceneRegistry.LightRecord result=null;
            foreach(var light in registry.Lights.Values)
            {
                if(light.Type!=LightType.Directional||(light.CullingMask&layers)==0)continue;
                if(result!=null||light.Cookie||light.UseTemperature||(light.CullingMask&layers)!=layers||
                    light.BakeType!=LightmapBakeType.Realtime)
                    throw new InvalidOperationException("BURP-E requires one real-time directional light covering the selected layers without a cookie or temperature override.");
                result=light;
            }
            if(result==null)throw new InvalidOperationException("Add a real-time directional light to inspect indirect lighting.");
            if(!float.IsFinite(result.Intensity)||result.Intensity<0f||
               !IsFinite(new Vector3(result.Color.r,result.Color.g,result.Color.b)))
                throw new InvalidOperationException("The directional light has invalid color or intensity.");
            foreach(var geometry in registry.Geometries.Values)
            {
                if((layers&(1<<geometry.Layer))==0)continue;
                if((geometry.RenderingLayers&result.RenderingLayers)==0)
                    throw new InvalidOperationException($"The diagnostic does not capture excluded rendering layers: {geometry.Source.name}.");
            }
            return result;
        }

        private static LightFrame GetLightFrame(Bounds worldBounds,BurpeSceneRegistry.LightRecord light)
        {
            var rotation=light?.Rotation??Quaternion.LookRotation(new Vector3(.33f,-.92f,.21f));
            Vector3 direction=rotation*Vector3.forward;
            Vector3 eye=worldBounds.center-direction*(worldBounds.extents.magnitude+1f);
            var view=Matrix4x4.Scale(new Vector3(1f,1f,-1f))*Matrix4x4.TRS(eye,rotation,Vector3.one).inverse;
            var lightBounds=new Bounds(view.MultiplyPoint3x4(worldBounds.center),Vector3.zero);
            for(int corner=0;corner<8;corner++)
            {
                var p=new Vector3((corner&1)==0?worldBounds.min.x:worldBounds.max.x,
                    (corner&2)==0?worldBounds.min.y:worldBounds.max.y,(corner&4)==0?worldBounds.min.z:worldBounds.max.z);
                lightBounds.Encapsulate(view.MultiplyPoint3x4(p));
            }
            lightBounds.Expand(.1f);
            var min=lightBounds.min;var max=lightBounds.max;
            var projection=Matrix4x4.Ortho(min.x,max.x,min.y,max.y,-max.z,-min.z);
            return new LightFrame(GL.GetGPUProjectionMatrix(projection,true)*view,eye,-direction,
                light==null?Color.clear:LinearColor(light),new Vector2(max.x-min.x,max.y-min.y),light);
        }

        private void RecordCapture(CommandBuffer cmd,LightFrame light)
        {
            cmd.SetRenderTarget(mrt,depth);
            cmd.SetViewport(new Rect(0,0,mapSize,mapSize));
            cmd.ClearRenderTarget(true,true,Color.clear);
            cmd.SetGlobalMatrix(ViewProjection,light.VP);
            cmd.SetGlobalVector(LightDirection,light.ToLight);
            cmd.SetGlobalVector(LightColor,light.Color);
            cmd.SetGlobalFloat(TexelArea,light.Size.x*light.Size.y/(mapSize*mapSize));
            if (!scope.HasValue)
            {
                cmd.SetGlobalMatrix("_BurpeLightVP",light.VP);
                cmd.SetGlobalVector("_BurpeLightEye",light.Eye);
                cmd.SetGlobalFloat("_BurpeVisibilityTexel",Mathf.Max(light.Size.x,light.Size.y)/visibility.width);
                cmd.SetGlobalInteger("_BurpeVisibilitySize",visibility.width);
            }
            RecordGeometry(cmd,CapturePass,-1,light.Main);
        }

        private void RecordGeometry(CommandBuffer cmd,int pass,int cullingMask,BurpeSceneRegistry.LightRecord main=null)
        {
            foreach(var draw in draws)
            {
                if((cullingMask&(1<<draw.Layer))==0)continue;
                inputs.Clear();
                if (!scope.HasValue)
                {
                    draw.Surface.BindCapture(inputs, draw.Mesh.HasVertexAttribute(VertexAttribute.Tangent));
                    if (pass == CapturePass) BindCaptureLights(main, draw);
                }
                inputs.SetVector(Albedo,draw.Diffuse);
                inputs.SetVector(Emission,draw.Emission);
                cmd.DrawMesh(draw.Mesh,draw.Transform,material,draw.Submesh,pass,inputs);
            }
        }

        private void RecordOutputClear(RenderTexture output)
        {
            commands.SetRenderTarget(output);
            commands.SetViewport(new Rect(0,0,output.width,output.height));
            commands.ClearRenderTarget(true,true,Color.clear);
        }

        private RenderTexture CreateTarget(string label,RenderTextureFormat format,int depthBits=0)
        {
            var target=new RenderTexture(mapSize,mapSize,depthBits,format,RenderTextureReadWrite.Linear)
                {name=label,filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.HideAndDontSave};
            if(EnsureCreated(target))return target;
            Destroy(target);
            throw new InvalidOperationException($"Could not allocate {label}.");
        }

        private static bool EnsureCreated(RenderTexture target)=>target.IsCreated()||target.Create();

        private static void Destroy(UnityEngine.Object value)
        {
            if(!value)return;
            if(value is RenderTexture texture)texture.Release();
            if(Application.isPlaying)UnityEngine.Object.Destroy(value);else UnityEngine.Object.DestroyImmediate(value);
        }

        public void Dispose()
        {
            if(disposed)return;
            disposed=true;
            commands.Dispose();
            DisposeGraphTargets();
            Destroy(positions);Destroy(normals);Destroy(flux);Destroy(depth);Destroy(material);
        }
    }
}
