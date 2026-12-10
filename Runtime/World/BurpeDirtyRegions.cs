// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using UnityEngine;

namespace ByKush.BURPE
{
    // Conservative brick mask. Each marked brick is rebuilt in full, including all
    // overlapping live geometry. Distinguishes geometry and lighting invalidation.
    public sealed class BurpeDirtyRegions
    {
        public readonly int Resolution,BrickSize,BricksPerAxis;
        private readonly bool[] geometry,radiance;
        public BurpeDirtyRegions(int resolution,int brickSize)
        {
            if(resolution<1||resolution>512||brickSize<1||resolution%brickSize!=0)
                throw new ArgumentOutOfRangeException(nameof(resolution));
            Resolution=resolution;BrickSize=brickSize;BricksPerAxis=resolution/brickSize;
            int count=checked(BricksPerAxis*BricksPerAxis*BricksPerAxis);
            geometry=new bool[count];radiance=new bool[count];
        }
        public void Clear(){Array.Clear(geometry,0,geometry.Length);Array.Clear(radiance,0,radiance.Length);}
        public void MarkAll(bool geometryChanged)
        {
            for(int i=0;i<radiance.Length;i++){radiance[i]=true;if(geometryChanged)geometry[i]=true;}
        }
        public void Mark(BurpeCellRegion region,BurpeCellRegion volume,bool geometryChanged)
        {
            var size=volume.Size;
            if(size.x!=Resolution||size.y!=Resolution||size.z!=Resolution)throw new ArgumentException("Volume size mismatch.");
            var r=region.Intersect(volume);if(r.Empty)return;
            var lo=(r.Min-volume.Min)/BrickSize;var hi=(r.Max-volume.Min-Vector3Int.one)/BrickSize;
            int n=BricksPerAxis;
            for(int z=lo.z;z<=hi.z;z++)for(int y=lo.y;y<=hi.y;y++)for(int x=lo.x;x<=hi.x;x++)
            {
                int i=x+n*(y+n*z);
                radiance[i]=true;if(geometryChanged)geometry[i]=true;
            }
        }
        public void MarkBounds(Bounds bounds,float cellSize,BurpeCellRegion volume,bool geometryChanged)
        {
            if(!(cellSize>0)||float.IsInfinity(cellSize))throw new ArgumentOutOfRangeException(nameof(cellSize));
            Vector3 a=bounds.min/cellSize,b=bounds.max/cellSize;
            if(!Finite(a)||!Finite(b)){MarkAll(geometryChanged);return;}
            // Clip in double precision before integer conversion; boundary contact
            // conservatively dirties both adjacent cells.
            var lo=Vector3Int.zero;var hi=Vector3Int.zero;
            for(int k=0;k<3;k++)
            {
                double l=Math.Max(volume.Min[k],Math.Floor((double)a[k]-0.00001));
                double h=Math.Min(volume.Max[k],Math.Floor((double)b[k]+0.00001)+1);
                if(l>=h)return;
                lo[k]=(int)l;hi[k]=(int)h;
            }
            Mark(new BurpeCellRegion(lo,hi),volume,geometryChanged);
        }
        private static bool Finite(Vector3 v)=>!float.IsNaN(v.x)&&!float.IsNaN(v.y)&&!float.IsNaN(v.z)&&
            !float.IsInfinity(v.x)&&!float.IsInfinity(v.y)&&!float.IsInfinity(v.z);
        public void Apply(IReadOnlyList<BurpeSceneRegistry.DirtyChange> changes,float cellSize,BurpeCellRegion volume)
        {
            foreach(var c in changes)
            {
                if(c.Global){MarkAll(!c.IsLight);continue;}
                if(c.OldBounds.HasValue)MarkBounds(c.OldBounds.Value,cellSize,volume,!c.IsLight);
                if(c.NewBounds.HasValue)MarkBounds(c.NewBounds.Value,cellSize,volume,!c.IsLight);
                // Occlusion and bounce influence can extend outside changed bounds.
                // Until a visibility dependency system exists, invalidate radiance
                // conservatively across the volume for any changed geometry/light.
                MarkAll(false);
            }
        }
        public void Collect(BurpeCellRegion volume,bool geometryOnly,List<BurpeCellRegion> output)
        {
            output.Clear();int n=BricksPerAxis;var bits=geometryOnly?geometry:radiance;
            for(int z=0;z<n;z++)for(int y=0;y<n;y++)for(int x=0;x<n;x++)
            {
                if(!bits[x+n*(y+n*z)])continue;
                var lo=volume.Min+new Vector3Int(x,y,z)*BrickSize;
                output.Add(new BurpeCellRegion(lo,lo+Vector3Int.one*BrickSize));
            }
        }
    }
}
