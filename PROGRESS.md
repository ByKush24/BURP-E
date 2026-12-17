# BURP-E progress

Last updated 2026-12-17, [Session 0009](logs/0009-2026-12-17-github-sync.md). Deferred+ diffuse GI is available as an opt-in renderer feature in the validated TestGrnds configuration.

## Current evidence

- Unity 6000.6.2f1 / URP 17.6.0 / DX12 / RTX 3060 Laptop. TestGrnds integrated fixture passed off-camera transport, live material/light/geometry changes, 4.5 cm wall visibility, direct parity and native ambient replacement/restore. The isolated RSM regression passed.
- Balanced at native 1920×1080 in Editor Play Mode, median GPU RSM/visibility/moving gather were 0.010/0.001/0.996 ms. Cached gather was 0.966 ms. Unity tracked 8,505,350 bytes for feature textures.
- Scope is one directional light, scalar opaque geometry in one scene and first-layer light-space visibility. Sealed/moving occluders, spatial artifacts in general scenes, lightmaps/APV, Deferred parity, standalone profiling/builds and AMD/Vulkan remain open. SSR-first reflections remain at design scope.

## Roadmap

Fixed 61 goals. Two complete, 33 started/unaccepted and 26 untouched. Zero runtime goals accepted.

| Phase | Complete | Started/unaccepted | Untouched |
|---|---:|---:|---:|
| 00 Product and integration | 2 | 3 | 0 |
| 01 Core | 0 | 6 | 0 |
| 02 Live metadata | 0 | 6 | 0 |
| 03 World surface sampling | 0 | 6 | 2 |
| 04 Radiance and visibility | 0 | 5 | 2 |
| 05 Diffuse GI | 0 | 6 | 0 |
| 06 Hybrid reflections | 0 | 0 | 9 |
| 07 Qualification | 0 | 1 | 6 |
| 08 Expansion | 0 | 0 | 7 |
| Total | 2 | 33 | 26 |

Started IDs: 00.03–05, 01.01–06, 02.01–06, 03.01–05/03.07, 04.01/04.02/04.04/04.06/04.07, 05.01–06 and 07.03.

Session 0008 started 01.02/01.05/01.06, 04.04/04.07, 05.03/05.04/05.06 and 07.03. No acceptance status changed.

**Next:** verify standalone Deferred+ variant retention and A/B GPU time, then run the fixture with moving and enclosed occluders and qualify Deferred separately.

## Session index

- [0001 — Architecture reset](logs/0001-2026-12-10-architecture-reset.md)
- [0002 — URP integration and math reference](logs/0002-2026-12-10-integration-and-spatial-reference.md)
- [0003 — Spatial GPU diagnostics](logs/0003-2026-12-10-gpu-spatial-diagnostics.md)
- [0004 — Live world registry](logs/0004-2026-12-10-live-world-registry.md)
- [0005 — Live indexed occupancy](logs/0005-2026-12-10-live-indexed-occupancy.md)
- [0006 — Live voxel surfaces](logs/0006-2026-12-16-live-voxel-surfaces.md)
- [0007 — World-space indirect reset](logs/0007-2026-12-16-world-indirect-reset.md)
- [0008 — Integrated RSM diffuse GI](logs/0008-2026-12-17-rsm-urp-gi.md)
- [0009 — GitHub synchronization](logs/0009-2026-12-17-github-sync.md)
