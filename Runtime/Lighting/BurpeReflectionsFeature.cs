// SPDX-License-Identifier: Apache-2.0
using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace ByKush.BURPE
{
    [DisallowMultipleRendererFeature("BURP-E Reflections")]
    public sealed class BurpeReflectionsFeature : ScriptableRendererFeature
    {
        [SerializeField] private Shader screenTraceShader;
        [SerializeField] private ComputeShader worldTraceShader;
        [SerializeField] private bool enableReflections = true;
        [SerializeField] private bool unresolvedWorldTrace = true;
        [SerializeField] private bool showReflectionRoutes;
        [SerializeField, Range(0, 1)] private float intensity = 1;
        [SerializeField, Range(8, 64)] private int screenSteps = 24;
        [SerializeField, Range(1, 4)] private int resolutionDivisor = 3;
        [SerializeField, Min(.1f)] private float screenDistance = 24;
        [SerializeField, Min(.01f)] private float screenThickness = .18f;
        [SerializeField, Min(.1f)] private float worldDistance = 36;
        [SerializeField, Range(.15f, 1f)] private float worldMinimumSmoothness = .55f;

        internal static readonly ProfilingSampler ScreenSampler = new("BURP-E SSR");
        internal static readonly ProfilingSampler WorldSampler = new("BURP-E unresolved triangle reflections");

        private static readonly Type BridgeType = typeof(UniversalRenderer).Assembly.GetType(
            "UnityEngine.Rendering.Universal.Internal.BurpeDiffuseBridge");
        private static readonly Action<RenderGraph, ContextContainer, TextureHandle, float> Resolve =
            (Action<RenderGraph, ContextContainer, TextureHandle, float>)BridgeType
                ?.GetMethod("RecordReflectionResolve", BindingFlags.Public | BindingFlags.Static)
                ?.CreateDelegate(typeof(Action<RenderGraph, ContextContainer, TextureHandle, float>));
        internal static readonly ProfilingSampler ResolveSampler =
            BridgeType?.GetField("ReflectionResolveSampler", BindingFlags.Public | BindingFlags.Static)
                ?.GetValue(null) as ProfilingSampler;

        private Material material;
        private ReflectionPass pass;
        private BurpeReflectionWorld world;
        internal bool EnableReflections { get => enableReflections; set => enableReflections = value; }
        internal bool EnableWorldTrace { get => unresolvedWorldTrace; set => unresolvedWorldTrace = value; }
        public string Status { get; private set; } = "";

        public override void Create()
        {
            Release();
            if (!screenTraceShader) screenTraceShader = Shader.Find("Hidden/BURP-E/Reflections");
            if (screenTraceShader && screenTraceShader.isSupported)
                material = CoreUtils.CreateEngineMaterial(screenTraceShader);
            pass = new ReflectionPass(this);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData data)
        {
            if (!enableReflections || intensity <= 0)
            {
                Status = "Disabled";
                return;
            }
            if (Resolve == null || !material)
            {
                Status = "Install the current URP bridge and assign the screen trace shader.";
                return;
            }
            var camera = data.cameraData;
            if (camera.renderType == CameraRenderType.Base && camera.cameraType == CameraType.Game &&
                !camera.camera.stereoEnabled && camera.cameraTargetDescriptor.msaaSamples == 1)
                renderer.EnqueuePass(pass);
        }

        private void Release()
        {
            CoreUtils.Destroy(material);
            material = null;
            world?.Dispose();
            world = null;
        }

        protected override void Dispose(bool disposing) => Release();

        private sealed class ReflectionPass : ScriptableRenderPass
        {
            private readonly BurpeReflectionsFeature feature;
            private static readonly int Depth = Shader.PropertyToID("_BurpeTraceDepth");
            private static readonly int Normals = Shader.PropertyToID("_BurpeTraceNormals");
            private static readonly int Flags = Shader.PropertyToID("_BurpeTraceFlags");
            private static readonly int Settings = Shader.PropertyToID("_BurpeTraceSettings");
            private static readonly Vector4 Fullscreen = new(1, 1, 0, 0);

            internal ReflectionPass(BurpeReflectionsFeature feature)
            {
                this.feature = feature;
                renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;
                requiresIntermediateTexture = true;
                ConfigureInput(ScriptableRenderPassInput.Depth);
            }

            private sealed class TraceData
            {
                internal TextureHandle Source, Depth, Normals, Flags;
                internal Material Material;
                internal Vector4 Settings;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var resources = frame.Get<UniversalResourceData>();
                var gb = resources.gBuffer;
                if (resources.isActiveTargetBackBuffer || !resources.cameraDepthTexture.IsValid() ||
                    gb == null || gb.Length < 3 || !gb[0].IsValid() || !gb[2].IsValid())
                {
                    feature.Status = "Requires a Deferred or Deferred+ camera with intermediate color and depth.";
                    return;
                }

                bool doWorld = false;
                if (feature.unresolvedWorldTrace && feature.worldTraceShader)
                {
                    feature.world ??= new BurpeReflectionWorld(feature.worldTraceShader);
                    doWorld = feature.world.Ready;
                }

                var source = resources.activeColorTexture;
                var desc = graph.GetTextureDesc(source);
                int divisor = Mathf.Max(1, feature.resolutionDivisor);
                desc.name = "BURP-E resolved reflection radiance";
                desc.width = Mathf.Max(1, (desc.width + divisor - 1) / divisor);
                desc.height = Mathf.Max(1, (desc.height + divisor - 1) / divisor);
                desc.msaaSamples = MSAASamples.None;
                desc.depthBufferBits = DepthBits.None;
                desc.colorFormat = GraphicsFormat.R16G16B16A16_SFloat;
                desc.enableRandomWrite = doWorld;
                desc.clearBuffer = false;
                var traced = graph.CreateTexture(desc);

                using (var builder = graph.AddRasterRenderPass<TraceData>(ScreenSampler.name, out var data, ScreenSampler))
                {
                    data.Source = source;
                    data.Depth = resources.cameraDepthTexture;
                    data.Flags = gb[0];
                    data.Normals = gb[2];
                    data.Material = feature.material;
                    data.Settings = new Vector4(0, feature.screenSteps, feature.screenDistance, feature.screenThickness);
                    builder.UseTexture(data.Source);
                    builder.UseTexture(data.Depth);
                    builder.UseTexture(data.Flags);
                    builder.UseTexture(data.Normals);
                    builder.SetRenderAttachment(traced, 0, AccessFlags.Write);
                    builder.AllowGlobalStateModification(true);
                    builder.SetRenderFunc(static (TraceData d, RasterGraphContext ctx) =>
                    {
                        ctx.cmd.SetGlobalTexture(Depth, d.Depth);
                        ctx.cmd.SetGlobalTexture(Flags, d.Flags);
                        ctx.cmd.SetGlobalTexture(Normals, d.Normals);
                        ctx.cmd.SetGlobalVector(Settings, d.Settings);
                        Blitter.BlitTexture(ctx.cmd, d.Source, Fullscreen, d.Material, 0);
                    });
                }

                feature.Status = "SSR active.";
                if (doWorld)
                {
                    var camera = frame.Get<UniversalCameraData>();
                    feature.world.Record(graph, camera, resources.cameraDepthTexture, gb[2],
                        traced, desc.width, desc.height, feature.worldDistance, feature.worldMinimumSmoothness);
                    feature.Status += " " + feature.world.Status;
                }
                else if (feature.unresolvedWorldTrace)
                    feature.Status += " " + (feature.world?.Status ?? "Assign the unified world trace compute shader.");

                if (feature.showReflectionRoutes)
                {
                    var debugDesc = graph.GetTextureDesc(source);
                    debugDesc.name = "BURP-E reflection route view";
                    var debug = graph.CreateTexture(debugDesc);
                    var blit = new RenderGraphUtils.BlitMaterialParameters(traced, debug, feature.material, 1);
                    graph.AddBlitPass(blit, "BURP-E reflection routes");
                    resources.cameraColor = debug;
                }
                else Resolve(graph, frame, traced, feature.intensity);
            }
        }
    }
}
