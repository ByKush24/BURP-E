using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;

namespace ByKush.BURPE
{
    // Frame-local handles: never cache across cameras or frames.
    public sealed class BurpeFrameResources : ContextItem
    {
        public TextureHandle Color;
        public TextureHandle Depth;
        public UnityEngine.Camera Camera;
        public int Width;
        public int Height;

        public override void Reset()
        {
            Color = default;
            Depth = default;
            Camera = null;
            Width = Height = 0;
        }
    }
}
