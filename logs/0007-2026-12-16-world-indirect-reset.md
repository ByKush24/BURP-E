# Session 0007 — world-space indirect reset

Date 2026-12-16. Starting main `1f0b2c219e97b5a876b32dd891bf417d49292b92`. Before removing anything, created and verified local `legacy/0.5.3-voxel-surfaces` at exactly that commit. Session 0006's work and logs remain preserved. Active main removes the retired GPU occupancy, clipmap and compute-coverage code and their diagnostics/reference tools. It retains indexed mesh access, scene and light tracking, material descriptors and old/new bounds.

## Selection and implementation

- Compared reflective shadow maps, 3D Radiance Cascades, runtime probes, software BVHs and later SSR traversal. Selected the established reflective shadow-map method for the small current-frame diffuse fixture. The Unity cascade demo inspected is screen-space, and the inspected RTXGI implementation relies on ray tracing and probe hysteresis. The BVH and MIT-licensed SSR references are for later unresolved-ray design. See [source and license evidence](../RESEARCH.md). No third-party code or assets were copied.
- `Runtime/Lighting/BurpeWorldIndirect.cs` owns three light-view float textures, depth, temporary bindings and one command buffer. It uses the live registry and Unity's mesh rasterization to capture the whole scene scope from one directional light. Scene revisions rebuild the capture; camera edits reuse it. Unsupported scenes clear the result and report why. Output is a caller-owned linear HDR render texture separate from the camera.
- `Runtime/Shaders/BurpeWorldIndirect.shader` records world positions and areas, normals and reflected/emitted flux. The receiver pass gathers one-bounce diffuse transport using facing and distance, with a finite-area bound. The separate output leaves stock URP lighting and OpenPBR untouched. The scalar material adapter reuses the existing descriptor.
- The editor fixture creates a temporary additive scene with neutral URP Lit receivers, an off-camera colored OpenPBR panel and a dynamic directional light. The preview supports explicit captures and optional editor refresh of an eligible active scene. README, architecture, research and roadmap now define independent world GI and SSR-first hybrid reflections.

## Validation

TestGrnds remains linked to the local checkout. Unity 6000.6.2f1, URP 17.6.0, OpenPBR 0.3.0, DX12 on NVIDIA RTX 3060 Laptop GPU. Executed **Tools → BURP-E → Diagnostics → Run World Indirect Validation**, **Run Live Registry Validation**, **Run Indexed GPU Mesh Validation**, and the installed URP source audit. C# and shader compiled. All three Unity diagnostics passed. The original TestGrnds scene was restored clean.

- The fixture asserts the source bounds are outside the camera frustum. Receiver mean linear red was 0.05217. Editing the off-camera panel material yielded mean green 0.04443. Relighting with the opposite incident direction passed the expected decrease. With intensity zero and no emission the result was black.
- Off-camera emission contributed mean green 0.05237 with the light intensity zero. Moving the emitter farther reduced it to 0.00990. Removal returned the output to black. Unsupported geometry invalidated the output and the subsequent supported scene recovered.
- Repeated input matched every pixel without a light capture rebuild. Moving the inspection camera reused the light capture. The diagnostic explicitly rejected the camera's own output target. Inspected `TestGrnds/Library/BURP-E/world-indirect-fixture.png` using a display exposure of ×5. Assertions used untouched HDR pixels.
- The fixture uses a 24² map and 256×192 receiver image. No profiler budget, vertex-heavy scene, standalone player, Vulkan, AMD, Deferred mode parity or production integration was qualified.

## Limits and next work

One directional light and supported scalar opaque geometry. Light-to-source occlusion uses light-view depth. Secondary visibility and emissive patches hidden from the light view are outside the prototype. Native URP indirect ownership remains open because GBuffer already combines native indirect and emission and the internal irradiance hook is unqualified. No SSR or fallback tracing was implemented in this batch.

The active roadmap keeps 61 IDs, with two documentation goals complete, 24 started/unaccepted and 35 untouched. No new accepted goals. Next, measure secondary leakage with a thin-wall fixture and time the bounded gather before selecting any additional visibility structure. Keep the image isolated until native ownership is validated.
