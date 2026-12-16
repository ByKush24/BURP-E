# Spatial GPU diagnostic prototype — session 0003

Historical record through Session 0006. The compute coverage and directional mip fixtures described here are preserved on `legacy/0.5.3-voxel-surfaces`.

This is deliberately separate from camera rendering. No renderer feature, camera output writes, temporal processing, scene bake, automatic scene registry or actual indirect lighting. The algorithms are source-implemented but not compiled or executed on a GPU in this session.

## Coverage contracts

- Coordinates in voxel units; region bounds inclusive min/exclusive max; closed-cell triangle contact counts as occupied on both sides of a boundary. Test epsilon 0.00001 voxel units expands the box on all axes. Production precision and camera-relative coordinates must be qualified independently.
- Triangle input is three float4 values; output one uint per ring-addressed cell. Atomic OR is deterministic for binary occupancy. The clear kernel dispatches only a specified world-cell region. No float atomic requirement.
- AABB candidate: a group of 64 lanes per triangle enumerates its clipped three-dimensional bounds, then performs the 13-axis SAT triangle/box test.
- Projected candidate: select largest absolute plane normal component, enumerate projected columns, bound intersection depth by the plane's extrema over the expanded cell footprint, then apply the same SAT. Degenerate triangles use the AABB path. This is compute projection, not a hardware rasterizer port. Large projected triangles can still be expensive. It is a candidate for later tiled scheduling, not a production backend.
- Both are invoked only by an editor diagnostic. Each fixture uploads tiny synthetic inputs, clears and writes occupancy, reads it back, and compares against independent double-precision polygon clipping. No gameplay readback. Later production code must consume mesh/instance buffers and tile lists rather than upload expanded CPU triangles each frame.
- Clipmap ring addressing and disjoint newly exposed slabs are reusable CPU integer primitives. Object changes require invalidating old and new regions; the diagnostic tests removal by full refresh, not production dirty-object tracking. Toroidal base addresses are not a complete mip layout; directional mips need aligned spatial addressing and valid-cell masks across wrapping.

## Directional radiance

Eight children in x+2y+4z order, each RGBA premultiplied linear radiance and opacity. For each of six directions, composite front + (1-front.a)*back in four columns then average. Output is six float4 values per case. No temporal sample, no irradiance propagation. Synthetic validation includes transparent empty, opaque constant, ordered opaque colors and fractional-opacity random data. Full spatial mip hierarchy and light injection are future work.

## Offline evidence

The double-precision model in Tools~/reference/projected-coverage.mjs independently checks every cell for 206 triangles (200 seeded random and 6 fixtures), both candidates versus polygon clipping:
- 1,687,552 comparisons, no mismatches.
- AABB candidate cells: 218,934; projected candidates: 42,459 (80.606% fewer).
- 22,008 occupied triangle-cell pairs.
- Seed 0x73b1af42. These are candidate counts for this small synthetic distribution, not dispatch timing, bandwidth, or float32 GPU correctness.

## GPU diagnostic (authored, not run)

Tools > BURP-E > Diagnostics > Report GPU Capabilities
Tools > BURP-E > Diagnostics > Run Spatial GPU Validation

Editor only; do not add any scene component or renderer feature. Can also be called with Unity -executeMethod ByKush.BURPE.Editor.BurpeSpatialDiagnostics.Run using a real graphics device (not -nographics). The harness checks 57,344 occupancy cells across both kernels, including negative origin, no movement, multiple-axis shifts, teleport and removal; plus 1,608 scalar directional mip comparisons. A mismatch throws with location/expected/actual. Counts are intended test workload, not executed results. Report only actual success after a Unity run. The synchronous GraphicsBuffer.GetData is confined to this diagnostic.

## Next

Qualify shader compile, GPU readback parity and timings on the actual Unity version/driver. Compare projected compute against a hardware-raster candidate and tiled dispatch, then implement live scene mesh/instance registration and dirty-region ownership. Continue independent infrastructure while exact URP composition remains blocked.
