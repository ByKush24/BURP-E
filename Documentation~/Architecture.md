# Architecture

BURP-E extends URP without forking it. Render Graph is the preferred integration path. Modules must be independently switchable, allocate resources only when needed, and share scene data where practical.

## Planned modules

- Core: camera resources, capability checks, profiling and history ownership.
- Lighting: hybrid reflections, scene-space GI, AO and shadows.
- Surfaces: water, automotive paint, glass, skin and vegetation.
- Atmosphere: sky, fog and volumetrics.
- Imaging: temporal reconstruction and post-processing.
- OpenPBR integration: optional material-data and shading bridge; no mandatory package dependency.

## Initial milestone

An experimental Render Graph entry point and frame context now exist. See [Core integration](Core.md). Next: validate compilation and camera behavior, implement persistent history and sampleable scene inputs, then establish the material-data contract before hybrid reflections. Prefer vendor-neutral GPU paths; hardware ray tracing is optional. No visual effects implemented yet.
