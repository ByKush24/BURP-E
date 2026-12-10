# Research and decision register

Initial sources reviewed for proposal. A reference is not proof of performance in this package. Revisit full papers/API source before implementing; record specific version and license if copying code.

## Platform / engine

- Unity 6000.6 URP compatibility: https://docs.unity.com/en-us/engine/6000.6/manual/render-pipelines/universal-render-pipeline/requirements
- DX12: https://docs.unity.com/en-us/engine/6000.6/manual/platform-specific/cross-platform-features/graphics-apis/using-dx11gl3features
- Vulkan: https://docs.unity.com/en-us/engine/6000.6/manual/platform-specific/cross-platform-features/graphics-apis/vulkan
- DXC: https://docs.unity.com/en-us/engine/6000.6/manual/materials-and-shaders/shaders/shader-troubleshooting/shader-reducing/shader-dxc-compiler
- GPU Resident Drawer: https://docs.unity.com/en-us/engine/6000.6/manual/analysis/graphics-performance-profiling/in-urp/reduce-draw-calls-urp/reduce-rendering-work-on-cpu/gpu-resident-drawer
- RenderGraph: https://docs.unity.com/en-us/engine/6000.6/manual/render-pipelines/universal-render-pipeline/customizing-urp/render-graph
- Deferred pass order: https://docs.unity.com/en-us/engine/6000.6/manual/render-pipelines/universal-render-pipeline/introduction/urp-concepts/rendering-paths/deferred-rendering-path/render-passes-deferred
- Unity Graphics Kernel announcement: https://discussions.unity.com/t/introducing-the-unity-graphics-kernel/1741739

Finding: both APIs support URP and compute-driven paths; Unity's documented Windows Vulkan limitations for async compute and hardware RT favor DX12 as reference. Newer kernel developments may change this but are not assumed in 6000.6.2f1. Vulkan is portable baseline compatibility, not mandatory native RT. DXC portability and actual driver behavior require qualification. Inspect installed URP sources rather than extrapolating from staging/master.

## World-space lighting

- Crassin et al., Interactive Indirect Illumination Using Voxel Cone Tracing (2011): https://research.nvidia.com/publication/2011-09_interactive-indirect-illumination-using-voxel-cone-tracing
- CRYENGINE SVOGI documentation: https://www.cryengine.com/docs/static/engines/cryengine-5/categories/23756816/pages/25535599

Finding: spatially prefiltered scene radiance can approximate diffuse and glossy transport; real game implementation precedent exists. Coarse voxels lose thin features and mirror detail; cost and dynamic geometry support vary by implementation. We propose runtime cascaded volumes, directional opacity and bounded work, not a literal port. Research alternatives (sparse bricks, 3D Radiance Cascades, surface caches) only if benchmark or quality gates reject baseline. No temporal convergence requirement.

## Reflection / visibility candidates

- McGuire and Mara, Efficient GPU Screen-Space Ray Tracing (2014): https://jcgt.org/published/0003/04/04/
- Intel XeGTAO repository: https://github.com/GameTechDev/XeGTAO (MIT according to repository; verify exact LICENSE before reuse).

Finding: deterministic perspective-correct screen traversal is a candidate for visible sharp detail; use world-space fallback and validate projection and hits. XeGTAO has a spatial filter but optionally leverages TAA; only spatial mode is eligible and must be independently evaluated for noise. Neither source constitutes an implemented or validated BURP-E feature.

## Decisions

| ID | Decision | Status |
|---|---|---|
| ADR-001 | DX12 primary, portable compute baseline, Vulkan qualification, optional RT | Adopted baseline |
| ADR-002 | No mandatory bake or temporal reconstruction; optional upscalers external | Adopted hard contract |
| ADR-003 | Cascaded spatial voxel radiance primary, deterministic hybrid specular secondary | Selected direction; validate via G03–G06 |
| ADR-004 | No old renderer implementation on active branch; archive exact prior head | Adopted |
| ADR-005 | Exact URP indirect ownership before visible composition | Pending 00.03 |
| ADR-006 | Voxelization, storage, material registry and shadow visibility method | Pending 00.05 / 02–04 |
| ADR-007 | 120 FPS reference budget and lower tier quality | Goal, not measurement |

No external source code was copied in this session. Paper/engine documentation used for design inspiration only. Maintain this register with specific source revisions and license checks as implementation progresses.
