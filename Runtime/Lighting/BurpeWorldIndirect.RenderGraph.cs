// SPDX-License-Identifier: Apache-2.0
using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;

namespace ByKush.BURPE
{
    public sealed partial class BurpeWorldIndirect
    {
        internal static readonly ProfilingSampler CaptureSampler=new("BURP-E RSM capture");
        internal static readonly ProfilingSampler VisibilitySampler=new("BURP-E secondary visibility map");
        internal static readonly ProfilingSampler GatherSampler=new("BURP-E diffuse gather");
        private readonly RTHandle[] captureHandles=new RTHandle[4];
        private RenderTexture visibility,visibilityDepth,receiver,receiverDepth;
        private RTHandle visibilityHandle,visibilityDepthHandle,receiverHandle,receiverDepthHandle;
        private int recordedLayers, recordedBudget;
        private LightFrame lightFrame;

        private readonly struct LightFrame
        {
            internal readonly Matrix4x4 VP;
            internal readonly Vector3 Eye,ToLight;
            internal readonly Color Color;
            internal readonly BurpeSceneRegistry.LightRecord Main;
            internal readonly Vector2 Size;

            internal LightFrame(Matrix4x4 vp,Vector3 eye,Vector3 toLight,Color color,Vector2 size,BurpeSceneRegistry.LightRecord main)
            {
                VP=vp;Eye=eye;ToLight=toLight;Color=color;Size=size;Main=main;
            }
        }

        private sealed class CaptureData
        {
            internal BurpeWorldIndirect Owner;
            internal LightFrame Light;
        }

        private sealed class GatherData
        {
            internal BurpeWorldIndirect Owner;
            internal Matrix4x4 View,Projection;
            internal LightFrame Light;
            internal int Layers,Steps;
            internal float Distance,Intensity;
            internal bool PreserveAmbient;
        }

        internal long AttachmentBytes=>Bytes(positions)+Bytes(normals)+Bytes(flux)+Bytes(depth)+
            Bytes(visibility)+Bytes(visibilityDepth)+Bytes(receiver)+Bytes(receiverDepth);

        internal long TrackedTextureBytes=>Tracked(positions)+Tracked(normals)+Tracked(flux)+Tracked(depth)+
            Tracked(visibility)+Tracked(visibilityDepth)+Tracked(receiver)+Tracked(receiverDepth);

        private static long Tracked(RenderTexture texture)=>texture?Profiler.GetRuntimeMemorySizeLong(texture):0;

        private static long Bytes(RenderTexture texture)
        {
            if(!texture)return 0;
            var format=texture.graphicsFormat==GraphicsFormat.None?texture.depthStencilFormat:texture.graphicsFormat;
            return (long)texture.width*texture.height*GraphicsFormatUtility.GetBlockSize(format);
        }

