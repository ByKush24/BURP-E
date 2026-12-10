# BURP-E development roadmap

Version 1.0 of plan, 2026-12-10. Work package IDs are permanent. The progress file is the source of execution status; this document specifies acceptance. Batches may be combined only when dependencies and tests are satisfied. No SSR-first development.

## Status vocabulary

NOT STARTED -> IN PROGRESS -> IMPLEMENTED (source exists) -> COMPILED (Unity target verified) -> VALIDATED (functional and visual gates pass) -> BENCHMARKED (measured target). BLOCKED and REJECTED are explicit states. Documentation-only work can be COMPLETE. A runtime package cannot be marked complete solely because it was committed. Regressions reopen the relevant ID.

## Phase 00 — architecture and experimental contract

| ID | Work | Acceptance |
|---|---|---|
| 00.01 | Archive rejected renderer and reset active package | Exact old main reachable via legacy branch; new main has no old runtime/editor implementation; license/package identity preserved |
| 00.02 | Adopt product contract, research, roadmap and session logs | Goals, architecture, research, progress and append-only logs exist with sources, decisions and unresolved items |
| 00.03 | Qualify exact engine integration | Inspect installed URP 17.6 source and sample, record GBuffer packing, native probe/GI ownership, compute features, shadow resources, render event order, stencil and material flags; choose safe composition seam or document blocker |
| 00.04 | Create performance and image reference protocol | Fixed scene/camera paths, native 1080p, TAA/upscalers off, reference hardware and driver settings, CPU/GPU timing, noise/leak/ghost acceptance, traceable captures |
| 00.05 | Audit reusable algorithms and licenses | Source/provenance register, SPDX/NOTICE for code reused, classify research-only material, decide voxelization candidates and fallback matrix |

Gate G00: owner-approved core goals; exact API contract verified against installed package; measurable baseline and known integration seam. No visible lighting effect before this gate; isolated diagnostics allowed.

## Phase 01 — core and measurement

| ID | Work | Acceptance |
|---|---|---|
| 01.01 | Create runtime/editor/test assemblies, metadata and package layout | Clean install/update, compile in exact Unity version, no missing shader/script references in fresh project |
| 01.02 | Renderer feature, camera filtering, RenderGraph frame resources | Disabled/empty feature makes no visual change and records no unnecessary GPU work; Deferred+ and multiple cameras safe |
| 01.03 | Capabilities and platform layer | Report compute/format/UAV/3D texture limits and optional RT, enforce safe fallback; no vendor assumption |
| 01.04 | GPU resource ownership and scheduling | Resource names, explicit read/write access, per-camera/world ownership, disposal and resize/domain reload tests |
| 01.05 | Profiling harness and fixtures | GPU markers per pass, CPU markers, timings/memory export; empty renderer A/B baseline; test scene factory does not require bake |
| 01.06 | Validate GBuffer material readback | Linear texture ramp, URP metallic/specular and OpenPBR, normals, flags, depth, render scale; unsupported classification documented |

Gate G01: compile and no-op rendering parity; baseline timing and memory recorded. Resource/shader bindings reviewed against actual Unity headers.

## Phase 02 — automatic world registry and GPU geometry

| ID | Work | Acceptance |
|---|---|---|
| 02.01 | Runtime scene registration and stable instance IDs | Existing/offscreen objects, spawn/despawn, enable/disable, additive scenes, transform changes, no per-object authoring |
| 02.02 | Mesh/submesh GPU access and deduplication | Shared mesh data cached once, valid indices/topologies and transforms including non-uniform/negative scale; no full CPU triangle rebuild/upload each frame |
| 02.03 | Material descriptor contract | Standard Lit/OpenPBR texture maps, channels, scalar fallbacks, independent UVs, linear color, material swaps/overrides; unsupported custom shaders reported |
| 02.04 | Light registry and revisions | Directional, point, spot, emissive changes; runtime updates even if outside view; bounded work and correct removal |
| 02.05 | Geometry variants | Terrain, skinned meshes, LOD transitions, instanced renderers: validate each or record explicit unsupported state with native fallback |
| 02.06 | Dirty regions and change tracking | Old/new bounds, invalidation on move/remove, version counters, camera-independent registry; CPU profiling with 1k/10k objects |

Gate G02: live world metadata correct, no mandatory bake. Unsupported classes visible in diagnostics, not silently ignored. Measure registry overhead.

