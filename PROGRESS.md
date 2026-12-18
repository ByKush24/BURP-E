# BURP-E progress

TestGrnds FPS_PhysicalReactions now runs full-resolution mirror SSR, compacted world continuation and independent world-space diffuse bounce. Valid hits replace native base environment specular. Valid GI receivers replace native ambient by default.

Unity 6000.6.2f1, URP 17.6 Deferred+, DX12, RTX 3060 Laptop at native 1920x1080. The final 40-frame Editor sample averaged 5.76 ms across GPU markers against a provisional 2.5 ms budget. World tracing including builds accounted for 3.29 ms. All 18 skinned instances registered. Mixed sunlight and local lights produced nonzero indirect illumination in gameplay.

Next measure traversal and deforming-mesh rebuilds separately in a moving shot. Check off-screen shading at the viewport boundary and under overlapping roofs. Deferred, Vulkan and standalone player performance remain unverified.

See [Session 0012](logs/0012-2026-12-18-gameplay-continuation.md) for measurements and [README](README.md#enable-burp-e) for setup.
