# Product contract

Status: adopted as the reset baseline, 2026-12-10. A change to a hard requirement requires explicit owner approval and a logged design decision.

## Mission

Deliver convincing, dynamic indirect lighting and reflections in a fast-moving desktop game using Unity URP. Approximate the physics where needed, not the clarity of the final image. OpenPBR-Realtime owns material authoring and BRDF response; BURP-E owns scene-light transport and integration. Standard URP Lit must work without converting assets to OpenPBR.

## Hard requirements

- R01 — Real-time world representation built automatically from ordinary Unity scenes at runtime. No required editor scene bake, manually placed proxy geometry, probe volume authoring, or per-object custom script.
- R02 — Current-frame lighting independent of camera history: no TAA, frame-color history, reprojection, temporal denoising, frame-dependent sampling noise, jitter requirement, checkerboard history, or multi-frame Monte Carlo convergence.
- R03 — Persistent scene resources are allowed (geometry, material tables, GPU volumes). Dirty changes must invalidate affected data, not leave ghosts or require a convergence period. World-space caching is not permission for stale visible lighting. Camera cuts and teleports must have a correct fallback or synchronous rebuild; never reuse invalid data.
- R04 — Deferred+ primary; Deferred compatibility is a separate verified mode. Forward-only/transparent receivers are an explicit integration work package, not silently treated as valid deferred pixels.
- R05 — Standard URP Lit metallic and specular workflows and OpenPBR supported. Honor authored roughness, metallic, normal, base color, emission, AO, UV transforms, alpha clipping, shadow/lighting flags. Never infer unsupported data from an incompatible GBuffer. No material changes required to hide renderer bugs.
- R06 — NVIDIA and AMD compute-capable desktop baseline; hardware RT optional, never required for GI or ordinary rough reflections. DX12 reference; Vulkan portable compute path qualified independently. No vendor-exclusive core.
- R07 — Dynamic local and directional lights, indoor/outdoor transitions, moving geometry and emissive surfaces. Static scene acceleration is acceptable only as an automatically updated runtime cache. Spawn, despawn, transforms, material/texture swaps, terrain and skinned geometry need defined behavior and qualification.
- R08 — Geometry and final image render at native resolution for reference tests. Lighting buffers may be reduced resolution with current-frame edge-aware reconstruction. Optional DLSS/FSR/XeSS belong outside the core and are not required to pass any gate; temporal upscaling is a user choice, not a core dependency. No frame generation in performance claims.
- R09 — Respect direct lighting and replace only the indirect contribution owned by BURP-E; no arbitrary additive overlay, duplicate reflections, or global darkening that hides errors. Explicitly handle probes, lightmaps/APV, AO and rendering layers.
- R10 — Free/open-source-compatible distribution. Audit licenses and retain notices; paper descriptions are not permission to copy proprietary source. Keep Unity and OpenPBR versions pinned during validation.
- R11 — Fail safely: unsupported capabilities, invalid resource layouts or unqualified integration leave native URP lighting intact and give actionable diagnostics. Avoid per-frame console spam.
- R12 — No unverified visual or performance claims. Source authored, compiled, functional, visually validated, and benchmarked are distinct states.

## First playable milestone (M1)

Dynamic one-bounce diffuse GI (including emissive and color bleed), directional visibility, broad world-space specular, sharp visible reflections via deterministic SSR, a coherent world fallback, spatial reconstruction, quality presets, and native URP/OpenPBR integration. Stable in a running FPS scene with no TAA.

Accurate arbitrary off-screen mirrors on non-RT hardware are not a baseline guarantee; use a clearly documented stable fallback or qualified software tracing. No duplicate silhouettes or screen-edge disappearance to black. Optional selective hardware triangle tracing is a quality enhancement, not a substitute for world GI.

## Performance targets

- Reference: RTX 3060 Laptop GPU 6 GB, i7-11800H, 64 GB RAM; record power/TGP, thermals, driver and actual engine version.
- 1920×1080, native render scale 1, 120 FPS (8.33 ms frame interval), no upscaling or frame generation. CPU and GPU each need to fit the interval; do not add CPU/GPU timings as though serial.
- Balanced BURP-E incremental GPU budget: 2.50 ms provisional; base scene must fit the remaining 5.83 ms. Lower hardware goal 60 FPS / 16.67 ms with reduced lighting quality. Exact low-tier device TBD; do not claim it was benchmarked.
- Proposed dedicated persistent world-lighting VRAM ceiling 192 MiB balanced, 96 MiB low, 384 MiB high; report actual transient peak separately. These are starting budgets, not allocations or achieved results.
- Frame-time distributions, worst transitions, resource growth, shader variants and CPU cost matter, not just average FPS.
- Optional native 1440p or player-controlled upscaling after baseline is qualified. Do not use output FPS to conceal internal GPU cost.

## Later scope

Additional indirect bounces, refined shadows, AO, volumetrics, water and specialized rendering integration. Build these on reusable infrastructure where appropriate; do not build all simultaneously or treat these as requirements for the first voxel debug milestone.
