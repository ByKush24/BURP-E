# BURP-E
ByKush's Universal Render Pipeline Extension.

## 0.4.0 - world lighting rebuild
Target: Unity 6000.6 / URP 17.6, desktop Deferred+ with reflection probe blending. OpenPBR is unchanged. The old 0.3.1 reflection backend is archived in archive/0.3.1-reflections, not used by the new renderer.

### Setup
1. Install/update the Git package. Enable the existing BURP-E reflections renderer feature.
2. In a scene, use Tools > BURP-E > Create World Lighting Scene, then Bake World Geometry. Exclude player-only layers before baking. Alternatively, Create World Lighting Test Scene creates an isolated mirror/cubes/roughness-ramp scene and bakes it.
3. Keep World Tracing enabled and Screen Refinement disabled. Set Debug View to World Albedo or World Radiance to verify off-screen geometry without SSR or history.
4. Set Debug View to Off for the native-probe-relative reflection composite. Enable Screen Refinement only after checking the world result. Reflection Source: blue world, green screen, red unresolved/native environment; mixed blue/green indicates refinement of the same hit.
5. Diffuse Irradiance visualizes single-bounce world-space transport. Enable Sky Only Diffuse Replacement only when the scene uses ambient/sky lighting without baked GI or APV.

### Architecture
- Editor-baked triangle BVH with UVs, material texture array, alpha-tested surfaces and nearest-hit validation against brute force. Actual triangle intersections, not boxes or cubemap proxies.
- Runtime refit for existing rigid mesh transforms and renderer visibility, plus history invalidation.
- Shared world hit shading using GGX, diffuse response, scene lights, shadow rays and sky/ambient.
- Optional perspective-correct screen DDA with geometric hit validation and one shared world/screen hit decision.
- Roughness-driven GGX VNDF rays, separate signed indirect buffer and per-camera motion/depth/normal/roughness-aware history.
- Native URP GBuffer decoding and clustered probe reference instead of additive duplicate environment reflections.

### Validation and scope
The world baker contains a CPU nearest-hit comparison against brute force that runs on each bake. Unity compilation, GPU traversal parity, visual quality and GPU timings have not yet been verified. First reference implementation uses a CPU-built/refitted BVH and GPU traversal, not a production-scale acceleration structure. Rebake after changing mesh/material contents or adding objects. Skinned geometry, terrain, exact baked-lighting reconstruction, multi-bounce GI, Hi-Z SSR and full production denoising are not yet implemented. Unsupported materials are reported. No valid bake leaves native URP unchanged. The default composition is restricted to compatible specular-workflow Lit receivers; standard metallic URP Lit is opt-in. See [research and acceptance gates](Documentation~/LightingRebuild.md).

ByKush24. Apache-2.0.
