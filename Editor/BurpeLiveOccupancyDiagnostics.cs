// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Stopwatch=System.Diagnostics.Stopwatch;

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

        [MenuItem("Tools/BURP-E/Diagnostics/Run Live GPU Surface Validation")]
        public static void RunSurface()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Run outside Play Mode.");
            var previous=SceneManager.GetActiveScene();
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
            Mesh mesh=null;
            Material red=null,green=null,blue=null;
            Texture2D unsupported=null;
            BurpeOccupancyDiagnostic world=null;
            const int n=16;
            var origin=new Vector3Int(-7,-8,-9);
            var displacedOrigin=origin+new Vector3Int(40,0,0);
            int checks=0,snapshots=0;
            var watch=new Stopwatch();
            double updateMs=0,noOpMs=0;
            long bufferBytes=0;
            BurpeVoxelSurface[] fixtureSlice=null;
            bool[] fixtureDirty=null;
            try
            {
                SceneManager.SetActiveScene(scene);
                var lit=Shader.Find("Universal Render Pipeline/Lit");
                var openPbr=Shader.Find("ByKush/OpenPBR Realtime");
                Require(lit&&openPbr,"both URP Lit and OpenPBR must be installed for surface validation");
                var shader=AssetDatabase.LoadAssetAtPath<ComputeShader>("Packages/com.bykush.burpe/Runtime/Shaders/BurpeLiveOccupancy.compute");
                Require(shader&&!Array.Exists(ShaderUtil.GetComputeShaderMessages(shader),
                    message=>message.severity==UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error),"surface compute failed compilation");
                red=new Material(lit){name="BURP-E red Lit"};
                green=new Material(openPbr){name="BURP-E green OpenPBR"};
                blue=new Material(lit){name="BURP-E blue emissive Lit"};
                Color redTint=new Color(.7f,.17f,.12f),greenTint=new Color(.15f,.65f,.21f),blueTint=new Color(.16f,.28f,.8f);
                Color greenEmission=new Color(.2f,1.7f,.06f),blueEmission=new Color(.12f,.4f,3.25f);
                red.SetColor("_BaseColor",redTint);red.SetColor("_EmissionColor",Color.white);red.DisableKeyword("_EMISSION");
                green.SetColor("_BaseColor",greenTint);green.SetColor("_EmissionColor",greenEmission);
                blue.SetColor("_BaseColor",blueTint);blue.SetColor("_EmissionColor",blueEmission);blue.EnableKeyword("_EMISSION");
                mesh=new Mesh{name="BURP-E surface fixture quad",indexFormat=IndexFormat.UInt16};
                mesh.vertices=new[]{new Vector3(-.85f,-.85f,.25f),new Vector3(.85f,-.85f,.25f),
                    new Vector3(-.85f,.85f,.25f),new Vector3(.85f,.85f,.25f)};
                mesh.SetIndices(new[]{0,1,2,2,1,3},MeshTopology.Triangles,0,true);
                world=new BurpeOccupancyDiagnostic(shader,n,4,1,scene);
                MeshRenderer Add(string label,Vector3 position,Material material,Vector3 scale)
                {
                    var go=new GameObject(label);
                    go.transform.position=position;go.transform.localScale=scale;
                    go.AddComponent<MeshFilter>().sharedMesh=mesh;
                    var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;
                    return renderer;
                }
                BurpeVoxelSurface[] Capture(Vector3Int next)
                {
                    watch.Restart();
                    bool valid=world.UpdateForDiagnostic(next,true);
                    watch.Stop();
                    Require(valid,world.Failure);
                    if(world.LastDispatches==0)noOpMs=watch.Elapsed.TotalMilliseconds;
                    else updateMs+=watch.Elapsed.TotalMilliseconds;
                    bufferBytes=Math.Max(bufferBytes,world.AllocatedBufferBytes);
                    var data=world.ReadSurface();var occupancy=world.ReadOccupancy();
                    for(int i=0;i<data.Length;i++)
                    {
                        Require(data[i].Occupied==(occupancy[i]!=0),"occupancy/surface disagreement at ring address "+i);
                        if(!data[i].Occupied)
                            Require(data[i].AlbedoOpacity==Vector4.zero&&data[i].Emission==Vector3.zero&&data[i].Normal==Vector3.zero,
                                "stale surface in an empty voxel at ring address "+i);
                        checks++;
                    }
                    snapshots++;
                    return data;
                }
                int Mod(int x)=>(x%n+n)%n;
                BurpeVoxelSurface Cell(BurpeVoxelSurface[] data,Vector3Int cell)=>data[Mod(cell.x)+n*(Mod(cell.y)+n*Mod(cell.z))];
                void Expect(BurpeVoxelSurface[] data,Vector3Int cell,Color tint,Color emission,Vector3? normal=null)
                {
                    var voxel=Cell(data,cell);
                    var linear=tint.linear;
                    Require(voxel.Occupied&&Mathf.Abs(voxel.AlbedoOpacity.w-1f)<.0001f&&
                        ((Vector3)voxel.AlbedoOpacity-new Vector3(linear.r,linear.g,linear.b)).sqrMagnitude<1e-8f&&
                        (voxel.Emission-new Vector3(emission.r,emission.g,emission.b)).sqrMagnitude<1e-8f&&
                        Vector3.Dot(voxel.Normal,normal??Vector3.forward)>.99999f,"wrong surface at "+cell);
                }
                void Same(BurpeVoxelSurface[] a,BurpeVoxelSurface[] b)
                {
                    for(int i=0;i<a.Length;i++)Require(a[i].Equals(b[i]),"nondeterministic surface at ring address "+i);
                }
                Vector3Int redCell=new Vector3Int(-3,0,0),movedCell=new Vector3Int(-3,3,0),blueCell=new Vector3Int(3,0,0);
                var a=Add("Red Lit contributor",redCell,red,Vector3.one);
                Expect(Capture(origin),redCell,redTint,Color.black);
                var b=Add("Overlapping OpenPBR contributor",redCell,green,Vector3.one);
                var blueRenderer=Add("Mirrored emissive contributor",blueCell,blue,new Vector3(-1.5f,2f,1));
                blueRenderer.transform.rotation=Quaternion.Euler(15f,29f,-10f);
                var blueNormal=blueRenderer.transform.rotation*Vector3.forward;
                var overlap=Capture(origin);
                Require(world.LastUniqueMeshViews==1,"surface passes did not deduplicate shared native mesh views");
                bool redWins=a.GetEntityId().CompareTo(b.GetEntityId())<0;
                Expect(overlap,redCell,redWins?redTint:greenTint,redWins?Color.black:greenEmission);
                Expect(overlap,blueCell,blueTint,blueEmission,blueNormal);
                using(var independent=new BurpeOccupancyDiagnostic(shader,n,4,1,scene))
                {
                    Require(independent.UpdateForDiagnostic(origin,true),independent.Failure);
                    Same(overlap,independent.ReadSurface());
                }
                Same(overlap,Capture(origin));
                Require(world.LastDispatches==0&&world.LastDirtyBricks==0,"unchanged surface dispatched work");
                Capture(displacedOrigin);
                Same(overlap,Capture(origin));
                a.transform.position=movedCell;
                var moved=Capture(origin);
                Expect(moved,redCell,greenTint,greenEmission);
                Expect(moved,movedCell,redTint,Color.black);
                fixtureSlice=world.ReadSlice(-origin.z);
                fixtureDirty=new bool[n*n];
                for(int y=0;y<n;y++)for(int x=0;x<n;x++)
                {
                    var local=new Vector3Int(x,y,-origin.z);
                    Require(fixtureSlice[x+n*y].Equals(Cell(moved,origin+local)),"wrapped slice order differs from volume");
                    fixtureDirty[x+n*y]=world.WasLastUpdateDirty(local);
                }
                UnityEngine.Object.DestroyImmediate(b.gameObject);
                Require(!Cell(Capture(origin),redCell).Occupied,"removed contributor remained in its old voxel");
                var newTint=new Color(.31f,.52f,.73f);
                red.SetColor("_BaseColor",newTint);
                blue.DisableKeyword("_EMISSION");
                var recolored=Capture(origin);
                Require(world.LastDirtyBricks>0&&world.LastDirtyBricks<64,"material-only change did not stay incremental");
                Expect(recolored,movedCell,newTint,Color.black);
                Expect(recolored,blueCell,blueTint,Color.black,blueNormal);
                unsupported=new Texture2D(1,1);
                red.SetTexture("_BaseMap",unsupported);
                Require(!world.UpdateForDiagnostic(origin,true)&&!world.Valid&&world.Failure.Contains("_BaseMap"),
                    "active texture unexpectedly published as scalar");
                try { world.ReadSurface();throw new Exception("invalid surface was readable"); }
                catch(InvalidOperationException) { }
                red.SetTexture("_BaseMap",null);
                Same(recolored,Capture(origin));
                world.Dispose();
                Require(!world.Valid&&world.AllocatedBufferBytes==0,"surface owner failed to retire buffers");
                Debug.Log($"BURP-E live GPU surface diagnostic PASS: {checks} cells across {snapshots} snapshots, " +
                    $"deterministic overlap/full rebuild, Lit/OpenPBR, incremental material changes, failed texture and recovery. " +
                    $"Owned peak allocation {bufferBytes} bytes; {updateMs:F3} ms total for {snapshots-1} synchronous changed captures, " +
                    $"last no-op {noOpMs:F3} ms (Editor CPU + GPU wait, excluding volume readbacks).");
            }
            finally
            {
                world?.Dispose();
                if(previous.IsValid()&&previous.isLoaded)SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene,true);
                if(mesh)UnityEngine.Object.DestroyImmediate(mesh);
                if(red)UnityEngine.Object.DestroyImmediate(red);
                if(green)UnityEngine.Object.DestroyImmediate(green);
                if(blue)UnityEngine.Object.DestroyImmediate(blue);
                if(unsupported)UnityEngine.Object.DestroyImmediate(unsupported);
            }
            if(!Application.isBatchMode)
                BurpeVoxelSliceWindow.ShowFixture(n,origin,-origin.z,fixtureSlice,fixtureDirty);
        }
    }
}