## Phase 03 — GPU voxelization and clipmaps

| ID | Work | Acceptance |
|---|---|---|
| 03.01 | Choose raster vs compute conservative voxelization | Compare isolated implementation candidates, coverage correctness, portability and GPU timings; justify selected backend |
| 03.02 | Integer clipmap addressing and storage | 1 cascade first, wrap/negative coordinates/teleports, validity masks, explicit resource limits and format tests |
| 03.03 | Conservative triangle coverage | Thin diagonal wall, overlapping geometry, sub-voxel geometry and transformed mesh tests; no unexplained holes |
| 03.04 | Deterministic attribute/opacity reduction | Concurrent writers give consistent results; alpha clip and material channels preserved; verify GPU readback against fixture |
| 03.05 | Static/dynamic dirty updates | Moving cube leaves no stale occupancy; new objects appear; changed bounds cleared and regenerated; no editor scene bake |
| 03.06 | Cascades and overlap | 2/3 levels, snapped origins, wrap, stable transitions; invalid regions never sampled |
| 03.07 | Directional opacity and debug | Display slices, occupancy, normals, dirty regions, validity and cascade bounds; thin-wall leakage fixture |
| 03.08 | Cost and memory gate | Measure full init, steady state, motion, spawn burst, teleport, worst dirty region; budget and overflow strategy recorded |

Gate G03: accurate live world occupancy with SSR nonexistent; report actual memory, timings and failure behavior.

## Phase 04 — light injection and spatial radiance

| ID | Work | Acceptance |
|---|---|---|
| 04.01 | Surface data and linear radiometric contract | Albedo, emission, normal, opacity, light units and precision tests; no sRGB double conversion |
| 04.02 | Directional light + sky injection | Sun and ambient change in runtime; correct dark/bright sides and blocked sky |
| 04.03 | Local light binning/injection | Point/spot lights move, toggle, change color/range; offscreen emitters and bounded dispatch cost |
| 04.04 | World visibility | Conservative directional opacity or verified selective shadow tracing; sealed room and moving occluder test |
| 04.05 | Directional radiance storage and mips | Opacity-aware prefilter, no ordinary cross-wall averaging; HDR range and mip transitions checked |
| 04.06 | Emissive and invalidation | Emissive texture contributes; removed or moved source cannot leave stale radiance; no frame averaging |
| 04.07 | Debug and performance | Raw radiance/visibility/directional mips, isolated measurement and update latency under scene changes |

Gate G04: lit world field reacts to light and geometry without screen history; raw voxel/radiance buffers validated and within revised measured budget.

## Phase 05 — diffuse GI and integration (first visible lighting)

| ID | Work | Acceptance |
|---|---|---|
| 05.01 | Deterministic cone transport | Fixed spatial directions and normalized weights; constant-radiance/black-room analytical tests, opacity termination and cascade transition |
| 05.02 | Half/quarter-res diffuse buffer | World-space bounce independent of camera visibility; linear HDR, no final-color feedback or history |
| 05.03 | Spatial reconstruction | Edge-aware depth/normal/material upsample; fine detail preserved, thin object and first-person silhouette tests |
| 05.04 | Indirect ownership integration | Verified native GI hook or approved explicit URP layer; direct light/emission unaffected, no double-counting probes/APV/lightmaps/AO |
| 05.05 | Scene qualification | Indoor/outdoor, doorway, colored walls, emissive objects, moving light/occluder, camera cut; no leakage beyond agreed tolerance |
| 05.06 | GI performance | A/B timings, current-frame updates, 1% low/p95 and peak VRAM; revise quality presets based on measurement |

Gate G05: dynamic one-bounce GI visually validated without temporal accumulation and with acceptable cost. Do not proceed to SSR as a substitute for failed world lighting.

## Phase 06 — world specular and hybrid reflections

