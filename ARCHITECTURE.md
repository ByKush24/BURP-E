# Architecture proposal — spatial lighting

Decision status: selected direction, implementation not started. Algorithms, layouts and budgets below are proposals subject to benchmark gates.

## A. Platform and integration

Primary Windows DX12, Unity 6000.6.2f1 / URP 17.6.0. Portable raster/compute HLSL, explicit resource bindings and capability checks. Vulkan is a separate qualification matrix (Windows/Linux as available), not an assumed speedup. Use Unity RenderGraph rather than raw Vulkan/D3D12 plugin code in the baseline. No native ray-tracing dependency in the core. Optional backend can use hardware ray queries only after verifying installed APIs, runtime support and measurable benefit. No engine upgrade without owner approval.

Use native URP GBuffer/direct lights/shadows wherever possible. Before writing transport, inspect the exact installed URP package: pass order, GBuffer packing, stencil/material classification, light/shadow buffers, probe/APV data, environment toggles, rendering layers, RenderGraph resources and platform variants. Choose an actual indirect-light ownership mechanism (native hook if available, otherwise a small explicitly versioned URP integration layer with owner approval). An after-opaque color delta without exact ownership is NOT the default architecture. Until ownership is qualified, transport results are isolated debug buffers, not added to camera color. Stock URP must remain usable when BURP-E is off.

## B. Data flow

1. Scene discovery/change tracking -> renderer instance table, mesh resources, material descriptors, light state.
2. Runtime GPU voxelization -> occupancy/opacity, surface attributes, dirty region tracking in world-aligned clipmaps.
3. Light injection -> scene-space directional outgoing radiance using direct lights, shadows, emission and sky visibility.
4. Spatial directional mip construction -> prefiltered radiance/opacity for cone integration, with conservative visibility.
5. Diffuse cone integration -> low-frequency irradiance, sky visibility and occlusion; optional same-frame second bounce after M1.
6. Specular cone integration -> roughness-dependent world fallback; sharp detail via deterministic screen DDA/Hi-Z and optional selective world triangle tracing.
7. Spatial reconstruction -> depth/normal/material-aware upsample of separate diffuse/specular/visibility buffers.
8. Native indirect-light composition -> one coherent diffuse and specular solution, preserve direct light/emission and native-resolution texture detail.
9. Optional native non-temporal AA (SMAA 1x) and output upscaling external to BURP-E.

Screen-space data refines world lighting, not the only source. Per reflected direction or cone, resolve one source with a defined confidence and fallback; never sum two representations of the same hit.

## C. World representation

Candidate baseline: dense, GPU-resident toroidal cascades first; sparse bricks only if profiling demonstrates need. Spatial resolution increases near the camera. Balanced starting experiment: 3 × 64^3 base cells covering 8 m, 32 m, 128 m edge lengths (0.125, 0.5, 2 m cell sizes). Low: 2 × 32^3; High: investigate 3 × 128^3, only within VRAM budget. Cascade transitions blend valid overlapping samples with consistent opacity, not two independent lighting sums.

- Integer world-grid origin and snapped movement, explicit ring offsets, valid masks and full rebuild on large jump. Test negative coordinates, non-power-of-two world positions, wrap, nested boundary and floating-origin changes.
- Automatic renderer registry with generation IDs, mesh/material handles and old/new world bounds; camera visibility is not a registration filter. Select a supported Unity change-tracking API after source verification. Bootstrap discovery once, amortized rescan only as fallback, no full scene CPU triangle expansion or all-mesh upload per frame.
- Upload or access mesh buffers per unique mesh, draw/dispatch instanced geometry. Implement conservative triangle coverage using portable raster or compute voxelization; prototype both if needed. Resolve concurrent writes deterministically using atomics/accumulation and explicit normalization; never rely on unordered last writer. Include alpha clip; transparent surfaces excluded until policy verified.
- Separate static-resident and dynamic occupancy logically. Invalidate old AND new bounds when objects move, disable or vanish. Merge occupancy without stale holes or ghosts. Material changes and light revisions invalidate dependent data. Do not use an editor bake.
- Support mesh renderer, terrain and skinned mesh paths with explicit gates; first-person geometry may use a documented rendering-layer opt-out only when necessary (e.g. view-model projection does not represent world geometry). Default ordinary world objects register automatically.
- Candidate storage: compact occupancy, surface albedo/emission/normal and directional radiance in 3D textures or GPU buffers. Determine actual precision, packing, atomics and format support on DX12/Vulkan before freezing. Six axial directions are a candidate; test cross-face filtering and thin wall leakage. Use mip generation that accounts for opacity/transmittance rather than ordinary averaging across walls. Separate read/write resources to avoid hazards.
- 64^3 × 3 = 786,432 base cells. One RGBA16F field with full 3D mip chain is roughly 6.86 MiB; six such fields ~41.14 MiB before occupancy, attributes, scratch and duplicates. Three 128^3 volumes scale this by 8. These are theoretical footprints, not measured peak residency. Budget explicitly before allocating.
- Dirty geometry/radiance may persist only while valid. Cache updates are deterministic, not image history. Clear invalid regions and use sky/native or coarser valid representation rather than stale samples. Measure update latency; visible near changes must be correct in the first rendered frame after update, with budget overflow reported. Do not promise unlimited dynamic objects at fixed cost.

## D. Lighting and cone transport

