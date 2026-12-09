using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace ByKush.BURPE
{
    // Same renderer feature asset identity as the old package. All old tracing code is removed.
    public sealed class BurpeReflectionsFeature : ScriptableRendererFeature
    {
        public enum View { Off, Roughness, Reflectance, Normals, WorldHit, WorldAlbedo, WorldRadiance, ReflectionSource, DiffuseIrradiance, ReflectionCorrection }
        [SerializeField] private Shader reflectionShader;
        [SerializeField] private bool worldTracing = true;
        [SerializeField, Tooltip("Refine diffuse-looking visible hits using the current scene; world geometry remains the fallback.")]
        private bool screenRefinement;
        [SerializeField, Tooltip("Restrict composition to specular-workflow Lit receivers (including OpenPBR). Disable only for compatible URP Lit materials with native environment reflections enabled.")]
        private bool specularWorkflowOnly = true;
        [SerializeField, Range(0,1)] private float reflectionBlend = 1;
        [SerializeField, Range(1,16)] private int specularSamples = 4;
        [SerializeField, Min(0.1f)] private float traceDistance = 30;
        [SerializeField, Range(32,256)] private int screenSteps = 128;
        [SerializeField, Range(1,4)] private int pixelStride = 1;
        [SerializeField, Range(.005f,.25f)] private float screenThickness = .05f;
        [SerializeField] private bool temporalReconstruction = true;
        [SerializeField, Tooltip("Only enable composition in an unbaked, sky/ambient-probe-only scene. Do not double-count lightmaps or APV.")]
        private bool skyOnlyDiffuseReplacement;
        [SerializeField, Range(1,16)] private int diffuseSamples = 4;
        [SerializeField, Range(0,1)] private float diffuseBlend = 1;
        [SerializeField] private View debugView;
        [SerializeField] private bool includeSceneView = true;

        private Material material;
        private LightingPass pass;
        private bool warnedNoWorld;

        public override void Create()
        {
            pass?.Dispose();
            CoreUtils.Destroy(material);
            if(reflectionShader == null) reflectionShader=Shader.Find("Hidden/BURP-E/Reflections");
            material=reflectionShader != null ? CoreUtils.CreateEngineMaterial(reflectionShader):null;
            pass=new LightingPass { renderPassEvent=RenderPassEvent.BeforeRenderingTransparents };
            pass.ConfigureInput(ScriptableRenderPassInput.Depth|ScriptableRenderPassInput.Motion);
            pass.requiresIntermediateTexture=true;
            warnedNoWorld=false;
        }
        public override void AddRenderPasses(ScriptableRenderer renderer,ref RenderingData data)
        {
            if(material==null||pass==null)return;
            var camera=data.cameraData.camera;
            if(data.cameraData.renderType!=CameraRenderType.Base||camera==null||camera.stereoEnabled||camera.orthographic)return;
            if(camera.cameraType!=CameraType.Game&&!(includeSceneView&&camera.cameraType==CameraType.SceneView))return;
            var scene=BurpeWorldScene.Active;
            // No baked scene: preserve stock URP. Never fall back to the removed legacy backend.
            if(scene==null||!scene.EnsureBuffers())
            {
                if(!warnedNoWorld)
                {
                    Debug.LogWarning("BURP-E: no valid world bake. Tools > BURP-E > Create World Lighting Scene, then Bake World Geometry. Native URP lighting remains active.");
                    warnedNoWorld=true;
                }
                return;
            }
            warnedNoWorld=false;
            pass.Material=material;
            pass.Scene=scene;
            pass.Settings=new Settings
            {
                World=worldTracing,Screen=screenRefinement,SpecularOnly=specularWorkflowOnly,
                Blend=reflectionBlend,Distance=traceDistance,Steps=screenSteps,Stride=pixelStride,Thickness=screenThickness,
                Samples=specularSamples,Temporal=temporalReconstruction,Diffuse=skyOnlyDiffuseReplacement,
                DiffuseSamples=diffuseSamples,DiffuseBlend=diffuseBlend,Debug=(int)debugView
            };
            renderer.EnqueuePass(pass);
        }
        protected override void Dispose(bool disposing)
        {
            pass?.Dispose();pass=null;
            CoreUtils.Destroy(material);material=null;
        }
        private struct Settings
        {
            public bool World,Screen,SpecularOnly,Temporal,Diffuse;
            public float Blend,Distance,Thickness,DiffuseBlend;
            public int Steps,Stride,Samples,DiffuseSamples,Debug;
            public int Signature()
            {
                unchecked
                {
                    int h=17;
                    h=h*31+World.GetHashCode();h=h*31+Screen.GetHashCode();h=h*31+SpecularOnly.GetHashCode();
                    h=h*31+Blend.GetHashCode();h=h*31+Distance.GetHashCode();h=h*31+Thickness.GetHashCode();
                    h=h*31+Steps;h=h*31+Stride;h=h*31+Samples;h=h*31+DiffuseSamples;
                    h=h*31+Diffuse.GetHashCode();h=h*31+DiffuseBlend.GetHashCode();h=h*31+Temporal.GetHashCode();
                    return h*31+Debug;
                }
            }
        }
        private sealed class FrameLighting
        {
            public readonly Vector4[] Positions=new Vector4[16],Colors=new Vector4[16],Directions=new Vector4[16],Cones=new Vector4[16],SH=new Vector4[7];
            public int Count;
            public Texture Sky;
            public Vector4 SkyHDR;
            private static Vector4 V(Vector3 v,float w=0)=>new Vector4(v.x,v.y,v.z,w);
            public FrameLighting(Vector3 cameraPosition)
            {
                // Off-screen lights must remain available to the world hit shader.
                var lights=UnityEngine.Object.FindObjectsByType<Light>();
                Array.Sort(lights,(a,b)=>
                {
                    bool da=a.type==LightType.Directional,db=b.type==LightType.Directional;
                    if(da!=db)return da?-1:1;
                    return (a.transform.position-cameraPosition).sqrMagnitude.CompareTo((b.transform.position-cameraPosition).sqrMagnitude);
                });
                foreach(var l in lights)
                {
                    if(Count>=16)break;
                    if(!l.isActiveAndEnabled||l.intensity<=0||l.bakingOutput.lightmapBakeType==LightmapBakeType.Baked)continue;
                    if(l.type!=LightType.Directional&&l.type!=LightType.Point&&l.type!=LightType.Spot)continue;
                    int i=Count++;
                    float kind=l.type==LightType.Directional?0:l.type==LightType.Point?1:2;
                    Color color=l.color.linear*l.intensity;
                    Positions[i]=V(l.transform.position,kind);Colors[i]=new Vector4(color.r,color.g,color.b,l.range);
                    Directions[i]=V(kind==0?-l.transform.forward:l.transform.forward);
                    float outer=Mathf.Cos(l.spotAngle*Mathf.Deg2Rad*.5f),inner=Mathf.Cos(l.innerSpotAngle*Mathf.Deg2Rad*.5f);
                    Cones[i]=new Vector4(outer,1/Mathf.Max(.001f,inner-outer),l.shadows!=LightShadows.None?1:0,0);
                }
                var sh=RenderSettings.ambientProbe;
                for(int c=0;c<3;c++)
                {
                    SH[c]=new Vector4(sh[c,3],sh[c,1],sh[c,2],sh[c,0]-sh[c,6]);
                    SH[c+3]=new Vector4(sh[c,4],sh[c,5],3*sh[c,6],sh[c,7]);
                }
                SH[6]=new Vector4(sh[0,8],sh[1,8],sh[2,8],1);
                Sky=ReflectionProbe.defaultTexture;
                SkyHDR=ReflectionProbe.defaultTextureHDRDecodeValues;
            }
        }
        private sealed class History
        {
            public readonly RTHandle[] Color=new RTHandle[2],Geometry=new RTHandle[2];
            public int Index,Width,Height,Frame=-1,Signature,WorldRevision;
            public bool Valid;
            public Vector3 CameraPosition;
            public BurpeWorldAsset Asset;
            public Camera Camera;
            public void Ensure(int w,int h)
            {
                if(Color[0]!=null&&w==Width&&h==Height)return;
                Release();Width=w;Height=h;
                for(int i=0;i<2;i++)
                {
                    Color[i]=Allocate(w,h,GraphicsFormat.R16G16B16A16_SFloat,"BURP-E indirect history "+i);
                    Geometry[i]=Allocate(w,h,GraphicsFormat.R32G32B32A32_SFloat,"BURP-E geometry history "+i);
                }
                Index=0;Valid=false;
            }
            private static RTHandle Allocate(int w,int h,GraphicsFormat format,string name)
            {
                var desc=new RenderTextureDescriptor(w,h,format,0)
                {
                    msaaSamples=1,volumeDepth=1,dimension=TextureDimension.Tex2D,
                    useMipMap=false,autoGenerateMips=false,useDynamicScale=false,enableRandomWrite=false
                };
                var tex=new RenderTexture(desc){name=name,filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
                if(!tex.Create()){CoreUtils.Destroy(tex);throw new InvalidOperationException("Could not allocate "+name);}
                return RTHandles.Alloc(tex,true);
            }
            public void Release()
            {
                for(int i=0;i<2;i++){Color[i]?.Release();Geometry[i]?.Release();Color[i]=Geometry[i]=null;}
                Valid=false;Frame=-1;
            }
        }
        private sealed class LightingPass:ScriptableRenderPass
        {
            public Material Material;
            public BurpeWorldScene Scene;
            public Settings Settings;
            private readonly Dictionary<int,History> histories=new Dictionary<int,History>();
            private int sequence;
            private sealed class PassData
            {
                public TextureHandle Source,G0,G1,G2,Depth,Motion,Previous,PreviousGeometry,Resolved;
                public GraphicsBuffer Nodes,Triangles,Materials;
                public Texture2DArray Maps;
                public int NodeCount,Sequence,HistoryValid;
                public Vector3 PreviousCamera;
                public Material Material;
                public Settings Settings;
                public FrameLighting Lighting;
            }
            public void Dispose()
            {
                foreach(var h in histories.Values)h.Release();
                histories.Clear();
            }
            private static void BindGBuffer(PassData d,RasterGraphContext ctx)
            {
                ctx.cmd.SetGlobalTexture("_BurpeG0",d.G0);
                ctx.cmd.SetGlobalTexture("_BurpeG1",d.G1);
                ctx.cmd.SetGlobalTexture("_BurpeG2",d.G2);
                ctx.cmd.SetGlobalTexture("_BurpeDepth",d.Depth);
            }
            private static void BindSettings(PassData d)
            {
                var m=d.Material;var s=d.Settings;
                m.SetVector("_BurpeParams",new Vector4(s.Blend,s.Distance,s.Thickness,s.Stride));
                m.SetInt("_BurpeSteps",s.Steps);m.SetInt("_BurpeSamples",s.Samples);
                m.SetInt("_BurpeDiffuseSamples",s.DiffuseSamples);m.SetInt("_BurpeFrame",d.Sequence);
                m.SetInt("_BurpeDebugMode",s.Debug);
                m.SetInt("_BurpeWorldEnabled",s.World?1:0);m.SetInt("_BurpeScreenEnabled",s.Screen?1:0);
                m.SetInt("_BurpeSpecularOnly",s.SpecularOnly?1:0);
                m.SetInt("_BurpeDiffuseMode",s.Diffuse?1:0);m.SetFloat("_BurpeDiffuseStrength",s.DiffuseBlend);
            }
            private static void Inputs(IRasterRenderGraphBuilder builder,PassData d)
            {
                builder.UseTexture(d.Source,AccessFlags.Read);
                builder.UseTexture(d.G0,AccessFlags.Read);builder.UseTexture(d.G1,AccessFlags.Read);
                builder.UseTexture(d.G2,AccessFlags.Read);builder.UseTexture(d.Depth,AccessFlags.Read);
                builder.AllowGlobalStateModification(true);
            }
            private void Fill(PassData d,TextureHandle source,TextureHandle[] gb,TextureHandle depth,int frame)
            {
                d.Source=source;d.G0=gb[0];d.G1=gb[1];d.G2=gb[2];d.Depth=depth;
                d.Material=Material;d.Settings=Settings;d.Sequence=frame;
            }
            public override void RecordRenderGraph(RenderGraph graph,ContextContainer frame)
            {
                var resources=frame.Get<UniversalResourceData>();
                var cameraData=frame.Get<UniversalCameraData>();
                var gb=resources.gBuffer;
                if(resources.isActiveTargetBackBuffer||!resources.cameraDepthTexture.IsValid()||
                    gb==null||gb.Length<3||!gb[0].IsValid()||!gb[1].IsValid()||!gb[2].IsValid())return;
                var source=resources.activeColorTexture;
                if(!source.IsValid()||Scene==null||Scene.BakedScene==null||Scene.Nodes==null)return;
                var camera=cameraData.camera;
                int seq=++sequence;
                var sourceDesc=graph.GetTextureDesc(source);
                var traceDesc=sourceDesc;
                traceDesc.name="_BurpeIndirectTrace";traceDesc.clearBuffer=false;
                traceDesc.msaaSamples=MSAASamples.None;traceDesc.depthBufferBits=DepthBits.None;
                traceDesc.colorFormat=GraphicsFormat.R16G16B16A16_SFloat;
                var trace=graph.CreateTexture(traceDesc);
                var lighting=new FrameLighting(camera.transform.position);
                using(var builder=graph.AddRasterRenderPass<PassData>("BURP-E World + Screen Trace",out var d))
                {
                    Fill(d,source,gb,resources.cameraDepthTexture,seq);
                    d.Nodes=Scene.Nodes;d.Triangles=Scene.Triangles;d.Materials=Scene.Materials;
                    d.Maps=Scene.BakedScene.Maps;d.NodeCount=Scene.BakedScene.Nodes.Length/BurpeWorldAsset.NodeStride;d.Lighting=lighting;
                    Inputs(builder,d);
                    builder.UseBuffer(graph.ImportBuffer(d.Nodes),AccessFlags.Read);
                    builder.UseBuffer(graph.ImportBuffer(d.Triangles),AccessFlags.Read);
                    builder.UseBuffer(graph.ImportBuffer(d.Materials),AccessFlags.Read);
                    builder.UseAllGlobalTextures(true);
                    builder.SetRenderAttachment(trace,0,AccessFlags.Write);
                    builder.SetRenderFunc((PassData data,RasterGraphContext ctx)=>
                    {
                        BindSettings(data);BindGBuffer(data,ctx);
                        ctx.cmd.SetGlobalBuffer("_BurpeNodes",data.Nodes);
                        ctx.cmd.SetGlobalBuffer("_BurpeTriangles",data.Triangles);
                        ctx.cmd.SetGlobalBuffer("_BurpeMaterials",data.Materials);
                        var m=data.Material;var l=data.Lighting;
                        m.SetTexture("_BurpeWorldMaps",data.Maps);m.SetInt("_BurpeNodeCount",data.NodeCount);
                        m.SetInt("_BurpeLightCount",l.Count);
                        m.SetVectorArray("_BurpeLightPos",l.Positions);m.SetVectorArray("_BurpeLightColor",l.Colors);
                        m.SetVectorArray("_BurpeLightDir",l.Directions);m.SetVectorArray("_BurpeLightCone",l.Cones);
                        m.SetVectorArray("_BurpeSH",l.SH);
                        m.SetFloat("_BurpeHasWorldSky",l.Sky!=null?1:0);
                        if(l.Sky!=null){m.SetTexture("_BurpeWorldSky",l.Sky);m.SetVector("_BurpeWorldSkyHDR",l.SkyHDR);}
                        Blitter.BlitTexture(ctx.cmd,data.Source,new Vector4(1,1,0,0),m,0);
                    });
                }
                TextureHandle resolved=trace;
                int id=camera.GetInstanceID();
                if(!histories.TryGetValue(id,out var history))
                {history=new History{Camera=camera};histories.Add(id,history);}
                // Avoid histories for debug views and unsupported dynamic-resolution render sizes.
                bool reconstruct=Settings.Debug==0&&!camera.allowDynamicResolution&&
                    sourceDesc.width>0&&sourceDesc.height>0;
                if(reconstruct)
                {
                    history.Ensure(sourceDesc.width,sourceDesc.height);
                    int signature=Settings.Signature(),now=Time.frameCount;
                    bool motionValid=resources.motionVectorColor.IsValid();
                    bool canReuse=Settings.Temporal&&Application.isPlaying&&camera.cameraType==CameraType.Game&&
                        motionValid&&history.Valid&&history.Frame==now-1&&history.Asset==Scene.BakedScene&&history.Signature==signature&&history.WorldRevision==Scene.Revision&&
                        Vector3.Distance(history.CameraPosition,camera.transform.position)<5;
                    int prev=history.Index,next=1-prev;
                    var oldColor=graph.ImportTexture(history.Color[prev]);
                    var oldGeo=graph.ImportTexture(history.Geometry[prev]);
                    var newColor=graph.ImportTexture(history.Color[next]);
                    var newGeo=graph.ImportTexture(history.Geometry[next]);
                    using(var builder=graph.AddRasterRenderPass<PassData>("BURP-E Material-Aware Temporal Reconstruction",out var d))
                    {
                        Fill(d,trace,gb,resources.cameraDepthTexture,seq);
                        d.Previous=oldColor;d.PreviousGeometry=oldGeo;
                        d.Motion=motionValid?resources.motionVectorColor:trace;
                        d.HistoryValid=canReuse?1:0;d.PreviousCamera=history.CameraPosition;
                        Inputs(builder,d);
                        builder.UseTexture(d.Previous,AccessFlags.Read);builder.UseTexture(d.PreviousGeometry,AccessFlags.Read);
                        builder.UseTexture(d.Motion,AccessFlags.Read);
                        builder.SetRenderAttachment(newColor,0,AccessFlags.Write);
                        builder.SetRenderAttachment(newGeo,1,AccessFlags.Write);
                        builder.SetRenderFunc((PassData data,RasterGraphContext ctx)=>
                        {
                            BindSettings(data);BindGBuffer(data,ctx);
                            ctx.cmd.SetGlobalTexture("_BurpeHistory",data.Previous);
                            ctx.cmd.SetGlobalTexture("_BurpeHistoryGeometry",data.PreviousGeometry);
                            ctx.cmd.SetGlobalTexture("_BurpeMotion",data.Motion);
                            data.Material.SetInt("_BurpeHistoryValid",data.HistoryValid);
                            data.Material.SetVector("_BurpePreviousCamera",data.PreviousCamera);
                            Blitter.BlitTexture(ctx.cmd,data.Source,new Vector4(1,1,0,0),data.Material,1);
                        });
                    }
                    resolved=newColor;
                    history.Index=next;history.Valid=true;history.Frame=now;
                    history.Signature=signature;history.Asset=Scene.BakedScene;history.WorldRevision=Scene.Revision;history.CameraPosition=camera.transform.position;
                }
                else history.Valid=false;
                var outputDesc=sourceDesc;outputDesc.name="_BurpeWorldLightingComposite";
                outputDesc.clearBuffer=false;outputDesc.msaaSamples=MSAASamples.None;outputDesc.depthBufferBits=DepthBits.None;
                var destination=graph.CreateTexture(outputDesc);
                using(var builder=graph.AddRasterRenderPass<PassData>("BURP-E Indirect Composition",out var d))
                {
                    d.Material=Material;d.Settings=Settings;d.Source=source;d.Resolved=resolved;
                    builder.UseTexture(source,AccessFlags.Read);builder.UseTexture(resolved,AccessFlags.Read);
                    builder.AllowGlobalStateModification(true);
                    builder.SetRenderAttachment(destination,0,AccessFlags.Write);
                    builder.SetRenderFunc((PassData data,RasterGraphContext ctx)=>
                    {
                        data.Material.SetInt("_BurpeDebugMode",data.Settings.Debug);
                        ctx.cmd.SetGlobalTexture("_BurpeResolved",data.Resolved);
                        Blitter.BlitTexture(ctx.cmd,data.Source,new Vector4(1,1,0,0),data.Material,2);
                    });
                }
                resources.cameraColor=destination;
            }
        }
    }
}
