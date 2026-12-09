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

Implement and validate a Render Graph integration and material-data contract before hybrid reflections. Support standard URP materials where practical. Prefer vendor-neutral GPU paths; hardware ray tracing is optional. Validate GPU timings, camera stacking, dynamic resolution and resource lifetime before enabling effects by default.

Current status: package scaffold only; no rendering effects implemented or validated.
