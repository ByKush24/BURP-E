# BURP-E progress

Last updated: 2026-12-16 • Session 0006 • Live voxel surfaces (0.5.3 development checkout)

**Current state: Phase 00 gate remains open. Indexed occupancy and scalar voxel surfaces compile and pass in the Unity Editor on DX12. Visible lighting is outside the current milestone.**

## At a glance

| Phase | Status | Work packages closed |
|---|---|---|
| 00 Architecture | IN PROGRESS | 00.01, 00.02 (documentation/reset only) |
| 01 Core | IN PROGRESS (isolated diagnostics) | 0 / 6 |
| 02 World registry | IN PROGRESS (registry and capture prototypes) | 0 / 6 |
| 03 Voxelization | IN PROGRESS (live occupancy, scalar surfaces and slice inspection) | 0 / 8 |
| 04 Radiance | IN PROGRESS (scalar surface inputs and reduction diagnostic) | 0 / 7 |
| 05 Diffuse GI | NOT STARTED | 0 / 6 |
| 06 Hybrid specular | NOT STARTED | 0 / 9 |
| 07 Qualification | NOT STARTED | 0 / 7 |
| 08 Expansion | NOT STARTED | 0 / 7 |

Fixed roadmap: **61 goals, 2 complete, 20 started/unaccepted, 39 not started**. Runtime goals accepted: 0. Task-count completion 3.28%, not an effort estimate.

| Phase | Complete | Started/unaccepted | Not started | Total |
|---|---:|---:|---:|---:|
| 00 | 2 | 3 | 0 | 5 |
| 01 | 0 | 3 | 3 | 6 |
| 02 | 0 | 6 | 0 | 6 |
| 03 | 0 | 6 | 2 | 8 |
| 04 | 0 | 2 | 5 | 7 |
| 05 | 0 | 0 | 6 | 6 |
| 06 | 0 | 0 | 9 | 9 |
| 07 | 0 | 0 | 7 | 7 |
| 08 | 0 | 0 | 7 | 7 |
| Total | 2 | 20 | 39 | 61 |

Started IDs: 00.03–05, 01.01/01.03/01.04, 02.01–06, 03.01–05/03.07, 04.01/04.05. Newly started in 0006: 03.04, 03.07 and 04.01. No new acceptances. Textured/clipped and directional coverage and the production gates remain open.

## Latest iteration

- 0006: linked TestGrnds to local main, repaired the DX12 projected kernels and reused live dirty bricks for deterministic scalar surfaces. An atomic triangle key selects one writer per voxel. The slice window displays occupancy, linear albedo, geometric normals, HDR emission, opacity, dirty bricks and invalid captures.
- Unity 6000.6.2f1, URP 17.6.0 and RTX 3060 Laptop GPU/DX12: registry, indexed mesh, spatial, live occupancy and live surface diagnostics passed. Live occupancy checked 45,056 cells and live surfaces checked 36,864 cells. Four offline reference suites also passed.
- Five-frame Play Mode smoke passed runtime spawn, movement, deferred destruction and empty attribute recovery in a temporary scene.
- The 16³ fixture used 147,976 bytes of owner-allocated GPU buffers. Synchronous Editor timing includes CPU work and the GPU status wait. The player build, Vulkan/AMD and GPU-only timing remain unqualified.
- [Session 0006](logs/0006-2026-12-16-live-voxel-surfaces.md) and [surface and slice contract](Documentation~/LiveOccupancy.md).

### Session 0005

- 0005: integrated native indexed mesh GPU occupancy, compact instance rows, shared buffer views, dirty-brick update and fail-closed diagnostic resource owner. 01.04/03.05 newly started; 02.01–06/03.02–03 advanced; not compiled or accepted.
- Offline live ring model: 1,600 snapshots, 819,200 cell comparisons passed against full rebuild; 1,071 zero-dirty snapshots. Synthetic model, not GPU evidence.
- Live GPU fixture authored for 45,056 cell comparisons and lifecycle/no-op/failure recovery checks; not run.
- [Session 0005](logs/0005-2026-12-10-live-indexed-occupancy.md) and [occupancy contract](Documentation~/LiveOccupancy.md).

### Session 0004

- 0004: 02.01 live scene discovery/IDs/lifecycle; 02.02 shared layout/raw GPU mesh read fixture; 02.03 authored material snapshots; 02.04 light revisions; 02.05 unsupported geometry classification; 02.06 old/new bounds and dirty-brick mask. Source implemented in prototype scope, not compiled or accepted.
- Offline dirty brick model: 500 randomized scenarios, 37,142 assertions passed; independent exhaustive brick overlap. No GPU result.
- Added opt-in Unity registry and direct indexed GPU readback fixtures; not executed. No active rendering.
- [Session 0004](logs/0004-2026-12-10-live-world-registry.md) and [registry contract](Documentation~/LiveSceneRegistry.md).

