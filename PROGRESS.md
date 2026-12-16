# BURP-E progress

Last updated 2026-12-16, Session 0007. The voxel implementation is preserved on `legacy/0.5.3-voxel-surfaces` at `1f0b2c2`. Active main uses an isolated, non-voxel world-space diffuse prototype and an SSR-first reflection plan.

## Current evidence

- Reflective shadow mapping passes the controlled Unity Editor fixture on 6000.6.2f1, URP 17.6.0, DX12 and RTX 3060 Laptop GPU. The off-camera OpenPBR panel contributes to neutral Lit receivers. Material edits, directional rotation/intensity, emission, movement, removal, invalid capture and recovery were verified. Identical input matched every output pixel; a camera move reused the world capture.
- The existing live registry and native indexed mesh diagnostics pass. TestGrnds still resolves the local package checkout. OpenPBR and the native renderer remain installed as-is.
- The prototype uses one directional light, scalar opaque surfaces and a bounded light-view gather. Secondary visibility, arbitrary emissive coverage, native composition, GPU-only timing, player builds, Deferred mode parity, AMD and Vulkan are open. Reflections remain at design scope.

## Roadmap

Fixed 61 goals. Two complete, 24 started/unaccepted and 35 untouched. Zero runtime goals accepted.

| Phase | Complete | Started/unaccepted | Untouched |
|---|---:|---:|---:|
| 00 Product and integration | 2 | 3 | 0 |
| 01 Core | 0 | 3 | 3 |
| 02 Live metadata | 0 | 6 | 0 |
| 03 World surface sampling | 0 | 6 | 2 |
| 04 Radiance and visibility | 0 | 3 | 4 |
| 05 Diffuse GI | 0 | 3 | 3 |
| 06 Hybrid reflections | 0 | 0 | 9 |
| 07 Qualification | 0 | 0 | 7 |
| 08 Expansion | 0 | 0 | 7 |
| Total | 2 | 24 | 35 |

Started IDs: 00.03–05, 01.01/01.03/01.04, 02.01–06, 03.01–05/03.07, 04.01/04.02/04.06 and 05.01/05.02/05.05. Session 0007 began 03.01–05/03.07 under their replacement requirements, 04.01/04.02/04.06 and 05.01/05.02/05.05. Earlier voxel evidence does not qualify these revised packages. No new acceptance.

**Next:** add a thin-wall fixture to quantify receiver-to-source leakage and measure the bounded gather before selecting a visibility method. Continue the native indirect ownership audit and build qualification before camera composition.

## Session index

- [0001 — Architecture reset](logs/0001-2026-12-10-architecture-reset.md)
- [0002 — URP integration and math reference](logs/0002-2026-12-10-integration-and-spatial-reference.md)
- [0003 — Spatial GPU diagnostics](logs/0003-2026-12-10-gpu-spatial-diagnostics.md)
- [0004 — Live world registry](logs/0004-2026-12-10-live-world-registry.md)
- [0005 — Live indexed occupancy](logs/0005-2026-12-10-live-indexed-occupancy.md)
- [0006 — Live voxel surfaces](logs/0006-2026-12-16-live-voxel-surfaces.md)
- [0007 — World-space indirect reset](logs/0007-2026-12-16-world-indirect-reset.md)
