// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ByKush.BURPE.Editor
{
    public static class BurpeSceneDiagnostics
    {
        private static void Require(bool condition,string message)
        {if(!condition)throw new InvalidOperationException("BURP-E fixture: "+message);}
        private static Mesh MakeMesh(IndexFormat format)
        {
            var mesh=new Mesh{name="BURP-E indexed fixture",indexFormat=format};
            mesh.vertices=new[]{new Vector3(99,99,99),new Vector3(-1,0,0),new Vector3(1,0,0),
                new Vector3(-1,1,0),new Vector3(1,1,0)};
            mesh.SetIndices(new[]{0,1,2,2,1,3},MeshTopology.Triangles,0,true,1);
            mesh.RecalculateBounds();return mesh;
        }
        [MenuItem("Tools/BURP-E/Diagnostics/Run Live Registry Validation")]
        public static void RunRegistry()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Run the editor fixture outside Play Mode.");
            var previous=SceneManager.GetActiveScene();
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
            Mesh mesh=null;Material material=null;
            try
            {
                SceneManager.SetActiveScene(scene);
                var lit=Shader.Find("Universal Render Pipeline/Lit");Require(lit!=null,"URP Lit missing");
                mesh=MakeMesh(IndexFormat.UInt16);material=new Material(lit);
                MeshRenderer Make(string name,Vector3 position)
                {
                    var go=new GameObject(name);go.transform.position=position;
                    go.AddComponent<MeshFilter>().sharedMesh=mesh;
                    var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=material;return r;
                }
                var a=Make("BURP-E fixture A",new Vector3(0,0,0));
                var b=Make("BURP-E fixture B",new Vector3(100,0,0));
                var light=new GameObject("BURP-E fixture light").AddComponent<Light>();
                light.type=LightType.Point;light.range=5;
                var registry=new BurpeSceneRegistry();registry.Refresh();
                Require(registry.Geometries.TryGetValue(a,out var ga),"missing A");
                Require(registry.Geometries.TryGetValue(b,out var gb),"missing offscreen B");
                Require(ga.State==BurpeSceneRegistry.GeometryState.MeshCandidate,"unexpected geometry state "+ga.State);
                Require(ReferenceEquals(ga.Layout,gb.Layout),"mesh layout not deduplicated");
                Require(ReferenceEquals(ga.Materials[0],gb.Materials[0]),"material not deduplicated");
                ulong aid=ga.Id,bid=gb.Id,lid=registry.Lights[light].Id;
                var old=a.bounds;registry.Refresh();
                Require(!Has(registry,aid)&&!Has(registry,bid)&&!Has(registry,lid),"unchanged objects marked dirty");
                a.transform.position=new Vector3(-12,3,4);a.transform.localScale=new Vector3(-2,1,3);
                registry.Refresh();
                Require(registry.Geometries[a].Id==aid,"move changed ID");
                var move=Find(registry,aid,BurpeSceneRegistry.ChangeKind.Changed);
                Require(move.OldBounds.HasValue&&move.NewBounds.HasValue&&move.OldBounds.Value.Equals(old)&&
                    move.NewBounds.Value.Equals(a.bounds),"old/new bounds lost");
                material.SetFloat("_Smoothness",.123f);registry.Refresh();
                Require(Has(registry,aid)&&Has(registry,bid),"shared material edit not propagated");
                registry.NotifyMeshChanged(mesh);registry.Refresh();
                Require(Has(registry,aid)&&Has(registry,bid),"explicit mesh change not propagated");
                light.intensity=2.123f;registry.Refresh();Find(registry,lid,BurpeSceneRegistry.ChangeKind.Changed);
                light.type=LightType.Directional;registry.Refresh();
                Require(Find(registry,lid,BurpeSceneRegistry.ChangeKind.Changed).Global,"directional invalidation not global");
                b.enabled=false;registry.Refresh();Find(registry,bid,BurpeSceneRegistry.ChangeKind.Removed);
                Require(!registry.Geometries.ContainsKey(b),"disabled geometry retained");
                b.enabled=true;registry.Refresh();ulong newBid=registry.Geometries[b].Id;
                Require(newBid!=bid,"removed ID reused");Find(registry,newBid,BurpeSceneRegistry.ChangeKind.Added);
                UnityEngine.Object.DestroyImmediate(b.gameObject);registry.Refresh();
                Find(registry,newBid,BurpeSceneRegistry.ChangeKind.Removed);
                var c=Make("BURP-E fixture spawned",new Vector3(3,3,3));registry.Refresh();
                Find(registry,registry.Geometries[c].Id,BurpeSceneRegistry.ChangeKind.Added);
                ValidateDirtyBricks();
                Debug.Log("BURP-E live registry diagnostic PASS: dedup, offscreen discovery, stable IDs, transforms, shared material edit, mesh notification, light revisions, disable/enable, removal, spawn, dirty bricks.");
            }
            finally
            {
                if(previous.IsValid()&&previous.isLoaded)SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene,true);
                if(mesh)UnityEngine.Object.DestroyImmediate(mesh);
                if(material)UnityEngine.Object.DestroyImmediate(material);
            }
        }
        private static bool Has(BurpeSceneRegistry r,ulong id)
        {foreach(var c in r.Changes)if(c.Id==id)return true;return false;}
        private static BurpeSceneRegistry.DirtyChange Find(BurpeSceneRegistry r,ulong id,BurpeSceneRegistry.ChangeKind kind)
        {foreach(var c in r.Changes)if(c.Id==id&&c.Kind==kind)return c;throw new InvalidOperationException($"Missing {kind} for {id}");}
        private static void ValidateDirtyBricks()
        {
            var volume=BurpeClipmap.Bounds(new Vector3Int(-8,-8,-8),16);
            var dirty=new BurpeDirtyRegions(16,4);var output=new List<BurpeCellRegion>();
            dirty.Mark(new BurpeCellRegion(new Vector3Int(-7,-7,-7),new Vector3Int(-5,-5,-5)),volume,true);
            dirty.Mark(new BurpeCellRegion(new Vector3Int(-7,-7,-7),new Vector3Int(-5,-5,-5)),volume,true);
            dirty.Collect(volume,true,output);Require(output.Count==1,"overlap duplicate brick");
            var change=new BurpeSceneRegistry.DirtyChange(1,BurpeSceneRegistry.ChangeKind.Changed,false,false,
                new Bounds(new Vector3(-6,-6,-6),Vector3.one),new Bounds(new Vector3(6,6,6),Vector3.one));
            dirty.Clear();dirty.Apply(new[]{change},1,volume);
            dirty.Collect(volume,true,output);Require(output.Count==2,"old/new dirty brick mismatch");
            dirty.Collect(volume,false,output);Require(output.Count==64,"conservative radiance invalidation mismatch");
            dirty.Clear();dirty.MarkAll(false);dirty.Collect(volume,true,output);Require(output.Count==0,"light cleared geometry");
        }
        [MenuItem("Tools/BURP-E/Diagnostics/Run Indexed GPU Mesh Validation")]
        public static void RunIndexedGpu()
        {
            if(!BurpeCapabilities.CanRunCoverageDiagnostic(out string reason))throw new InvalidOperationException(reason);
            var shader=AssetDatabase.LoadAssetAtPath<ComputeShader>("Packages/com.bykush.burpe/Runtime/Shaders/BurpeIndexedMeshDiagnostic.compute");
            Require(shader!=null,"indexed shader missing");
            int kernel=shader.FindKernel("ReadIndexedPositions");
            int checks=0;
            foreach(IndexFormat format in new[]{IndexFormat.UInt16,IndexFormat.UInt32})
            {
                var mesh=MakeMesh(format);
                try
                {
                    var layout=new BurpeMeshLayout(mesh);Require(layout.SupportsSubmesh(0),"fixture layout rejected");
                    var sub=layout.Submeshes[0];
                    using var raw=layout.AcquireRaw(true);
                    using var output=new GraphicsBuffer(GraphicsBuffer.Target.Structured,sub.indexCount,16);
                    Matrix4x4 transform=Matrix4x4.TRS(new Vector3(-4,7,2),Quaternion.Euler(20,45,10),new Vector3(-2,3,.5f));
                    shader.SetBuffer(kernel,"_BurpeVertexBytes",raw.Vertices);shader.SetBuffer(kernel,"_BurpeIndexBytes",raw.Indices);
                    shader.SetBuffer(kernel,"_BurpePositions",output);
                    shader.SetInt("_BurpeIndexStart",sub.indexStart);shader.SetInt("_BurpeIndexCount",sub.indexCount);
                    shader.SetInt("_BurpeIndexStride",format==IndexFormat.UInt16?2:4);
                    shader.SetInt("_BurpeBaseVertex",sub.baseVertex);shader.SetInt("_BurpeVertexCount",layout.VertexCount);
                    shader.SetInt("_BurpePositionStride",layout.PositionStride);shader.SetInt("_BurpePositionOffset",layout.PositionOffset);
                    shader.SetMatrix("_BurpeLocalToWorld",transform);
                    shader.Dispatch(kernel,(sub.indexCount+63)/64,1,1);
                    var actual=new Vector4[sub.indexCount];output.GetData(actual);
                    var indices=mesh.GetIndices(0,true);var vertices=mesh.vertices;
                    for(int i=0;i<actual.Length;i++)
                    {
                        Vector3 expected=transform.MultiplyPoint3x4(vertices[indices[i]]);
                        Require(actual[i].w==1&&((Vector3)actual[i]-expected).sqrMagnitude<1e-8f,$"{format} index {i}: expected {expected}, got {actual[i]}");
                        checks++;
                    }
                }
                finally{UnityEngine.Object.DestroyImmediate(mesh);}
            }
            Debug.Log($"BURP-E indexed mesh diagnostic PASS: {checks} transformed vertices, UInt16 and UInt32 with base vertex offset.");
        }
    }
}
