# BURP-E contributor instructions

Owner-approved workflow revision, 2026-12-17. Applies to all contributors and coding agents. This replaces the previous procedural gates and mandatory 61-goal accounting, not the product requirements.

## Mission and non-negotiable direction

Ship a usable, lightweight Unity URP lighting extension for ordinary gameplay. Read GOALS.md for product requirements and ARCHITECTURE.md for the current design.

- Dynamic, non-voxel world-space diffuse GI, independent of reflections. Preserve the existing RSM implementation where suitable; fix demonstrated limitations rather than reset the architecture.
- SSR is the primary reflection technique. A reliable SSR hit must perform zero world-space reflection traces. Only unresolved queries may use non-voxel world-space tracing. Resolve one coherent specular contribution, with native environment fallback when neither tracing path succeeds.
- No mandatory baking, temporal accumulation, reprojection, TAA, hardware ray tracing, upscaling or frame generation.
- Ordinary textured URP Lit and OpenPBR, dynamic lights and normal Unity scene workflows are baseline requirements. Deferred+ primary, Deferred compatibility; DX12 reference, AMD/NVIDIA and Vulkan portability. Preserve native lighting when disabled or invalid, and avoid double-counting.
- Target native 1080p at 120 FPS on RTX 3060 Laptop 6 GB / i7-11800H, scalable 60 FPS on lower-tier hardware, with a provisional 2.5 ms incremental GPU budget. Targets are not achieved benchmarks.

## Start and resume

Read GOALS.md, ARCHITECTURE.md and PROGRESS.md once as needed; inspect the current branch, working tree and latest relevant session log. Read RAVIE_TO_CODEX.md on the first session after this revision and briefly acknowledge it. On resume, consult the latest commit and concise handoff; do not repeat completed work or discard uncommitted changes.

ROADMAP.md and historical logs provide direction and context, not mandatory session boundaries. Old procedural gates and fixed goal-count reporting are superseded. Follow the owner's current assignment; do not restart the project or revive rejected voxel code.

## Implement continuously

- Prioritize usable gameplay functionality: remove artificial GI prototype restrictions, implement efficient SSR, then selective world-space fallback, and integrate the effects. Continue through related work in one coherent assignment when feasible.
- Reuse Unity's native material, geometry, culling, batching and rendering facilities and compatible established implementations. Check licenses and retain attribution before reusing source.
- Simplify algorithms and implementation, not the supported use case. Avoid arbitrary limits, silent geometry exclusion and whole-scene disablement for an individual unsupported contributor. Retain necessary correctness, capability and resource safeguards; unsupported cases need explicit, safe handling.
- No speculative architectures, redundant reference simulations, extensive research-only sessions, unnecessary frameworks, repeated file reading, verbose progress narration or premature optimization. Investigate specific blockers only as needed.
- Keep shader/C# changes coherent, preserve package identity and metadata, and protect unrelated user changes. Do not modify OpenPBR unnecessarily.
- Compile and run focused smoke tests in TestGrnds using ordinary textured gameplay where available. Verify meaningful visual behavior and measure integrated CPU/GPU overhead where feasible. Reuse existing fixtures; do not build a test framework or benchmark every intermediate pass. Distinguish source implementation, actual execution and measured results. If a blocker remains, report it and continue independent work where possible.

## Checkpoint and finish (mandatory)

Commit and push coherent working changes at meaningful boundaries, particularly before context or usage exhaustion where possible. Preserve enough concise progress notes to resume without repeating work.

Before declaring a session finished:
1. Run relevant compilation and focused gameplay validation; review the diff.
2. Update PROGRESS.md and add one short numbered append-only session log (next unused NNNN-YYYY-MM-DD-topic.md). Record what changed, what actually ran, remaining blockers and the next concrete action. No fixed goal counts, elaborate templates or per-pass bureaucracy.
3. Commit relevant changes and push to the corresponding GitHub branch; push newly created archival branches too.
4. Verify that the remote refs contain the intended commits. A local commit is not completion.

Never force-push, include credentials, overwrite unrelated changes or fabricate results. If push or validation fails, report the actual error. Final report: implemented functionality, actual test results and measured cost if available, remaining limitations, branch, commit SHA, GitHub commit URL and verified push status.

Ravie independently reviews the pushed implementation for the owner. The review is collaborative; the owner's requirements remain authoritative.
