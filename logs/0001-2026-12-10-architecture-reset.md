# Session 0001 — architecture reset

Date: 2026-12-10
Starting main: d7de3f184ab900fc35e607074f15ef815c11c50a (v0.4.1 + rejection notes)
Scope: 00.01, 00.02; preliminary platform research for 00.03/00.05.

## Handoff and reason for reset

Prior experiments delivered SSR-only additive passes, analytical world boxes, camera-local cubemap correction, stochastic multi-ray blur and then editor-baked triangle BVH tracing with full-resolution hit shading. User reported repeated reflected silhouettes, noise, unacceptable performance and ordinary URP materials missing reflection. The 0.4 workflow required a scene geometry bake and did not satisfy runtime authoring. These are rejected designs, not a foundation to patch again.

Owner agreed to a world-space-first, spatial voxel-cone architecture targeting visually convincing rather than physically exact light transport, native 1080p 120 FPS on RTX 3060 Laptop 6 GB, lower-quality 60 FPS tier, no mandatory temporal reconstruction/TAA and no required baking. Optional DLSS or other upscaling can remain an external output choice. OpenPBR remains independent and working; no edits requested there.

## Research and graphics API decision

Checked Unity 6000.6 URP requirements, DX12/Vulkan graphics support, DXC documentation, GPU Resident Drawer, RenderGraph and deferred pass documentation. Unity documents Windows Vulkan limitations for async compute and hardware RT; its newer Graphics Kernel announcement is promising but does not establish support in this exact installed version. Choose DX12 primary, portable HLSL compute core and Vulkan qualification later. Both NVIDIA and AMD remain target vendors; hardware RT optional. No project settings changed, no comparative benchmark claimed.

Reviewed primary VCT research and CryEngine SVOGI documentation for spatial GI precedent, plus XeGTAO spatial filter behavior. VCT is a candidate that can be deterministic without history, not a guarantee of no light leaks or perfect offscreen mirrors. SSR is later refinement; use geometry-aware spatial reconstruction. Exact source/links and adoption decisions in RESEARCH.md.

## Repository actions

1. Inspected current main ref and full recursive tree. Prior head contained runtime core, reflection shader, world tracing, geometry bake/refit, editor tools, metadata, and old docs.
2. Created legacy/0.4.1-pre-spatial-reset at exact prior head and independently read back the branch SHA. Earlier archive and rebuild branches left unchanged.
3. Prepared a fresh Git tree retaining existing LICENSE and package/README/changelog metadata; remove prior Runtime, Editor and Documentation~ implementation and notes from active main. The legacy branch and history retain them. No force-push, no history deletion.
4. New package version 0.5.0 identifies the planning reset (no runtime implementation). Same package name, author, dependency and engine target. No OpenPBR changes.
5. Added GOALS.md, ARCHITECTURE.md, ROADMAP.md, PROGRESS.md, RESEARCH.md, AGENTS.md, updated README/CHANGELOG and this log. Roadmap specifies task IDs, gates, evidence protocol and status vocabulary. PROGRESS records general status; logs preserve detailed session handoffs.
6. Chosen reset form is a normal descendant commit with a clean tree and guarded main ref update. Final branch/tree verification is performed outside this document; the commit cannot contain its own SHA.

## Validation and evidence

- GitHub legacy ref confirmed: d7de3f184ab900fc35e607074f15ef815c11c50a.
- No new shaders, renderer features, geometry bakers or compute dispatches authored. No Unity compile, image, GPU timing or performance benchmark performed.
- Source tree intended to contain planning documents and package metadata only. Existing projects must remove old BURP-E feature references/components before importing to prevent missing scripts. No scene changes performed by this session.

## Decisions and blockers

- 2.50 ms incremental GPU budget, 192 MiB balanced world memory target, initial 3 × 64^3 clipmaps are provisional choices, not results. Measure and revise with owner visibility.
- Exact native indirect composition seam, material contract, runtime change tracking, voxel reduction and visibility methods unresolved. Do not implement guessed API calls.
- No installed Unity source or GPU runner accessible in this session; exact compile/benchmark requires project-side evidence. DX12 vs Vulkan speed cannot be concluded from docs.
- No full production lighting pipeline yet. Reset is intentionally inert.

## Next session

Start 00.03: inspect exact installed URP files (GBufferInput/Output, BRDF, GlobalIllumination, UniversalRenderer RenderGraph, relevant shadow/probe paths), identify safe native indirect ownership, and log findings. Establish baseline protocol/fixtures and license checks next. Then proceed to Phase 01 only after G00. Never resume the old SSR path.

Update PROGRESS.md and create the next sequential log when work resumes.
