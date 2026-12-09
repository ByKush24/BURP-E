using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;

namespace ByKush.BURPE
{
    // Frame-local handles: never cache across cameras or frames.
    public sealed class BurpeFrameResources : ContextItem
    {
        public TextureHandle Color;
        public TextureHandle Depth;
        public int CameraId;
        public int Width;
        public int Height;

        public override void Reset()
        {
            Color = default;
            Depth = default;
            CameraId = Width = Height = 0;
        }
    }
}
