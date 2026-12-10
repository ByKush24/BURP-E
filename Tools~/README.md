# Developer tools

These tools are outside the Unity player/runtime. Node 18+:

- `node Tools~/reference/spatial-reference.mjs`: mathematical correctness reference.
- `node Tools~/reference/projected-coverage.mjs`: exhaustive small-grid coverage comparisons and candidate count model (not GPU timing).
- `node Tools~/reference/dirty-bricks.mjs`: independent exhaustive dirty-brick overlap checks.
- `node Tools~/reference/live-ring.mjs`: synthetic live occupancy updates versus full rebuild.
- `node Tools~/audit-urp.mjs "D:\\Unity\\Projects\\TestGrnds"`: read-only installed URP source inventory. Supply the actual project path.

Neither requires a bake, performs a lighting change, or substitutes for Unity compilation and GPU measurements.
