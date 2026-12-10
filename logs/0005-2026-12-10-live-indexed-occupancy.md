# Session 0005 — live indexed GPU occupancy

Date: 2026-12-10
Starting main: 2b89066eec48d47d4628415792fc8b8f771eb9a7
Scope: connect 02.01–02.06 to 03.02/03.03, start 01.04 resource ownership and 03.05 live dirty updates in isolated diagnostic form. Continue no immediate owner testing. Fixed 61 goals.

## Handoff

Session 0004 added live registry metadata, mesh view access, material/light snapshots and dirty bricks. Session 0003 added conservative GPU kernels. Connect them instead of starting unrelated effects. G00 remains open; no temporal processing, baking, camera output or URP/OpenPBR changes.

## Decisions and implementation

- BurpeLiveOccupancy.compute: directly reads native indexed mesh buffers, uses compact 3xfloat4 affine rows, conservative dominant-axis projection and SAT, dirty brick mask and ring address. Invalid reads atomically set GPU error status. Binary occupancy only. No CPU expansion of scene triangles.
- BurpeOccupancyDiagnostic.cs: caller-owned registry, persistent occupancy/mask/status/instance buffers, reused shared native views for each update, old/new bounds, shifted clipmap slabs, clear and rebuild all current overlapping contributors, no dispatch when unchanged. Scoped diagnostic scene optional. Fail closed for unsupported geometry, alpha clip, shadow-only, malformed/oversize work, and GPU failures; failed publication forces full retry. Synchronous status readback to release wrappers is isolated diagnostic logic, not production scheduling.
- BurpeSceneRegistry.cs: optional Scene scope for isolated fixture; default discovery remains loaded scenes. BurpeDirtyRegions.cs: use double division before boundary conversion to align with owner culling.
- Editor/BurpeLiveOccupancyDiagnostics.cs: shared indexed mesh fixture, move/disable/enable/remove/spawn, nonuniform negative scale, camera-origin shift and teleport, no-op dispatch check, fail-closed alpha clip and recovery. Uses the previous independent CPU polygon clipping oracle, exposed internally in Editor assembly. Cleans temporary scene/assets.
- Tools~/reference/live-ring.mjs: original exhaustive synthetic occupancy ring model. Documentation~/LiveOccupancy.md records resource contract, limits, validation and next work.

## Validation

Executed the offline model in JavaScript environment: 1,600 snapshots, 819,200 cell comparisons, zero mismatches, 1,071 zero-dirty snapshots; seed 0x0a05f1c7. This is an independent full-rebuild comparison for synthetic cell boxes, not HLSL/Unity validation. GPU fixture is authored for 45,056 cell comparisons across 11 snapshots, but not run. Source-level kernel/binding and structural checks before commit; no actual Unity compile, standalone build, GPU validation or performance measurements. No hardware target claims.

## Constraints and next steps

Resource owner is synchronous diagnostic only; future GPU fence/RenderGraph lifetime, allocation-free registry, compact triangle/brick scheduling and measured dispatch cost still required. Native mesh wrappers acquired each changed update; no persistent handles across mutation. One dispatch per submesh/chunk, one group per triangle, dirty-mask filtering rather than fully binned triangle lists. Production attribute/material/alpha handling, deformation, terrain/LOD, validity hierarchy and light injection remain incomplete. No full lighting pipeline yet. Exact URP installed source and composition seam still blocked. Next implement deterministic surface attributes and directional opacity/radiance field (03.04/03.07/04.01/04.05), while preparing integrated validation.

## Progress accounting

61 goals fixed: 2 complete, 17 started/unaccepted, 42 not started. Newly started 01.04 and 03.05; no new accepted goals. Existing 02/03 work advanced with integrated source instead of more standalone references. Runtime goals accepted 0; no inflation of progress.
