// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ByKush.BURPE
{
    // Pull-based correctness reference. Refresh discovers live Unity objects at the
    // call site, independent of camera visibility. Not wired into any render loop.
    // Full discovery cost is deliberately measurable; do not call per camera.
    public sealed class BurpeSceneRegistry
    {
        public enum GeometryState{MeshCandidate,MissingMesh,UnsupportedLayout,UnsupportedMaterial,PropertyBlock,StaticBatch,Lod,Skinned,Terrain,Other}
        public enum ChangeKind{Added,Changed,Removed}
        public readonly struct DirtyChange
        {
            public readonly ulong Id;
            public readonly ChangeKind Kind;
            public readonly bool IsLight,Global;
            public readonly Bounds? OldBounds,NewBounds;
            public DirtyChange(ulong id,ChangeKind kind,bool light,bool global,Bounds? oldBounds,Bounds? newBounds)
            {Id=id;Kind=kind;IsLight=light;Global=global;OldBounds=oldBounds;NewBounds=newBounds;}
        }
        public sealed class Geometry
        {
            public ulong Id{get;internal set;}
            public Component Source{get;internal set;}
            public Mesh Mesh{get;internal set;}
            public BurpeMeshLayout Layout{get;internal set;}
            public Bounds Bounds{get;internal set;}
            public Matrix4x4 LocalToWorld{get;internal set;}
            public GeometryState State{get;internal set;}
            public uint RenderingLayers{get;internal set;}
            public int Layer{get;internal set;}
            public ShadowCastingMode ShadowMode{get;internal set;}
            public bool ReceiveShadows{get;internal set;}
            public BurpeMaterialSnapshot[] Materials{get;internal set;}
            internal bool Seen;
        }
        public sealed class LightRecord
        {
            public ulong Id{get;internal set;}
            public Light Source{get;internal set;}
            public LightType Type{get;internal set;}
            public Vector3 Position{get;internal set;}
            public Quaternion Rotation{get;internal set;}
            public Color Color{get;internal set;}
            public float Intensity{get;internal set;}
            public float Range{get;internal set;}
            public float Outer{get;internal set;}
            public float Inner{get;internal set;}
            public float Temperature{get;internal set;}
            public bool UseTemperature{get;internal set;}
            public LightShadows Shadows{get;internal set;}
            public float ShadowStrength{get;internal set;}
            public float ShadowBias{get;internal set;}
            public float ShadowNormalBias{get;internal set;}
            public int CullingMask{get;internal set;}
            public uint RenderingLayers{get;internal set;}
            public Texture Cookie{get;internal set;}
            public uint CookieUpdate{get;internal set;}
            public LightmapBakeType BakeType{get;internal set;}
            public bool Supported=>Type==LightType.Directional||Type==LightType.Point||Type==LightType.Spot;
            public bool Global=>Type==LightType.Directional||!Supported;
            public Bounds Bounds=>new Bounds(Position,Vector3.one*(2*Mathf.Max(0,Range)));
            internal bool Seen;
        }
        private readonly Dictionary<Component,Geometry> geometry=new Dictionary<Component,Geometry>();
        private readonly Dictionary<Light,LightRecord> lights=new Dictionary<Light,LightRecord>();
        private readonly Dictionary<Mesh,BurpeMeshLayout> meshes=new Dictionary<Mesh,BurpeMeshLayout>();
        private readonly Dictionary<Material,BurpeMaterialSnapshot> materials=new Dictionary<Material,BurpeMaterialSnapshot>();
        private readonly List<Material> scratch=new List<Material>();
        private readonly List<Component> deadGeometry=new List<Component>();
        private readonly List<Light> deadLights=new List<Light>();
        private readonly List<DirtyChange> changes=new List<DirtyChange>();
        private readonly HashSet<Mesh> explicitlyDirtyMeshes=new HashSet<Mesh>();
        private ulong nextId=1;
        private static readonly BurpeSceneRegistry Gameplay = new();
        private static int gameplayFrame = -1;

        internal static BurpeSceneRegistry RefreshGameplay()
        {
            if (!Application.isPlaying || gameplayFrame != Time.frameCount)
            {
                Gameplay.Refresh(null, inspectRawMeshes:false);
                gameplayFrame = Time.frameCount;
            }
            return Gameplay;
        }

        public ulong Revision{get;private set;}
        public IReadOnlyDictionary<Component,Geometry> Geometries=>geometry;
        public IReadOnlyDictionary<Light,LightRecord> Lights=>lights;
        public IReadOnlyList<DirtyChange> Changes=>changes;
        public int UniqueMeshCount=>meshes.Count;
        public int UniqueMaterialCount=>materials.Count;

        // A same-layout procedural vertex mutation is not observable reliably via public
        // Mesh metadata. This hook is optional for custom mesh writers, not registration.
        public void NotifyMeshChanged(Mesh mesh){if(mesh)explicitlyDirtyMeshes.Add(mesh);}
        public void Refresh(Scene? scope=null) => Refresh(scope, inspectRawMeshes:true);

        private void Refresh(Scene? scope, bool inspectRawMeshes)
        {
            changes.Clear();meshes.Clear();materials.Clear();
            foreach(var item in geometry.Values)item.Seen=false;
            foreach(var item in lights.Values)item.Seen=false;
            foreach(var renderer in UnityEngine.Object.FindObjectsByType<Renderer>())
            {
                if(!renderer||!renderer.enabled||renderer.forceRenderingOff||!renderer.gameObject.activeInHierarchy||
                    !renderer.gameObject.scene.IsValid()||!renderer.gameObject.scene.isLoaded||(scope.HasValue&&!renderer.gameObject.scene.Equals(scope.Value)))continue;
                CaptureRenderer(renderer,inspectRawMeshes);
            }
            foreach(var terrain in UnityEngine.Object.FindObjectsByType<Terrain>())
            {
                if(!terrain||!terrain.isActiveAndEnabled||!terrain.drawHeightmap||!terrain.terrainData||
                    !terrain.gameObject.scene.IsValid()||!terrain.gameObject.scene.isLoaded||(scope.HasValue&&!terrain.gameObject.scene.Equals(scope.Value)))continue;
                var b=terrain.terrainData.bounds;b.center+=terrain.transform.position;
                CaptureGeometry(terrain,null,null,b,terrain.transform.localToWorldMatrix,GeometryState.Terrain,
                    0,terrain.gameObject.layer,ShadowCastingMode.On,true,Array.Empty<BurpeMaterialSnapshot>(),inspectRawMeshes);
            }
            foreach(var light in UnityEngine.Object.FindObjectsByType<Light>())
            {
                if(!light||!light.isActiveAndEnabled||!light.gameObject.scene.IsValid()||!light.gameObject.scene.isLoaded||(scope.HasValue&&!light.gameObject.scene.Equals(scope.Value)))continue;
                CaptureLight(light);
            }
            deadGeometry.Clear();
            foreach(var kv in geometry)if(!kv.Value.Seen){deadGeometry.Add(kv.Key);changes.Add(new DirtyChange(kv.Value.Id,ChangeKind.Removed,false,false,kv.Value.Bounds,null));}
            foreach(var key in deadGeometry)geometry.Remove(key);
            deadLights.Clear();
            foreach(var kv in lights)if(!kv.Value.Seen){deadLights.Add(kv.Key);changes.Add(new DirtyChange(kv.Value.Id,ChangeKind.Removed,true,kv.Value.Global,kv.Value.Bounds,null));}
            foreach(var key in deadLights)lights.Remove(key);
            explicitlyDirtyMeshes.Clear();
            if(changes.Count>0)Revision++;
        }
        private void CaptureRenderer(Renderer r,bool inspectRawMeshes)
        {
            Mesh mesh=null;BurpeMeshLayout layout=null;
            GeometryState state;
            if(r is MeshRenderer)
            {
                var filter=r.GetComponent<MeshFilter>();mesh=filter?filter.sharedMesh:null;
                if(!mesh)state=GeometryState.MissingMesh;
                else if (!inspectRawMeshes) state=GeometryState.MeshCandidate;
                else
                {
                    if(!meshes.TryGetValue(mesh,out layout)){layout=new BurpeMeshLayout(mesh);meshes.Add(mesh,layout);}
                    state=layout.SupportsRawPosition?GeometryState.MeshCandidate:GeometryState.UnsupportedLayout;
                    for(int i=0;i<layout.Submeshes.Length;i++)if(!layout.SupportsSubmesh(i))state=GeometryState.UnsupportedLayout;
                }
                if(r.isPartOfStaticBatch)state=GeometryState.StaticBatch;
                else if(r.GetComponentInParent<LODGroup>())state=GeometryState.Lod;
            }
            else if(r is SkinnedMeshRenderer skin){mesh=skin.sharedMesh;state=GeometryState.Skinned;}
            else state=GeometryState.Other;
            scratch.Clear();r.GetSharedMaterials(scratch);
            var slots=new BurpeMaterialSnapshot[scratch.Count];
            for(int i=0;i<slots.Length;i++)
            {
                var material=scratch[i];
                if(material)
                {
                    if(!materials.TryGetValue(material,out var desc)){desc=new BurpeMaterialSnapshot(material);materials.Add(material,desc);}
                    slots[i]=desc;
                }
                if(state==GeometryState.MeshCandidate&&(slots[i]==null||slots[i].Kind==BurpeMaterialSnapshot.Model.Unsupported||slots[i].Transparent))
                    state=GeometryState.UnsupportedMaterial;
            }
            if(inspectRawMeshes&&state==GeometryState.MeshCandidate&&(layout==null||slots.Length!=layout.Submeshes.Length))
                state=GeometryState.UnsupportedMaterial;
            if(state==GeometryState.MeshCandidate&&r.HasPropertyBlock())state=GeometryState.PropertyBlock;
            CaptureGeometry(r,mesh,layout,r.bounds,r.localToWorldMatrix,state,unchecked((uint)r.renderingLayerMask),r.gameObject.layer,
                r.shadowCastingMode,r.receiveShadows,slots,inspectRawMeshes);
        }
        private void CaptureGeometry(Component source,Mesh mesh,BurpeMeshLayout layout,Bounds bounds,Matrix4x4 matrix,
            GeometryState state,uint renderingLayers,int layer,ShadowCastingMode shadowMode,bool receiveShadows,BurpeMaterialSnapshot[] slots,bool inspectRawMeshes)
        {
            bool exists=geometry.TryGetValue(source,out var item);
            if(!exists){item=new Geometry{Id=nextId++,Source=source};geometry.Add(source,item);}
            bool altered=!exists||item.Mesh!=mesh||!item.Bounds.Equals(bounds)||!item.LocalToWorld.Equals(matrix)||
                item.State!=state||item.RenderingLayers!=renderingLayers||item.Layer!=layer||item.ShadowMode!=shadowMode||
                item.ReceiveShadows!=receiveShadows||(mesh&&explicitlyDirtyMeshes.Contains(mesh))||
                (layout==null?item.Layout!=null:!layout.SameLayout(item.Layout))||!SameMaterials(item.Materials,slots);
            // Unqualified deforming/override geometry is not a valid persistent cache.
            // Mark it dirty each refresh until a dedicated capture path exists.
            if(inspectRawMeshes&&(state==GeometryState.Skinned||state==GeometryState.PropertyBlock||state==GeometryState.Terrain))altered=true;
            if(altered)changes.Add(new DirtyChange(item.Id,exists?ChangeKind.Changed:ChangeKind.Added,false,false,exists?item.Bounds:(Bounds?)null,bounds));
            item.Seen=true;item.Mesh=mesh;item.Layout=layout;item.Bounds=bounds;item.LocalToWorld=matrix;item.State=state;
            item.RenderingLayers=renderingLayers;item.Layer=layer;item.ShadowMode=shadowMode;item.ReceiveShadows=receiveShadows;item.Materials=slots;
        }
        private static bool SameMaterials(BurpeMaterialSnapshot[] a,BurpeMaterialSnapshot[] b)
        {
            if(a==null||a.Length!=b.Length)return false;
            for(int i=0;i<a.Length;i++)if(a[i]==null?b[i]!=null:!a[i].Same(b[i]))return false;
            return true;
        }
        private void CaptureLight(Light source)
        {
            bool exists=lights.TryGetValue(source,out var old);
            var item=new LightRecord{Id=exists?old.Id:nextId++,Source=source,Type=source.type,
                Position=source.transform.position,Rotation=source.transform.rotation,Color=source.color,
                Intensity=source.intensity,Range=source.range,Outer=source.spotAngle,Inner=source.innerSpotAngle,
                Temperature=source.colorTemperature,UseTemperature=source.useColorTemperature,Shadows=source.shadows,
                ShadowStrength=source.shadowStrength,ShadowBias=source.shadowBias,ShadowNormalBias=source.shadowNormalBias,
                CullingMask=source.cullingMask,RenderingLayers=unchecked((uint)source.renderingLayerMask),Cookie=source.cookie,
                CookieUpdate=source.cookie?source.cookie.updateCount:0,BakeType=source.bakingOutput.lightmapBakeType,Seen=true};
            if(!exists||!SameLight(old,item))changes.Add(new DirtyChange(item.Id,exists?ChangeKind.Changed:ChangeKind.Added,true,
                item.Global||(exists&&old.Global),exists?old.Bounds:(Bounds?)null,item.Bounds));
            lights[source]=item;
        }
        private static bool SameLight(LightRecord a,LightRecord b)=>
            a.Type==b.Type&&a.Position.Equals(b.Position)&&a.Rotation.Equals(b.Rotation)&&a.Color.Equals(b.Color)&&
            a.Intensity.Equals(b.Intensity)&&a.Range.Equals(b.Range)&&a.Outer.Equals(b.Outer)&&a.Inner.Equals(b.Inner)&&
            a.Temperature.Equals(b.Temperature)&&a.UseTemperature==b.UseTemperature&&a.Shadows==b.Shadows&&
            a.ShadowStrength.Equals(b.ShadowStrength)&&a.ShadowBias.Equals(b.ShadowBias)&&a.ShadowNormalBias.Equals(b.ShadowNormalBias)&&
            a.CullingMask==b.CullingMask&&a.RenderingLayers==b.RenderingLayers&&a.Cookie==b.Cookie&&a.CookieUpdate==b.CookieUpdate&&a.BakeType==b.BakeType;
    }
}
