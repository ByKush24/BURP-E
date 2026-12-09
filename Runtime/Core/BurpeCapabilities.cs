using UnityEngine;
using UnityEngine.Rendering;

namespace ByKush.BURPE
{
    public readonly struct BurpeCapabilities
    {
        public readonly GraphicsDeviceType Device;
        public readonly bool Compute;
        public readonly bool RayTracing;
        public readonly int ShaderLevel;

        private BurpeCapabilities(GraphicsDeviceType device, bool compute, bool rayTracing, int shaderLevel)
        {
            Device = device;
            Compute = compute;
            RayTracing = rayTracing;
            ShaderLevel = shaderLevel;
        }

        public static BurpeCapabilities Query() => new BurpeCapabilities(
            SystemInfo.graphicsDeviceType, SystemInfo.supportsComputeShaders,
            SystemInfo.supportsRayTracing, SystemInfo.graphicsShaderLevel);
    }
}
