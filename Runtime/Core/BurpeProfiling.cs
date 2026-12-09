using UnityEngine.Rendering;

namespace ByKush.BURPE
{
    public static class BurpeProfiling
    {
        public static readonly ProfilingSampler Reflections = new ProfilingSampler("BURP-E Reflections");
        public static readonly ProfilingSampler GlobalIllumination = new ProfilingSampler("BURP-E GI");
        public static readonly ProfilingSampler AmbientOcclusion = new ProfilingSampler("BURP-E AO");
        public static readonly ProfilingSampler Volumetrics = new ProfilingSampler("BURP-E Volumetrics");
    }
}
