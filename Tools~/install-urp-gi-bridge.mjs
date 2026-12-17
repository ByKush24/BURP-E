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
const bridgeMarker = 'public sealed class BurpeDiffuseBridge';
const lightingMarker = 'TEXTURE2D(_BurpeIndirectTexture);';
const hashes = new Map([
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

if (existsSync(target)) {
  if (readFileSync(join(target, gbufferPath), 'utf8').includes(bridgeMarker) &&
      readFileSync(join(target, lightingPath), 'utf8').includes(lightingMarker)) {
    console.log('BURP-E URP bridge is already installed.');
    process.exit(0);
  }
  throw new Error(`Existing embedded URP package at ${target}; refusing to overwrite it.`);
}

const source = readdirSync(cache)
  .filter(name => name.startsWith(`${id}@`))
  .map(name => join(cache, name))
  .find(path => {
    const pkg = join(path, 'package.json');
    return existsSync(pkg) && JSON.parse(readFileSync(pkg, 'utf8')).version === '17.6.0' &&
      [...hashes].every(([file, hash]) =>
        createHash('sha256').update(readFileSync(join(path, file))).digest('hex').toUpperCase() === hash);
  });
if (!source) throw new Error('Open the project once with stock URP 17.6.0 (exact supported sources) before installing.');

const input = (file) => readFileSync(join(source, file), 'utf8').replace(/\r\n/g, '\n');
const gbuffer = patchGBuffer(input(gbufferPath));
const lighting = patchLighting(input(lightingPath));
const staging = join(root, 'Temp', `BURP-E-URP-${Date.now()}`);
mkdirSync(join(root, 'Temp'), { recursive: true });
cpSync(source, staging, { recursive: true, errorOnExist: true, force: false });
writeFileSync(join(staging, gbufferPath), gbuffer);
writeFileSync(join(staging, lightingPath), lighting);
renameSync(staging, target);
console.log(`Installed the BURP-E bridge in ${target} (URP 17.6.0). Unity will recompile.`);
