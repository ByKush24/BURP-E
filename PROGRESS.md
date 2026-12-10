# BURP-E progress

Last updated: 2026-12-10 • Session 0005 • Live indexed occupancy (0.5.3)

**Current state: Phase 00. Live registry connected to indexed GPU occupancy diagnostic; no active renderer or visible lighting. No runtime benchmark or Unity compilation claimed.**

## At a glance

| Phase | Status | Work packages closed |
|---|---|---|
| 00 Architecture | IN PROGRESS | 00.01, 00.02 (documentation/reset only) |
| 01 Core | IN PROGRESS (isolated diagnostics) | 0 / 6 |
| 02 World registry | IN PROGRESS (registry and capture prototypes) | 0 / 6 |
| 03 Voxelization | IN PROGRESS (isolated diagnostics) | 0 / 8 |
| 04 Radiance | IN PROGRESS (reduction reference) | 0 / 7 |
| 05 Diffuse GI | NOT STARTED | 0 / 6 |
| 06 Hybrid specular | NOT STARTED | 0 / 9 |
| 07 Qualification | NOT STARTED | 0 / 7 |
| 08 Expansion | NOT STARTED | 0 / 7 |

Fixed roadmap: **61 goals, 2 complete, 17 started/unaccepted, 42 not started**. Runtime goals accepted: 0. Task-count completion 3.28%, not an effort estimate.

| Phase | Complete | Started/unaccepted | Not started | Total |
|---|---:|---:|---:|---:|
| 00 | 2 | 3 | 0 | 5 |
| 01 | 0 | 3 | 3 | 6 |
| 02 | 0 | 6 | 0 | 6 |
| 03 | 0 | 4 | 4 | 8 |
| 04 | 0 | 1 | 6 | 7 |
| 05 | 0 | 0 | 6 | 6 |
| 06 | 0 | 0 | 9 | 9 |
| 07 | 0 | 0 | 7 | 7 |
| 08 | 0 | 0 | 7 | 7 |
| Total | 2 | 17 | 42 | 61 |

Started IDs: 00.03–05, 01.01/01.03/01.04, 02.01–06, 03.01–03/03.05, 04.05. Two newly started this session (01.04, 03.05); none newly accepted. A prototype or unsupported-path inventory is not a completed goal.

## Latest iteration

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

Continue 00.03 with exact installed source and native ownership contract. 00.04 baseline execution and 00.05 candidate qualification remain pending. Next isolated batch: deterministic voxel surface attributes, directional opacity/radiance field and material handling; production registry, GPU scheduling, synchronization and Unity validation still pending. No visible lighting integration or SSR before G00.

## Open decisions / blockers

D01–D10 in ARCHITECTURE.md are unresolved unless a subsequent log records a decision with evidence. Exact engine package files and an actual Unity build/profiling runner are not available in this session. No performance figure is measured. AMD/Vulkan hardware availability and low-tier reference device TBD.

## Evidence register

| Evidence | Status |
|---|---|
| Legacy branch exact old head | Verified via GitHub |
| New architecture documents | Authored |
| Offline reference math | 10,932 assertions passed in JS; saved Node invocation pending |
| Projected coverage model | 1,687,552 cell comparisons passed in JS; no GPU timings |
| Dirty-brick model | 37,142 assertions passed in JS over 500 scenarios |
| Live ring model | 819,200 cell comparisons passed over 1,600 snapshots |
| Live indexed GPU occupancy | Integrated diagnostic authored; GPU run pending |
| GPU readback harnesses | Authored; not executed |
| Live registry fixture | Authored; not executed |
| Source compilation | Unity compile pending |
| Unity package import | Not run |
| Native 1080p 120 FPS | Target, unmeasured |
| Lower-tier 60 FPS | Target, unmeasured |
| GPU memory and per-pass ms | Unmeasured |

## Session index

| Session | Date | Summary |
|---|---|---|
| 0001 | 2026-12-10 | [Archive, reset and spatial architecture](logs/0001-2026-12-10-architecture-reset.md) |
| 0002 | 2026-12-10 | [Integration and spatial reference](logs/0002-2026-12-10-integration-and-spatial-reference.md) |
| 0003 | 2026-12-10 | [GPU spatial diagnostics](logs/0003-2026-12-10-gpu-spatial-diagnostics.md) |
| 0004 | 2026-12-10 | [Live world registry](logs/0004-2026-12-10-live-world-registry.md) |
| 0005 | 2026-12-10 | [Live indexed occupancy](logs/0005-2026-12-10-live-indexed-occupancy.md) |

Update this file at the end of every engineering session, including rejected experiments and documentation-only work. Keep it concise; details belong in logs.
