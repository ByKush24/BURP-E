# BURP-E progress

Last updated: 2026-12-10 • Session 0003 • GPU spatial diagnostics (0.5.1)

**Current state: Phase 00. Isolated compute diagnostics and core math implemented; no active renderer or visible lighting. No runtime benchmark or Unity compilation claimed.**

## At a glance

| Phase | Status | Work packages closed |
|---|---|---|
| 00 Architecture | IN PROGRESS | 00.01, 00.02 (documentation/reset only) |
| 01 Core | IN PROGRESS (isolated diagnostics) | 0 / 6 |
| 02 World registry | NOT STARTED | 0 / 6 |
| 03 Voxelization | IN PROGRESS (isolated diagnostics) | 0 / 8 |
| 04 Radiance | IN PROGRESS (reduction reference) | 0 / 7 |
| 05 Diffuse GI | NOT STARTED | 0 / 6 |
| 06 Hybrid specular | NOT STARTED | 0 / 9 |
| 07 Qualification | NOT STARTED | 0 / 7 |
| 08 Expansion | NOT STARTED | 0 / 7 |

Phase 00: 2/5 work packages closed. This is not a percentage estimate of total engineering effort.

## Latest iteration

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

Continue 00.03 with exact installed source and native ownership contract. 00.04 baseline execution and 00.05 candidate qualification remain pending. Next isolated batch: automatic world registry and dirty bounds, mesh GPU access contract and tests; production voxel scheduling/attribute capture design. No visible lighting integration or SSR before G00.

## Open decisions / blockers

D01–D10 in ARCHITECTURE.md are unresolved unless a subsequent log records a decision with evidence. Exact engine package files and an actual Unity build/profiling runner are not available in this session. No performance figure is measured. AMD/Vulkan hardware availability and low-tier reference device TBD.

## Evidence register

| Evidence | Status |
|---|---|
| Legacy branch exact old head | Verified via GitHub |
| New architecture documents | Authored |
| Offline reference math | 10,932 assertions passed in JS; saved Node invocation pending |
| Projected coverage model | 1,687,552 cell comparisons passed in JS; no GPU timings |
| GPU readback harness | Authored; not executed |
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

Update this file at the end of every engineering session, including rejected experiments and documentation-only work. Keep it concise; details belong in logs.
