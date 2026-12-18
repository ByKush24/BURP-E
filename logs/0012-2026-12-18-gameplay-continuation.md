# 0012 - Gameplay continuation and diffuse bounce

Replaced roughness-directed rays with full-resolution mirror SSR and conservative distance-bounded BVH continuation. Fixed static batch transforms and submesh ranges, skinned scale, first-person material registration, signed HDR environment replacement and mixed-light collection. Limited the diffuse gather to weighted offsets near each receiver.

## FPS_PhysicalReactions Play Mode

Unity 6000.6.2f1, URP 17.6 Deferred+, DX12, RTX 3060 Laptop. Native 1920x1080, 64 screen steps, skinned refresh budget two submeshes, balanced GI with ambient replacement. C# and shaders loaded without errors. Compute import reports integer division and modulus warnings.

- A route readback gave 80,583 SSR, 181,133 rigid and 49,847 skinned hits. 241,885 eligible pixels used native fallback. The registry contained 54 mesh instances including 18/18 skins.
- Inspected the gold ball at roughness 0.025 and 0.57 and the pickup from two angles. The highlight broadened. No second medkit was apparent in these views. Off-screen lighting can still be dark and grazing silhouettes show artifacts.
- The initial gameplay capture had zero flux. The final indirect buffer had 70,474 nonzero samples out of 480x270. Under temporary cover, changing a local light from red to green moved mean indirect RGB from (0.00937, 0.00179, 0.00132) to (0.00452, 0.00588, 0.00132). Reducing GI intensity to 0.00001 with the green lamp nearly zeroed the buffer and changed visible shading. Bright outdoor bounce is subtle. Off-screen-only contribution was not isolated.
- Mean GPU markers over 40 Editor frames totaled 5.76 ms. GI took 1.00 ms including 0.87 ms gather. Reflection preparation and HDR copy took 0.19 ms, SSR 0.86, world 3.29 (including 1.17 build and 2.07 compact traversal), spatial 0.12 and resolve 0.31. This is a marker sum, without a whole-frame A/B measurement.

The 2.5 ms target remains open. Profile the world pass first, preserving coverage. Check pose latency, multilayer occlusion and illumination across the screen edge. Deferred, Vulkan and standalone remain untested. Temporary camera, lamp and pickup changes were Play Mode only.
