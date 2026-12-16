# BURP-E spatial lighting architecture

Session 0007 replaces the previous direction. The exact 0.5.3 implementation is preserved on the local branch `legacy/0.5.3-voxel-surfaces` at `1f0b2c2`. The active design shares live renderer, mesh, material, light and change metadata between separate effects where useful.

## World-space diffuse GI

The current candidate is one-bounce reflective shadow mapping. Rasterize the loaded scene from a directional light, keeping the nearest surface's world position, normal and outgoing flux. A small fixed sample map acts as a set of virtual diffuse emitters. Gather from it at world-space receiver positions using surface orientations, distance and receiver diffuse reflectance. The light view includes geometry outside the inspection camera. Scene or light changes replace the capture. Camera movement changes only the receiver pass. No previous image is sampled.

The prototype publishes only an isolated linear HDR indirect image. It handles scalar opaque Lit/OpenPBR, one real-time directional light and emission on surfaces captured in that light view. It uses the nearest geometry to establish light-to-source visibility. Source-to-receiver visibility, occluded emissive discovery, multiple lights and production-scale sampling remain gates. Keep this implementation bounded until a measured fixture demonstrates which improvement it needs.

## SSR-first hybrid reflections

1. Build a conservative current-frame depth hierarchy and select a current-frame radiance source that cannot feed itself.
2. Trace SSR first. Accept reliable hits using thickness, depth, facing, bounds and refinement checks. A resolved hit performs zero world traces.
3. Mark misses and unreliable hits as unresolved. Compact them for indirect dispatch where the measured cost warrants it. An initial bounded implementation may early-out on resolved queries.
4. Trace only unresolved rays against a world-space backend. Evaluate a software triangle BVH first for sharp fallback. Runtime probes or another world radiance approximation can cover broader lobes if qualified. Hardware tracing remains optional.
5. Resolve exactly one radiance source per query. Match SSR and fallback in linear HDR and apply the same roughness, Fresnel, occlusion and environment policy once. If neither tracer hits, use the qualified native environment. Screen-edge confidence determines eligibility for fallback, with stable thresholds and spatial reconstruction to avoid seams.

World diffuse GI continues independently when reflection work is disabled. Fallback shares scene metadata and suitable radiance inputs, and can use a separate acceleration structure.

## URP ownership and scheduling

Deferred+ is the primary target, with Deferred qualified separately. Validate DX12 first and Vulkan/AMD independently. Stock Lit and OpenPBR remain native. Installed URP GBuffer already contains emission and native indirect, and the native irradiance and reflection handles are internal. Camera-color addition would duplicate native lighting. A version-pinned material-time provider, or another explicit and owner-approved seam that preserves native direct and emission, must be validated before composition. See [URP integration evidence](Documentation~/URPIntegration.md).

Prototype render targets and command buffers are caller-owned. No renderer feature is installed. For production, profile light-space updates and receiver gather separately, schedule explicit RenderGraph dependencies, qualify memory and failure behavior, and use spatial reconstruction only where needed. The reference target remains native 1080p, 120 FPS and a provisional 2.5 ms incremental budget.
