# BURP-E development roadmap

Corrected in Session 0007. Existing IDs and the 61-goal denominator are retained. Retired work at those IDs is historical evidence only. Track execution and qualification in [PROGRESS.md](PROGRESS.md). Authored, compiled, validated and benchmarked are separate states.

## Phase 00 — product, evidence and integration

| ID | Work | Acceptance |
|---|---|---|
| 00.01 | Preserve retired implementations | Exact prior heads retained on legacy branches; package identity and license preserved |
| 00.02 | Correct product contract and roadmap | Requirements, chosen candidate, source evidence and append-only logs agree |
| 00.03 | Qualify installed URP ownership | Verify GBuffer and current-frame buffer availability, flags, variant stripping and a native indirect replacement seam |
| 00.04 | Baseline protocol | Reproducible native 1080p capture, exact scene/settings, motion routes, GPU timing and image criteria |
| 00.05 | Candidate and license audit | Compare 3D support, history, scene updates, costs and licensing; record imported code notices |

## Phase 01 — core and measurement

| ID | Work | Acceptance |
|---|---|---|
| 01.01 | Package assemblies and metadata | Fresh install and player compilation in the target Unity version |
| 01.02 | Renderer integration lifecycle | Scoped cameras, RenderGraph and disabled parity in Deferred+ and Deferred |
| 01.03 | Capability reporting | GPU formats, platform constraints and safe fallback reported |
| 01.04 | Resource ownership | Validated allocation, release, resizing and exception/domain-reload behavior |
| 01.05 | Profiling and fixtures | GPU markers, A/B timings, memory export and reproducible fixtures |
| 01.06 | Receiver material data | Verify stock Lit/OpenPBR normal, BRDF data and flags at the selected seam |

## Phase 02 — live world metadata

| ID | Work | Acceptance |
|---|---|---|
| 02.01 | Scene registration | Stable live identity, offscreen discovery, spawn/removal and additive scenes |
| 02.02 | Shared mesh access | Deduplicated indexed geometry across rigid transforms and material slots |
| 02.03 | Material descriptors | Scalar and texture paths with explicit unsupported states and revision tracking |
| 02.04 | Light tracking | Dynamic lights, emissive changes, bounds and correct removal |
| 02.05 | Geometry variants | Qualify or explicitly fall back for skinning, terrain, LOD and overrides |
| 02.06 | Change tracking | Correct old/new bounds, no stale output and measured update costs |

## Phase 03 — world-space surface sampling

| ID | Work | Acceptance |
|---|---|---|
| 03.01 | Select and qualify baseline sampling | Compare RSM, probes and 3D cascades against real scene and hardware evidence |
| 03.02 | Light-space world surface capture | Verify positions, normals and flux, including off-camera surfaces |
| 03.03 | Light-to-source visibility | Nearest samples and valid blockers in light view, with shadow tests |
| 03.04 | Capture validity and fallback | Unsupported or failed work clears diagnostic output and recovers cleanly |
| 03.05 | Dynamic capture updates | Movement, light and material changes rebuild; unchanged world data is reused |
| 03.06 | Coverage for larger scenes and emitters | Qualify capture placement, light coverage and sources missed by one light view |
| 03.07 | Inspect captures | Inspect raw data and an indirect-only view, including invalid-state feedback |
| 03.08 | Sampling budget | Profile update latency, coverage, GPU time and peak memory at representative scale |

## Phase 04 — world radiance and visibility

| ID | Work | Acceptance |
|---|---|---|
| 04.01 | Linear diffuse input contract | Validate base/diffuse tint, emission, normal, precision and texture policies |
| 04.02 | Directional and sky sources | Runtime light direction, intensity and sky coverage with plausible output |
| 04.03 | Local lights | Qualify bounded point/spot sources, masks and changes |
| 04.04 | Secondary visibility | Thin wall, sealed room and moving occluder tests; explicit leakage limits |
| 04.05 | World radiance representation | Profile practical sample/cache placement and broad-lobe filtering without temporal dependency |
| 04.06 | Emission and invalidation | Dynamic/off-camera emitters, masked/occluded cases and correct removal |
| 04.07 | Lighting diagnostics and profiling | Capture raw radiance, visibility and pass-specific timings |

