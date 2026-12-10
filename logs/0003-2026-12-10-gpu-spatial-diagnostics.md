# Session 0003 — GPU spatial diagnostics

Date: 2026-12-10
Starting main: 7e6e3971f9e0c62554696a9b23df29fcb214bf64
Scope: isolated early implementation for 01.01, 01.03, 03.01–03.03, 04.05, following session 0002. G00 still open; no visible lighting integration. User requested continuation without immediate playtesting.

## Handoff

Retain no history, no mandatory bake, no arbitrary additive lighting, DX12 primary and portable compute. Previous session established independent CPU coverage/clipmap/mip oracle and native URP indirect integration blocker. Do not alter URP or OpenPBR.

## Research

Verified Unity 6000.6 API documentation for ComputeShader.Dispatch/GetKernelThreadGroupSizes, GraphicsBuffer SetBuffer, SystemInfo.IsFormatSupported GraphicsFormatUsage.LoadStore (not obsolete FormatUsage), and device limits. Prior conservative triangle-box SAT and dominant-axis voxelization research remains the basis. Added a compute-projected candidate with largest normal component; not imported external source. All new source original Apache-2.0.

## Implementation

- Runtime and Editor asmdefs and Unity metadata: fresh package structure, no automatic feature or scene components.
- Runtime/Core/BurpeCapabilities.cs: opt-in platform report and buffer allocation checks; eligibility is not a compatibility guarantee. Reports device, API, driver, shader model, compute, 3D texture limits and UAV formats.
- Runtime/World/BurpeClipmap.cs: exclusive integer regions, positive modulo ring addresses, intersection, newly exposed disjoint slabs and large-jump full invalidation. No lighting history.
- Runtime/Shaders/BurpeVoxelCoverage.compute: 4 kernels, region clear, AABB triangle coverage, major-axis projected triangle coverage, six-direction premultiplied reduction. Binary occupancy uses uint atomic OR, portable structured buffers. Conservative box epsilon and bounded fixture dispatch; GPU validation still needed. No texture/material reduction or production scheduler.
- Editor/BurpeSpatialDiagnostics.cs: capability report and explicit fixture harness with independent double-precision polygon clipping, negative origins, no movement, shifts, teleport, removal by full refresh and directional mip readback. 57,344 occupancy comparisons and 1,608 scalar mip comparisons intended per run. Readback is diagnostic only.
- Tools~/reference/projected-coverage.mjs: double-precision enumeration model and independent clipping. Executed function in JavaScript environment; saved script is Node compatible but not invoked locally.
- Documentation~/SpatialDiagnostics.md: contracts, test entrypoints, candidate scope, evidence and next steps. Updated PROGRESS and package version 0.5.1. No old files resurrected.

## Validation

Offline candidate model: 206 triangles (200 seeded random, 6 fixtures), 1,687,552 cell comparisons for two algorithms against independent polygon clipping; zero mismatch. AABB 218,934 candidate tests vs projected 42,459 (80.606% reduction for this dataset); 22,008 occupied triangle-cell pairs. Seed 0x73b1af42. Prior suite's 10,932 assertions are separate evidence. Double precision is not proof of float32 GPU equivalence. Candidate reduction is not measured performance. Source inspection checks kernel names/bindings and brace balance; Unity import, compilation, GPU diagnostics, standalone runtime and performance not run.

## Decisions and blockers

Candidate projection prunes work by conservative depth interval; baseline retained as comparison. Production selection pending measured GPU cost and precision, geometry binning, material reduction and automatic runtime registry. The diagnostic uses tiny synthetic triangle uploads and synchronous readback, never to be used as gameplay architecture. No camera-color passes, temporal logic or scene baking. Exact URP composition/installed package, shader variant qualification and benchmark access remain open; no owner test requested now.

## Next session

Implement automatic runtime mesh/light registry and GPU mesh access planning with stable handles and dirty bounds, plus isolated tests. Continue qualification of production voxel scheduling and material capture, and integration seam research. Do not mark G00/G01/G03 complete without evidence. Update progress and next session log.
