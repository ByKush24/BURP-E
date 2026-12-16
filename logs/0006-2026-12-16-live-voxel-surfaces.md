# Session 0006 — live indexed voxel surfaces

Date 2026-12-16. Starting main `e4dd8a8a192ec184639c16a1f3185c8e69333841` (package 0.5.3). Local main fast-forwarded cleanly from `bff843d`. TestGrnds originally resolved Git package 0.4.1 and now resolves `file:D:/projects/BURP-E` from its manifest and lock. Scope was baseline DX12 validation and an inspectable scalar surface field.

## Goal and handoff

Session 0005 provided the registry, native index and vertex views, ring-addressed dirty bricks and a live coverage oracle. This batch starts 03.04, 03.07 and 04.01, advances existing 01.01/01.04/02.03/03.02/03.03/03.05 evidence, and leaves every runtime acceptance gate open. Fixed 61 goals. Two documentation goals complete, 20 started/unaccepted and 39 untouched.

## Sources and decisions

- Audited Unity 6000.6.2f1 (770e33f6875c), installed URP 17.6.0 `Shaders/LitInput.hlsl` and `ShaderLibrary/SurfaceInput.hlsl`, and OpenPBR 0.3.0 package commit `be211fea0ecb4ca47ac2a8a99a0c930ed2ab1637`, `Runtime/OpenPBRSurface.hlsl`. Ran the existing installed URP source audit. Its inventory records GBuffer ownership evidence but does not qualify a composition seam.
- A one-pixel GPU probe with matching property declarations observed ordinary Color 0.5 reaching a Linear project's shader as 0.2140 and HDR Color 2.0 reaching it as 2.0. Captured the stored ordinary tint as linear once, and preserved the stored HDR emission. [Unity Material.SetColor](https://docs.unity3d.com/jp/current/ScriptReference/Material.SetColor.html)
- Used a minimum triangle key in a separate selection pass followed by one writer per winning cell. Rejected unordered multi-field writes, which could pair channels from different triangles, and averaging, which would mix distinct opaque materials. Used stable entity ordering for the same live renderer set without depending on registry discovery or native ID bit layout. No third-party source copied. [Unity EntityId](https://docs.unity.com/en-us/engine/6000.6/script-reference/unityengine/entityid)

## Implementation

- `Runtime/Shaders/BurpeLiveOccupancy.compute` and `Runtime/Shaders/BurpeVoxelCoverage.compute` replace dynamic vector component writes in variable loops with axis steps. The original DX12 compiler could not unroll those loops. Both coverage implementations keep their existing interval and SAT rules. The original live occupancy suite passed immediately after the baseline kernel correction.
- `Runtime/Shaders/BurpeLiveOccupancy.compute` and `Runtime/World/BurpeOccupancyDiagnostic.cs` clear dirty cells, select their minimum triangle keys and resolve one 32-byte scalar payload per winner. Two ordered traversals share the existing mesh acquisitions. An empty cell clears its payload and uses the maximum uint key. The 4-byte key doubles as the internal occupancy indication. Current-update dispatch heartbeats and indexed read errors must pass before publication. Wrapped surface readbacks, logical XY slices and brick dirtiness use the existing owner. Normal encoding uses two 16-bit octahedral components, with winding corrected for mirrored transforms.
- `Runtime/Scene/BurpeMaterialSnapshot.cs` exposes constant linear base tint, HDR emission and opaque coverage from the existing descriptor. Lit and OpenPBR keep their emission policies. Relevant active textures, alpha clip, unsupported renderers and invalid input fail closed. Existing material revisions drive the same dirty bricks as occupancy. Representative normals are geometric triangle normals.
- `Editor/BurpeLiveOccupancyDiagnostics.cs` extends the fixture and keeps the original coverage oracle. `Editor/BurpeVoxelSliceWindow.cs` adds a temporary verified fixture slice and explicit active-scene capture with occupancy, albedo, geometric normal, emission, opacity, dirty brick and invalid views.
- `Documentation~/LiveOccupancy.md`, `PROGRESS.md` and this session log record the behavior and evidence. Unity metadata is included for the new editor source and session log.

## Validation

TestGrnds, Windows DX12 (level 12.2), NVIDIA GeForce RTX 3060 Laptop GPU reporting 5,994 MiB, Linear color space. The installed package resolves from the local checkout and the existing `PC_RPAsset` remained active.

| Check | Result |
|---|---|
| Tools → BURP-E → Diagnostics → Run Live Registry Validation | Passed discovery, shared data, material and light changes, lifecycle and dirty bounds |
| Run Indexed GPU Mesh Validation | Passed 12 transformed vertices, UInt16 and UInt32, with baseVertex |
| Run Spatial GPU Validation | Passed 57,344 cells across the two coverage variants and 1,608 directional reference mip values |
| Run Live GPU Occupancy Validation | Passed 45,056 cell comparisons over 11 snapshots against the independent CPU clipping oracle. Verified lifecycle, origin shifts, no-op and failed alpha clip/recovery |
| Run Live GPU Surface Validation | Passed 36,864 cells over nine live snapshots, independent-owner and forced-rebuild equality, Lit/OpenPBR linear color and HDR, tilted mirrored normal, voxel slice order, material-only updates and texture rejection/recovery |
| Temporary TestGrnds Play Mode smoke | Passed five actual frames in an isolated 8³ scene, including runtime spawn, movement, deferred Destroy, empty attribute recovery and zero-dispatch no-op. Unloaded the scene and removed the temporary probe |
| Node reference tools | Passed spatial (10,932), projected coverage (1,687,552), dirty bricks (37,142) and live ring (819,200) checks |

The final Editor surface fixture reported 147,976 bytes of peak owner buffer allocation at 16³, 16.973 ms accumulated over eight synchronous changed captures and 0.451 ms for the unchanged capture. These are fixture-only buffer bytes and Editor stopwatch elapsed time including CPU submission and the GPU status wait. Surface/occupancy diagnostic readbacks are excluded from that stopwatch. GPU-only pass timings, full project VRAM residency and native 1080p FPS were not measured.

Displayed and visually inspected the validated albedo fixture slice. It shows the red Lit patch at its new location, the green OpenPBR patch revealed in the old location, and the rotated blue emissive Lit patch.

## Limitations and next work

Scalar capture deliberately rejects active maps contributing to recorded attributes. Alpha-clip, textured albedo/normal/emission, interpolated shading normals, blended opacity, terrain, skinning and production GPU scheduling remain unqualified. Dense fields and two traversals need GPU-only profiling at realistic scene sizes. Player build, Vulkan and AMD were not qualified. The existing renderer and material shaders were left as installed. No gate or rendering roadmap goal was accepted in this batch.

Next: add directional opacity storage to the same dirty-voxel owner, qualify reduction on thin walls and empty cells, then begin light injection. Keep the data isolated from camera composition until the integration gate is met.