## Phase 05 — diffuse GI and composition

| ID | Work | Acceptance |
|---|---|---|
| 05.01 | One-bounce world transport | Verify receiver orientation, source distance, energy approximation and current-frame independence |
| 05.02 | Isolated diffuse result | Off-camera bounce in a linear HDR diagnostic without camera-color feedback |
| 05.03 | Spatial reconstruction | Profile edge-aware reconstruction without temporal accumulation |
| 05.04 | Native indirect ownership | Replace only authorized indirect terms; verify probes, lightmaps/APV and native direct/emission parity |
| 05.05 | Scene qualification | Indoor/outdoor, moving lights/objects, offscreen emitters, occlusion and motion fixtures |
| 05.06 | GI performance | Standalone A/B GPU timing and memory against the scalable budget |

## Phase 06 — SSR-first hybrid reflections

Qualify current-frame depth and SSR hit acceptance first. Use the measured miss workload to size and choose the world fallback.

| ID | Work | Acceptance |
|---|---|---|
| 06.01 | World fallback backend | Qualify a bounded software scene query for unresolved rays and broad-lobe alternatives |
| 06.02 | BRDF and reflection ownership | Fresnel, perceptual roughness, flags and occlusion applied once for both paths |
| 06.03 | Unresolved query routing | Valid SSR rays generate zero world queries; instrument and compact misses if beneficial |
| 06.04 | Current-frame depth and radiance | Verify depth hierarchy, projection, render scale and feedback-free radiance source |
| 06.05 | SSR tracing | Deterministic Hi-Z/DDA with thickness, depth, facing and edge validation |
| 06.06 | Single reflection resolve | Select one route, preserve brightness and environment fallback at edges |
| 06.07 | Spatial reconstruction | Preserve sharp mirror detail, roughness response and motion clarity |
| 06.08 | Optional precise backend | Qualify optional hardware path independently without changing core requirements |
| 06.09 | Hybrid acceptance | Visible and offscreen targets, occlusion, roughness ramp, screen edges, fast motion and no duplicates |

## Phase 07 — presets and qualification

| ID | Work | Acceptance |
|---|---|---|
| 07.01 | Spatial indirect visibility | Evaluate current-frame AO once at the owned stage |
| 07.02 | Contact refinement | Preserve native shadow ownership and avoid double-darkening |
| 07.03 | Quality presets | Scalable world sample, receiver and tracing budgets with usable fallback |
| 07.04 | Performance | Standalone native 1080p GPU/CPU timing and memory with repeatable A/B runs |
| 07.05 | API/vendor support | NVIDIA DX12 reference; independent AMD and Vulkan qualification |
| 07.06 | Motion clarity | Camera cuts and fast motion remain clear without history or TAA |
| 07.07 | Distribution | Clean install, upgrade, feature disable, builds, documentation and licensing |

## Phase 08 — post-M1

08.01 second bounce; 08.02 volumetric integration; 08.03 soft shadows; 08.04 specialized materials; 08.05 optional external upscalers; 08.06 large-scene streaming and bounded world data; 08.07 wider platforms and stress qualification. Each requires a separate design, reference captures and timing.

## Gates

Use isolated diagnostic outputs until native indirect ownership is qualified. World GI must produce independently verified off-camera transport. Hybrid qualification requires counters proving reliable hits avoid the fallback. Before claiming performance, compare the same standalone scene at native 1080p with a pinned camera path, quality settings, and frame reconstruction disabled. Record GPU pass timings, p95/p99, VRAM and backend/device evidence.
