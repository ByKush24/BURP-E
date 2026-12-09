using UnityEngine;

namespace ByKush.BURPE
{
    // Explicit serialized layout: all GPU buffer elements are float4, stride 16.
    // Nodes: 3 vectors; triangles: 8 vectors; materials: 12 vectors.
    public sealed class BurpeWorldAsset : ScriptableObject
    {
        public const int LayoutVersion = 2;
        public const int NodeStride = 3, TriangleStride = 8, MaterialStride = 12;
        [SerializeField] private int layout = LayoutVersion;
        [SerializeField] private Vector4[] nodes;
        [SerializeField] private Vector4[] triangles;
        [SerializeField] private Vector4[] materials;
        [SerializeField] private Texture2DArray maps;
        [SerializeField] private string report;
        public Vector4[] Nodes => nodes;
        public Vector4[] Triangles => triangles;
        public Vector4[] Materials => materials;
        public Texture2DArray Maps => maps;
        public string Report => report;
        public int TriangleCount => triangles == null ? 0 : triangles.Length / TriangleStride;
        public bool Valid => layout == LayoutVersion && nodes != null && nodes.Length >= NodeStride &&
            nodes.Length % NodeStride == 0 && triangles != null && TriangleCount > 0 &&
            triangles.Length % TriangleStride == 0 && materials != null && materials.Length >= MaterialStride &&
            materials.Length % MaterialStride == 0 && maps != null;
        public void Initialize(Vector4[] n, Vector4[] t, Vector4[] m, Texture2DArray tex, string summary)
        {
            layout = LayoutVersion; nodes = n; triangles = t; materials = m; maps = tex; report = summary;
        }
    }
}
