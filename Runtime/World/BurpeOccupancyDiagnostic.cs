// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ByKush.BURPE
{
    // Isolated synchronous GPU experiment. No render-loop hook, no published lighting.
    // All native mesh wrappers survive the GPU completion/readback boundary.
    public sealed class BurpeOccupancyDiagnostic:IDisposable
    {
        private readonly ComputeShader shader;
        private readonly int clearKernel,voxelKernel,n,brick,dim;
        private readonly float cellSize;
        private readonly Scene? scope;
        private readonly BurpeSceneRegistry registry=new BurpeSceneRegistry();
        private readonly BurpeDirtyRegions dirty;
        private readonly List<BurpeCellRegion> regions=new List<BurpeCellRegion>(),slabs=new List<BurpeCellRegion>(6);
        private readonly List<Vector4> rows=new List<Vector4>();
        private readonly List<Work> work=new List<Work>();
        private readonly Dictionary<Mesh,BurpeMeshGpuView> views=new Dictionary<Mesh,BurpeMeshGpuView>();
        private readonly uint[] mask,error=new uint[1];
        private GraphicsBuffer occupancy,dirtyBuffer,instanceBuffer,errorBuffer;
        private bool disposed,valid;
        private Vector3Int origin;
        public bool Valid=>valid&&!disposed;
        public Vector3Int Origin=>origin;
        public int LastDirtyBricks{get;private set;}
        public int LastDispatches{get;private set;}
        public long LastTriangles{get;private set;}
        public int LastUniqueMeshViews{get;private set;}
        public string Failure{get;private set;}="";
        private readonly struct Work
        {
            public readonly BurpeMeshLayout Layout;
            public readonly SubMeshDescriptor Sub;
            public readonly int Instance;
            public Work(BurpeMeshLayout layout,SubMeshDescriptor sub,int instance){Layout=layout;Sub=sub;Instance=instance;}
        }
        public BurpeOccupancyDiagnostic(ComputeShader shader,int resolution,int brickSize,float cellSize,Scene? scope=null)
        {
            if(!shader)throw new ArgumentNullException(nameof(shader));
            if(!BurpeCapabilities.CanRunCoverageDiagnostic(out string reason))throw new InvalidOperationException(reason);
            if(resolution<1||resolution>128||brickSize<1||resolution%brickSize!=0||!(cellSize>0)||float.IsInfinity(cellSize))
                throw new ArgumentException("Invalid diagnostic volume.");
            this.shader=shader;n=resolution;brick=brickSize;dim=n/brick;this.cellSize=cellSize;this.scope=scope;
            dirty=new BurpeDirtyRegions(n,brick);mask=new uint[dim*dim*dim];
            clearKernel=shader.FindKernel("ClearDirty");voxelKernel=shader.FindKernel("VoxelizeIndexed");
            try
            {
                occupancy=NewBuffer(n*n*n,4);dirtyBuffer=NewBuffer(mask.Length,4);errorBuffer=NewBuffer(1,4);
            }
            catch{Dispose();throw;}
        }
        private static GraphicsBuffer NewBuffer(int count,int stride)
        {
            BurpeCapabilities.CheckStructuredBuffer(count,stride);
            return new GraphicsBuffer(GraphicsBuffer.Target.Structured,count,stride);
        }
        private static bool Finite(float x)=>!float.IsNaN(x)&&!float.IsInfinity(x);
        private static int Mod(int v,int d){int q=v%d;return q<0?q+d:q;}
        private void EnsureRows(int count)
        {
            if(instanceBuffer!=null&&instanceBuffer.count>=count)return;
            instanceBuffer?.Dispose();instanceBuffer=null;
            instanceBuffer=NewBuffer(Mathf.NextPowerOfTwo(Math.Max(1,count)),16);
        }
        // Only this owner refreshes its registry, so no lost lifecycle delta between updates.
        public void NotifyMeshChanged(Mesh mesh){registry.NotifyMeshChanged(mesh);}
        public bool UpdateForDiagnostic(Vector3Int next,bool allowPrepareRaw=false)
        {
            if(disposed)throw new ObjectDisposedException(nameof(BurpeOccupancyDiagnostic));
            bool wasValid=valid;valid=false;Failure="";
            LastDirtyBricks=LastDispatches=LastUniqueMeshViews=0;LastTriangles=0;
            try
            {
                var volume=BurpeClipmap.Bounds(next,n);
                registry.Refresh(scope);
                dirty.Clear();
                if(!wasValid)dirty.MarkAll(true);
                else
                {
                    BurpeClipmap.NewlyExposed(origin,next,n,slabs);
                    foreach(var region in slabs)dirty.Mark(region,volume,true);
                    dirty.Apply(registry.Changes,cellSize,volume);
                }
                dirty.Collect(volume,true,regions);LastDirtyBricks=regions.Count;
                Array.Clear(mask,0,mask.Length);
                foreach(var region in regions)
                {
                    var q=(region.Min-next)/brick;
                    mask[q.x+dim*(q.y+dim*q.z)]=1;
                }
                rows.Clear();work.Clear();
                foreach(var g in registry.Geometries.Values)
                {
                    // Unsupported geometry must never silently become empty space.
                    if(!TryCellBounds(g.Bounds,volume,out var bounds))continue;
                    if(g.State!=BurpeSceneRegistry.GeometryState.MeshCandidate||g.Layout==null)
                        throw new InvalidOperationException($"Unsupported geometry within volume: {g.Source.name} ({g.State}).");
                    foreach(var m in g.Materials)
                        if(m.AlphaClip)throw new InvalidOperationException("Alpha-clipped occupancy not implemented: "+g.Source.name);
                    if(g.ShadowMode==ShadowCastingMode.ShadowsOnly)
                        throw new InvalidOperationException("Shadow-only geometry policy unqualified: "+g.Source.name);
                    if(!TouchesDirty(bounds,next))continue;
                    int instance=rows.Count/3;
                    // Local voxel coordinates reduce precision loss in SAT; translation
                    // is calculated in double precision before conversion to float.
                    var matrix=g.LocalToWorld;
                    for(int axis=0;axis<3;axis++)
                    {
                        Vector4 row=matrix.GetRow(axis);
                        row.x/=cellSize;row.y/=cellSize;row.z/=cellSize;
                        row.w=(float)((double)row.w/cellSize-next[axis]);
                        if(!Finite(row.x)||!Finite(row.y)||!Finite(row.z)||!Finite(row.w))
                            throw new InvalidOperationException("Nonfinite instance transform.");
                        rows.Add(row);
                    }
                    foreach(var sub in g.Layout.Submeshes)
                    {
                        long indexEnd=(long)sub.indexStart+sub.indexCount;
                        int stride=g.Layout.IndexFormat==IndexFormat.UInt16?2:4;
                        if(indexEnd*stride>uint.MaxValue||(long)g.Layout.VertexCount*g.Layout.PositionStride>uint.MaxValue)
                            throw new InvalidOperationException("Raw buffer address range exceeded.");
                        work.Add(new Work(g.Layout,sub,instance));LastTriangles+=sub.indexCount/3;
                    }
                }
                // Conservative test workload cap, not a production performance budget.
                if(LastTriangles>250000||work.Count>4096)throw new InvalidOperationException("Diagnostic workload cap exceeded; volume invalid.");
                if(regions.Count==0){origin=next;valid=true;return true;}
                foreach(var w in work)
                {
                    if(!views.TryGetValue(w.Layout.Mesh,out var view))
                    {view=w.Layout.AcquireRaw(allowPrepareRaw);views.Add(w.Layout.Mesh,view);}
                    // Reject unaligned final UInt16 loads on backends without padding.
                    long bytes=(long)view.Indices.count*view.Indices.stride;
                    int stride=w.Layout.IndexFormat==IndexFormat.UInt16?2:4;
                    long end=(long)(w.Sub.indexStart+w.Sub.indexCount)*stride;
                    if(((end+3)&~3L)>bytes)
                        throw new InvalidOperationException("Index buffer requires unqualified tail padding.");
                }
                LastUniqueMeshViews=views.Count;
                EnsureRows(rows.Count);if(rows.Count>0)instanceBuffer.SetData(rows);
                dirtyBuffer.SetData(mask);error[0]=0;errorBuffer.SetData(error);
                shader.SetInt("_BurpeResolution",n);shader.SetInt("_BurpeBrickSize",brick);shader.SetInt("_BurpeBricksPerAxis",dim);
                shader.SetInts("_BurpeOriginMod",Mod(next.x,n),Mod(next.y,n),Mod(next.z,n));
                shader.SetBuffer(clearKernel,"_BurpeDirtyBricks",dirtyBuffer);shader.SetBuffer(clearKernel,"_BurpeOccupancy",occupancy);
                shader.Dispatch(clearKernel,(n+3)/4,(n+3)/4,(n+3)/4);LastDispatches++;
                shader.SetBuffer(voxelKernel,"_BurpeDirtyBricks",dirtyBuffer);shader.SetBuffer(voxelKernel,"_BurpeOccupancy",occupancy);
                shader.SetBuffer(voxelKernel,"_BurpeInstanceRows",instanceBuffer);shader.SetBuffer(voxelKernel,"_BurpeError",errorBuffer);
                foreach(var w in work)
                {
                    var view=views[w.Layout.Mesh];var sub=w.Sub;
                    shader.SetBuffer(voxelKernel,"_BurpeVertexBytes",view.Vertices);shader.SetBuffer(voxelKernel,"_BurpeIndexBytes",view.Indices);
                    shader.SetInt("_BurpeInstance",w.Instance);shader.SetInt("_BurpeIndexStart",sub.indexStart);
                    shader.SetInt("_BurpeIndexStride",w.Layout.IndexFormat==IndexFormat.UInt16?2:4);
                    shader.SetInt("_BurpeBaseVertex",sub.baseVertex);shader.SetInt("_BurpeVertexCount",w.Layout.VertexCount);
                    shader.SetInt("_BurpePositionStride",w.Layout.PositionStride);shader.SetInt("_BurpePositionOffset",w.Layout.PositionOffset);
                    int triangles=sub.indexCount/3;shader.SetInt("_BurpeTriangleCount",triangles);
                    for(int start=0;start<triangles;start+=65535)
                    {
                        shader.SetInt("_BurpeTriangleOffset",start);
                        shader.Dispatch(voxelKernel,Math.Min(65535,triangles-start),1,1);LastDispatches++;
                    }
                }
                // Blocking diagnostic completion, NOT a future per-frame solution.
                // Occupancy readback is separate and opt-in; this status synchronizes writes.
                errorBuffer.GetData(error);
                if(error[0]!=0)throw new InvalidOperationException($"Indexed mesh GPU access failed: {error[0]}.");
                origin=next;valid=true;return true;
            }
            catch(Exception ex){Failure=ex.Message;valid=false;return false;}
            finally
            {
                // On exceptions after submission, synchronize before releasing views.
                if(!valid&&LastDispatches>0&&errorBuffer!=null)
                {try{errorBuffer.GetData(error);}catch(Exception){/* device failure: no publication */}}
                foreach(var view in views.Values)view.Dispose();views.Clear();
            }
        }
        private bool TryCellBounds(Bounds b,BurpeCellRegion volume,out BurpeCellRegion result)
        {
            var lo=Vector3Int.zero;var hi=Vector3Int.zero;
            for(int axis=0;axis<3;axis++)
            {
                double a=(double)b.min[axis]/cellSize,c=(double)b.max[axis]/cellSize;
                if(double.IsNaN(a)||double.IsNaN(c)||double.IsInfinity(a)||double.IsInfinity(c))
                    throw new InvalidOperationException("Nonfinite renderer bounds.");
                double l=Math.Max(volume.Min[axis],Math.Floor(a-0.00001));
                double h=Math.Min(volume.Max[axis],Math.Floor(c+0.00001)+1);
                if(l>=h){result=default;return false;}
                lo[axis]=(int)l;hi[axis]=(int)h;
            }
            result=new BurpeCellRegion(lo,hi);return true;
        }
        private bool TouchesDirty(BurpeCellRegion bounds,Vector3Int volumeOrigin)
        {
            var a=(bounds.Min-volumeOrigin)/brick;var b=(bounds.Max-volumeOrigin-Vector3Int.one)/brick;
            for(int z=a.z;z<=b.z;z++)for(int y=a.y;y<=b.y;y++)for(int x=a.x;x<=b.x;x++)
                if(mask[x+dim*(y+dim*z)]!=0)return true;
            return false;
        }
        public uint[] ReadOccupancy()
        {
            if(!Valid)throw new InvalidOperationException("No valid occupancy snapshot.");
            var data=new uint[n*n*n];occupancy.GetData(data);return data;
        }
        public void Dispose()
        {
            if(disposed)return;disposed=true;valid=false;
            foreach(var view in views.Values)view.Dispose();views.Clear();
            occupancy?.Dispose();dirtyBuffer?.Dispose();instanceBuffer?.Dispose();errorBuffer?.Dispose();
            occupancy=dirtyBuffer=instanceBuffer=errorBuffer=null;
        }
    }
}