### Session 0003

- 0003: 01.01/01.03 assembly and capability sources; 03.01–03.03 two conservative compute candidates, ring addressing and clear/shift; 04.05 directional reduction kernel. IMPLEMENTED (diagnostic scope only), Unity compile pending.
- 206-triangle offline enumeration model: 1,687,552 comparisons passed; 80.606% fewer projected candidate cells (42,459 vs 218,934), not measured GPU speedup.
- Authored opt-in GPU readback harness: 57,344 occupancy cells, 1,608 scalar mip comparisons intended; not run.
- [Session 0003](logs/0003-2026-12-10-gpu-spatial-diagnostics.md) and [diagnostic contracts](Documentation~/SpatialDiagnostics.md).

### Session 0002

- Session 0002: pinned upstream URP 17.6.0 source; confirmed native indirect ownership and internal/stripped integration hooks. 00.03 IN PROGRESS; exact installed source/build unverified.
- 00.04 protocol authored in Documentation~/ValidationProtocol.md; measurements pending.
- 00.05 researched conservative raster/compute voxelization; no third-party code copied; selection pending GPU comparison.
- Offline reference suite: 10,932 assertions passed in JS environment (5,000 SAT vs clipping random cases, translation checks, 300 clipmap moves, directional compositing). Not GPU validation. Local source audit utility authored, not run against installed package.
- Detailed record: [Session 0002](logs/0002-2026-12-10-integration-and-spatial-reference.md).

### Previous iteration

- Preserved previous main at legacy/0.4.1-pre-spatial-reset (d7de3f184ab900fc35e607074f15ef815c11c50a).
- Removed prior runtime, editor and shader implementation from the active tree; retained package identity and Apache-2.0 license.
- Adopted spatial/no-history lighting architecture, DX12-first and Vulkan compatibility path, native 1080p reference target.
- Established detailed roadmap, evidence register and session workflow.
- No new renderer implemented.

Detailed record: [Session 0001](logs/0001-2026-12-10-architecture-reset.md).

## Next work

Use the verified surface field to build an isolated directional opacity buffer and validate thin-wall and empty-cell reduction before injecting radiance. Continue 00.03 ownership qualification with the audited installed URP files. Production GPU scheduling, textured materials, GPU-only profiling and G00 remain open.

## Open decisions / blockers

D01–D10 remain open for the production design. The exact installed URP files and Unity Editor GPU are available. A player build, GPU-only timing, AMD/Vulkan qualification and lower-tier device qualification remain pending.

## Evidence register

| Evidence | Status |
|---|---|
| Legacy branch exact old head | Verified via GitHub |
| New architecture documents | Authored |
| Offline reference math | 10,932 assertions passed in JS; saved Node invocation pending |
| Projected coverage model | 1,687,552 cell comparisons passed in JS; no GPU timings |
| Dirty-brick model | 37,142 assertions passed in JS over 500 scenarios |
| Live ring model | 819,200 cell comparisons passed over 1,600 snapshots |
| Live indexed GPU occupancy | DX12 passed 45,056 cells over 11 snapshots |
| Live indexed GPU surface | DX12 passed 36,864 cells over 9 snapshots and exact repeated owner/rebuild comparisons |
| GPU readback harnesses | Registry, indexed mesh, spatial and live fixtures passed |
| Source compilation | Unity Editor C# and three diagnostic compute assets compiled on DX12 |
| Unity package import | TestGrnds resolves the local main checkout |
| Native 1080p 120 FPS | Target, unmeasured |
| Lower-tier 60 FPS | Target, unmeasured |
| GPU memory and per-pass ms | Fixture-owned buffer allocation measured; GPU-only per-pass timing pending |

## Session index

| Session | Date | Summary |
|---|---|---|
| 0001 | 2026-12-10 | [Archive, reset and spatial architecture](logs/0001-2026-12-10-architecture-reset.md) |
| 0002 | 2026-12-10 | [Integration and spatial reference](logs/0002-2026-12-10-integration-and-spatial-reference.md) |
| 0003 | 2026-12-10 | [GPU spatial diagnostics](logs/0003-2026-12-10-gpu-spatial-diagnostics.md) |
| 0004 | 2026-12-10 | [Live world registry](logs/0004-2026-12-10-live-world-registry.md) |
| 0005 | 2026-12-10 | [Live indexed occupancy](logs/0005-2026-12-10-live-indexed-occupancy.md) |
| 0006 | 2026-12-16 | [Live indexed voxel surfaces](logs/0006-2026-12-16-live-voxel-surfaces.md) |

Update this file at the end of every engineering session, including rejected experiments and documentation-only work. Keep it concise; details belong in logs.
