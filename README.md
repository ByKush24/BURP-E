# BURP-E

**ByKush's Universal Render Pipeline Extension**

A modular, real-time desktop rendering extension for Unity URP, built around spatial light transport, predictable GPU cost and clear images in fast motion.

## Status

**0.5.3 — live indexed occupancy prototype.** Offline reference and source-audit tools, live scene registry, indexed GPU occupancy and opt-in readback diagnostics are available. No automatic renderer feature, scene bake or active lighting effect. Unity compilation and GPU validation pending. OpenPBR-Realtime remains a separate, untouched material package.

## Project documents

- [GOALS.md](GOALS.md): binding product requirements and non-goals.
- [ROADMAP.md](ROADMAP.md): implementation work packages, dependencies and acceptance gates.
- [PROGRESS.md](PROGRESS.md): concise, cumulative project status and the next work package.
- [ARCHITECTURE.md](ARCHITECTURE.md): rendering proposal, resource contracts and open decisions.
- [RESEARCH.md](RESEARCH.md): source register and evidence-driven technology decisions.
- [AGENTS.md](AGENTS.md): mandatory session workflow for humans and coding agents.
- [logs/](logs/): append-only, detailed session records.
- [URP integration evidence](Documentation~/URPIntegration.md) and [validation protocol](Documentation~/ValidationProtocol.md).
- [Developer tools](Tools~/README.md): offline reference tests and read-only installed-source audit.
- [Spatial diagnostics](Documentation~/SpatialDiagnostics.md): coverage kernels, clipmap logic and validation.
- [Live scene registry](Documentation~/LiveSceneRegistry.md): mesh/material/light metadata, dirty bounds and diagnostics.
- [Live occupancy](Documentation~/LiveOccupancy.md): indexed scene-to-voxel path, validity and validation.

## Supported target

Unity 6000.6.2f1 / URP 17.6.0; Deferred+ primary, Deferred compatibility to be validated. Windows DX12 is the primary development backend, Vulkan a portable secondary target. Native 1920×1080 at 120 FPS on the RTX 3060 Laptop 6 GB is the reference goal, with a lower-quality 60 FPS tier on lower-end hardware. These are targets, not achieved benchmarks.

## Migration from the previous implementation

Before updating to this planning release, remove the old BURP-E renderer features from your URP renderer asset and old BurpeWorldScene components from your scenes. Preserve any scene files you need with source control. The old scripts and shaders no longer exist on main, so retained references can appear as missing scripts. Do not delete OpenPBR materials or Unity's native probes.

The entire prior implementation is available at [legacy/0.4.1-pre-spatial-reset](https://github.com/ByKush24/BURP-E/tree/legacy/0.4.1-pre-spatial-reset). Existing earlier archives are unchanged. Git history is preserved; the reset is a normal descendant commit.

## License

Apache-2.0. ByKush24.
