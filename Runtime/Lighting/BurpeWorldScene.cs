using UnityEngine;
using UnityEngine.Rendering;

namespace ByKush.BURPE
{
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class BurpeWorldScene : MonoBehaviour
    {
        [SerializeField] private BurpeWorldAsset bakedScene;
        [SerializeField] private LayerMask bakeLayers = ~0;
        [SerializeField, Range(64,512)] private int mapResolution = 256;
        [SerializeField, Min(1000)] private int triangleBudget = 250000;
        [SerializeField] private bool includeNonStaticRenderers = true;
        public BurpeWorldAsset BakedScene => bakedScene;
        public LayerMask BakeLayers => bakeLayers;
        public int MapResolution => Mathf.ClosestPowerOfTwo(mapResolution);
        public int TriangleBudget => triangleBudget;
        public bool IncludeNonStaticRenderers => includeNonStaticRenderers;
        internal GraphicsBuffer Nodes { get; private set; }
        internal GraphicsBuffer Triangles { get; private set; }
        internal GraphicsBuffer Materials { get; private set; }
        private BurpeWorldAsset uploaded;
        public static BurpeWorldScene Active { get; private set; }

        private void OnEnable()
        {
            if (Active != null && Active != this)
                Debug.LogWarning("BURP-E supports one active baked world per loaded scene set. Disable the other BurpeWorldScene.", this);
            else Active = this;
        }

        private void OnDisable()
        {
            if (Active == this) Active = null;
            Release();
        }
        private void OnDestroy() { Release(); }

        public void SetBakedScene(BurpeWorldAsset value)
        {
            bakedScene = value;
            Release();
        }

        internal bool EnsureBuffers()
        {
            if (!isActiveAndEnabled || bakedScene == null || !bakedScene.Valid) return false;
            if (uploaded == bakedScene && Nodes != null && Triangles != null && Materials != null) return true;
            Release();
            try
            {
                Nodes = Upload(bakedScene.Nodes);
                Triangles = Upload(bakedScene.Triangles);
                Materials = Upload(bakedScene.Materials);
                uploaded = bakedScene;
                return true;
            }
            catch (System.Exception e)
            {
                Release();
                Debug.LogError("BURP-E world upload failed: " + e.Message, this);
                return false;
            }
        }

        private static GraphicsBuffer Upload(Vector4[] values)
        {
            var buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, values.Length, 16);
            try { buffer.SetData(values); return buffer; }
            catch { buffer.Dispose(); throw; }
        }

        private void Release()
        {
            Nodes?.Dispose(); Triangles?.Dispose(); Materials?.Dispose();
            Nodes = null; Triangles = null; Materials = null; uploaded = null;
        }
    }
}
