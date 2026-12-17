# Repository operating rules

Applies to all coding agents and contributors.

## Start of each session

1. Read GOALS.md, ROADMAP.md, PROGRESS.md, ARCHITECTURE.md and the latest session log. Inspect current main head and working changes. Never rely on prior conversation alone.
2. Select a bounded set of roadmap IDs; honor dependency gates. Record assumptions and expected evidence. Consult primary sources and exact installed Unity API before implementation when compatibility or algorithms are uncertain.
3. Do not revive legacy rendering code by default. Archive is for historical investigation, not a shortcut to reintroducing rejected behavior.

## During work

- Hard constraints in GOALS.md override convenience. Never introduce temporal reconstruction, mandatory baking, hidden material exclusion, or reliance on upscaling to meet core quality.
- Use meaningful integrated work batches, not repeated slider tweaks. Keep modules testable. Explicitly distinguish candidate, implemented, compiled, validated and benchmarked. No silent unsupported path.
- Prefer a single coherent commit/PR per iteration when feasible; keep shader and C# changes atomic. Preserve metadata and package identity. Verify tree/diff and current head before pushing; never force-push main for ordinary work.
- No arbitrary magic constants pretending to be physically correct. Document sample budgets, numerical tolerances, fallback policy and reference. Review license before copying source.
- If an implementation is rejected, log why, revert/disable the path safely and update progress. Do not layer fixes on a failed design without evidence.

## End of every session (mandatory)

1. Review the working tree and diff for unintended changes.
2. Run relevant compilation and validation.
3. Update PROGRESS.md and the session log.
4. Commit the relevant changes.
5. Push the commit to its GitHub branch and push any new archival branches.
6. Verify the GitHub refs contain the intended commits.

A local commit alone does not complete a session. Never force-push or include credentials or unrelated changes. Report the commit SHA, branch, GitHub commit URL, push and remote verification status, actual validation and remaining limits. If a push fails, report the exact error.

Create ONE new uniquely numbered Markdown log under logs/ named NNNN-YYYY-MM-DD-short-topic.md. Find the next unused number from the existing directory; don't overwrite prior sessions. If several work iterations happen within one session, record each in the same new log and update the progress tracker after each iteration/commit batch. On resuming a later session, create a new log. Read previous log first and summarize relevant handoff in the new one.

Keep the roadmap denominator at 61 unless the owner explicitly approves a scope change. Report complete, started/unaccepted, and untouched counts by phase in PROGRESS.md and in every user-facing session summary; list new IDs and actual acceptance changes. Do not count tests/assertions, files or source commits as completed goals. Runtime completion requires the documented gate.

Update PROGRESS.md every iteration: current phase, IDs/statuses, concise change summary, actual tests/results, blockers, next task, latest session link and cumulative session index. Update ROADMAP or ARCHITECTURE only for explicit scope or design changes, with rationale in the log.

Detailed log format:
- Session ID/date, starting commit, scope and previous-session handoff.
- Goal and selected roadmap IDs.
- Research (URLs, source versions, license/provenance and relevant findings).
- Decisions and alternatives (including assumptions and what was rejected).
- Implementation details (file paths, algorithm, API/resource contracts, changes and reason).
- Validation (commands, expected vs actual results, captures, timings/memory, test environment, failures; distinguish not run).
- Regressions, limitations and open blockers.
- Repository changes/commit references (do not attempt self-referential commit SHA inside the same commit).
- Next exact task and handoff.

A session with no code still gets a log if it advances the project. Do not claim that a file was written, a test ran or a commit landed unless verified. If Unity execution is unavailable, say so and provide exact next validation. Logs are append-only; corrections go in the next log, not rewritten history.
