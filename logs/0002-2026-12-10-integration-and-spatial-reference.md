# Session 0002 — integration and spatial reference

Date: 2026-12-10
Starting main: f16f1e3ee17e8a4bbb6497a47dd0fef036c4875d
Scope: 00.03 upstream source study, 00.04 protocol, 00.05 algorithm research, early independent reference for 03.02/03.03/04.05. User requested continuing without asking for tests right now. No Unity project settings changed.

## Handoff

Session 0001 removed rejected SSR/baked BVH code. Maintain no mandatory baking, no temporal frame history, GPU/vendor portability, standard Lit and OpenPBR, and native 1080p reference. No old algorithms resurrected.

## Research and decisions

Pinned Unity Graphics 6000.6/staging commit 47a1030e170cd7a860256e9cca094c8f99e0279f. URP manifest reports 17.6.0. Inspected LitGBufferPass, GlobalIllumination, GBufferOutput, GBufferPass, UniversalResourceData, UniversalRendererRenderGraph, StencilUsage, native GI/SSR features and shader stripper. GBuffer already combines emission and native indirect lighting; after-color correction cannot reliably own it. Native resource hooks are internal and variants can strip. A pre-GBuffer provider seam or explicitly owned deferred indirect stage must be verified before composition. Native pre-GBuffer SSR cannot consume future frame color; no temporal workaround. Propose a minimal version-pinned URP source seam for owner review, not a patch. Details and line references in Documentation~/URPIntegration.md.

Reviewed Crassin/Green raster voxelization, Schwarz/Seidel compute voxelization and Akenine-Moller triangle-box SAT references. Compute triangle/box conservative overlap is a correctness reference; production candidates are dominant-axis raster with conservative expansion vs tiled compute overlap, compare throughput before selection. Avoid vendor-only conservative raster or float atomic requirements in baseline. No third-party code copied. Research register updated.

## Implementation

- Added Tools~/reference/spatial-reference.mjs, original dependency-free reference code. Triangle/box SAT with 13 candidate axes is compared against independent six-plane polygon clipping. Closed-cell contact accepted. Degenerate point/line fixtures included. Ring addressing uses positive world-coordinate modulo; new dirty region computed as disjoint slabs, excluding intersection with previous bounds. Large jump returns full region. Directional mip oracle composites two premultiplied radiance/opacity children along each ray column, then averages four columns; test six-axis behavior, not naïve cross-wall color averaging. This is double-precision CPU reference, not the runtime algorithm or proof of GPU performance.
- Added read-only Tools~/audit-urp.mjs for future local exact source inspection (hashes, manifest, anchors; no modifications).
- Added benchmark/fixture specification and integration evidence, updated architecture research status and progress.
- No runtime renderer feature, GPU shader, scene bake, screen-space code or OpenPBR change.

## Validation

Executed the exact reference function definitions in the available JavaScript environment before serializing them into the committed Node-compatible file. Result: 10,932 assertions passed; 5,000 deterministic random triangles versus independent clipping and translated SAT invariance, 300 randomized clipmap moves with exhaustive dirty-cell and address checks, eight explicit triangle cases and directional/composition fixtures. Seed 0x13579bdf. Tests cover mathematical cases, not GPU precision, renderer correctness or performance. Node invocation of the saved artifact and installed-package audit have not been executed locally in Unity. No compile/player test or measured FPS. Benchmark procedure authored, not executed.

## Blockers and next steps

00.03 remains in progress: actual installed package and public seam/variant qualification not available. 00.04 protocol authored; baseline execution pending. 00.05 partial research; no third-party code adopted. G00 remains open, so no visible runtime lighting or speculative engine integration. Next: prototype core capability/resource and fixture code independently where contract verified; build GPU conservative coverage reference path and readback test harness as isolated diagnostics, with no camera-color writes, then measure when Unity access is available. Decide whether minimal version-pinned URP seam is acceptable before modifying engine/OpenPBR. Continue without demanding owner tests until a meaningful batch is ready.
