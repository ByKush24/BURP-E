using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace ByKush.BURPE
{
    public static class BurpeWorldBaker
    {
        private sealed class Triangle
        {
            public Vector3 A,B,C,NA,NB,NC;
            public Vector2 UA,UB,UC;
            public int Material,Owner;
            public Vector3 Min => Vector3.Min(A,Vector3.Min(B,C));
            public Vector3 Max => Vector3.Max(A,Vector3.Max(B,C));
            public Vector3 Center => (A+B+C)/3;
        }
        private sealed class Node
        {
            public Vector3 Min,Max;
            public int First,Count,Escape;
        }
        private static Vector4 V(Vector3 v,float w=0) => new Vector4(v.x,v.y,v.z,w);
        private static float F(Material m,string p,float fallback=0) => m.HasProperty(p)?m.GetFloat(p):fallback;
        private static Vector4 C(Material m,string p,Color fallback)
        {
            Color c=m.HasProperty(p)?m.GetColor(p):fallback;
            // Material.GetColor exposes the stored color value; no second gamma decode.
            return new Vector4(c.r,c.g,c.b,c.a);
        }
        private static string Prop(Material m,params string[] names)
        {
            foreach(var n in names) if(m.HasProperty(n)) return n;
            return null;
        }
        private static Vector4 ST(Material m,string p)
        {
            if(p==null) return new Vector4(1,1,0,0);
            Vector2 s=m.GetTextureScale(p),o=m.GetTextureOffset(p);
            return new Vector4(s.x,s.y,o.x,o.y);
        }
        private static bool HasMap(Material m,string p)
        {
            if(p==null) return false;
            var t=m.GetTexture(p);
            return t is Texture2D && !string.IsNullOrEmpty(AssetDatabase.GetAssetPath(t));
        }
        private sealed class MaterialTable
        {
            public readonly List<Vector4> Data=new List<Vector4>();
            public readonly List<Texture> Textures=new List<Texture>();
            private readonly Dictionary<Texture,int> slices=new Dictionary<Texture,int>();
            private readonly Dictionary<Material,int> ids=new Dictionary<Material,int>();
            private int Slice(Material m,string p,bool enabled)
            {
                if(!enabled || !HasMap(m,p)) return -1;
                var tex=m.GetTexture(p);
                if(slices.TryGetValue(tex,out int index)) return index;
                index=Textures.Count; Textures.Add(tex); slices.Add(tex,index); return index;
            }
            public int Get(Material m)
            {
                if(ids.TryGetValue(m,out int index)) return index;
                index=Data.Count/BurpeWorldAsset.MaterialStride;
                ids.Add(m,index);
                bool open=m.shader.name=="ByKush/OpenPBR Realtime";
                bool urp=m.shader.name=="Universal Render Pipeline/Lit" || m.shader.name=="Universal Render Pipeline/Simple Lit";
                bool unlit=m.shader.name=="Universal Render Pipeline/Unlit";
                string bp=Prop(m,"_BaseMap","_MainTex"),mp=Prop(m,"_MetallicGlossMap","_MetallicMap"),rp=Prop(m,"_RoughnessMap"),np=Prop(m,"_BumpMap"),ep=Prop(m,"_EmissionMap");
                bool baseActive=open?F(m,"_BaseActive")>.5f:HasMap(m,bp);
                bool metalActive=open?F(m,"_MetalActive")>.5f:HasMap(m,mp)&&m.IsKeywordEnabled("_METALLICSPECGLOSSMAP");
                bool roughActive=open?F(m,"_RoughActive")>.5f:metalActive;
                bool normalActive=open?F(m,"_NormalActive")>.5f:m.IsKeywordEnabled("_NORMALMAP");
                bool emissionActive=open?F(m,"_EmissionActive")>.5f:m.IsKeywordEnabled("_EMISSION");
                float metallic=F(m,"_Metallic"),rough=open?F(m,"_Roughness",.5f):1-F(m,"_Smoothness",.5f);
                float mc=open?F(m,"_MetalnessChannel"):0,rc=open?F(m,"_RoughnessChannel"):0;
                float ri=open?F(m,"_RoughnessInvert"):0,mi=0,legacy=0;
                bool explicitSpec=urp && F(m,"_WorkflowMode",1)<.5f;
                if(explicitSpec)
                {
                    // RGB specular map is retained in the same slice as the metallic data.
                    mp=Prop(m,"_SpecGlossMap");
                    metalActive=HasMap(m,mp)&&m.IsKeywordEnabled("_METALLICSPECGLOSSMAP");
                    roughActive=metalActive;
                    metallic=0;
                }
                if(open && F(m,"_PackingMode")>.5f)
                {
                    mp=rp="_PackedMap"; mc=F(m,"_PackedMetal",2); rc=F(m,"_PackedRough",1);
                    mi=F(m,"_PackedMetalInvert"); ri=F(m,"_PackedRoughInvert");
                }
                else if(open)
                {
                    float source=F(m,"_RoughnessSource",1);
                    if(source>1.5f){rp=source>2.5f?bp:mp;rc=3;legacy=1;ri=0;}
                }
                else
                {
                    bool baseAlpha=F(m,"_SmoothnessTextureChannel")>.5f;
                    if(baseAlpha){rp=bp;roughActive=HasMap(m,bp);}
                    else rp=mp;
                    rc=3; legacy=1;
                }
                var baseTint=C(m,m.HasProperty("_BaseColor")?"_BaseColor":"_Color",Color.white);
                var emission=C(m,"_EmissionColor",Color.black);
                if(!open&&!m.IsKeywordEnabled("_EMISSION")) emission=Vector4.zero;
                float cutoff=F(m,"_AlphaClip")>.5f||m.IsKeywordEnabled("_ALPHATEST_ON")?F(m,"_Cutoff",.5f):-1;
                float ior=F(m,"_SpecularIOR",1.5f);
                float dielectric=(ior-1)/(ior+1);dielectric*=dielectric;
                Data.Add(baseTint);
                Data.Add(new Vector4(emission.x,emission.y,emission.z,cutoff));
                Data.Add(ST(m,bp)); Data.Add(open?ST(m,mp):ST(m,bp)); Data.Add(open?ST(m,rp):ST(m,bp));
                Data.Add(open?ST(m,np):ST(m,bp)); Data.Add(open?ST(m,ep):ST(m,bp));
                Data.Add(new Vector4(Slice(m,bp,baseActive),Slice(m,mp,metalActive),Slice(m,rp,roughActive),Slice(m,np,normalActive)));
                Data.Add(new Vector4(Slice(m,ep,emissionActive),metallic,rough,F(m,"_BumpScale",1)));
                Data.Add(new Vector4(mc,rc,ri,legacy));
                Data.Add(new Vector4(dielectric,F(m,"_SpecularWeight",1),mi,unlit?1:0));
                var spec=C(m,"_SpecColor",new Color(.04f,.04f,.04f,1));
                Data.Add(new Vector4(spec.x,spec.y,spec.z,explicitSpec?1:0));
                return index;
            }
            public Texture2DArray CreateMaps(int size)
            {
                int count=Mathf.Max(1,Textures.Count);
                if(count>SystemInfo.maxTextureArraySlices) throw new InvalidOperationException("Too many unique textures for this GPU texture-array limit.");
                // GPU conversion happens only during editor bake, never in the frame loop.
                var array=new Texture2DArray(size,size,count,TextureFormat.RGBAHalf,true,true)
                    {name="World Material Maps",wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Trilinear,anisoLevel=1};
                var copy=new Texture2D(size,size,TextureFormat.RGBAHalf,false,true);
                var temp=RenderTexture.GetTemporary(size,size,0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
                var old=RenderTexture.active;
                bool oldSrgb=GL.sRGBWrite;
                try
                {
                    GL.sRGBWrite=false;
                    for(int i=0;i<count;i++)
                    {
                        EditorUtility.DisplayProgressBar("BURP-E world bake","Resampling material maps",.65f+.25f*i/count);
                        Graphics.Blit(Textures.Count==0?Texture2D.whiteTexture:Textures[i],temp);
                        RenderTexture.active=temp;
                        copy.ReadPixels(new Rect(0,0,size,size),0,0,false);
                        array.SetPixelData(copy.GetRawTextureData(),0,i);
                    }
                    array.Apply(true,false);
                    return array;
                }
                catch { UnityEngine.Object.DestroyImmediate(array); throw; }
                finally
                {
                    GL.sRGBWrite=oldSrgb; RenderTexture.active=old;
                    RenderTexture.ReleaseTemporary(temp); UnityEngine.Object.DestroyImmediate(copy);
                }
            }
        }

        [MenuItem("Tools/BURP-E/Create World Lighting Scene")]
        private static void CreateScene()
        {
            var scene=UnityEngine.Object.FindAnyObjectByType<BurpeWorldScene>();
            if(!scene)
            {
                var go=new GameObject("BURP-E World Lighting Scene");
                Undo.RegisterCreatedObjectUndo(go,"Create BURP-E world");
                scene=Undo.AddComponent<BurpeWorldScene>(go);
            }
            Selection.activeGameObject=scene.gameObject;
        }

        [MenuItem("Tools/BURP-E/Bake World Geometry")]
        public static void BakeSelected()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)
            { Debug.LogError("BURP-E: bake in Edit Mode."); return; }
            var scene=Selection.activeGameObject?Selection.activeGameObject.GetComponent<BurpeWorldScene>():null;
            if(!scene) scene=UnityEngine.Object.FindAnyObjectByType<BurpeWorldScene>();
            if(!scene){CreateScene();scene=UnityEngine.Object.FindAnyObjectByType<BurpeWorldScene>();}
            if(!scene)return;
            Bake(scene);
        }
        public static void Bake(BurpeWorldScene scene)
        {
            var triangles=new List<Triangle>();
            var table=new MaterialTable();
            var skipped=new List<string>();
            var sourceRenderers=new List<MeshRenderer>();
            var sourceMatrices=new List<Matrix4x4>();
            int included=0;
            Texture2DArray maps=null; BurpeWorldAsset asset=null; string assetPath=null;
            bool assetCreated=false;
            try
            {
                foreach(var renderer in UnityEngine.Object.FindObjectsByType<MeshRenderer>())
                {
                    if(!renderer.enabled||renderer.forceRenderingOff||renderer.shadowCastingMode==ShadowCastingMode.ShadowsOnly||
                       (scene.BakeLayers.value&(1<<renderer.gameObject.layer))==0||
                       (!scene.IncludeNonStaticRenderers&&!renderer.gameObject.isStatic)||
                       renderer.GetComponentInParent<Camera>()) continue;
                    var filter=renderer.GetComponent<MeshFilter>();
                    if(!filter||!filter.sharedMesh) continue;
                    var mesh=filter.sharedMesh;
                    var vertices=mesh.vertices; var normals=mesh.normals; var uv=mesh.uv;
                    var materials=renderer.sharedMaterials;
                    var transform=renderer.localToWorldMatrix;
                    var normalMatrix=transform.inverse.transpose;
                    bool includedRenderer=false;
                    for(int sub=0;sub<mesh.subMeshCount;sub++)
                    {
                        if(sub>=materials.Length||!materials[sub]||!materials[sub].shader||mesh.GetTopology(sub)!=MeshTopology.Triangles)
                        {skipped.Add(renderer.name+" submesh "+sub+": missing material or non-triangles");continue;}
                        var mat=materials[sub];
                        string sn=mat.shader.name;
                        if(mat.renderQueue>=3000||F(mat,"_Surface")>.5f)
                        {skipped.Add(renderer.name+" submesh "+sub+": transparent");continue;}
                        if(sn!="ByKush/OpenPBR Realtime"&&sn!="Universal Render Pipeline/Lit"&&sn!="Universal Render Pipeline/Simple Lit"&&sn!="Universal Render Pipeline/Unlit")
                        {skipped.Add(renderer.name+" submesh "+sub+": unsupported shader "+sn);continue;}
                        int material=table.Get(mat);
                        var indices=mesh.GetIndices(sub,true);
                        for(int i=0;i+2<indices.Length;i+=3)
                        {
                            int a=indices[i],b=indices[i+1],c=indices[i+2];
                            var p=transform.MultiplyPoint3x4(vertices[a]);var q=transform.MultiplyPoint3x4(vertices[b]);var z=transform.MultiplyPoint3x4(vertices[c]);
                            var cross=Vector3.Cross(q-p,z-p);
                            if(cross.sqrMagnitude<1e-16f) continue;
                            var face=cross.normalized;
                            var tri=new Triangle{A=p,B=q,C=z,Material=material,Owner=sourceRenderers.Count,
                                NA=normals.Length==vertices.Length?normalMatrix.MultiplyVector(normals[a]).normalized:face,
                                NB=normals.Length==vertices.Length?normalMatrix.MultiplyVector(normals[b]).normalized:face,
                                NC=normals.Length==vertices.Length?normalMatrix.MultiplyVector(normals[c]).normalized:face,
                                UA=uv.Length==vertices.Length?uv[a]:Vector2.zero,
                                UB=uv.Length==vertices.Length?uv[b]:Vector2.zero,
                                UC=uv.Length==vertices.Length?uv[c]:Vector2.zero};
                            triangles.Add(tri);
                            if(triangles.Count>scene.TriangleBudget)
                                throw new InvalidOperationException("Triangle budget exceeded. Reduce bake layers or increase budget; no geometry was silently truncated.");
                        }
                        includedRenderer=true;
                    }
                    if(includedRenderer){included++;sourceRenderers.Add(renderer);sourceMatrices.Add(transform);}
                }
                if(triangles.Count==0) throw new InvalidOperationException("No supported opaque mesh triangles found.");
                var sorted=triangles.ToArray();
                var nodes=new List<Node>();
                EditorUtility.DisplayProgressBar("BURP-E world bake","Building triangle BVH",.35f);
                Build(sorted,nodes,0,sorted.Length);
                Validate(sorted,nodes);
                var packedNodes=new List<Vector4>(nodes.Count*3);
                foreach(var n in nodes){packedNodes.Add(V(n.Min,n.First));packedNodes.Add(V(n.Max,n.Escape));packedNodes.Add(new Vector4(n.Count,0,0,0));}
                var packedTriangles=new List<Vector4>(sorted.Length*8);
                foreach(var t in sorted)
                {
                    packedTriangles.Add(V(t.A,t.Material));packedTriangles.Add(V(t.B,t.Owner));packedTriangles.Add(V(t.C));
                    packedTriangles.Add(V(t.NA));packedTriangles.Add(V(t.NB));packedTriangles.Add(V(t.NC));
                    packedTriangles.Add(new Vector4(t.UA.x,t.UA.y,t.UB.x,t.UB.y));
                    packedTriangles.Add(new Vector4(t.UC.x,t.UC.y,0,1));
                }
                maps=table.CreateMaps(scene.MapResolution);
                string report=$"{included} renderers, {sorted.Length} triangles, {nodes.Count} BVH nodes, {table.Data.Count/12} materials, {table.Textures.Count} texture maps. CPU BVH validation passed.\nSkipped submeshes: {skipped.Count}\n"+string.Join("\n",skipped);
                asset=ScriptableObject.CreateInstance<BurpeWorldAsset>();
                asset.Initialize(packedNodes.ToArray(),packedTriangles.ToArray(),table.Data.ToArray(),maps,report);
                assetPath=AssetDatabase.GenerateUniqueAssetPath("Assets/BurpeWorldLighting.asset");
                AssetDatabase.CreateAsset(asset,assetPath);assetCreated=true;
                AssetDatabase.AddObjectToAsset(maps,asset);
                EditorUtility.SetDirty(asset);AssetDatabase.SaveAssets();
                Undo.RecordObject(scene,"Assign BURP-E baked world");scene.SetBakedScene(asset,sourceRenderers.ToArray(),sourceMatrices.ToArray());
                EditorUtility.SetDirty(scene);EditorSceneManager.MarkSceneDirty(scene.gameObject.scene);
                Debug.Log("BURP-E world bake: "+report,scene);
            }
            catch(Exception e)
            {
                if(assetCreated)AssetDatabase.DeleteAsset(assetPath);
                else {if(asset)UnityEngine.Object.DestroyImmediate(asset);if(maps)UnityEngine.Object.DestroyImmediate(maps);}
                Debug.LogException(e);
            }
            finally {EditorUtility.ClearProgressBar();}
        }
        private static void Build(Triangle[] t,List<Node> nodes,int first,int count)
        {
            Vector3 lo=t[first].Min,hi=t[first].Max,cl=t[first].Center,ch=cl;
            for(int i=first+1;i<first+count;i++)
            {lo=Vector3.Min(lo,t[i].Min);hi=Vector3.Max(hi,t[i].Max);cl=Vector3.Min(cl,t[i].Center);ch=Vector3.Max(ch,t[i].Center);}
            var node=new Node{Min=lo-Vector3.one*.0001f,Max=hi+Vector3.one*.0001f,First=first,Count=count};
            nodes.Add(node);
            if(count>4)
            {
                var extent=ch-cl;int axis=extent.x>=extent.y&&extent.x>=extent.z?0:extent.y>=extent.z?1:2;
                Array.Sort(t,first,count,Comparer<Triangle>.Create((a,b)=>a.Center[axis].CompareTo(b.Center[axis])));
                node.First=-1;node.Count=0;
                int left=count/2;
                Build(t,nodes,first,left);Build(t,nodes,first+left,count-left);
            }
            node.Escape=nodes.Count;
        }
        private static bool Box(Node n,Vector3 p,Vector3 d,float max)
        {
            float lo=0,hi=max;
            for(int k=0;k<3;k++)
            {
                if(Mathf.Abs(d[k])<1e-8f){if(p[k]<n.Min[k]||p[k]>n.Max[k])return false;continue;}
                float a=(n.Min[k]-p[k])/d[k],b=(n.Max[k]-p[k])/d[k];
                lo=Mathf.Max(lo,Mathf.Min(a,b));hi=Mathf.Min(hi,Mathf.Max(a,b));if(hi<lo)return false;
            }
            return true;
        }
        private static float Intersect(Triangle t,Vector3 p,Vector3 d,float best)
        {
            var e1=t.B-t.A;var e2=t.C-t.A;var h=Vector3.Cross(d,e2);
            float det=Vector3.Dot(e1,h);if(Mathf.Abs(det)<1e-8f)return best;
            float inv=1/det;var s=p-t.A;float u=Vector3.Dot(s,h)*inv;if(u<0||u>1)return best;
            var q=Vector3.Cross(s,e1);float v=Vector3.Dot(d,q)*inv;if(v<0||u+v>1)return best;
            float dist=Vector3.Dot(e2,q)*inv;return dist>.0001f&&dist<best?dist:best;
        }
        private static void Validate(Triangle[] t,List<Node> nodes)
        {
            if(nodes[0].Escape!=nodes.Count)throw new Exception("Invalid BVH root escape.");
            foreach(var n in nodes)
                if(n.Count>0&&(n.First<0||n.First+n.Count>t.Length))throw new Exception("Invalid BVH leaf range.");
            var random=new System.Random(28471);
            var root=nodes[0];var center=(root.Min+root.Max)*.5f;
            float radius=Mathf.Max(1,(root.Max-root.Min).magnitude);
            for(int test=0;test<64;test++)
            {
                Vector3 direction=new Vector3((float)random.NextDouble()*2-1,(float)random.NextDouble()*2-1,(float)random.NextDouble()*2-1).normalized;
                if(direction.sqrMagnitude<.1f)continue;
                Vector3 p=center+direction*radius;Vector3 target=t[random.Next(t.Length)].Center;
                Vector3 d=(target-p).normalized;
                float reference=radius*4,actual=reference;
                foreach(var tri in t)reference=Intersect(tri,p,d,reference);
                int i=0;
                while(i<nodes.Count)
                {
                    var n=nodes[i];if(n.Escape<=i||n.Escape>nodes.Count)throw new Exception("Invalid BVH escape.");
                    if(!Box(n,p,d,actual)){i=n.Escape;continue;}
                    if(n.Count==0){i++;continue;}
                    for(int j=n.First;j<n.First+n.Count;j++)actual=Intersect(t[j],p,d,actual);
                    i=n.Escape;
                }
                if(Mathf.Abs(actual-reference)>Mathf.Max(.0001f,reference*.00001f))throw new Exception("BVH differs from brute-force nearest hit.");
            }
        }
    }

    [CustomEditor(typeof(BurpeWorldScene))]
    internal sealed class BurpeWorldSceneInspector:UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var scene=(BurpeWorldScene)target;
            if(scene.BakedScene)EditorGUILayout.HelpBox(scene.BakedScene.Report,MessageType.Info);
            EditorGUILayout.HelpBox("Rigid renderer transforms and visibility refit automatically. Rebake mesh/material changes or new renderers. Exclude first-person-only layers.",MessageType.Info);
            using(new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                if(GUILayout.Button("Bake World Geometry"))BurpeWorldBaker.Bake(scene);
        }
    }
}
