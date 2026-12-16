// SPDX-License-Identifier: Apache-2.0
using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ByKush.BURPE.Editor
{
    internal sealed class BurpeVoxelSliceWindow:EditorWindow
    {
        private const int LiveResolution=32;
        private enum Channel { Occupancy,Albedo,Normal,Emission,Opacity,DirtyBricks }
        private BurpeOccupancyDiagnostic world;
        private Scene scope;
        private Vector3Int liveOrigin=new Vector3Int(-16,-16,-16);
        private int liveZ=16,drawSize,worldZ;
        private Channel channel=Channel.Albedo;
        private bool prepareRaw,fixture;
        private BurpeVoxelSurface[] slice;
        private bool[] dirty;
        private Texture2D image;
        private string status="Capture the active scene or run Live GPU Surface Validation.";
        private bool invalid;

        [MenuItem("Tools/BURP-E/Diagnostics/Open Voxel Surface Slices")]
        private static void Open()=>GetWindow<BurpeVoxelSliceWindow>("Voxel Slices").Show();

        internal static void ShowFixture(int size,Vector3Int origin,int localZ,BurpeVoxelSurface[] data,bool[] dirtyCells)
        {
            var window=GetWindow<BurpeVoxelSliceWindow>("Voxel Slices");
            window.ReleaseWorld();
            window.fixture=true;window.invalid=false;window.drawSize=size;window.worldZ=origin.z+localZ;
            window.slice=data;window.dirty=dirtyCells;
            window.status="Validation fixture after moving the red surface. The green OpenPBR surface is now visible.";
            window.UpdateImage();
            window.Show();
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Active scene capture",EditorStyles.boldLabel);
            liveOrigin=EditorGUILayout.Vector3IntField("Origin cell",liveOrigin);
            prepareRaw=EditorGUILayout.ToggleLeft("Prepare Raw mesh buffer targets",prepareRaw);
            if(GUILayout.Button("Capture active scene (32³, 1 m voxels)"))Capture();
            EditorGUI.BeginChangeCheck();
            liveZ=EditorGUILayout.IntSlider("Local Z",liveZ,0,LiveResolution-1);
            channel=(Channel)EditorGUILayout.EnumPopup("Show",channel);
            if(EditorGUI.EndChangeCheck())
            {
                if(!fixture&&world!=null&&world.Valid)ReadWorldSlice();
                else UpdateImage();
            }
            EditorGUILayout.HelpBox(status,invalid?MessageType.Error:MessageType.Info);
            if(!image||invalid)return;

            EditorGUILayout.LabelField($"XY slice at world cell Z {worldZ}");
            float size=Mathf.Max(32f,Mathf.Min(position.width-24f,position.height-198f));
            var rect=GUILayoutUtility.GetRect(size,size,GUILayout.ExpandWidth(false));
            EditorGUI.DrawPreviewTexture(rect,image,null,ScaleMode.ScaleToFit);
        }

        private void Capture()
        {
            fixture=false;
            var scene=SceneManager.GetActiveScene();
            try
            {
                if(world==null||!scope.Equals(scene))
                {
                    ReleaseWorld();
                    var shader=AssetDatabase.LoadAssetAtPath<ComputeShader>("Packages/com.bykush.burpe/Runtime/Shaders/BurpeLiveOccupancy.compute");
                    world=new BurpeOccupancyDiagnostic(shader,LiveResolution,4,1f,scene);
                    scope=scene;
                }
                if(!world.UpdateForDiagnostic(liveOrigin,prepareRaw))
                    throw new InvalidOperationException(world.Failure);
                status=$"{scene.name} • {world.LastDirtyBricks} dirty bricks • {world.LastDispatches} GPU dispatches";
                invalid=false;
                ReadWorldSlice();
            }
            catch(Exception ex)
            {
                invalid=true;status="Invalid capture. "+ex.Message;slice=null;dirty=null;
                ReleaseImage();
            }
        }

        private void ReadWorldSlice()
        {
            drawSize=LiveResolution;worldZ=world.Origin.z+liveZ;
            slice=world.ReadSlice(liveZ);dirty=new bool[slice.Length];
            for(int y=0;y<drawSize;y++)for(int x=0;x<drawSize;x++)
                dirty[x+drawSize*y]=world.WasLastUpdateDirty(new Vector3Int(x,y,liveZ));
            UpdateImage();
        }

        private void UpdateImage()
        {
            if(slice==null)return;
            if(!image||image.width!=drawSize)
            {
                ReleaseImage();
                image=new Texture2D(drawSize,drawSize,TextureFormat.RGBA32,false,false)
                {name="BURP-E voxel slice",filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.HideAndDontSave};
            }
            var pixels=new Color32[slice.Length];
            for(int i=0;i<pixels.Length;i++)
            {
                var voxel=slice[i];
                if(channel==Channel.DirtyBricks)
                    pixels[i]=dirty[i]?new Color32(227,156,56,255):new Color32(25,28,34,255);
                else if(!voxel.Occupied)
                    pixels[i]=new Color32(17,20,25,255);
                else
                {
                    var albedo=voxel.AlbedoOpacity;
                    var n=voxel.Normal*.5f+Vector3.one*.5f;
                    var e=voxel.Emission;
                    float opacity=albedo.w;
                    pixels[i]=channel switch
                    {
                        Channel.Albedo=>new Color(albedo.x,albedo.y,albedo.z).gamma,
                        Channel.Normal=>new Color(n.x,n.y,n.z),
                        Channel.Emission=>new Color(e.x/(1f+e.x),e.y/(1f+e.y),e.z/(1f+e.z)).gamma,
                        Channel.Opacity=>new Color(opacity,opacity,opacity),
                        _=>Color.white
                    };
                }
            }
            image.SetPixels32(pixels);
            image.Apply(false);
            Repaint();
        }

        private void OnDisable()
        {
            ReleaseWorld();
            ReleaseImage();
        }

        private void ReleaseWorld(){world?.Dispose();world=null;}
        private void ReleaseImage(){if(image)DestroyImmediate(image);image=null;}
    }
}
