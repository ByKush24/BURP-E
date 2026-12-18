# BURP-E progress

Deferred+ runs textured RSM GI and SSR-first hybrid reflections in TestGrnds. The reflection update adds roughness-directed rays, hierarchical screen traversal, mip-filtered radiance and surface-aware spatial reconstruction. Compact BVH queries include budgeted skinned meshes and support lit cutouts.

- Unity 6000.6.2f1 / URP 17.6.0, DX12, RTX 3060 Laptop. C# and shaders compiled. The isolated RSM regression and FPS_PhysicalReactions Play Mode smoke ran. The gold sphere broadened between roughness 0.025 and 0.570. At default budgets, the route capture included SSR, rigid world and 79,245 skinned-hit display pixels.
- At native 1080p, measured GPU passes averaged 3.54 ms total. SSR took 0.15 ms and the world pass 2.26 ms, including 1.39 ms for BVH builds. These are Editor GPU markers. The provisional 2.5 ms target remains open.
- Off-screen hit lighting is approximate. Fine detail on rough curved surfaces can still show sampling noise. Skin rebuild budgets limit coverage. Deployment and non-reference backends remain unqualified.

See [Session 0011](logs/0011-2026-12-17-reflection-roughness.md) for measurements and [README](README.md#enable-burp-e) for setup.
Session 0012 checkpoint. Full-resolution mirror SSR and conservative BVH continuation are wired. TestGrnds imported the 128x1 kernel. Next verify gameplay routes, GI replacement and GPU cost.
Session 0012 gameplay checkpoint. Corrected static batch ranges, 100x skin scale, mixed light and signed resolve. FPS_PhysicalReactions 1080p readback now has 123079 lit GI samples. Next address the unsupported FPS arms and traversal cost.
FPS gameplay follow-up. Autodesk and first-person graphs now register (18/18 skins). Tested guarded radiance mips, roof and local lamp. Next improve near-field GI sampling and measure again.
