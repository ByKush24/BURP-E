# BURP-E progress

Last updated: 2026-12-10 • Session 0001 • Planning reset (0.5.0)

**Current state: Phase 00. No rendering code on main. No runtime benchmark or Unity compilation claimed.**

## At a glance

| Phase | Status | Work packages closed |
|---|---|---|
| 00 Architecture | IN PROGRESS | 00.01, 00.02 (documentation/reset only) |
| 01 Core | NOT STARTED | 0 / 6 |
| 02 World registry | NOT STARTED | 0 / 6 |
| 03 Voxelization | NOT STARTED | 0 / 8 |
| 04 Radiance | NOT STARTED | 0 / 7 |
| 05 Diffuse GI | NOT STARTED | 0 / 6 |
| 06 Hybrid specular | NOT STARTED | 0 / 9 |
| 07 Qualification | NOT STARTED | 0 / 7 |
| 08 Expansion | NOT STARTED | 0 / 7 |

Phase 00: 2/5 work packages closed. This is not a percentage estimate of total engineering effort.

## Latest iteration

- Preserved previous main at legacy/0.4.1-pre-spatial-reset (d7de3f184ab900fc35e607074f15ef815c11c50a).
- Removed prior runtime, editor and shader implementation from the active tree; retained package identity and Apache-2.0 license.
- Adopted spatial/no-history lighting architecture, DX12-first and Vulkan compatibility path, native 1080p reference target.
- Established detailed roadmap, evidence register and session workflow.
- No new renderer implemented.

Detailed record: [Session 0001](logs/0001-2026-12-10-architecture-reset.md).

## Next work

00.03: inspect exact installed Unity 6000.6.2f1 / URP 17.6.0 source and determine safe indirect ownership and resource contract. Then 00.04 baseline protocol execution and 00.05 algorithm/license qualification. Do not start voxel transport or SSR before integration and baseline gates.

## Open decisions / blockers

D01–D10 in ARCHITECTURE.md are unresolved unless a subsequent log records a decision with evidence. Exact engine package files and an actual Unity build/profiling runner are not available in this session. No performance figure is measured. AMD/Vulkan hardware availability and low-tier reference device TBD.

## Evidence register

| Evidence | Status |
|---|---|
| Legacy branch exact old head | Verified via GitHub |
| New architecture documents | Authored |
| Source compilation | Not applicable: planning-only tree |
| Unity package import | Not run |
| Native 1080p 120 FPS | Target, unmeasured |
| Lower-tier 60 FPS | Target, unmeasured |
| GPU memory and per-pass ms | Unmeasured |

## Session index

| Session | Date | Summary |
|---|---|---|
| 0001 | 2026-12-10 | [Archive, reset and spatial architecture](logs/0001-2026-12-10-architecture-reset.md) |

Update this file at the end of every engineering session, including rejected experiments and documentation-only work. Keep it concise; details belong in logs.
