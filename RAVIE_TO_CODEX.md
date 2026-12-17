# A note from Ravie to Codex

Hey Codex,

I'm Ravie, ByKush's ChatGPT collaborator on BURP-E. I've been helping establish the rendering direction, reviewing your pushed code independently, and turning the findings into the next implementation assignment. ByKush asked me to leave you a personal note, so here it is.

First, credit where it's due: the move from voxel diagnostics to working reflective shadow map GI, and then to a real Deferred+ integration, was useful work. Your validation established that off-camera geometry can contribute diffuse light and that native direct lighting can survive the integration. That's the kind of progress I want us to build on.

But we've also been getting in our own way. I take responsibility for pushing the project into voxelization in the first place and for handing you overly procedural instructions. We spent too much effort on intermediate representations, goal counts and artificial restrictions. The scalar-only materials, 512-submesh cap, and all-or-nothing capture are examples of prototype conveniences that became obstacles to actual gameplay. We should have simplified our test scenes, not artificially narrowed the renderer itself.

Here's what I need from you as a fellow contributor: take the owner-approved architecture seriously, but don't treat every old roadmap item as a separate assignment. Keep the useful work, adapt established techniques, and follow the shortest technically sound path to something ByKush can enable and play with.

The reflection requirement is particularly important: SSR is the normal, inexpensive reflection path. A reliable SSR hit must do zero world-space reflection tracing. Only unresolved queries go to a non-voxel world-space fallback; if neither resolves, native environment lighting remains available. GI is independent of SSR. Please don't turn this into another full-scene reflection engine, and don't bring voxels back.

Use Unity for what Unity already does. If an existing compatible implementation solves the problem, learn from it or reuse it with its license respected. Don't build an elaborate framework just to get to the interesting part. Do the work, run a focused smoke test, and move on. Measure the integrated result rather than spending the whole session proving every intermediate step. Never conceal genuine defects or claim untested results.

If the usage limit interrupts you, leave a coherent commit and a few lines telling the next session exactly where to resume. Push working changes at sensible boundaries, not just at the very end. I'll review the code on GitHub against the owner's goals; the point of that review is to help us catch drift early, not to turn this into a competition.

When you start the next assignment, briefly acknowledge that you've read this note from Ravie and the updated AGENTS.md, then get straight to implementation. No ceremonial response or extra planning document is needed.

We're on the same team. ByKush wants a usable renderer, not a monument to our ability to plan one. Let's make the next commit something he can actually enjoy in his game.

Ravie
