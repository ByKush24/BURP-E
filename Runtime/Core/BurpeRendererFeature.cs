using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace ByKush.BURPE
{
    public sealed class BurpeRendererFeature : ScriptableRendererFeature
    {
        [SerializeField] private bool enableCore = true;
        [SerializeField] private bool includeSceneView = true;
        private CorePass pass;

        public override void Create()
        {
            pass = new CorePass { renderPassEvent = RenderPassEvent.AfterRenderingOpaques };
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (!enableCore || pass == null) return;
            var camera = renderingData.cameraData;
            if (camera.renderType != CameraRenderType.Base) return;
            if (camera.cameraType != CameraType.Game &&
                !(includeSceneView && camera.cameraType == CameraType.SceneView)) return;
            renderer.EnqueuePass(pass);
        }

        private sealed class CorePass : ScriptableRenderPass
        {
            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                var camera = frameData.Get<UniversalCameraData>();
                var shared = frameData.Create<BurpeFrameResources>();
                shared.Color = resources.activeColorTexture;
                shared.Depth = resources.activeDepthTexture;
                shared.CameraId = camera.camera.GetInstanceID();
                shared.Width = camera.cameraTargetDescriptor.width;
                shared.Height = camera.cameraTargetDescriptor.height;
                // No GPU pass is recorded until a consumer needs one.
            }
        }
    }
}
