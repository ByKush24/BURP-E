# BURP-E
ByKush's Universal Render Pipeline Extension - modular real-time rendering for Unity URP.

## 0.3.0 integration preview
Target: Unity 6000.6 / URP 17.6, Deferred / Deferred+. Install via https://github.com/ByKush24/BURP-E.git.

### Hybrid specular
The renderer feature integrates multiple GGX visible-normal reflection directions with correlated Smith masking and Schlick Fresnel. Each direction resolves a screen-space hit, optional analytic box hit, or the existing environment contribution. Misses remain in the sample denominator. Environment Relative Resolve subtracts a captured reference from resolved directions to reduce double counting; the selected camera-local probe or sky is an approximation of URP's per-object/clustered probe lighting, not an exact separately stored specular buffer. Disable the option to compare additive behavior.

Start with Rays Per Pixel = 4, Steps = 24. Increase to 8 or 16 for quality comparisons. Debug Reflection Source encodes capture/reference coverage in red, screen hits in green and analytic world hits in blue. Material Debug includes Roughness, Roughness Bands and Reflection Correction.

### World-space captured radiance and diffuse irradiance
Use Tools > BURP-E > Create Realtime Radiance Volume (or an existing active reflection probe with a populated texture). Place and size it around the test area and camera. The feature selects a containing probe by importance and distance, or uses Unity's sky reflection if none exists. Reflection probe capture includes off-screen rendered geometry and texture lighting; box projection approximates parallax. The local diffuse mode cosine-integrates the capture minus the sky reference and applies the result to diffuse material response. Enable Local Diffuse Irradiance and use Debug Irradiance to isolate its positive component. It is optional because existing baked GI or APV may already include local bounce.

This is probe-based scene radiance, not a mesh BVH, and does not solve multi-bounce GI or per-pixel probe blending. Manual world proxies remain available for analytical intersections. Full-resolution multi-ray integration has not been benchmarked or compiled in Unity by the authoring agent; no temporal reprojection yet.

## Credit
ByKush24. Apache-2.0.
