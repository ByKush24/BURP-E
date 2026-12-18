# BURP-E

**ByKush's Universal Render Pipeline Extension**

A modular, real-time desktop rendering extension for Unity URP, built around spatial light transport, predictable GPU cost and clear images in fast motion.

## Enable BURP-E

1. Open the project once with Unity 6000.6.2f1 and URP 17.6.0. Close Unity and run `node Tools~/install-urp-gi-bridge.mjs "<Unity-project-directory>"` from the BURP-E checkout. This installs or upgrades the pinned URP bridge.
2. Add **BURP-E Diffuse GI** and **BURP-E Reflections** to your Deferred+ renderer. Assign `BurpeWorldIndirect.shader` to GI. Assign `BurpeReflections.shader` and the **ComputeShader** sub-asset of `BurpeWorldTrace.urtshader` to reflections.
3. Choose the renderer on the gameplay camera. Both features have independent controls for intensity and distance. GI also controls quality, the local light budget and whether native ambient stays in place. Reflections control screen steps, trace resolution, maximum roughness, world distance and software BVH coverage. New features use full-resolution mirror rays and replace native ambient on valid GI receivers. Check existing serialized settings after upgrading. Skinned triangle and submesh budgets spread changed-pose rebuilds over frames. Registered meshes retain the previous pose until refreshed.
4. For standalone software BVH tracing, add `INCLUDE_UNIFIED_RAYTRACING_COMPUTE_BACKEND` to the target's Unity scripting defines.

**Show Reflection Routes** displays green for SSR, orange for rigid world hits, magenta for skinned world hits and blue for unresolved queries. Black pixels are ineligible.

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
- [Progress and validation](PROGRESS.md).

## Supported target

Unity 6000.6.2f1 / URP 17.6.0; Deferred+ primary, Deferred compatibility to be validated. Windows DX12 is the primary development backend, Vulkan a portable secondary target. Native 1920×1080 at 120 FPS on the RTX 3060 Laptop 6 GB is the reference goal, with a lower-quality 60 FPS tier on lower-end hardware. These are targets, not achieved benchmarks.

## Migration from the previous implementation

Before updating from the retired voxel release, remove the old BURP-E renderer features from your URP renderer asset and old BurpeWorldScene components from your scenes. Preserve any scene files you need with source control. The old scripts and shaders no longer exist on main, so retained references can appear as missing scripts. Do not delete OpenPBR materials or Unity's native probes.

The retired voxel implementation is preserved at `1f0b2c2` on `legacy/0.5.3-voxel-surfaces`. The earlier archive remains [legacy/0.4.1-pre-spatial-reset](https://github.com/ByKush24/BURP-E/tree/legacy/0.4.1-pre-spatial-reset).

## License

Apache-2.0. ByKush24.
