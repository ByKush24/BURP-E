# Core integration (experimental)

Add BURP-E using its Git URL in Unity Package Manager. Open the Universal Renderer Data asset, choose Add Renderer Feature, then Burpe Renderer Feature. Keep Render Graph enabled. The feature records frame-local color/depth handles after opaque rendering for base Game cameras and optionally Scene View. Overlay, preview and reflection cameras are excluded. No GPU work or texture allocations are issued by the feature itself.

Consumers must execute after the core, declare their resource access to Render Graph, and check handle validity. Active color/depth are not guaranteed sampleable (backbuffer, MSAA and depth attachment restrictions); consumers must request appropriate inputs or copies. Never retain TextureHandle across frames. Persistent history ownership and invalidation are not implemented yet.

Validation: import in Unity 6000.6 with URP 17.6; check compilation, add feature, inspect Game and Scene views, verify no added GPU passes in Render Graph Viewer. Test camera stacks. This package has not been compiled in Unity by the authoring environment.
