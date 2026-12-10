# URP integration qualification: 17.6 source study

Session 0002. Source examined: Unity-Technologies/Graphics commit 47a1030e170cd7a860256e9cca094c8f99e0279f, branch 6000.6/staging; the inspected URP package manifest reports 17.6.0. This is a pinned upstream source snapshot, not a claim that it byte-matches the installed 6000.6.2f1 package. No Unity execution in this session.

Source root: https://github.com/Unity-Technologies/Graphics/tree/47a1030e170cd7a860256e9cca094c8f99e0279f/Packages/com.unity.render-pipelines.universal

## Confirmed composition contract

| Source | Evidence |
|---|---|
| Shaders/LitGBufferPass.hlsl:113–130, 229–245 | Native baked GI initialization, mixed light adjustment, GlobalIllumination, then writes emission + indirect lighting to output.color. |
| ShaderLibrary/GlobalIllumination.hlsl:19–26, 210–230, 439–472, 526–567 | Diffuse input can use screen-space irradiance, otherwise lightmaps/APV/SH. Native specular is probe/sky radiance blended with SSR and evaluated by EnvironmentBRDF; material occlusion applies to final indirect lighting. |
| ShaderLibrary/GBufferOutput.hlsl:76–126 | G0 albedo + flags; G1 specular RGB or metallic-workflow reflectivity R + AO; G2 normal + perceptual smoothness; separate color output already combines emission and indirect contribution. SpecularHighlightsOff clears packed specular. |
| Runtime/StencilUsage.cs:13–16 and Runtime/Passes/GBufferPass.cs:20–58 | Stencil material mask 0x60, Lit 0x20, SimpleLit 0x40, Unlit 0; ComplexLit/BakedLit may fill GBuffer but skip direct deferred lighting. GBuffer flags do not identify every material model. |
| Runtime/UniversalRendererRenderGraph.cs:1152–1215 | Custom post-prepass and before-GBuffer passes execute before material/indirect packing; after-GBuffer passes precede deferred direct lighting, which is followed by forward-only opaques. |
| Runtime/FrameData/UniversalResourceData.cs:149–203, 323–339 | Shadow/depth/normal resources public, irradianceTexture internal, ssrTexture internal and conditionally compiled. |
| Runtime/Passes/GBufferPass.cs:68–85, 162–179 | Pass itself binds irradiance resource and sets global keyword; manually setting keyword outside is insufficient. |
| Editor/ShaderScriptableStripper.cs:416–427, 683–699 | Native screen-space irradiance/SSR variants can be stripped when respective compile-time feature absent. Editor-only success is insufficient. |
| Shaders/Lit.shader:283–329 | Stock Lit GBuffer variants for environment-off, specular setup, clustered lights, native irradiance and reflection. |
| Runtime/RendererFeatures/SurfaceCacheGIRendererFeature/SurfaceCacheGIRendererFeature.cs:1,814,1093,1131 | Native GI feature is conditionally compiled; publishes internal irradiance handle before GBuffer. |
| Runtime/RendererFeatures/ScreenSpaceReflectionRendererFeature/ScreenSpaceReflectionPass.cs:1,120–139,597 | Native SSR is conditionally compiled, with a pre-GBuffer route and motion-vector-dependent code. Not our implementation candidate. |

## Why previous after-opaque composition was unsafe

The camera color is not an isolated indirect term. Native emission, ambient/probe lighting, direct illumination, mixed lighting and possibly forward-only surfaces are already present. Native environment flags and all material classes cannot be reconstructed from GBuffer RGB alone. Even subtracting a reconstructed probe value cannot recover exact per-material indirect light. A generic additive or negative-delta post-pass is rejected.

## Candidate integration seam

Prefer native material-time ownership. Candidate A is a version-pinned, minimal URP source integration layer with a public provider/resource contract that replaces diffuse irradiance and specular radiance before the stock BRDF/occlusion evaluation. This is a proposal, not a patch or permission to modify installed URP. Existing native GBuffer code demonstrates the seam. Avoid depending on the entire preview Surface Cache or SSR features, their history, or reflection/private API access. A shader-only hook in OpenPBR would not support ordinary stock Lit, so cannot be the sole integration. Candidate B: an explicit versioned custom deferred material pass that stores separate native indirect/emission and replaces only owned components, requiring additional bandwidth and broader shader integration. Compare cost and compatibility before choosing. A renderer-feature-only native resource hook is currently blocked by internal access and stripping in the inspected revision; do not fake support.

For diffuse GI, world cache can be produced independent of camera and queried after a **current-frame full depth/normal prepass**. Verify that the prepass includes opaque receivers and normal maps; account for cost. For world specular, obtain roughness at material shading time (world cone provider or a qualified prepass surface-data resource). For deterministic SSR, do not sample the future same-frame camera color from pre-GBuffer. Options to evaluate later: a dedicated current-frame direct/emissive source and explicit deferred indirect stage, or world hit lighting at visible hits. Neither is assumed free. Never use previous frame color or unqualified GBuffer feedback. Preserve native sky/probe fallback for invalid queries; no black fallback by default.

Stock URP flags must be honored at the material shading site. OpenPBR current shader blob 616e73a6f68e2bc0afc5eac425f49fb219d06141 calls native GlobalIllumination in GBuffer; it does not currently declare native screen-space keyword variants. Keep it unchanged now. If the seam requires changes, coordinate and test separately with the owner. Standard Lit, OpenPBR, SimpleLit/ComplexLit/Unlit, forward-only, transparent, mixed lighting, lightmaps/APV, decals, rendering layers, camera stacks and orthographic cases need an explicit ownership/fallback matrix. Native shadow textures are accessible but camera shadow coverage is not global visibility; world-space shadow queries remain necessary for uncovered locations.

## Local qualification

Tools~/audit-urp.mjs accepts a Unity project root and records package versions, hashes and anchor checks for the installed sources. Run only when a project is available. It does not modify project settings or files. It is evidence collection, not compilation or validation. The actual package snapshot, variant stripping, standalone player build, full prepass cost and ownership implementation remain G00 blockers. No visible effect until qualified; user testing deferred per session request.
