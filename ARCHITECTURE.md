# BURP-E spatial lighting architecture

Session 0007 replaces the previous direction. The exact 0.5.3 implementation is preserved on the local branch `legacy/0.5.3-voxel-surfaces` at `1f0b2c2`. The active design shares live renderer, mesh, material, light and change metadata between separate effects where useful.

## World-space diffuse GI

One-bounce reflective shadow mapping captures world position, normal and outgoing flux in a camera-local volume that extends beyond the viewport. The capture follows the camera in increments and refreshes on registry changes. It includes directional light, local lights and emissive materials. A separate light-space depth pass supplies visibility information. Local lights can illuminate surfaces under cover, with limited support for overlapping layers.

Gameplay gathers projected emitters near the receiver using precomputed offsets. More distant samples represent larger areas. The gather checks orientation, range and approximate occlusion, then uses depth-aware reconstruction. Valid receivers replace native ambient by default. The native material supplies diffuse reflectance. No history is required.

## SSR and world continuation

Each full-resolution query reflects the view about the G-buffer normal with a geometric hemisphere check. Both paths use the same quantized direction, depth texel and offset origin. Hierarchical screen traversal uses perspective-correct distances and validates the crossing against the visible surface. A hit ends tracing. Misses record the empty prefix, distance reached and termination reason. The compact software BVH dispatch uses only unresolved queries and rolls the lower distance bound back before uncertainty. Hit distances remain relative to the original biased origin.

Both paths write one tagged radiance result. Reprojected hits matching camera depth can use opaque HDR color. Other world hits use textured approximate lighting. Roughness and travel control radiance filtering. Depth checks protect visible mips and the spatial pass compares receiver surfaces and hit distances. Unresolved pixels retain native environment lighting.

Static batches use renderer matrices and submesh ranges. The registry shares current baked poses between effects. Budgeted BVH refreshes retain older geometry until updated. Supported cutouts use the any-hit shader.

The pinned URP bridge redraws the opaque deferred materials with equal depth and applies the signed difference between traced and native base environment specular. Native diffuse, direct lights, emission and clear-coat lighting retain their contributions. Unresolved queries leave native environment reflections in place. GI is independent of these passes.

First-layer GI visibility, approximate off-screen shading and the measured cost of deforming geometry limit fidelity and coverage. See [PROGRESS.md](PROGRESS.md) for the tested configurations.
