using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace ByKush.BURPE
{
    public sealed class BurpeReflectionsFeature : ScriptableRendererFeature
    {
        [SerializeField] private Shader reflectionShader;
        [SerializeField, Range(0, 1)] private float intensity = 0.35f;
        [SerializeField, Range(8, 64)] private int steps = 24;
        [SerializeField, Min(0.1f)] private float distance = 20f;
        [SerializeField, Min(0.01f)] private float thickness = 0.2f;
        [SerializeField] private bool debugHits;
        [SerializeField, Range(0, 1)] private float minimumSmoothness = 0.5f;
        [SerializeField] private bool debugSmoothness;
        private enum MaterialDebug { Off, Reflectance, Occlusion, Normals }
        [SerializeField] private MaterialDebug materialDebug;
        private Material material;
        private ReflectionPass pass;

        public override void Create()
        {
            CoreUtils.Destroy(material);
            material = reflectionShader != null ? CoreUtils.CreateEngineMaterial(reflectionShader) : null;
            pass = new ReflectionPass { renderPassEvent = RenderPassEvent.BeforeRenderingTransparents };
            pass.ConfigureInput(ScriptableRenderPassInput.Depth);
            pass.requiresIntermediateTexture = true;
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData data)
        {
            if (material == null || pass == null || (intensity <= 0 && !debugHits && !debugSmoothness && materialDebug == MaterialDebug.Off)) return;
            if (data.cameraData.renderType != CameraRenderType.Base) return;
            if (data.cameraData.cameraType != CameraType.Game && data.cameraData.cameraType != CameraType.SceneView) return;
            material.SetVector("_BurpeSettings", new Vector4(intensity, steps, distance, thickness));
            material.SetFloat("_BurpeDebug", debugHits ? 1 : 0);
            material.SetFloat("_BurpeDebugMaterial", (float)materialDebug);
            pass.Material = material;
            pass.MinimumSmoothness = minimumSmoothness;
            pass.DebugSmoothness = debugSmoothness;
            renderer.EnqueuePass(pass);
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(material);
            material = null;
        }

        private sealed class ReflectionPass : ScriptableRenderPass
        {
            public Material Material;
            public float MinimumSmoothness;
            public bool DebugSmoothness;
            private sealed class PassData
            {
                public TextureHandle Source;
                public TextureHandle G0, G1, G2;
                public float MinimumSmoothness;
                public bool DebugSmoothness;
                public Material Material;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var resources = frame.Get<UniversalResourceData>();
                if (resources.isActiveTargetBackBuffer || !resources.cameraDepthTexture.IsValid()) return;
                var gb = resources.gBuffer;
                if (gb == null || gb.Length < 3 || !gb[0].IsValid() || !gb[1].IsValid() || !gb[2].IsValid()) return;
                var source = resources.activeColorTexture;
                var desc = graph.GetTextureDesc(source);
                desc.name = "_BurpeReflectionComposite";
                desc.clearBuffer = false;
                desc.msaaSamples = MSAASamples.None;
                desc.depthBufferBits = DepthBits.None;
                var destination = graph.CreateTexture(desc);
                using (var builder = graph.AddRasterRenderPass<PassData>("BURP-E Screen Space Reflections", out var data))
                {
                    data.Source = source;
                    data.G0 = gb[0]; data.G1 = gb[1]; data.G2 = gb[2];
                    data.MinimumSmoothness = MinimumSmoothness;
                    data.DebugSmoothness = DebugSmoothness;
                    builder.UseTexture(data.G0, AccessFlags.Read);
                    builder.UseTexture(data.G1, AccessFlags.Read);
                    builder.UseTexture(data.G2, AccessFlags.Read);
                    builder.AllowGlobalStateModification(true);
                    data.Material = Material;
                    builder.UseTexture(source, AccessFlags.Read);
                    builder.UseTexture(resources.cameraDepthTexture, AccessFlags.Read);
                    builder.SetRenderAttachment(destination, 0, AccessFlags.Write);
                    builder.SetRenderFunc((PassData d, RasterGraphContext ctx) =>
                        {
                            ctx.cmd.SetGlobalTexture(Shader.PropertyToID("_BurpeG0"), d.G0);
                            ctx.cmd.SetGlobalTexture(Shader.PropertyToID("_BurpeG1"), d.G1);
                            ctx.cmd.SetGlobalTexture(Shader.PropertyToID("_BurpeG2"), d.G2);
                            d.Material.SetFloat("_BurpeMinSmoothness", d.MinimumSmoothness);
                            d.Material.SetFloat("_BurpeDebugSmoothness", d.DebugSmoothness ? 1 : 0);
                            Blitter.BlitTexture(ctx.cmd, d.Source, new Vector4(1, 1, 0, 0), d.Material, 0);
                        });
                }
                resources.cameraColor = destination;
            }
        }
    }
}
