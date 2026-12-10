// SPDX-License-Identifier: Apache-2.0
using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace ByKush.BURPE
{
    // Describes native mesh storage without duplicating vertices or expanding triangles.
    public sealed class BurpeMeshLayout
    {
        public readonly Mesh Mesh;
        public readonly int VertexCount, PositionStream, PositionOffset, PositionStride;
        public readonly VertexAttributeFormat PositionFormat;
        public readonly int PositionDimension;
        public readonly IndexFormat IndexFormat;
        public readonly SubMeshDescriptor[] Submeshes;
        public readonly bool SupportsRawPosition;
        public BurpeMeshLayout(Mesh mesh)
        {
            if (!mesh) throw new ArgumentNullException(nameof(mesh));
            Mesh=mesh;VertexCount=mesh.vertexCount;IndexFormat=mesh.indexFormat;
            if(mesh.HasVertexAttribute(VertexAttribute.Position))
            {
                PositionStream=mesh.GetVertexAttributeStream(VertexAttribute.Position);
                PositionOffset=mesh.GetVertexAttributeOffset(VertexAttribute.Position);
                PositionStride=mesh.GetVertexBufferStride(PositionStream);
                PositionFormat=mesh.GetVertexAttributeFormat(VertexAttribute.Position);
                PositionDimension=mesh.GetVertexAttributeDimension(VertexAttribute.Position);
                SupportsRawPosition=PositionFormat==VertexAttributeFormat.Float32 &&
                    PositionDimension==3 && PositionOffset>=0 && PositionOffset%4==0 &&
                    PositionStride%4==0 && PositionOffset+12<=PositionStride;
            }
            Submeshes=new SubMeshDescriptor[mesh.subMeshCount];
            for(int i=0;i<Submeshes.Length;i++)Submeshes[i]=mesh.GetSubMesh(i);
        }
        public bool SameLayout(BurpeMeshLayout other)
        {
            if(other==null || Mesh!=other.Mesh || VertexCount!=other.VertexCount ||
                PositionStream!=other.PositionStream || PositionOffset!=other.PositionOffset ||
                PositionStride!=other.PositionStride || PositionFormat!=other.PositionFormat ||
                PositionDimension!=other.PositionDimension || IndexFormat!=other.IndexFormat ||
                Submeshes.Length!=other.Submeshes.Length)return false;
            for(int i=0;i<Submeshes.Length;i++)if(!Submeshes[i].Equals(other.Submeshes[i]))return false;
            return true;
        }
        public bool SupportsSubmesh(int i)
        {
            if(!SupportsRawPosition||i<0||i>=Submeshes.Length)return false;
            var s=Submeshes[i];
            return s.topology==MeshTopology.Triangles&&s.indexStart>=0&&s.indexCount>0&&s.indexCount%3==0;
        }
        // Explicit acquisition only. Changing mesh targets can recreate native buffers.
        // Caller owns the wrapper, not the underlying Unity mesh. Do not retain across
        // mesh mutation or a deferred GPU command without a qualified lifetime contract.
        public BurpeMeshGpuView AcquireRaw(bool allowTargetChange)
        {
            if(!SupportsRawPosition||!Mesh)throw new InvalidOperationException("Unsupported mesh position layout.");
            bool raw=(Mesh.vertexBufferTarget&GraphicsBuffer.Target.Raw)!=0&&
                     (Mesh.indexBufferTarget&GraphicsBuffer.Target.Raw)!=0;
            if(!raw&&!allowTargetChange)throw new InvalidOperationException("Mesh Raw targets must be prepared explicitly.");
            if(!raw)
            {
                Mesh.vertexBufferTarget|=GraphicsBuffer.Target.Raw;
                Mesh.indexBufferTarget|=GraphicsBuffer.Target.Raw;
            }
            GraphicsBuffer vertices=null,indices=null;
            try
            {
                vertices=Mesh.GetVertexBuffer(PositionStream);indices=Mesh.GetIndexBuffer();
                if(vertices==null||indices==null||!vertices.IsValid()||!indices.IsValid())
                    throw new InvalidOperationException("Native mesh buffers unavailable.");
                return new BurpeMeshGpuView(vertices,indices);
            }
            catch{vertices?.Dispose();indices?.Dispose();throw;}
        }
    }
    public sealed class BurpeMeshGpuView:IDisposable
    {
        public GraphicsBuffer Vertices{get;private set;}
        public GraphicsBuffer Indices{get;private set;}
        internal BurpeMeshGpuView(GraphicsBuffer vertices,GraphicsBuffer indices){Vertices=vertices;Indices=indices;}
        public void Dispose(){Vertices?.Dispose();Indices?.Dispose();Vertices=null;Indices=null;}
    }
}