Inject outgoing diffuse/emissive radiance at occupied surfaces with verified linear color and units. Use native shadow resources only if the integration contract exposes valid off-screen coverage; otherwise implement spatial visibility using directional opacity or selective ray query. Sun, point, spot, ambient and emissive are independent tests. Cluster or bin lights to dirty regions; avoid per-cell all-lights loops. Shadowed exterior and sealed room tests precede general GI.

Cone traversal: deterministic directions fixed to a stable world-space frame, sample mip from cone diameter relative to voxel width, integrate opacity front-to-back and stop at bounded range/transmittance. Handle cascades with overlap and no double contribution. Derive weights from hemisphere solid angle/cosine and document normalization. Compare constant radiance and black enclosure analytically; no random per-frame sequence. Begin with one-bounce diffuse, half-resolution lighting and a bounded cone count. Assess 4/6/9 directions and contact detail against reference captures rather than fixing unmeasured defaults. Use linear HDR throughout; no tone map until final output.

Prevent leaks with conservative occupancy, directional opacity and surface-aware origin bias. Avoid normal bias that moves through thin walls. Multi-bounce later uses distinct same-frame read/write radiance fields and energy convergence checks; do not recursively feed last frame's radiance as required convergence.

## E. Reflections

- Decode perceptual roughness using the installed URP material contract. Use native BRDF/environment factor where matching URP composition; do not multiply Fresnel or AO twice.
- Broad glossy/rough: world radiance cone, aperture tied continuously to roughness and distance, spatial mip selection. Preserve low-frequency rough-specular energy rather than imposing an arbitrary intensity slider.
- Sharp: deterministic perspective-correct screen traversal over depth hierarchy. Refine intersection; validate depth, surface facing, hit distance, screen bounds and validity. Screen color from a compatible current-frame source must not feed itself. Camera-view radiance is not generally valid for highly specular hit surfaces; use world hit lighting or reduce confidence.
- SSR miss or screen edge -> world cone / qualified selective triangle query / native sky-probe fallback. Geometry behind camera contributes through the world representation, not a duplicated image. For a given query resolve one confidence-weighted source; preserve fallback energy. Roughness blending is continuous; candidate trace classifications are cost policies, not the physical BRDF.
- No fixed handful of sharp offset mirror rays presented as roughness. No temporal denoising or mandatory TAA. No claim of exact off-screen mirrors from coarse voxels. Hardware RT optional for selected polished pixels; software precise queries investigated only after baseline timing.
- Reflective weapons, floor and sphere must be correct with one colored cube in scene. Validate by camera sweep, cube translation/removal and material ramp.

## F. Scheduling and reconstruction

RenderGraph compute/raster passes with explicit dependencies, persistent resource lifetimes, camera policy, markers, dispatch dimensions, bounds checks, and release on reload/resizing. Avoid global mutable state shared across cameras. Keep full-resolution base geometry and materials. Lower-resolution lighting uses current-frame depth, normal, roughness/material guidance and edge-aware upsampling; no filtering of the final lit image. Do not blur across thin silhouettes, weapon edges or material boundaries. Evaluate spatial-only GTAO with fixed sampling, not a library's TAA-dependent mode.

Provisional balanced GPU allocation (ms): scene voxel update + light injection 0.65; diffuse GI 0.65; hybrid reflections 0.75; AO/spatial/composition 0.45 = 2.50. These are stretch budgets. CPU registration and GPU memory are tracked independently. If the budgets fail, change workload/resolution/representation before adding functionality; don't silently cut required quality or change the target.

## G. Planned package boundaries

Runtime/Core (capabilities, settings, frame resources, profiling); Runtime/Scene (registry, mesh/material/light data); Runtime/World (clipmaps, voxelization, radiance); Runtime/Lighting (GI, specular, visibility); Runtime/Integration (URP contracts); Runtime/Shaders (namespaced HLSL/compute); Editor (configuration, diagnostics and fixture generation); Tests (EditMode/PlayMode/reference captures); Documentation and logs. These directories are not created until they contain real work.

## H. Quality and failure behavior

Low: 2 cascades, 32^3 candidate, quarter-res diffuse, basic deterministic SSR and broad world specular. Balanced: 3 cascades, 64^3 candidate, half-res diffuse, Hi-Z refinement, no mandatory RT. High: finer volumes and specular, selective RT or same-frame second bounce if validated. Native final resolution in all profiles. Explicit feature capability/fallback matrix; no unsupported renderer guessed from GBuffer. No dynamic quality switching until a stable manual preset passes. No frame-history tricks in any profile.

## I. Unresolved decisions (must be closed by roadmap gates)

D01 exact native indirect-light ownership and compatibility with stock Lit/OpenPBR; D02 voxelization path and deterministic reduction; D03 clipmap formats/directional packing; D04 runtime registration APIs and deformation strategy; D05 source of off-screen shadow visibility; D06 spatial reconstruction kernel; D07 optional precise world ray API; D08 low-end reference GPU and baseline scene; D09 texture/material mapping and texture residency; D10 whether portable Vulkan meets same quality/performance on tested drivers. No production code implied by this proposal.


## Session 0002 integration finding

See [URP source qualification](Documentation~/URPIntegration.md). Native GBuffer already includes emission and indirect light; the native replacement resources are internal and variants can strip in player builds. Prefer a minimal, explicitly approved version-pinned provider seam before material BRDF evaluation, or an owned indirect stage with separately stored terms. No after-color correction. Exact installed source and build qualification still pending. The CPU [reference suite](Tools~/reference/spatial-reference.mjs) establishes triangle coverage, clipmap addressing and directional reduction math; it does not select the final GPU implementation.
