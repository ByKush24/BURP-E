// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using UnityEngine;

namespace ByKush.BURPE
{
    // Integer cell bounds, inclusive min/exclusive max. World cells, not local array coordinates.
    public readonly struct BurpeCellRegion
    {
        public readonly Vector3Int Min, Max;
        public BurpeCellRegion(Vector3Int min, Vector3Int max)
        {
            Min = min; Max = max;
        }
        public Vector3Int Size => Max - Min;
        public bool Empty => Min.x >= Max.x || Min.y >= Max.y || Min.z >= Max.z;
        public bool Contains(Vector3Int p) => p.x >= Min.x && p.y >= Min.y && p.z >= Min.z &&
            p.x < Max.x && p.y < Max.y && p.z < Max.z;
        public long CellCount => Empty ? 0 : checked((long)Size.x * Size.y * Size.z);
        public BurpeCellRegion Intersect(BurpeCellRegion b) =>
            new BurpeCellRegion(Vector3Int.Max(Min, b.Min), Vector3Int.Min(Max, b.Max));
    }

    public static class BurpeClipmap
    {
        private static void CheckResolution(int n)
        {
            if (n < 1 || n > 512) throw new ArgumentOutOfRangeException(nameof(n));
        }
        public static BurpeCellRegion Bounds(Vector3Int origin, int n)
        {
            CheckResolution(n);
            return new BurpeCellRegion(origin, new Vector3Int(checked(origin.x+n), checked(origin.y+n), checked(origin.z+n)));
        }
        private static int Mod(int x, int n) { int r=x%n; return r<0?r+n:r; }
        public static int Address(Vector3Int p, int n)
        {
            CheckResolution(n);
            return Mod(p.x,n) + n * (Mod(p.y,n) + n*Mod(p.z,n));
        }
        // Writes at most six nonoverlapping slabs. Caller owns and reuses the list.
        public static void NewlyExposed(Vector3Int previous, Vector3Int next, int n, List<BurpeCellRegion> output)
        {
            if (output == null) throw new ArgumentNullException(nameof(output));
            output.Clear();
            var dst=Bounds(next,n);
            var overlap=dst.Intersect(Bounds(previous,n));
            if(overlap.Empty){output.Add(dst);return;}
            Vector3Int lo=dst.Min,hi=dst.Max;
            for(int axis=0;axis<3;axis++)
            {
                if(lo[axis]<overlap.Min[axis])
                {
                    var end=hi;end[axis]=overlap.Min[axis];output.Add(new BurpeCellRegion(lo,end));
                }
                if(hi[axis]>overlap.Max[axis])
                {
                    var start=lo;start[axis]=overlap.Max[axis];output.Add(new BurpeCellRegion(start,hi));
                }
                lo[axis]=overlap.Min[axis];hi[axis]=overlap.Max[axis];
            }
        }
    }
}
