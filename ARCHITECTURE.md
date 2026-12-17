# BURP-E spatial lighting architecture

Session 0007 replaces the previous direction. The exact 0.5.3 implementation is preserved on the local branch `legacy/0.5.3-voxel-surfaces` at `1f0b2c2`. The active design shares live renderer, mesh, material, light and change metadata between separate effects where useful.

## World-space diffuse GI

The current candidate is one-bounce reflective shadow mapping. Rasterize the loaded scene from a directional light, keeping the nearest surface's world position, normal and outgoing flux. A small fixed sample map acts as a set of virtual diffuse emitters. Gather from it at world-space receiver positions using surface orientations, distance and receiver diffuse reflectance. The light view includes geometry outside the inspection camera. Scene or light changes replace the capture. Camera movement changes only the receiver pass. No previous image is sampled.

Gameplay capture collects opaque Lit and OpenPBR from loaded scenes in a camera-local volume. The directional RSM also samples realtime point/spot irradiance and emission on captured surfaces. Its auxiliary light-space depth map rejects some receiver-to-source paths. Depth-aware reconstruction filters the receiver texture before adding dynamic bounce to native ambient or explicitly replacing diffuse GI. Native material shading on receivers is unchanged.

## SSR-first hybrid reflections

A current-frame screen trace reads the opaque HDR color, depth and GBuffer normal. It clips and marches in projected space, refines crossings and rejects inconsistent depth, facing and ray separation. It records screen hits, eligible misses and ineligible pixels separately.

The optional software pass returns immediately for any pixel that SSR resolved. Other eligible rays traverse Unity's Unified Ray Tracing compute BVH over actual scene triangles. Off-screen hit radiance uses interpolated hit normals and UVs, texture tints, emission and approximate lighting. Nothing reads from the resolved camera color during tracing.

The pinned URP bridge redraws the opaque deferred materials with equal depth and applies the signed difference between traced and native base environment specular. Native diffuse, direct lights, emission and clear-coat lighting retain their contributions. Unresolved queries leave native environment reflections in place. GI is independent of these passes.

First-layer GI visibility, coarse world-hit shading and omitted deformed/cutout reflection geometry limit fidelity. See [PROGRESS.md](PROGRESS.md) for the tested configurations.
