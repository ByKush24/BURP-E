# Changelog

## Unreleased

- Preserve the retired implementation on `legacy/0.5.3-voxel-surfaces`.
- Replace the active lighting direction with world-space diffuse GI and SSR-first hybrid reflections.
- Add a reflective shadow-map diffuse prototype, an indirect-only preview and an off-camera transport fixture.

## 0.5.3 — 2026-12-10

- Connect live scene registry to an indexed GPU occupancy diagnostic.
- Reuse occupancy and compact instance buffers, track dirty bricks and clipmap shifts, fail closed on unsupported geometry or GPU access errors.
- Add full-rebuild offline reference and opt-in live GPU occupancy validation.
- No active rendering, baking or temporal processing. Unity execution pending.

## 0.5.2 — 2026-12-10

- Add live scene registry correctness baseline, shared mesh/material descriptors, light revisions and dirty brick tracking.
- Add opt-in native indexed GPU buffer and live lifecycle validation fixtures.
- Add independent dirty-region model and fixed-denominator progress accounting.
- No active renderer, scene bake or temporal dependencies. Unity compilation and GPU measurements remain pending.

## 0.5.1 — 2026-12-10

- Add isolated spatial GPU diagnostic kernels, clipmap math and capability report.
- Compare conservative AABB and dominant-axis projected coverage against independent CPU reference.
- Add opt-in Unity editor readback harness and directional radiance reduction prototype.
- No automatic rendering, camera modification, scene bake or temporal processing. Unity compilation and GPU validation pending.

## 0.5.0 — 2026-12-10

- Clean planning reset: remove all previous runtime/editor rendering implementation from main.
- Preserve previous implementation at legacy/0.4.1-pre-spatial-reset.
- Establish spatial-only product contract, architecture, detailed roadmap, progress tracker and append-only session logs.
- DX12 primary, portable compute path and secondary Vulkan qualification.
- No rendering functionality in this planning release.
