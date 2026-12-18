// SPDX-License-Identifier: Apache-2.0
using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

[assembly:System.Runtime.CompilerServices.InternalsVisibleTo("ByKush.BURPE.Editor")]

namespace ByKush.BURPE
{
    [DisallowMultipleRendererFeature("BURP-E Diffuse GI")]
    public sealed class BurpeGiFeature:ScriptableRendererFeature
    {
        public enum Quality { Low, Balanced, High }

        [SerializeField] private Shader worldIndirectShader;
        [SerializeField] private bool enableGi=true;
        [SerializeField] private Quality quality=Quality.Balanced;
        [SerializeField, Min(0)] private float intensity=1f;
        [SerializeField, Min(.1f)] private float bounceDistance=8f;
        [SerializeField] private LayerMask geometryLayers=-1;

        [SerializeField, Range(0,32)] private int localLightBudget=8;
        [SerializeField] private bool preserveNativeAmbient=false;

        private GiPass pass;
        private BurpeWorldIndirect world;
        private Quality activeQuality;
        private Shader activeShader;
        public string Status {get;private set;}="";
        public bool EnableGi {get=>enableGi;set=>enableGi=value;}
        public float Intensity {get=>intensity;set=>intensity=value;}
        public float BounceDistance {get=>bounceDistance;set=>bounceDistance=value;}
        public long AttachmentBytes=>world?.AttachmentBytes??0;
        public long TrackedTextureBytes=>world?.TrackedTextureBytes??0;
        public bool LastCaptureRebuilt=>world?.LastCaptureRebuilt??false;
#if UNITY_EDITOR
        internal bool BypassVisibilityForValidation {get;set;}
        internal bool PreserveNativeAmbient {get=>preserveNativeAmbient;set=>preserveNativeAmbient=value;}
#endif

        public static void SetGpuTimingRecording(bool value)
        {
            BurpeWorldIndirect.CaptureSampler.enableRecording=value;
            BurpeWorldIndirect.VisibilitySampler.enableRecording=value;
            BurpeWorldIndirect.GatherSampler.enableRecording=value;
        }

        public static Vector3 GpuMilliseconds=>new(BurpeWorldIndirect.CaptureSampler.gpuElapsedTime,
            BurpeWorldIndirect.VisibilitySampler.gpuElapsedTime,BurpeWorldIndirect.GatherSampler.gpuElapsedTime);

        // The optional, exact-version bridge is a public method in the embedded URP.
        // Resolving it once allows the package to compile safely in stock URP as well.
        private static class Bridge
        {
            private static readonly Type Type=typeof(UniversalRenderer).Assembly.GetType(
                "UnityEngine.Rendering.Universal.Internal.BurpeDiffuseBridge");
            internal static readonly Func<ScriptableRenderer,bool> Supports=Bind<Func<ScriptableRenderer,bool>>("Supports");
            internal static readonly Action<ContextContainer,TextureHandle> Publish=
                Bind<Action<ContextContainer,TextureHandle>>("Publish");

            private static T Bind<T>(string name) where T:Delegate
            {
                var method=Type?.GetMethod(name,BindingFlags.Public|BindingFlags.Static);
                return method?.CreateDelegate(typeof(T)) as T;
            }
        }

        public static bool BridgeInstalled=>Bridge.Publish!=null&&Bridge.Supports!=null;

        public override void Create()
        {
            ReleaseWorld();
            pass=new GiPass(this){renderPassEvent=RenderPassEvent.BeforeRenderingGbuffer};
        }

        public override void AddRenderPasses(ScriptableRenderer renderer,ref RenderingData renderingData)
        {
            if(!enableGi||!float.IsFinite(intensity)||intensity<=0)
            {
                Status="Disabled";
                ReleaseWorld();
                return;
            }
            if(!BridgeInstalled)
            {
                Status="BURP-E needs the URP 17.6 diffuse bridge. See the package README.";
                return;
            }
            if(!Bridge.Supports(renderer))
            {
                Status="BURP-E currently requires Deferred or Deferred+ with RenderGraph.";
                return;
            }
            var cameraData=renderingData.cameraData;
            if(cameraData.renderType!=CameraRenderType.Base||cameraData.cameraType!=CameraType.Game||
                cameraData.camera.stereoEnabled||cameraData.cameraTargetDescriptor.msaaSamples!=1)
                return;
            if(!worldIndirectShader)
            {
                Status="Assign the World Indirect shader on the renderer feature.";
                return;
            }
            renderer.EnqueuePass(pass);
        }

        protected override void Dispose(bool disposing)=>ReleaseWorld();

        private void ReleaseWorld()
        {
            world?.Dispose();
            world=null;
        }

        private sealed class GiPass:ScriptableRenderPass
        {
            private readonly BurpeGiFeature feature;
            internal GiPass(BurpeGiFeature feature)=>this.feature=feature;

            public override void RecordRenderGraph(RenderGraph graph,ContextContainer frame)
            {
                var cameraData=frame.Get<UniversalCameraData>();
                var camera=cameraData.camera;
                int samples=feature.quality==Quality.Low?16:feature.quality==Quality.High?32:24;
                int visibilitySize=feature.quality==Quality.Low?64:feature.quality==Quality.High?192:128;
                int steps=feature.quality==Quality.Low?6:feature.quality==Quality.High?14:10;
#if UNITY_EDITOR
                if(feature.BypassVisibilityForValidation)steps=0;
#endif
                int divisor=feature.quality==Quality.Low?4:feature.quality==Quality.High?2:3;
                if(feature.world==null||feature.activeQuality!=feature.quality||
                    feature.activeShader!=feature.worldIndirectShader)
                {
                    feature.ReleaseWorld();
                    try
                    {
                        feature.world=new BurpeWorldIndirect(feature.worldIndirectShader,mapSize:samples);
                        feature.activeQuality=feature.quality;
                        feature.activeShader=feature.worldIndirectShader;
                    }
                    catch(Exception ex){feature.Status=ex.Message;return;}
                }
                var descriptor=cameraData.cameraTargetDescriptor;
                float distance=float.IsFinite(feature.bounceDistance)?Mathf.Max(.1f,feature.bounceDistance):8f;
                var texture=feature.world.Record(graph,camera,feature.geometryLayers,divisor,visibilitySize,steps,feature.localLightBudget,
                    feature.intensity,distance,descriptor.width,descriptor.height,feature.preserveNativeAmbient);
                if(texture.IsValid())
                {
                    Bridge.Publish(frame,texture);
                    feature.Status=$"GI active. {feature.world.SkippedGeometry} unsupported contributions skipped.";
                }
                else feature.Status=feature.world.Failure;
            }
        }
    }
}
