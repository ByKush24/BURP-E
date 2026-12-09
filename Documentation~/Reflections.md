# SSR prototype

Add Burpe Reflections Feature to Universal Renderer Data. Assign Runtime/Shaders/BurpeReflections.shader to its Reflection Shader field. Render Graph must be enabled. Start with a flat opaque floor and nearby opaque objects, and enable Debug Hits to see white successful ray hits. Disable Debug Hits to see the provisional Fresnel-weighted composite. Remove or disable the feature to compare.

This is an experimental screen-space ray marcher, not hybrid reflections yet. No material roughness or metalness masking, temporal filtering, hierarchical depth, world-space fallback, transparent reflections or replacement of URP environment specular. The composite is diagnostic and can affect matte surfaces; do not ship it as physically based lighting. Full resolution, linear stepping, no performance claims. XR, MSAA, dynamic resolution, camera stacks and Unity compilation are unverified. Test on a non-XR perspective base camera with MSAA disabled first.