| ID | Work | Acceptance |
|---|---|---|
| 06.01 | World-space glossy cone sampling | Roughness-dependent aperture/mip, continuous material response, offscreen colored geometry, no discrete repeated silhouettes |
| 06.02 | BRDF and specular ownership | URP metallic/specular and OpenPBR, Fresnel/roughness/AO once, environment-off flags handled, native probe fallback |
| 06.03 | Sharp reflection policy | Precisely define non-RT fallback, evaluate optional selective hardware/compute triangle queries; no coarse-voxel perfect-mirror claim |
| 06.04 | Current-frame depth pyramid | Reversed Z, projection, resolution, mip dimensions, camera types and conservative reduction tests |
| 06.05 | Deterministic screen tracing | Perspective-correct DDA/Hi-Z, hit refinement, facing/depth validation, offscreen fallback; no stochastic or temporal sequence |
| 06.06 | Unified hit/radiance resolve | Confidence blend one representation per query; no duplicate object image, no black edge dropout, no self-feedback |
| 06.07 | Spatial specular reconstruction | Material-aware filtering/upsample, preserve mirror clarity and roughness lobe, no full-image blur |
| 06.08 | Optional precise backend | Hardware capability gate and independent benchmarks on NVIDIA/AMD where supported; core remains valid without it |
| 06.09 | Reflections acceptance | One green cube (visible/offscreen), one orange cube, mirrors, gold sphere, roughness ramp, AK motion, removal, screen edges, fully rough floor; compare to native and references |

Gate G06: stable plausible hybrid reflection, not necessarily exact arbitrary offscreen mirrors. World-only path remains independently testable. No reliance on temporal reconstruction.

## Phase 07 — visibility, presets and release qualification

| ID | Work | Acceptance |
|---|---|---|
| 07.01 | Spatial-only AO | Evaluate XeGTAO or alternative with fixed sampling, no TAA dependence; integrate indirect visibility once |
| 07.02 | Contact shadows | Evaluate deterministic local shadow refinement with existing URP shadows; no shadow double-darkening |
| 07.03 | Quality presets | Low/Balanced/High explicitly define resolution, cascades, cone count, trace policy and budget; unsupported resources degrade safely |
| 07.04 | Performance pass | GPU profiler, RenderGraph viewer, memory peak, CPU registry; native 1080p standalone measurements and no frame generation |
| 07.05 | API/vendor compatibility | DX12 NVIDIA reference, AMD comparable system, Vulkan compute qualification; document absent hardware rather than claim parity |
| 07.06 | Native image clarity and motion | Fixed camera paths, camera cuts, rapid 180-degree turns, moving weapons, no TAA/jitter, no history ghosts; optional spatial SMAA |
| 07.07 | Installation and release | Clean project, upgrade, feature disable, build/player, docs, licenses and sample scenes; no per-scene bake |

Gate G07 (M1): one-bounce diffuse, world/specular + SSR, AO/visibility, native motion clarity, actual timings and compatibility claims supported by evidence. 120 FPS target depends on base scene budget; any shortfall is explicit and blocks performance qualification.

## Phase 08 — expanded rendering (post-M1)

08.01 same-frame second bounce / radiance propagation; 08.02 volumetrics with spatial-only integration; 08.03 advanced soft shadows; 08.04 water and specialized surface integration; 08.05 optional external upscalers; 08.06 scalable large world streaming/sparse bricks; 08.07 broader platform and stress qualification. Each requires separate design notes, timing and image gates before implementation is accepted.

## Validation protocol (applies to every gate)

- Baseline and feature-enabled capture in the identical standalone player, 1080p native, VSync off, TAA/upscaling/frame generation off, same quality settings, camera paths, geometry and lights. Fixed render scale and resolution.
- Record engine/URP/package commit, GPU/driver/TGP, CPU/RAM, backend, resolution, preset, scene object/light counts, warmup, capture duration, median/p95/p99 CPU and GPU ms, 1% low FPS, per-pass GPU times, VRAM peak, shader compile and warnings. Start with 30s warmup and 60s timed path; repeat 3 times. Capture initialization and teleport separately.
- Visual fixtures: linear roughness texture ramp and scalar ramp; URP metallic/specular + OpenPBR; one green cube behind mirror/camera plus visible orange cube; room with thin walls and doorway; outdoor sunlight and night; animated player/weapon, moving cube/occluder/light; spawn/despawn; camera cut and clipmap boundary. Record raw buffers plus final image, image sequence for movement.
- Establish tolerances from analytical cases and agreed screenshots, not fabricated thresholds. No invalid pixels/NaNs, repeated geometry, stale object ghosts, frame-history smearing or silent exclusions. Log unsupported coverage and actual quantitative results.
- Record each gate's evidence path in PROGRESS and session log. If no Unity runner exists, report uncompiled and request the exact focused validation; do not call it fixed. Stop a rejected implementation before building layers on it.
