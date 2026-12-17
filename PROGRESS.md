# BURP-E progress

Deferred+ gameplay now runs textured RSM GI, current-frame SSR and software triangle fallback on the same renderer. The [setup steps](README.md#enable-burp-e) apply to the regular gameplay camera.

- GI captures opaque Lit and OpenPBR across loaded scenes, adds sampled realtime directional/point/spot bounce and emission, and preserves native ambient by default. Unsupported contributors are skipped individually. Secondary visibility and depth-aware reconstruction remain bounded.
- Reflections use current-frame opaque HDR color, depth and material normals. SSR hits skip Unity's software BVH entirely. Software hits use geometry UVs and approximate lighting. Native URP shades the final specular difference and owns the environment on misses.
- Unity 6000.6.2f1 / URP 17.6.0, DX12, RTX 3060 Laptop. The isolated RSM regression passed. The textured TestGrnds FPS_PhysicalReactions scene rendered in Play Mode with all three paths, an enabled/disabled comparison and a route capture.
- Native 1080p Editor GPU markers totaled about 5.56 ms on the sampled gameplay frames. The software fallback was 2.94 ms and the diffuse gather 1.89 ms. Tracked GI textures used 3.72 MiB. The 2.5 ms target remains open.
- First-layer GI leakage, skinned/terrain capture, world cutout intersections and accurate rough off-screen lighting remain open. Standalone, Deferred (non-plus), AMD and Vulkan are unqualified.

Next, measure standalone A/B and improve visibility/roughness where gameplay captures show errors. See [Session 0010](logs/0010-2026-12-17-gameplay-rendering.md) and [historical sessions](logs/).
