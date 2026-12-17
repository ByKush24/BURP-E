# BURP-E

**ByKush's Universal Render Pipeline Extension**

A modular, real-time desktop rendering extension for Unity URP, built around spatial light transport, predictable GPU cost and clear images in fast motion.

## Enable diffuse GI

1. Open the project once with Unity 6000.6.2f1 and stock URP 17.6.0. Close Unity and run `node Tools~/install-urp-gi-bridge.mjs "<Unity-project-directory>"` from the BURP-E checkout. The installer embeds that exact URP version with a two-file diffuse lighting bridge.
2. Reopen Unity. Add **BURP-E Diffuse GI** to a Deferred+ renderer asset and assign `BurpeWorldIndirect.shader` from the BURP-E package.
3. Set **Enable Gi**, **Quality**, **Intensity**, **Bounce Distance**, and **Geometry Layers** in the renderer feature Inspector. Disable the feature or set intensity to zero to restore native diffuse lighting.

**Tools → BURP-E → Diagnostics → Create or Open GI Test Scene** creates a dedicated renderer and fixture for evaluation. **Run Integrated GI Validation** compares rendered HDR pixels. In Play Mode, **Profile GI Test Scene** measures GPU pass time and texture memory.

The current RSM uses one directional light and scalar opaque Lit/OpenPBR geometry in the camera's scene and selected layers. Secondary visibility traces against a light-space depth map; occluders hidden behind another surface in that view can leak. Unsupported scenes fall back to URP.

## Project documents

- [GOALS.md](GOALS.md): binding product requirements and non-goals.
- [ROADMAP.md](ROADMAP.md): implementation work packages, dependencies and acceptance gates.
- [PROGRESS.md](PROGRESS.md): concise, cumulative project status and the next work package.
- [ARCHITECTURE.md](ARCHITECTURE.md): rendering proposal, resource contracts and open decisions.
- [RESEARCH.md](RESEARCH.md): source register and evidence-driven technology decisions.
- [AGENTS.md](AGENTS.md): mandatory session workflow for humans and coding agents.
- [logs/](logs/): append-only, detailed session records.
- [URP integration evidence](Documentation~/URPIntegration.md) and [validation protocol](Documentation~/ValidationProtocol.md).
- [Developer tools](Tools~/README.md) and [live scene registry](Documentation~/LiveSceneRegistry.md).
- [Session 0008](logs/0008-2026-12-17-rsm-urp-gi.md) records integration, validation and profiling.

## Supported target

Unity 6000.6.2f1 / URP 17.6.0; Deferred+ primary, Deferred compatibility to be validated. Windows DX12 is the primary development backend, Vulkan a portable secondary target. Native 1920×1080 at 120 FPS on the RTX 3060 Laptop 6 GB is the reference goal, with a lower-quality 60 FPS tier on lower-end hardware. These are targets, not achieved benchmarks.

## Migration from the previous implementation

Before updating to this planning release, remove the old BURP-E renderer features from your URP renderer asset and old BurpeWorldScene components from your scenes. Preserve any scene files you need with source control. The old scripts and shaders no longer exist on main, so retained references can appear as missing scripts. Do not delete OpenPBR materials or Unity's native probes.

The retired voxel implementation is preserved at `1f0b2c2` on `legacy/0.5.3-voxel-surfaces`. The earlier archive remains [legacy/0.4.1-pre-spatial-reset](https://github.com/ByKush24/BURP-E/tree/legacy/0.4.1-pre-spatial-reset).

## License

Apache-2.0. ByKush24.
