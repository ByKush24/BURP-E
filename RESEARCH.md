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


## Session 0002 — pinned integration and conservative coverage

- Unity Graphics source commit 47a1030e170cd7a860256e9cca094c8f99e0279f (URP manifest 17.6.0): https://github.com/Unity-Technologies/Graphics/tree/47a1030e170cd7a860256e9cca094c8f99e0279f . See Documentation~/URPIntegration.md for source paths, lines and native resource/stripping constraints. Source study only, no code copied. Actual installed revision not established.
- Unity 6000.6 deferred passes: https://docs.unity.com/en-us/engine/6000.6/manual/render-pipelines/universal-render-pipeline/introduction/urp-concepts/rendering-paths/deferred-rendering-path/render-passes-deferred
- Crassin and Green, Octree-Based Sparse Voxelization Using the GPU Hardware Rasterizer: https://research.nvidia.com/labs/rtr/publication/crassin2012voxelization/ . Research-only; dominant-axis rasterization candidate.
- Schwarz and Seidel, Fast Parallel Surface and Solid Voxelization on GPUs: https://michael-schwarz.com/research/publ/2010/vox/ . Research-only; compute conservative overlap candidate.
- Akenine-Moller triangle-box overlap references: https://fileadmin.cs.lth.se/cs/Personal/Tomas_Akenine-Moller/code/ . Author lists permissive terms for published code; no code imported or reliance on license wording in this session. Original generic SAT and polygon clipping reference authored instead.
- ADR-005 remains open: native material-time ownership is preferred, minimal pinned source seam candidate requires owner approval and exact installed build test; do not use internal reflection or rely on stripped keywords.
- ADR-006 remains open: compare portable raster and compute voxelization using independent CPU reference; deterministic directional premultiplied mip is a candidate, not a validated GPU path.


## Session 0003

Unity 6000.6 scripting reference: https://docs.unity.cn/6000.6/Documentation/ScriptReference/ComputeShader.Dispatch.html ; https://docs.unity.cn/6000.6/Documentation/ScriptReference/SystemInfo.IsFormatSupported.html ; https://docs.unity.com/en-us/engine/6000.6/script-reference/unityengine/systeminfo . Use GraphicsFormatUsage overload and explicit kernel sizes. Structured uint atomic OR diagnostic and dominant-axis projected enumeration implemented from general geometric principles, no third-party code. ADR-006 still pending GPU timing and precision qualification; see Documentation~/SpatialDiagnostics.md.


## Session 0004

- Unity 6000.6 Mesh.GetVertexBuffer: https://docs.unity.com/en-us/engine/6000.6/script-reference/unityengine/mesh/getvertexbuffer ; Mesh layout and advanced APIs: https://docs.unity.com/en-us/engine/6000.6/script-reference/unityengine/mesh ; MeshData: https://docs.unity.com/en-us/engine/6000.6/script-reference/unityengine/mesh/meshdata . Raw target flags may recreate storage; no private APIs assumed. Direct buffer read diagnostic uses explicit temporary mesh preparation.
- Renderer and shared material APIs: https://docs.unity.com/en-us/engine/6000.6/script-reference/unityengine/renderer ; texture update counter: https://docs.unity.com/en-us/engine/6000.6/script-reference/unityengine/texture/updatecount ; terrain bounds: https://docs.unity.com/en-us/engine/6000.6/script-reference/unityengine/terraindata . Full discovery is a baseline, not a measured production strategy.
- Unity GPU Resident Drawer: https://docs.unity.com/en-us/engine/6000.6/manual/analysis/graphics-performance-profiling/in-urp/reduce-draw-calls-urp/gpu-resident-drawer . Public runtime change notification coverage still unresolved; no reliance on its internal dispatcher.
- OpenPBR source shader and include inspected (blob IDs in registry documentation). Captured descriptors, not copied shading code. ADR-006/D04/D09 remain open. No new external code incorporated.
