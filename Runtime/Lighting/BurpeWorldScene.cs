using System.Collections.Generic;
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
        [SerializeField, HideInInspector] private MeshRenderer[] sourceRenderers;
        [SerializeField, HideInInspector] private Matrix4x4[] bakedMatrices;
        public BurpeWorldAsset BakedScene => bakedScene;
        public LayerMask BakeLayers => bakeLayers;
        public int MapResolution => Mathf.ClosestPowerOfTwo(mapResolution);
        public int TriangleBudget => triangleBudget;
        public bool IncludeNonStaticRenderers => includeNonStaticRenderers;
        internal GraphicsBuffer Nodes { get; private set; }
        internal GraphicsBuffer Triangles { get; private set; }
        internal GraphicsBuffer Materials { get; private set; }
        internal int Revision { get; private set; }
        private BurpeWorldAsset uploaded;
        private Vector4[] currentNodes,currentTriangles;
        private List<int>[] ownedTriangles;
        private Matrix4x4[] lastMatrices;
        private bool[] lastActive;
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

        public void SetBakedScene(BurpeWorldAsset value,MeshRenderer[] sources,Matrix4x4[] matrices)
        {
            bakedScene=value;sourceRenderers=sources;bakedMatrices=matrices;
            Release();Revision++;
        }

        internal bool EnsureBuffers()
        {
            if (!isActiveAndEnabled || bakedScene == null || !bakedScene.Valid ||
                sourceRenderers==null||bakedMatrices==null||sourceRenderers.Length!=bakedMatrices.Length) return false;
            try
            {
                if(uploaded!=bakedScene||Nodes==null||Triangles==null||Materials==null)
                {
                    Release();
                    currentNodes=(Vector4[])bakedScene.Nodes.Clone();
                    currentTriangles=(Vector4[])bakedScene.Triangles.Clone();
                    ownedTriangles=new List<int>[sourceRenderers.Length];
                    lastMatrices=(Matrix4x4[])bakedMatrices.Clone();
                    lastActive=new bool[sourceRenderers.Length];
                    for(int i=0;i<sourceRenderers.Length;i++){ownedTriangles[i]=new List<int>();lastActive[i]=true;}
                    for(int i=0;i<currentTriangles.Length;i+=BurpeWorldAsset.TriangleStride)
                    {
                        int owner=(int)currentTriangles[i+1].w;
                        if(owner<0||owner>=ownedTriangles.Length)throw new System.InvalidOperationException("Invalid triangle owner; rebake the world.");
                        ownedTriangles[owner].Add(i);
                    }
                    Nodes=Upload(currentNodes);Triangles=Upload(currentTriangles);Materials=Upload(bakedScene.Materials);
                    uploaded=bakedScene;Revision++;
                }
                RefitChangedRenderers();
                return true;
            }
            catch (System.Exception e)
            {
                Release();
                Debug.LogError("BURP-E world upload/refit failed: " + e.Message, this);
                return false;
            }
        }
        private static Vector3 XYZ(Vector4 v)=>new Vector3(v.x,v.y,v.z);
        private static Vector4 WithXYZ(Vector4 v,Vector3 p)=>new Vector4(p.x,p.y,p.z,v.w);
        private void RefitChangedRenderers()
        {
            bool changed=false;
            for(int owner=0;owner<sourceRenderers.Length;owner++)
            {
                var renderer=sourceRenderers[owner];
                bool active=renderer!=null&&renderer.enabled&&renderer.gameObject.activeInHierarchy&&
                    !renderer.forceRenderingOff&&renderer.shadowCastingMode!=ShadowCastingMode.ShadowsOnly;
                Matrix4x4 matrix=active?renderer.localToWorldMatrix:lastMatrices[owner];
                if(active==lastActive[owner]&&(!active||matrix==lastMatrices[owner]))continue;
                lastActive[owner]=active;lastMatrices[owner]=matrix;changed=true;
                Matrix4x4 delta=matrix*bakedMatrices[owner].inverse;
                Matrix4x4 normal=delta.inverse.transpose;
                foreach(int i in ownedTriangles[owner])
                {
                    var flag=currentTriangles[i+7];flag.w=active?1:0;currentTriangles[i+7]=flag;
                    if(!active)continue;
                    for(int k=0;k<3;k++)
                    {
                        var src=bakedScene.Triangles[i+k];
                        currentTriangles[i+k]=WithXYZ(src,delta.MultiplyPoint3x4(XYZ(src)));
                        src=bakedScene.Triangles[i+3+k];
                        currentTriangles[i+3+k]=WithXYZ(src,normal.MultiplyVector(XYZ(src)).normalized);
                    }
                }
            }
            if(!changed)return;
            // Preorder nodes are refitted in reverse order. Children always precede parents here.
            for(int node=currentNodes.Length/3-1;node>=0;node--)
            {
                int i=node*3,count=(int)currentNodes[i+2].x;
                Vector3 lo=Vector3.one*1e20f,hi=-lo;
                if(count>0)
                {
                    int first=(int)currentNodes[i].w;
                    for(int j=first;j<first+count;j++)
                    {
                        int k=j*8;if(currentTriangles[k+7].w<.5f)continue;
                        for(int v=0;v<3;v++)
                        {var p=XYZ(currentTriangles[k+v]);lo=Vector3.Min(lo,p);hi=Vector3.Max(hi,p);}
                    }
                    if(lo.x<=hi.x){lo-=Vector3.one*.0001f;hi+=Vector3.one*.0001f;}
                }
                else
                {
                    int left=i+3,right=(int)currentNodes[left+1].w*3;
                    lo=Vector3.Min(XYZ(currentNodes[left]),XYZ(currentNodes[right]));
                    hi=Vector3.Max(XYZ(currentNodes[left+1]),XYZ(currentNodes[right+1]));
                }
                currentNodes[i]=WithXYZ(currentNodes[i],lo);
                currentNodes[i+1]=WithXYZ(currentNodes[i+1],hi);
            }
            Triangles.SetData(currentTriangles);
            Nodes.SetData(currentNodes);
            Revision++;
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
            currentNodes=currentTriangles=null;ownedTriangles=null;lastMatrices=null;lastActive=null;
        }
    }
}
