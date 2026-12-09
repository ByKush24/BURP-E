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
        [SerializeField, HideInInspector] private float minimumSmoothness = 0.5f; // Legacy serialized setting; no longer controls reflection energy.
        [SerializeField] private bool debugSmoothness;
        private enum MaterialDebug { Off, Reflectance, Occlusion, Normals, Roughness, RoughnessBands, ReflectionCorrection }
        [SerializeField] private MaterialDebug materialDebug;
        [System.Serializable]
        private struct WorldProxy
        {
            public Vector3 center;
            public Vector3 size;
            [ColorUsage(false, true)] public Color radiance;
        }
        [SerializeField, Range(1, 16)] private int raysPerPixel = 4;
        [SerializeField] private bool environmentRelativeResolve = true;
        [Tooltip("Use the closest active reflection probe containing the camera as the radiance reference. If none exists, use Unity's sky reflection.")]
        [SerializeField] private bool useSceneRadiance = true;
        [SerializeField] private bool localDiffuseIrradiance;
        [SerializeField, Range(0, 2)] private float irradianceStrength = 1;
        [SerializeField, Range(4, 32)] private int irradianceSamples = 16;
        [SerializeField] private bool debugIrradiance;
        [SerializeField] private bool worldFallback = true;
        [SerializeField] private bool screenSpace = true;
        [SerializeField] private bool debugReflectionSource;
        [SerializeField] private WorldProxy[] worldProxies = new WorldProxy[0];
        private readonly Vector4[] proxyCenters = new Vector4[16];
        private readonly Vector4[] proxyExtents = new Vector4[16];
        private readonly Vector4[] proxyRadiance = new Vector4[16];
        private Material material;
        private ReflectionPass pass;

        private ReflectionProbe FindRadiance(Camera camera)
        {
            ReflectionProbe best = null;
            float bestDistance = float.PositiveInfinity;
            int bestImportance = int.MinValue;
            foreach (var probe in Object.FindObjectsByType<ReflectionProbe>())
            {
                if (!probe.isActiveAndEnabled || probe.texture == null || !probe.bounds.Contains(camera.transform.position))
                    continue;
                float d = (probe.transform.position-camera.transform.position).sqrMagnitude;
                if (probe.importance > bestImportance || (probe.importance == bestImportance && d < bestDistance))
                { best = probe; bestImportance = probe.importance; bestDistance = d; }
            }
            return best;
        }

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
            if (material == null || pass == null || (intensity <= 0 && !debugHits && !debugSmoothness && !debugReflectionSource && !localDiffuseIrradiance && !debugIrradiance && materialDebug == MaterialDebug.Off)) return;
            if (data.cameraData.renderType != CameraRenderType.Base) return;
            if (data.cameraData.cameraType != CameraType.Game && data.cameraData.cameraType != CameraType.SceneView) return;
            material.SetVector("_BurpeSettings", new Vector4(intensity, steps, distance, thickness));
            material.SetFloat("_BurpeDebug", debugHits ? 1 : 0);
            material.SetFloat("_BurpeDebugMaterial", (float)materialDebug);
            int count = worldFallback && worldProxies != null ? Mathf.Min(16, worldProxies.Length) : 0;
            for (int i = 0; i < count; i++)
            {
                var p = worldProxies[i];
                proxyCenters[i] = p.center;
                proxyExtents[i] = new Vector4(Mathf.Max(0.001f, Mathf.Abs(p.size.x)*0.5f), Mathf.Max(0.001f, Mathf.Abs(p.size.y)*0.5f), Mathf.Max(0.001f, Mathf.Abs(p.size.z)*0.5f), 0);
                proxyRadiance[i] = p.radiance.linear;
            }
            material.SetInt("_BurpeProxyCount", count);
            material.SetVectorArray("_BurpeProxyCenters", proxyCenters);
            material.SetVectorArray("_BurpeProxyExtents", proxyExtents);
            material.SetVectorArray("_BurpeProxyRadiance", proxyRadiance);
            material.SetFloat("_BurpeScreenSpace", screenSpace ? 1 : 0);
            material.SetFloat("_BurpeDebugSource", debugReflectionSource ? 1 : 0);
            material.SetInt("_BurpeRayCount", Mathf.Clamp(raysPerPixel,1,16));
            material.SetFloat("_BurpeDeltaResolve", environmentRelativeResolve ? 1 : 0);
            var capture = useSceneRadiance ? FindRadiance(data.cameraData.camera) : null;
            var texture = useSceneRadiance ? (capture != null ? capture.texture : ReflectionProbe.defaultTexture) : null;
            material.SetFloat("_BurpeHasCapture", texture != null ? 1 : 0);
            material.SetFloat("_BurpeLocalCapture", capture != null ? 1 : 0);
            var sky = ReflectionProbe.defaultTexture;
            material.SetFloat("_BurpeHasSky", sky != null ? 1 : 0);
            if (sky != null)
            {
                material.SetTexture("_BurpeSky", sky);
                material.SetVector("_BurpeSkyHDR", ReflectionProbe.defaultTextureHDRDecodeValues);
            }
            material.SetFloat("_BurpeIrradianceStrength", localDiffuseIrradiance ? irradianceStrength : 0);
            material.SetInt("_BurpeIrradianceSamples", irradianceSamples);
            material.SetFloat("_BurpeIrradianceDebug", debugIrradiance ? 1 : 0);
            material.SetFloat("_BurpeCaptureBox", capture != null && capture.boxProjection ? 1 : 0);
            if (texture != null)
            {
                material.SetTexture("_BurpeCapture", texture);
                material.SetVector("_BurpeCaptureHDR", capture != null ? capture.textureHDRDecodeValues : ReflectionProbe.defaultTextureHDRDecodeValues);
                if (capture != null)
                {
                    material.SetVector("_BurpeCapturePosition",capture.transform.position);
                    material.SetVector("_BurpeCaptureMin",capture.bounds.min);
                    material.SetVector("_BurpeCaptureMax",capture.bounds.max);
                }
            }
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
                public TextureHandle G0, G1, G2, Correction;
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
                desc.name = "_BurpeSignedIndirect";
                desc.colorFormat = UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16B16A16_SFloat;
                var correction = graph.CreateTexture(desc);
                using (var builder = graph.AddRasterRenderPass<PassData>("BURP-E Trace Indirect", out var data))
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
                    builder.SetRenderAttachment(correction, 0, AccessFlags.Write);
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
                using (var builder = graph.AddRasterRenderPass<PassData>("BURP-E Reconstruct Indirect", out var data))
                {
                    data.Source = source;
                    data.Correction = correction;
                    data.G0=gb[0]; data.G1=gb[1]; data.G2=gb[2];
                    data.Material=Material;
                    builder.UseTexture(source,AccessFlags.Read);
                    builder.UseTexture(correction,AccessFlags.Read);
                    builder.UseTexture(data.G0,AccessFlags.Read);
                    builder.UseTexture(data.G1,AccessFlags.Read);
                    builder.UseTexture(data.G2,AccessFlags.Read);
                    builder.UseTexture(resources.cameraDepthTexture,AccessFlags.Read);
                    builder.AllowGlobalStateModification(true);
                    builder.SetRenderAttachment(destination,0,AccessFlags.Write);
                    builder.SetRenderFunc((PassData d,RasterGraphContext ctx)=>
                    {
                        ctx.cmd.SetGlobalTexture(Shader.PropertyToID("_BurpeG0"),d.G0);
                        ctx.cmd.SetGlobalTexture(Shader.PropertyToID("_BurpeG1"),d.G1);
                        ctx.cmd.SetGlobalTexture(Shader.PropertyToID("_BurpeG2"),d.G2);
                        ctx.cmd.SetGlobalTexture(Shader.PropertyToID("_BurpeCorrection"),d.Correction);
                        Blitter.BlitTexture(ctx.cmd,d.Source,new Vector4(1,1,0,0),d.Material,1);
                    });
                }
                resources.cameraColor = destination;
            }
        }
    }
}
