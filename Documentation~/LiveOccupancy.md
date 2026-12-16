# Live indexed GPU occupancy and surfaces

Historical record through Session 0006. The active implementation was replaced in Session 0007; the source described below is preserved at `1f0b2c2` on `legacy/0.5.3-voxel-surfaces`.

## Contract and boundaries

BurpeOccupancyDiagnostic is an explicit, caller-owned, synchronous prototype connecting the runtime scene registry to GPU voxel occupancy. It is not installed as a URP renderer feature, is not called from gameplay and does not publish lighting. It supports opaque rigid MeshRenderer candidates with raw Float32x3 position streams and UInt16/UInt32 triangle indices. No baking, camera history, CPU triangle expansion in the occupancy path or modification of camera color. The independent editor oracle may expand fixture triangles on CPU for comparison only.

1. Refresh the owner-local registry. No visibility filtering; optional scene scope is used only to isolate the diagnostic fixture. Calculate newly exposed clipmap slabs and old/new dirty geometry bounds. Clip to current volume, align to local bricks and deduplicate with a mask.
2. If invalid, first update or prior failure, rebuild the entire volume. Clear only marked bricks otherwise. For each supported live instance overlapping any dirty brick, enqueue its submeshes. This is an instance-to-dirty-brick intersection test, not yet a compact GPU triangle bin list. For overlapping objects, clear once and re-voxelize all current contributors.
3. Upload three float4 matrix rows per selected instance (48 bytes), transformed to local voxel space. Acquire each unique native mesh buffer view once per update. Reuse occupancy/dirty/status/instance buffers; grow instance buffer only when required. No persistent Unity mesh wrappers across edits. Raw target preparation is explicit; changing target flags can recreate mesh resources, so the diagnostic permits it only for known fixtures.
4. Clear the winner and surface payload in each dirty cell. Indexed projected compute reads native vertex/index bytes, handles baseVertex and independent stream offset/stride, transforms positions and conservatively intersects triangle cells. Degenerate triangles use bounding-box SAT. Each covered cell atomically selects the smallest triangle key. Keys are ordered by live Unity renderer entity ID, submesh index and triangle order. They are dispatch-local ranks, so a retained key in a clean cell is used only as an occupancy bit. Tie order is stable across diagnostic owners for the same live objects, not specified across scene reloads or separately instantiated copies.
5. An ordered second traversal writes one complete surface payload for the selected key. There is one writer per covered dirty cell, so color, normal and emission always come from the same triangle. The status buffer flags invalid reads and records a heartbeat from each dispatch. Synchronize it via blocking GetData before releasing native mesh views. A failed update invalidates all public readbacks and forces a full retry. Production GPU scheduling and retirement remain open.

The local mask is re-derived for each origin; ring address is positive world-cell modulo N. Shifting by any number of cells preserves only overlapping cells, and rebuilds all bricks touched by the exposed slabs. No-change path emits no GPU dispatch. Geometry edits can trigger unnecessary radiance invalidation in the registry; no radiance consumes it yet.

## Safety and unsupported cases

Intersecting unsupported geometry, alpha clip, shadow-only geometry, invalid data, nonfinite bounds/transform, unqualified UInt16 tail padding, or diagnostic limits invalidate the entire snapshot instead of silently omitting it. Unsupported geometry outside the local volume is irrelevant to the binary occupancy diagnostic, not proof of complete lighting coverage. Position format, native buffer sizes, material and renderer eligibility come from earlier registry contracts. Scope is rigid opaque surfaces only; skin/terrain/LOD/transparent/override and arbitrary unnotified mesh mutations are not production-supported. World lighting must eventually handle or explicitly fall back for them.

Diagnostic cap: N <=128, 250k selected triangles, 4096 work records. These are provisional guardrails, not a GPU time bound. The two indexed traversals each use a group per triangle and one or more dispatches per submesh. Clear visits all cells and masks writes. There is no renderer integration or radiance injection.

## Surface and slice contract

- 32 payload bytes per cell plus a 4-byte selection key. The payload stores RGB32F linear authored base tint, float opacity, RGB32F HDR emission and a packed two-component 16-bit octahedral geometric normal. At 64³ the key and payload fields total 9 MiB. Empty voxels clear all attributes. Zero-area triangles keep conservative occupancy and have an undefined normal, returned as zero. Mirrored transforms correct winding to match the material side of the source mesh.
- Scalar surfaces use the installed URP Lit or OpenPBR material properties. The ordinary base tint is converted from sRGB once. HDR emission is taken as authored, with URP Lit gated by `_EMISSION`. OpenPBR's constant emission tint works with its map toggle off. “Albedo” here is base tint before metallic splitting. Opacity is 1 for occupied opaque cells and 0 for empty cells.
- Active base, emission, normal, detail and parallax textures that affect the recorded attributes are rejected. Textured sampling, interpolated shading normals, alpha clip, layered surfaces and material workflows beyond these scalar attributes remain unqualified. Registry updates to geometry and materials dirty old/new bricks. A light-only change does not rebuild these surface fields.
- `ReadOccupancy` and `ReadSurface` share physical ring ordering. `ReadSlice(localZ)` reads one XY plane in logical local order. `WasLastUpdateDirty` reports the last successful update's brick mask, including empty bricks. A valid snapshot is required by all four reads.
- In Unity use **Tools → BURP-E → Diagnostics → Open Voxel Surface Slices**, choose an origin and capture a supported active scene. The window shows occupancy, albedo, normals, emission, opacity, dirty bricks or a failure reason. The **Run Live GPU Surface Validation** command makes a temporary additive scene and leaves a CPU slice of the verified fixture in the window. No scene asset, bake, camera pass or lighting change is required.

## Evidence

Offline Tools~/reference/live-ring.mjs: 40 randomized runs x 40 snapshots, 819,200 cell comparisons, 1,071 zero-dirty snapshots, no mismatches against full rebuild. Includes object add/move/remove, shift, teleport and unchanged. Uses synthetic occupied-cell boxes, not HLSL, native scene buffers or triangle precision; prior triangle reference tests are separate.

The live occupancy oracle passed 45,056 comparisons against independent CPU clipping on Unity 6000.6.2f1, URP 17.6.0 and DX12 on an RTX 3060 Laptop GPU. The surface fixture validates independent owners, exact repeated captures, overlap, wrap and teleport, Lit/OpenPBR colors and HDR emission, moved/deleted geometry, incremental material edits, zero-dispatch no-op, failed texture capture and recovery. See [Session 0006](../logs/0006-2026-12-16-live-voxel-surfaces.md) for observed timings, byte counts and qualification limits.

## Next

Validate directional opacity storage and reduction against the live surface field before injecting direct, sky or emissive radiance. Qualify production registry/scheduling and nonblocking GPU ownership in parallel with the exact URP integration contract. No visible composition before G00 and corresponding validation.
