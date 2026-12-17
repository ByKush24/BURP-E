// SPDX-License-Identifier: Apache-2.0
import { createHash } from 'node:crypto';
import { cpSync, existsSync, mkdirSync, readFileSync, readdirSync, renameSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const id = 'com.unity.render-pipelines.universal';
const root = resolve(process.argv[2] || '.');
const target = join(root, 'Packages', id);
const cache = join(root, 'Library', 'PackageCache');
const gbufferPath = 'Runtime/Passes/GBufferPass.cs';
const lightingPath = 'ShaderLibrary/GlobalIllumination.hlsl';
const outputPath = 'ShaderLibrary/GBufferOutput.hlsl';
const resolveMarker = 'public static void RecordReflectionResolve(';
const bridgeMarker = 'public sealed class BurpeDiffuseBridge';
const lightingMarker = 'TEXTURE2D(_BurpeIndirectTexture);';
const previousHashes = new Map([
  [gbufferPath, '5D48691F9B5219E26A4BC2F6ABE65CAFA58A8A9127505EAAD73127BBD0BA5D56'],
  [lightingPath, '6B653E4429613B1CB41532354770DB15E6AC44C20C6A21D98A332D26819FC8A5'],
  [outputPath, '3190A7802B20F850FA1CD6B47645F1E4634F635420CAD048DE313612A44B0868'],
]);
const hashes = new Map([
  [outputPath, previousHashes.get(outputPath)],
  [gbufferPath, '519082D91CD368E3504E34B7787E1D6FEE0DBB8C5638AF7750D737CCEAD96AE8'],
  [lightingPath, '23938DCB7FAF56B4C277EF0B7D824779C9FB8FCD1CCAD05BC4EE43AE0D98A4FF'],
]);

function patch(source, before, after) {
  if (source.split(before).length !== 2) throw new Error(`Ambiguous URP bridge patch anchor: ${before}`);
  return source.replace(before, after);
}

function patchGBuffer(s) {
  s = patch(s, '    // Render all tiled-based deferred lights.', `    // BURP-E opt-in diffuse input, confined to this camera's native GBuffer pass.
    [UnityEngine.Scripting.Preserve]
    public sealed class BurpeDiffuseBridge : ContextItem
    {
        internal TextureHandle irradiance;

        [UnityEngine.Scripting.Preserve]
        public static bool Supports(ScriptableRenderer renderer) =>
            renderer is UniversalRenderer universal && universal.usesDeferredLighting;

        [UnityEngine.Scripting.Preserve]
        public static void Publish(ContextContainer frame, TextureHandle texture) =>
            frame.GetOrCreate<BurpeDiffuseBridge>().irradiance = texture;

        public override void Reset() => irradiance = TextureHandle.nullHandle;
    }

    // Render all tiled-based deferred lights.`);
  s = patch(s, '            cmd.DrawRendererList(rendererList);', `            if (data.burpeDiffuse.IsValid())
            {
                cmd.SetGlobalTexture("_BurpeIndirectTexture", data.burpeDiffuse);
                cmd.SetGlobalFloat("_BurpeDiffuseEnabled", 1f);
            }
            cmd.DrawRendererList(rendererList);
            if (data.burpeDiffuse.IsValid())
                cmd.SetGlobalFloat("_BurpeDiffuseEnabled", 0f);`);
  s = patch(s, '            internal TextureHandle screenSpaceIrradianceHdl;',
    '            internal TextureHandle burpeDiffuse;\n            internal TextureHandle screenSpaceIrradianceHdl;');
  return patch(s, '            TextureHandle irradianceTexture = resourceData.irradianceTexture;', `            passData.burpeDiffuse = TextureHandle.nullHandle;
            if (frameData.Contains<BurpeDiffuseBridge>())
            {
                passData.burpeDiffuse = frameData.Get<BurpeDiffuseBridge>().irradiance;
                if (passData.burpeDiffuse.IsValid())
                    builder.UseTexture(passData.burpeDiffuse, AccessFlags.Read);
            }

            TextureHandle irradianceTexture = resourceData.irradianceTexture;`);
}

function patchLighting(s) {
  // Change only the diffuse term after native mixed-light processing. Stock Lit and
  // OpenPBR already call this overload; reflection probes, AO and direct stay native.
  const offset = s.indexOf('half3 GlobalIllumination(BRDFData brdfData, BRDFData brdfDataClearCoat, float clearCoatMask,\n    half3 bakedGI, half occlusion, float3 positionWS,');
  if (offset < 0) throw new Error('URP GlobalIllumination overload changed');
  s = s.slice(0, offset) + `${lightingMarker}
float _BurpeDiffuseEnabled;

` + s.slice(offset);
  const diffuse = s.indexOf('    half3 indirectDiffuse = bakedGI;', offset);
  if (diffuse < 0) throw new Error('URP diffuse assignment changed');
  const at = diffuse + '    half3 indirectDiffuse = bakedGI;'.length;
  return s.slice(0, at) + `
    UNITY_BRANCH if (_BurpeDiffuseEnabled > 0.5)
    {
        float4 burpe = SAMPLE_TEXTURE2D_LOD(_BurpeIndirectTexture, sampler_PointClamp, normalizedScreenSpaceUV, 0.0);
        float eyeDepth = -TransformWorldToView(positionWS).z;
        // The half-resolution receiver pass stores view depth; pixels belonging
        // to excluded or foreground geometry keep their original diffuse GI.
        if (burpe.a > 0.0 && abs(eyeDepth - burpe.a) <= max(0.025, eyeDepth * 0.0075))
            indirectDiffuse = (half3)burpe.rgb;
    }` + s.slice(at);
}

function upgradeLighting(s) {
  s = patch(s, 'float _BurpeDiffuseEnabled;', `float _BurpeDiffuseEnabled;
TEXTURE2D(_BurpeReflectionTexture);
TEXTURE2D_FLOAT(_BurpeReflectionDepth);
float _BurpeResolveEnabled;
float _BurpeReflectionStrength;
static half3 burpeSpecularDelta;`);
  const start = s.indexOf('        float4 burpe = SAMPLE_TEXTURE2D_LOD');
  const end = s.indexOf('\n    }', start);
  if (start < 0 || end < 0) throw new Error('Missing BURP-E diffuse bridge.');
  s = s.slice(0, start) + `        float eyeDepth = -TransformWorldToView(positionWS).z;
        uint width, height;
        _BurpeIndirectTexture.GetDimensions(width, height);
        float2 size = float2(width, height);
        float2 pixel = normalizedScreenSpaceUV * size - 0.5;
        int2 corner = int2(floor(pixel));
        float2 f = frac(pixel);
        float3 irradiance = 0;
        float weight = 0;
        float preserve = 0;
        [unroll] for (int y = 0; y < 2; y++)
        [unroll] for (int x = 0; x < 2; x++)
        {
            int2 coord = clamp(corner + int2(x, y), int2(0,0), int2(size) - 1);
            float4 tap = LOAD_TEXTURE2D(_BurpeIndirectTexture, coord);
            float w = (x == 0 ? 1-f.x : f.x) * (y == 0 ? 1-f.y : f.y);
            if (tap.a != 0 && abs(eyeDepth - abs(tap.a)) <= max(0.04, eyeDepth * 0.012))
            {
                irradiance += tap.rgb * w;
                preserve += (tap.a < 0 ? 1 : 0) * w;
                weight += w;
            }
        }
        if (weight > 0.05)
            indirectDiffuse = (half3)(irradiance / weight + bakedGI * (preserve / weight));` + s.slice(end);
  s = patch(s, 'TEXTURE2D(_BurpeIndirectTexture);', 'TEXTURE2D(_BurpeIndirectTexture);\nfloat4 _BurpeIndirectTexture_TexelSize;');
  return patch(s, '    half3 color = EnvironmentBRDF(brdfData, indirectDiffuse, indirectSpecular, fresnelTerm);\n\n    if (IsOnlyAOLightingFeatureEnabled())', `    UNITY_BRANCH if (_BurpeResolveEnabled > 0.5)
    {
        burpeSpecularDelta = 0;
        #if !defined(_ENVIRONMENTREFLECTIONS_OFF) && !defined(_SPECULARHIGHLIGHTS_OFF)
        uint reflectionWidth, reflectionHeight;
        _BurpeReflectionTexture.GetDimensions(reflectionWidth, reflectionHeight);
        float2 traceSize = float2(reflectionWidth, reflectionHeight);
        float2 p = normalizedScreenSpaceUV * traceSize - 0.5;
        int2 center = clamp(int2(p + 0.5), int2(0,0), int2(traceSize) - 1);
        float4 traced = LOAD_TEXTURE2D(_BurpeReflectionTexture, center);
        if (traced.a > 0.0 && !IsOnlyAOLightingFeatureEnabled())
        {
            // Reconstruct only the selected source and receiver plane.
            int2 corner = int2(floor(p));
            float2 f = frac(p);
            float3 radiance = 0;
            float total = 0;
            float geoTolerance = max(.025, abs(TransformWorldToView(positionWS).z) * .008);
            [unroll] for (int y = 0; y < 2; y++)
            [unroll] for (int x = 0; x < 2; x++)
            {
                int2 coord = clamp(corner + int2(x,y), int2(0,0), int2(traceSize)-1);
                float4 tap = LOAD_TEXTURE2D(_BurpeReflectionTexture, coord);
                if (tap.a != traced.a) continue;
                float2 sampleUV = (float2(coord) + .5) / traceSize;
                float rawDepth = SAMPLE_TEXTURE2D_LOD(_BurpeReflectionDepth, sampler_PointClamp, sampleUV, 0).r;
                #if !UNITY_REVERSED_Z
                rawDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, rawDepth);
                #endif
                float3 world = ComputeWorldSpacePosition(sampleUV, rawDepth, UNITY_MATRIX_I_VP);
                float weight = (x == 0 ? 1-f.x : f.x) * (y == 0 ? 1-f.y : f.y);
                if (abs(dot(world - positionWS, normalWS)) <= geoTolerance)
                {
                    radiance += tap.rgb * weight;
                    total += weight;
                }
            }
            if (total > .01)
            {
            traced.rgb = radiance / total;
            half weight = _BurpeReflectionStrength * saturate((brdfData.perceptualRoughness - 0.85) * -6.6667);
            burpeSpecularDelta = (half3(traced.rgb) - indirectSpecular) *
                                EnvironmentBRDFSpecular(brdfData, fresnelTerm) * (occlusion * weight);
            #if defined(_CLEARCOAT) || defined(_CLEARCOATMAP)
            burpeSpecularDelta *= 1.0 - (kDielectricSpec.x + kDielectricSpec.a * fresnelTerm) * clearCoatMask;
            #endif
            }
        }
        #endif
    }

    half3 color = EnvironmentBRDF(brdfData, indirectDiffuse, indirectSpecular, fresnelTerm);

    if (IsOnlyAOLightingFeatureEnabled())`);
}

function upgradeOutput(s) {
  return patch(patch(s, '    output.gBuffer0 = half4(surfaceData.albedo.rgb, PackGBufferMaterialFlags(materialFlags));',
    '    output.gBuffer0 = half4(surfaceData.albedo.rgb, PackGBufferMaterialFlags(materialFlags));\n    if (_BurpeResolveEnabled > 0.5) output.gBuffer0 = 0;'),
    '    output.gBuffer0 = half4(brdfData.albedo.rgb, PackGBufferMaterialFlags(materialFlags));',
    '    output.gBuffer0 = half4(brdfData.albedo.rgb, PackGBufferMaterialFlags(materialFlags));\n    if (_BurpeResolveEnabled > 0.5) output.gBuffer0 = half4(burpeSpecularDelta, 0);');
}

function upgradeGBuffer(s) {
  s = patch(s, '        internal TextureHandle irradiance;', `        internal TextureHandle irradiance;
        internal GBufferPass gbuffer;
        public static readonly ProfilingSampler ReflectionResolveSampler = new ProfilingSampler("BURP-E native reflection resolve");

        [UnityEngine.Scripting.Preserve]
        public static void RecordReflectionResolve(RenderGraph graph, ContextContainer frame, TextureHandle traced, float strength)
        {
            if (frame.Contains<BurpeDiffuseBridge>())
                frame.Get<BurpeDiffuseBridge>().gbuffer?.RecordBurpeResolve(graph, frame, traced, strength);
        }`);
  s = patch(s, 'public override void Reset() => irradiance = TextureHandle.nullHandle;', `public override void Reset()
        {
            irradiance = TextureHandle.nullHandle;
            gbuffer = null;
        }`);
  s = patch(s, '            passData.burpeDiffuse = TextureHandle.nullHandle;', `            frameData.GetOrCreate<BurpeDiffuseBridge>().gbuffer = this;
            passData.burpeDiffuse = TextureHandle.nullHandle;`);
  const index = s.lastIndexOf('    }\n}');
  if (index < 0) throw new Error('Missing GBuffer pass boundary.');
  return s.slice(0, index) + `
        private sealed class BurpeResolveData
        {
            internal RendererListHandle list;
            internal TextureHandle traced, depth;
            internal float strength;
        }

        internal void RecordBurpeResolve(RenderGraph graph, ContextContainer frame, TextureHandle traced, float strength)
        {
            var resources = frame.Get<UniversalResourceData>();
            var rendering = frame.Get<UniversalRenderingData>();
            var camera = frame.Get<UniversalCameraData>();
            var lights = frame.Get<UniversalLightData>();
            using var builder = graph.AddRasterRenderPass<BurpeResolveData>(BurpeDiffuseBridge.ReflectionResolveSampler.name,
                out var data, BurpeDiffuseBridge.ReflectionResolveSampler);
            var blend = BlendState.defaultValue;
            blend.blendState0 = new RenderTargetBlendState(ColorWriteMask.Red | ColorWriteMask.Green | ColorWriteMask.Blue,
                BlendMode.One, BlendMode.One);
            var state = new RenderStateBlock(RenderStateMask.Blend | RenderStateMask.Depth)
            {
                blendState = blend,
                depthState = new DepthState(false, CompareFunction.Equal)
            };
            var settings = CreateDrawingSettings(s_ShaderTagUniversalGBuffer, rendering, camera, lights, camera.defaultOpaqueSortFlags);
            var parameters = new RendererListParams(rendering.cullResults, settings, m_FilteringSettings);
            using var tagValues = new NativeArray<ShaderTagId>(1, Allocator.Temp);
            using var states = new NativeArray<RenderStateBlock>(new[] { state }, Allocator.Temp);
            parameters.tagValues = tagValues;
            parameters.stateBlocks = states;
            data.list = graph.CreateRendererList(parameters);
            data.traced = traced;
            data.depth = resources.cameraDepthTexture;
            data.strength = strength;
            builder.UseRendererList(data.list);
            builder.UseTexture(traced, AccessFlags.Read);
            builder.UseTexture(data.depth, AccessFlags.Read);
            RenderGraphUtils.UseDBufferIfValid(builder, resources);
            builder.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.ReadWrite);
            builder.SetRenderAttachmentDepth(resources.activeDepthTexture, AccessFlags.Read);
            builder.AllowGlobalStateModification(true);
            builder.SetRenderFunc(static (BurpeResolveData d, RasterGraphContext ctx) =>
            {
                ctx.cmd.SetGlobalTexture("_BurpeReflectionTexture", d.traced);
                ctx.cmd.SetGlobalTexture("_BurpeReflectionDepth", d.depth);
                ctx.cmd.SetGlobalFloat("_BurpeReflectionStrength", d.strength);
                ctx.cmd.SetGlobalFloat("_BurpeResolveEnabled", 1f);
                ctx.cmd.DrawRendererList(d.list);
                ctx.cmd.SetGlobalFloat("_BurpeResolveEnabled", 0f);
            });
        }
` + s.slice(index);
}

const digest = bytes => createHash('sha256').update(bytes).digest('hex').toUpperCase();
function upgrade(source, destination, alreadyPatched) {
  const input = file => readFileSync(join(source, file), 'utf8').replace(/\r\n/g, '\n');
  const files = new Map([
    [gbufferPath, upgradeGBuffer(alreadyPatched ? input(gbufferPath) : patchGBuffer(input(gbufferPath)))],
    [lightingPath, upgradeLighting(alreadyPatched ? input(lightingPath) : patchLighting(input(lightingPath)))],
    [outputPath, upgradeOutput(input(outputPath))],
  ]);
  for (const [file, contents] of files) writeFileSync(join(destination, file), contents);
}

if (existsSync(target)) {
  const gbuffer = readFileSync(join(target, gbufferPath), 'utf8');
  if (gbuffer.includes(resolveMarker)) {
    console.log('BURP-E URP rendering bridge is already installed.');
    process.exit(0);
  }
  if (!gbuffer.includes(bridgeMarker) ||
      ![...previousHashes].every(([file, hash]) => digest(readFileSync(join(target, file))) === hash))
    throw new Error(`Existing embedded URP package at ${target}; refusing to overwrite unrecognized files.`);
  upgrade(target, target, true);
  console.log('Upgraded the BURP-E URP bridge. Unity will recompile.');
  process.exit(0);
}

const source = readdirSync(cache)
  .filter(name => name.startsWith(`${id}@`))
  .map(name => join(cache, name))
  .find(path => {
    const pkg = join(path, 'package.json');
    return existsSync(pkg) && JSON.parse(readFileSync(pkg, 'utf8')).version === '17.6.0' &&
      [...hashes].every(([file, hash]) => digest(readFileSync(join(path, file))) === hash);
  });
if (!source) throw new Error('Open the project once with stock URP 17.6.0 (exact supported sources) before installing.');

const staging = join(root, 'Temp', `BURP-E-URP-${Date.now()}`);
mkdirSync(join(root, 'Temp'), { recursive: true });
cpSync(source, staging, { recursive: true, errorOnExist: true, force: false });
upgrade(source, staging, false);
renameSync(staging, target);
console.log(`Installed the BURP-E bridge in ${target} (URP 17.6.0). Unity will recompile.`);
