# Live indexed GPU occupancy — session 0005

## Contract and boundaries

BurpeOccupancyDiagnostic is an explicit, caller-owned, synchronous prototype connecting the runtime scene registry to GPU voxel occupancy. It is not installed as a URP renderer feature, is not called from gameplay and does not publish lighting. It supports opaque rigid MeshRenderer candidates with raw Float32x3 position streams and UInt16/UInt32 triangle indices. No baking, camera history, CPU triangle expansion in the occupancy path or modification of camera color. The independent editor oracle may expand fixture triangles on CPU for comparison only.

1. Refresh the owner-local registry. No visibility filtering; optional scene scope is used only to isolate the diagnostic fixture. Calculate newly exposed clipmap slabs and old/new dirty geometry bounds. Clip to current volume, align to local bricks and deduplicate with a mask.
2. If invalid, first update or prior failure, rebuild the entire volume. Clear only marked bricks otherwise. For each supported live instance overlapping any dirty brick, enqueue its submeshes. This is an instance-to-dirty-brick intersection test, not yet a compact GPU triangle bin list. For overlapping objects, clear once and re-voxelize all current contributors.
3. Upload three float4 matrix rows per selected instance (48 bytes), transformed to local voxel space. Acquire each unique native mesh buffer view once per update. Reuse occupancy/dirty/status/instance buffers; grow instance buffer only when required. No persistent Unity mesh wrappers across edits. Raw target preparation is explicit; changing target flags can recreate mesh resources, so the diagnostic permits it only for known fixtures.
4. Compute clear pass writes ring-addressed occupancy for dirty cells. Indexed projected compute reads native vertex/index bytes, handles baseVertex and independent stream offset/stride, transforms positions and conservatively intersects triangle cells. Degenerate triangles use bounding-box SAT. Only dirty cells receive writes; binary atomic OR resolves concurrent contributions deterministically. The GPU status buffer flags failed reads instead of dropping geometry silently.
5. Synchronize diagnostic status using blocking GetData before releasing views. ReadOccupancy is a separate diagnostic readback. If anything fails, mark invalid, prohibit readback and force full rebuild next time. This is not the intended production synchronization or resource lifetime mechanism; GPU fences/RenderGraph and resource retirement remain needed.

The local mask is re-derived for each origin; ring address is positive world-cell modulo N. Shifting by any number of cells preserves only overlapping cells, and rebuilds all bricks touched by the exposed slabs. No-change path emits no GPU dispatch. Geometry edits can trigger unnecessary radiance invalidation in the registry; no radiance consumes it yet.

## Safety and unsupported cases

Intersecting unsupported geometry, alpha clip, shadow-only geometry, invalid data, nonfinite bounds/transform, unqualified UInt16 tail padding, or diagnostic limits invalidate the entire snapshot instead of silently omitting it. Unsupported geometry outside the local volume is irrelevant to the binary occupancy diagnostic, not proof of complete lighting coverage. Position format, native buffer sizes, material and renderer eligibility come from earlier registry contracts. Scope is rigid opaque surfaces only; skin/terrain/LOD/transparent/override and arbitrary unnotified mesh mutations are not production-supported. World lighting must eventually handle or explicitly fall back for them.

Diagnostic cap: N <=128, 250k selected triangles, 4096 work records. These are provisional guardrails, not a GPU time bound. One group per triangle and one or more dispatches per submesh remain potentially expensive, even when dirty coverage is sparse. Later tiled lists/indirect dispatch, allocation-free registry, triangle/brick scheduling and GPU timings are needed. The full volume clear dispatch visits all cells and masks writes; optimize if measured necessary. No renderer integration, radiance injection or material attributes in this session.

## Evidence

Offline Tools~/reference/live-ring.mjs: 40 randomized runs x 40 snapshots, 819,200 cell comparisons, 1,071 zero-dirty snapshots, no mismatches against full rebuild. Includes object add/move/remove, shift, teleport and unchanged. Uses synthetic occupied-cell boxes, not HLSL, native scene buffers or triangle precision; prior triangle reference tests are separate.

Unity editor command Tools > BURP-E > Diagnostics > Run Live GPU Occupancy Validation. Creates temporary additive scene with two shared indexed meshes, negative/nonuniform transform, moves/disables/reenables/removes/spawns geometry, changes origin, teleports and returns, verifies zero-dispatch unchanged update and alpha-clip rejection/recovery. Compares 11 intended snapshots x 4096 cells = 45,056 cell checks against independent CPU clipping. Also asserts shared buffer view dedup. Unity fixture authored but not executed. No GPU timing claims.

## Next

Implement spatial attribute capture with deterministic reduction and material handling, then hierarchical directional opacity/radiance storage and injection. In parallel qualify actual Unity compilation and production registry/scheduling, including non-blocking GPU ownership and exact URP integration. No visible composition before G00 and corresponding validation.