        // Called while building one camera's graph. Imported textures remain owned by this instance.
        internal TextureHandle Record(RenderGraph graph,Camera camera,int layers,int divisor,
            int visibilitySize,int steps,int lightBudget,float intensity,float distance,int width,int height,bool preserveAmbient)
        {
            Failure="";
            LastCaptureRebuilt=false;
            registry=BurpeSceneRegistry.RefreshGameplay();
            // Extend the view-facing side without losing the full bounce radius behind the eye.
            Vector3 cameraPosition = camera.transform.position + camera.transform.forward * (distance * .5f);
            bool reframe = !captured || captureRadius != distance * 2 ||
                (cameraPosition - captureCenter).sqrMagnitude > distance * distance * .125f;
            if (reframe)
            {
                captureCenter = cameraPosition;
                captureRadius = distance * 2;
            }
            bool rebuild=reframe||recordedBudget!=lightBudget||recordedLayers!=layers||capturedRevision!=registry.Revision;
            bool restored=!positions.IsCreated()||!normals.IsCreated()||!flux.IsCreated()||!depth.IsCreated()||
                !visibility||!visibility.IsCreated()||!visibilityDepth||!visibilityDepth.IsCreated();
            try
            {
                EnsureGraphTargets(visibilitySize,Mathf.Max(1,(width+divisor-1)/divisor),
                    Mathf.Max(1,(height+divisor-1)/divisor));
                rebuild |= restored;
                if(rebuild)
                {
                    var bounds = new Bounds(captureCenter, Vector3.one * (captureRadius * 2));
                    // Fit the capture to nearby scene bounds while retaining a camera-local maximum.
                    PrepareGameplayDraws(layers, bounds);
                    if (sampleBounds.HasValue)
                    {
                        var world = sampleBounds.Value;
                        var min = Vector3.Max(bounds.min, world.min);
                        var max = Vector3.Min(bounds.max, world.max);
                        bounds.SetMinMax(min, max);
                    }
                    if(draws.Count==0)
                    {
                        captured=false;
                        Failure="No eligible BURP-E renderers on the selected layers.";
                        return TextureHandle.nullHandle;
                    }
                    lightFrame=GetLightFrame(bounds,GatherLights(captureCenter,layers,lightBudget));
                    PrepareGatherOffsets(distance,lightFrame.Size);
                }

                var p=graph.ImportTexture(captureHandles[0]);
                var n=graph.ImportTexture(captureHandles[1]);
                var f=graph.ImportTexture(captureHandles[2]);
                var v=graph.ImportTexture(visibilityHandle);
                if(rebuild)
                {
                    using(var pass=graph.AddUnsafePass<CaptureData>(VisibilitySampler.name,out var data,VisibilitySampler))
                    {
                        data.Owner=this;data.Light=lightFrame;
                        pass.UseTexture(v,AccessFlags.Write);
                        pass.UseTexture(graph.ImportTexture(visibilityDepthHandle),AccessFlags.Write);
                        pass.AllowGlobalStateModification(true);
                        pass.SetRenderFunc(static (CaptureData d,UnsafeGraphContext ctx)=>
                            d.Owner.RecordVisibility(CommandBufferHelpers.GetNativeCommandBuffer(ctx.cmd),d.Light));
                    }
                    using(var pass=graph.AddUnsafePass<CaptureData>(CaptureSampler.name,out var data,CaptureSampler))
                    {
                        data.Owner=this;data.Light=lightFrame;
                        pass.UseTexture(v,AccessFlags.Read);
                        pass.UseTexture(p,AccessFlags.Write);
                        pass.UseTexture(n,AccessFlags.Write);
                        pass.UseTexture(f,AccessFlags.Write);
                        pass.UseTexture(graph.ImportTexture(captureHandles[3]),AccessFlags.Write);
                        pass.AllowGlobalStateModification(true);
                        pass.SetRenderFunc(static (CaptureData d,UnsafeGraphContext ctx)=>
                            d.Owner.RecordCapture(CommandBufferHelpers.GetNativeCommandBuffer(ctx.cmd),d.Light));
                    }
                    captured=true;
                    capturedRevision=registry.Revision;
                    recordedLayers=layers;
                    recordedBudget=lightBudget;
                    LastCaptureRebuilt=true;
                }

                GeometryUtility.CalculateFrustumPlanes(camera, receiverFrustum);
                var output=graph.ImportTexture(receiverHandle,new ImportResourceParams{clearOnFirstUse=true,clearColor=Color.clear});
                var outputDepth=graph.ImportTexture(receiverDepthHandle,new ImportResourceParams{clearOnFirstUse=true});
                using(var pass=graph.AddRasterRenderPass<GatherData>(GatherSampler.name,out var data,GatherSampler))
                {
                    data.Owner=this;data.Light=lightFrame;data.Steps=steps;
                    data.Intensity=intensity;data.Distance=distance;data.PreserveAmbient=preserveAmbient;data.Layers=camera.cullingMask;
                    data.View=camera.worldToCameraMatrix;
                    data.Projection=GL.GetGPUProjectionMatrix(camera.nonJitteredProjectionMatrix,true)*data.View;
                    pass.UseTexture(p,AccessFlags.Read);pass.UseTexture(n,AccessFlags.Read);
                    pass.UseTexture(f,AccessFlags.Read);pass.UseTexture(v,AccessFlags.Read);
                    pass.SetRenderAttachment(output,0,AccessFlags.Write);
                    pass.SetRenderAttachmentDepth(outputDepth,AccessFlags.ReadWrite);
                    pass.SetRenderFunc(static (GatherData d,RasterGraphContext ctx)=>d.Owner.RecordGather(ctx.cmd,d));
                }
                return output;
            }
            catch(Exception ex)
            {
                captured=false;
                Failure=ex.Message;
                return TextureHandle.nullHandle;
            }
        }

        private void RecordVisibility(CommandBuffer cmd,LightFrame light)
        {
            cmd.SetRenderTarget(visibility,visibilityDepth);
            cmd.SetViewport(new Rect(0,0,visibility.width,visibility.height));
            cmd.ClearRenderTarget(true,true,Color.clear);
            cmd.SetGlobalMatrix(ViewProjection,light.VP);
            cmd.SetGlobalVector(LightDirection,light.ToLight);
            cmd.SetGlobalVector("_BurpeLightEye",light.Eye);
            RecordGeometry(cmd,2,-1);
        }

