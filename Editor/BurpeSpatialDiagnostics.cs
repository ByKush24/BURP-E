// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ByKush.BURPE.Editor
{
    // Explicit opt-in only. Synchronous readback is intentional in the test, never in gameplay.
    public static class BurpeSpatialDiagnostics
    {
        private const int N=16;
        private const double Epsilon=0.00001;
        private const string ShaderPath="Packages/com.bykush.burpe/Runtime/Shaders/BurpeVoxelCoverage.compute";

        [MenuItem("Tools/BURP-E/Diagnostics/Report GPU Capabilities")]
        public static void Report() => Debug.Log(BurpeCapabilities.Describe());

        [MenuItem("Tools/BURP-E/Diagnostics/Run Spatial GPU Validation")]
        public static void Run()
        {
            if(!BurpeCapabilities.CanRunCoverageDiagnostic(out string reason))
                throw new InvalidOperationException(reason);
            var shader=AssetDatabase.LoadAssetAtPath<ComputeShader>(ShaderPath);
            if(!shader)throw new InvalidOperationException("Missing diagnostic compute shader: "+ShaderPath);
            int clear=shader.FindKernel("ClearRegion");
            RequireGroup(shader,clear,4,4,4);
            int comparisons=0,occupied=0,count=0;
            foreach(string kernel in new[]{"RasterTriangles","RasterProjected"})
            {
                int raster=shader.FindKernel(kernel);
                RequireGroup(shader,raster,64,1,1);
                var triangles=BuildFixture();
                count=triangles.Length/3;
                BurpeCapabilities.CheckStructuredBuffer(triangles.Length,16);
                BurpeCapabilities.CheckStructuredBuffer(N*N*N,4);
                using var input=new GraphicsBuffer(GraphicsBuffer.Target.Structured,triangles.Length,16);
                using var occupancy=new GraphicsBuffer(GraphicsBuffer.Target.Structured,N*N*N,4);
                input.SetData(triangles);
                shader.SetInt("_BurpeResolution",N);
                shader.SetInt("_BurpeTriangleCount",count);
                shader.SetBuffer(clear,"_BurpeOccupancy",occupancy);
                shader.SetBuffer(raster,"_BurpeOccupancy",occupancy);
                shader.SetBuffer(raster,"_BurpeTriangles",input);
                var origin=new Vector3Int(-8,-8,-8);
                var nextOrigins=new[]{origin,new Vector3Int(-5,-9,-4),new Vector3Int(-5,-9,-4),
                    new Vector3Int(-12,-4,-9),new Vector3Int(40,-30,20),origin};
                var dirty=new List<BurpeCellRegion>(6);
                for(int frame=0;frame<nextOrigins.Length;frame++)
                {
                    var next=nextOrigins[frame];
                    var bounds=BurpeClipmap.Bounds(next,N);
                    if(frame==0){dirty.Clear();dirty.Add(bounds);}
                    else BurpeClipmap.NewlyExposed(origin,next,N,dirty);
                    foreach(var region in dirty)
                    {
                        DispatchRegion(shader,clear,raster,region,count);
                    }
                    var actual=new uint[N*N*N];
                    occupancy.GetData(actual);
                    occupied=Compare(bounds,triangles,actual,ref comparisons);
                    origin=next;
                }
                // Simulate removal/movement within the current volume. Full region for this fixture:
                // production dirty bounds are a later registry work package.
                for(int i=0;i<3;i++)triangles[i]+=new Vector4(100,100,100,0);
                input.SetData(triangles);
                DispatchRegion(shader,clear,raster,BurpeClipmap.Bounds(origin,N),count);
                var after=new uint[N*N*N];occupancy.GetData(after);
                occupied=Compare(BurpeClipmap.Bounds(origin,N),triangles,after,ref comparisons);
            }
            int mipChecks=ValidateMip(shader);
            Debug.Log($"BURP-E spatial GPU diagnostic PASS: {comparisons} occupancy cells across both kernels, {mipChecks} directional mip values, {count} triangles, final occupied {occupied}. " +
                      "Readback validation only, not gameplay timing.\n"+BurpeCapabilities.Describe());
        }

        private static void RequireGroup(ComputeShader shader,int k,uint x,uint y,uint z)
        {
            shader.GetKernelThreadGroupSizes(k,out uint a,out uint b,out uint c);
            if(a!=x||b!=y||c!=z)throw new InvalidOperationException("Unexpected kernel thread group size.");
        }
        private static void DispatchRegion(ComputeShader s,int clear,int raster,BurpeCellRegion region,int count)
        {
            if(region.Empty)return;
            var p=region.Min;var d=region.Size;
            s.SetInts("_BurpeRegionMin",p.x,p.y,p.z);
            s.SetInts("_BurpeRegionSize",d.x,d.y,d.z);
            s.Dispatch(clear,(d.x+3)/4,(d.y+3)/4,(d.z+3)/4);
            const int maxGroups=65535;
            for(int start=0;start<count;start+=maxGroups)
            {
                s.SetInt("_BurpeTriangleOffset",start);
                s.Dispatch(raster,Math.Min(maxGroups,count-start),1,1);
            }
        }
        private static Vector4[] BuildFixture()
        {
            var points=new List<Vector4>();
            void Tri(Vector3 a,Vector3 b,Vector3 c)
            {points.Add(new Vector4(a.x,a.y,a.z,0));points.Add(new Vector4(b.x,b.y,b.z,0));points.Add(new Vector4(c.x,c.y,c.z,0));}
            Tri(new Vector3(-7,-6,-7),new Vector3(7,-6,-7),new Vector3(0,7,7));
            Tri(new Vector3(0,-7,-7),new Vector3(0,7,-7),new Vector3(0,0,7));
            Tri(new Vector3(-4,-2,0),new Vector3(3,1,0),new Vector3(0,4,0));
            Tri(new Vector3(.25f,.25f,.25f),new Vector3(.5f,.25f,.25f),new Vector3(.25f,.5f,.25f));
            Tri(Vector3.zero,Vector3.zero,Vector3.zero);
            Tri(new Vector3(-4,-4,-4),new Vector3(4,4,4),new Vector3(4,4,4));
            Tri(new Vector3(8,0,0),new Vector3(8,1,0),new Vector3(8,0,1));
            Tri(new Vector3(9,0,0),new Vector3(9,1,0),new Vector3(9,0,1));
            Tri(new Vector3(50,-25,25),new Vector3(52,-25,25),new Vector3(50,-23,25));
            var rng=new System.Random(28471);
            Vector3 Point()=>new Vector3(rng.Next(-36,37)*.25f,rng.Next(-36,37)*.25f,rng.Next(-36,37)*.25f);
            for(int i=0;i<48;i++)Tri(Point(),Point(),Point());
            return points.ToArray();
        }

        // Independent double-precision polygon clipping oracle, not a copy of the shader SAT.
        private readonly struct D3
        {
            public readonly double X,Y,Z;
            public D3(double x,double y,double z){X=x;Y=y;Z=z;}
            public double At(int axis)=>axis==0?X:axis==1?Y:Z;
            public static D3 Lerp(D3 a,D3 b,double t)=>new D3(a.X+(b.X-a.X)*t,a.Y+(b.Y-a.Y)*t,a.Z+(b.Z-a.Z)*t);
        }
        private static bool Overlaps(Vector4[] t,int i,Vector3Int cell,D3[] a,D3[] b)
        {
            for(int j=0;j<3;j++)a[j]=new D3(t[i+j].x-cell.x-.5,t[i+j].y-cell.y-.5,t[i+j].z-cell.z-.5);
            // Cheap coordinate rejection before polygon clipping.
            for(int k=0;k<3;k++)
                if(Math.Min(a[0].At(k),Math.Min(a[1].At(k),a[2].At(k)))>.5+Epsilon||
                   Math.Max(a[0].At(k),Math.Max(a[1].At(k),a[2].At(k)))<-.5-Epsilon)return false;
            int n=3;
            for(int axis=0;axis<3;axis++)for(int sign=-1;sign<=1;sign+=2)
            {
                int m=0;
                for(int j=0;j<n;j++)
                {
                    D3 p=a[j],q=a[(j+1)%n];
                    double dp=.5+Epsilon-sign*p.At(axis),dq=.5+Epsilon-sign*q.At(axis);
                    if(dp>=0)b[m++]=p;
                    if((dp>=0)!=(dq>=0))b[m++]=D3.Lerp(p,q,dp/(dp-dq));
                }
                if(m==0)return false;
                var temp=a;a=b;b=temp;n=m;
            }
            return true;
        }
        internal static int Compare(BurpeCellRegion bounds,Vector4[] triangles,uint[] actual,ref int checks)
        {
            int occupied=0;var a=new D3[32];var b=new D3[32];
            for(int z=bounds.Min.z;z<bounds.Max.z;z++)
            for(int y=bounds.Min.y;y<bounds.Max.y;y++)
            for(int x=bounds.Min.x;x<bounds.Max.x;x++)
            {
                var p=new Vector3Int(x,y,z);bool expected=false;
                for(int i=0;i<triangles.Length&&!expected;i+=3)
                    expected=Overlaps(triangles,i,p,a,b);
                uint got=actual[BurpeClipmap.Address(p,N)];
                checks++;
                if(got!=(expected?1u:0u))
                    throw new InvalidOperationException($"Coverage mismatch at {p}, expected {expected}, GPU={got}.");
                if(got==1)occupied++;
            }
            return occupied;
        }
        private static int ValidateMip(ComputeShader shader)
        {
            const int cases=67;
            int k=shader.FindKernel("ReduceDirectional");RequireGroup(shader,k,64,1,1);
            var values=new Vector4[cases*8];var expected=new Vector4[cases*6];
            var rng=new System.Random(397);
            for(int i=0;i<values.Length;i++)
            {
                float a=(float)rng.NextDouble();
                values[i]=new Vector4((float)rng.NextDouble()*a*4,(float)rng.NextDouble()*a,(float)rng.NextDouble()*a,a);
            }
            for(int i=0;i<8;i++)
            {
                values[i]=Vector4.zero;
                values[8+i]=new Vector4(1,0,0,1);
                values[16+i]=(i&1)==0?new Vector4(1,0,0,1):new Vector4(0,1,0,1);
            }
            for(int c=0;c<cases;c++)for(int d=0;d<6;d++)
            {
                int axis=d/2,bit=1<<axis;
                for(int i=0;i<8;i++)if((i&bit)==0)
                {
                    var near=values[c*8+((d&1)==0?i:i+bit)];
                    var far=values[c*8+((d&1)==0?i+bit:i)];
                    expected[c*6+d]+=(near+(1-near.w)*far)*.25f;
                }
            }
            using var input=new GraphicsBuffer(GraphicsBuffer.Target.Structured,values.Length,16);
            using var output=new GraphicsBuffer(GraphicsBuffer.Target.Structured,expected.Length,16);
            input.SetData(values);
            shader.SetInt("_BurpeMipCaseCount",cases);
            shader.SetBuffer(k,"_BurpeMipChildren",input);
            shader.SetBuffer(k,"_BurpeMipParents",output);
            shader.Dispatch(k,(expected.Length+63)/64,1,1);
            var actual=new Vector4[expected.Length];output.GetData(actual);
            for(int i=0;i<expected.Length;i++)
            {
                var delta=actual[i]-expected[i];
                for(int j=0;j<4;j++)
                    if(float.IsNaN(actual[i][j])||Math.Abs(delta[j])>0.00002f)
                        throw new InvalidOperationException($"Directional mip mismatch {i}: expected {expected[i]}, got {actual[i]}.");
            }
            return expected.Length*4;
        }
    }
}
