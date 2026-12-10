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
    public static class BurpeLiveOccupancyDiagnostics
    {
        private static void Require(bool value,string message)
        {if(!value)throw new InvalidOperationException("BURP-E live occupancy: "+message);}
        [MenuItem("Tools/BURP-E/Diagnostics/Run Live GPU Occupancy Validation")]
        public static void Run()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Run outside Play Mode.");
            var previous=SceneManager.GetActiveScene();
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
            Mesh mesh=null;Material material=null;BurpeOccupancyDiagnostic world=null;
            try
            {
                SceneManager.SetActiveScene(scene);
                var lit=Shader.Find("Universal Render Pipeline/Lit");
                Require(lit!=null,"URP Lit unavailable");material=new Material(lit);
                mesh=new Mesh{name="BURP-E live GPU quad",indexFormat=IndexFormat.UInt16};
                mesh.vertices=new[]{new Vector3(99,99,99),new Vector3(-2,-2,0),new Vector3(2,-2,0),new Vector3(-2,2,0),new Vector3(2,2,0)};
                mesh.SetIndices(new[]{0,1,2,2,1,3},MeshTopology.Triangles,0,true,1);mesh.RecalculateBounds();
                var shader=AssetDatabase.LoadAssetAtPath<ComputeShader>("Packages/com.bykush.burpe/Runtime/Shaders/BurpeLiveOccupancy.compute");
                Require(shader!=null,"compute shader missing");
                world=new BurpeOccupancyDiagnostic(shader,16,4,1,scene);
                var renderers=new List<MeshRenderer>();
                MeshRenderer Add(Vector3 p,Vector3 scale)
                {
                    var obj=new GameObject("BURP-E live fixture");obj.transform.position=p;obj.transform.localScale=scale;
                    obj.AddComponent<MeshFilter>().sharedMesh=mesh;var r=obj.AddComponent<MeshRenderer>();r.sharedMaterial=material;
                    renderers.Add(r);return r;
                }
                var a=Add(new Vector3(-3,0,0),Vector3.one);
                var b=Add(new Vector3(2,1,1),new Vector3(-1,2,1));
                var origin=new Vector3Int(-8,-8,-8);
                int checks=0,updates=0;
                void Check(Vector3Int next)
                {
                    Require(world.UpdateForDiagnostic(next,true),world.Failure);
                    var data=world.ReadOccupancy();var triangles=new List<Vector4>();
                    foreach(var renderer in renderers)
                    {
                        if(!renderer||!renderer.enabled||!renderer.gameObject.activeInHierarchy)continue;
                        var matrix=renderer.localToWorldMatrix;var vertices=mesh.vertices;
                        foreach(int index in mesh.GetIndices(0,true))
                        {
                            var p=matrix.MultiplyPoint3x4(vertices[index]);triangles.Add(new Vector4(p.x,p.y,p.z,0));
                        }
                    }
                    BurpeSpatialDiagnostics.Compare(BurpeClipmap.Bounds(next,16),triangles.ToArray(),data,ref checks);updates++;
                }
                Check(origin);Require(world.LastUniqueMeshViews==1,"shared mesh views not deduplicated");
                Check(origin);Require(world.LastDispatches==0&&world.LastDirtyBricks==0,"unchanged world dispatched work");
                a.transform.position=new Vector3(-4,2,-2);Check(origin);
                b.enabled=false;Check(origin);
                b.enabled=true;Check(origin);
                Check(new Vector3Int(-5,-9,-6));
                UnityEngine.Object.DestroyImmediate(a.gameObject);Check(new Vector3Int(-5,-9,-6));
                Add(new Vector3(3,3,3),Vector3.one);Check(new Vector3Int(-5,-9,-6));
                Check(new Vector3Int(40,-30,20));Check(origin);
                // Fail closed for unsupported alpha clipping, then recover on full refresh.
                material.EnableKeyword("_ALPHATEST_ON");
                Require(!world.UpdateForDiagnostic(origin,true)&&!world.Valid,"unsupported alpha clipping published");
                material.DisableKeyword("_ALPHATEST_ON");Check(origin);
                Debug.Log($"BURP-E live GPU occupancy diagnostic PASS: {checks} cells across {updates} snapshots, zero-dispatch unchanged update, fail-closed/recovery.");
            }
            finally
            {
                world?.Dispose();
                if(previous.IsValid()&&previous.isLoaded)SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene,true);
                if(mesh)UnityEngine.Object.DestroyImmediate(mesh);
                if(material)UnityEngine.Object.DestroyImmediate(material);
            }
        }
    }
}
