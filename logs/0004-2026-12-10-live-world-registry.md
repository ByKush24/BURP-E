# Session 0004 — live world registry

Date: 2026-12-10
Starting main: de4255a0400ec835dbf8a221eaa54439f3114259
Scope: 02.01–02.06 early source implementation and explicit unsupported-path inventory, isolated mesh GPU diagnostic and dirty brick reference. User requested continued implementation and fixed-denominator progress chart each session. Preserve 61 work package IDs; distinguish complete from started and unverified.

## Handoff

Session 0003 implemented isolated conservative voxelization and directional reduction kernels; CPU models passed, Unity GPU run pending. G00 still open due to exact installed source/indirect ownership and baseline. No bake, temporal reconstruction, camera modification, SSR or OpenPBR edits.

## Research

Checked Unity 6000.6 Mesh.GetVertexBuffer, Mesh advanced layout and MeshData documentation, Renderer.GetSharedMaterials, Texture.updateCount, TerrainData.bounds and Unity GPU Resident Drawer docs. Mesh Raw targets must be requested before access and CPU edits may recreate GPU buffers. Native wrappers need disposal. Light rendering mask is converted explicitly to uint. Unity public discovery provides a correctness reference but internal ObjectDispatcher access is not assumed. Read actual OpenPBR shader and surface include to identify authored properties and packed-map keyword; no code copied. Links in RESEARCH and LiveSceneRegistry documentation.

## Implementation

- BurpeMeshLayout.cs: native stream/stride/offset/format and submesh/index metadata, explicit disposable Raw buffer views; no CPU triangle expansion. Restricted position format Float32x3; nonqualified variants reported.
- BurpeMaterialSnapshot.cs: unique shared material metadata with scalar/color/map/ST/keyword snapshots, texture revisions, opaque/alpha-clip and shader model classification. Capture only, not a BRDF/material evaluator.
- BurpeSceneRegistry.cs: caller-owned live scene discovery reference, stable local IDs, lifecycle delta and previous/current bounds, shared mesh/material dedup within refresh, light metadata and revisions, explicit unsupported geometry states. No renderer loop hook. Full discovery and allocations require optimization; same-layout procedural vertex changes need notification or future automatic change tracker.
- BurpeDirtyRegions.cs: region-to-brick mask, deduplicated geometry and radiance invalidations. Global conservative radiance invalidation for transport correctness until spatial dependency tracking. No GPU scene scheduling yet.
- BurpeIndexedMeshDiagnostic.compute and BurpeSceneDiagnostics.cs: GPU byte-address mesh read/transform fixture and live registry lifecycle fixture. Temporary assets and additive test scene cleaned on completion; explicit invocation only.
- Tools~/reference/dirty-bricks.mjs: independent exhaustive reference comparison. Documentation, manifest 0.5.2 and progress updated. No actual lighting changes.

## Validation

Offline dirty-brick enumeration model: 500 randomized scenarios, 37,142 assertions, zero mismatch; seed 0x465a3b17. Model is JS, not a C# runtime test. GPU indexed fixture intends 12 transformed vertex checks across UInt16/UInt32; Unity registry fixture intends checks for IDs, spawn/despawn, transform, material/mesh/light edits and dirty bounds. Neither Unity fixture nor shader compilation executed. Source structural and binding checks performed before atomic commit. No FPS or GPU measurements. No claim of full automatic production registration, material evaluation or deformation support.

## Progress accounting

Roadmap remains 61 goals: 2 complete (00.01,00.02), 15 started but not accepted (00.03–05, 01.01,01.03, 02.01–06, 03.01–03, 04.05), 44 not started. Six additional work packages started this session. Runtime accepted remains zero; 3.28% is a task-count fraction, not an effort forecast. Explicit unsupported inventory counts as started, not completed.

## Next

Build scene-to-voxel indexed GPU work scheduling and brick bins, GPU resource ownership, compact instance records, and occupancy publication with validity; extend isolated tests and prepare a coherent Unity validation batch. Continue exact URP integration qualification before any visible composition. No request for owner testing yet, but actual Unity execution remains necessary before runtime acceptance. Do not promise completion tonight.