        // A projected bounce radius is constant across the orthographic RSM.
        // Partition it once per capture. Dense near samples and progressively
        // wider outer cells integrate the projected area without a full scan.
        private readonly Vector4[] gatherOffsets = new Vector4[121];
        private int gatherCount;
        private void PrepareGatherOffsets(float distance, Vector2 size)
        {
            int rings = mapSize <= 24 ? 2 : mapSize <= 48 ? 3 : 5;
            Vector2Int Cell(int index, float span)
            {
                if (index == 0) return new Vector2Int(0,1);
                int radius = Mathf.Min(mapSize, Mathf.CeilToInt(distance * mapSize / span));
                int lo = 1 << (Math.Abs(index)-1);
                int hi = Math.Abs(index) == rings ? radius : Math.Min(radius, 2*lo-1);
                return new Vector2Int(Math.Sign(index)*((lo+hi)/2),Math.Max(0,hi-lo+1));
            }
            gatherCount = 0;
            for (int y = -rings; y <= rings; ++y)
            for (int x = -rings; x <= rings; ++x)
            {
                var u = Cell(x,size.x);
                var v = Cell(y,size.y);
                int area = u.y*v.y;
                if (area > 0) gatherOffsets[gatherCount++] = new Vector4(u.x,v.x,area,0);
            }
        }

        private void RecordGather(RasterCommandBuffer cmd,GatherData data)
        {
            inputs.Clear();
            inputs.SetMatrix(ViewProjection,data.Projection);
            inputs.SetVectorArray("_BurpeGatherOffsets",gatherOffsets);
            inputs.SetInteger("_BurpeGatherCount",gatherCount);
            inputs.SetMatrix("_BurpeReceiverView",data.View);
            inputs.SetMatrix("_BurpeLightVP",data.Light.VP);
            inputs.SetVector(LightDirection,data.Light.ToLight);
            inputs.SetVector("_BurpeLightEye",data.Light.Eye);
            inputs.SetFloat("_BurpeVisibilityTexel",Mathf.Max(data.Light.Size.x,data.Light.Size.y)/visibility.width);
            inputs.SetInteger("_BurpeVisibilitySize",visibility.width);
            inputs.SetInteger("_BurpeVisibilitySteps",data.Steps);
            inputs.SetFloat("_BurpeIntensity",data.Intensity);
            inputs.SetFloat("_BurpeMaximumDistance",data.Distance);
            foreach(var draw in draws)
            {
                if (!draw.Receives || (data.Layers & (1 << draw.Layer)) == 0 ||
                    !GeometryUtility.TestPlanesAABB(receiverFrustum, draw.Bounds)) continue;
                draw.Surface.BindCapture(inputs, draw.Mesh.HasVertexAttribute(VertexAttribute.Tangent));
                inputs.SetFloat("_BurpePreserveAmbient", data.PreserveAmbient ? 1 : 0);
                cmd.DrawMesh(draw.Mesh, draw.Transform, material, draw.Submesh, 3, inputs);
            }
            inputs.Clear();
        }

        private void EnsureGraphTargets(int visibilitySize,int width,int height)
        {
            if(captureHandles[0]==null)
            {
                captureHandles[0]=RTHandles.Alloc(positions);captureHandles[1]=RTHandles.Alloc(normals);
                captureHandles[2]=RTHandles.Alloc(flux);captureHandles[3]=RTHandles.Alloc(depth);
            }
            if(!EnsureCreated(positions)||!EnsureCreated(normals)||!EnsureCreated(flux)||!EnsureCreated(depth))
                throw new InvalidOperationException("Could not allocate the RSM attachments.");
            Ensure(ref visibility,ref visibilityHandle,"BURP-E secondary depth",visibilitySize,visibilitySize,RenderTextureFormat.RFloat,0);
            Ensure(ref visibilityDepth,ref visibilityDepthHandle,"BURP-E secondary depth attachment",visibilitySize,visibilitySize,RenderTextureFormat.Depth,24);
            material.SetTexture("_BurpeVisibilityDepth",visibility);
            Ensure(ref receiver,ref receiverHandle,"BURP-E diffuse irradiance",width,height,RenderTextureFormat.ARGBHalf,0);
            Ensure(ref receiverDepth,ref receiverDepthHandle,"BURP-E receiver depth attachment",width,height,RenderTextureFormat.Depth,24);
        }

        private static void Ensure(ref RenderTexture texture,ref RTHandle handle,string label,
            int width,int height,RenderTextureFormat format,int depthBits)
        {
            if(texture&&texture.width==width&&texture.height==height&&EnsureCreated(texture))return;
            handle?.Release();
            handle=null;
            Destroy(texture);
            texture=new RenderTexture(width,height,depthBits,format,RenderTextureReadWrite.Linear)
                {name=label,filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.HideAndDontSave};
            if(!texture.Create())throw new InvalidOperationException("Could not allocate "+label);
            handle=RTHandles.Alloc(texture);
        }

        private void DisposeGraphTargets()
        {
            foreach(var handle in captureHandles)handle?.Release();
            visibilityHandle?.Release();visibilityDepthHandle?.Release();
            receiverHandle?.Release();receiverDepthHandle?.Release();
            Destroy(visibility);Destroy(visibilityDepth);Destroy(receiver);Destroy(receiverDepth);
        }
    }
}
