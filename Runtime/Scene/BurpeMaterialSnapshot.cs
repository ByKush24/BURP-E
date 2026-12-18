// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using UnityEngine;

namespace ByKush.BURPE
{
    // Exact authored-input capture, NOT a shading implementation. Capture once per
    // unique material per refresh; never instantiate Renderer.material.
    public sealed class BurpeMaterialSnapshot
    {
        public enum Model{Unsupported,UrpLit,OpenPbr,Autodesk}
        public readonly Material Material;
        public readonly Shader Shader;
        public readonly Model Kind;
        public readonly int Queue;
        public readonly bool AlphaClip,Transparent;
        public readonly float[] Scalars;
        public readonly Vector4[] Colors;
        public readonly TextureSlot[] Textures;
        public readonly string[] Keywords;
        public static readonly string[] ScalarNames={
            "_WorkflowMode","_Metallic","_Smoothness","_SmoothnessTextureChannel","_Roughness",
            "_RoughnessSource","_RoughnessChannel","_RoughnessInvert","_MetalnessChannel","_OcclusionChannel",
            "_SpecularIOR","_SpecularWeight","_BumpScale","_OcclusionStrength","_ClearCoatMask","_CoatRoughness",
            "_ClearCoatSmoothness","_AlphaClip","_Cutoff","_Cull","_ReceiveShadows","_Surface",
            "_BaseActive","_MetalActive","_RoughActive","_NormalActive","_AOActive","_EmissionActive",
            "_PackedAO","_PackedRough","_PackedMetal","_PackedAOInvert","_PackedRoughInvert","_PackedMetalInvert",
            "_SpecularAA","_SurfaceDebug","_Parallax","_DetailAlbedoMapScale","_DetailNormalMapScale"};
        public static readonly string[] ColorNames={"_BaseColor","_SpecColor","_EmissionColor"};
        public static readonly string[] TextureNames={"_BaseMap","_MetallicGlossMap","_SpecGlossMap","_RoughnessMap",
            "_BumpMap","_OcclusionMap","_EmissionMap","_PackedMap","_ParallaxMap","_DetailMask","_DetailAlbedoMap","_DetailNormalMap"};
        public readonly struct TextureSlot
        {
            public readonly Texture Texture;
            public readonly Vector2 Scale,Offset;
            public readonly uint UpdateCount;
            public TextureSlot(Texture t,Vector2 scale,Vector2 offset)
            {Texture=t;Scale=scale;Offset=offset;UpdateCount=t?t.updateCount:0;}
            public bool Same(TextureSlot b)=>Texture==b.Texture&&Scale.Equals(b.Scale)&&Offset.Equals(b.Offset)&&UpdateCount==b.UpdateCount;
        }
        public BurpeMaterialSnapshot(Material m)
        {
            Material=m;Shader=m?m.shader:null;
            string name=Shader?Shader.name:"";
            Kind=name=="Universal Render Pipeline/Lit"?Model.UrpLit:name=="ByKush/OpenPBR Realtime"?Model.OpenPbr:
                name=="Universal Render Pipeline/Autodesk Interactive/AutodeskInteractive" ||
                name=="Parallax/First Person/FPSArmsAutodesk" ? Model.Autodesk : Model.Unsupported;
            Queue=m?m.renderQueue:0;
            Scalars=new float[ScalarNames.Length];Colors=new Vector4[ColorNames.Length];Textures=new TextureSlot[TextureNames.Length];
            for(int i=0;i<Scalars.Length;i++)Scalars[i]=m&&m.HasProperty(ScalarNames[i])?m.GetFloat(ScalarNames[i]):float.NaN;
            for(int i=0;i<Colors.Length;i++)Colors[i]=m&&m.HasProperty(ColorNames[i])?(Vector4)m.GetColor(ColorNames[i]):Vector4.zero;
            for(int i=0;i<Textures.Length;i++)
            {
                string p=TextureNames[i];
                if(m&&m.HasProperty(p))Textures[i]=new TextureSlot(m.GetTexture(p),m.GetTextureScale(p),m.GetTextureOffset(p));
            }
            // Autodesk Interactive and the first-person graph share inputs.
            // Normalize them into the same snapshot used for Lit/OpenPBR maps.
            if (Kind == Model.Autodesk)
            {
                Colors[0] = m.GetColor("_Color");
                Vector2 scale = m.GetVector("_UvTiling"), offset = m.GetVector("_UvOffset");
                void Map(string slot,string texture,string toggle)
                {
                    bool use = m.HasProperty(toggle) && m.GetFloat(toggle) > .5f;
                    Textures[Array.IndexOf(TextureNames,slot)] = new TextureSlot(use ? m.GetTexture(texture) : null,scale,offset);
                }
                Map("_BaseMap","_MainTex","_UseColorMap");
                Map("_MetallicGlossMap","_MetallicGlossMap","_UseMetallicMap");
                Map("_BumpMap","_BumpMap","_UseNormalMap");
                Map("_EmissionMap","_EmissionMap","_UseEmissiveMap");
            }
            var enabled=m?m.enabledKeywords:Array.Empty<UnityEngine.Rendering.LocalKeyword>();
            Keywords=new string[enabled.Length];for(int i=0;i<enabled.Length;i++)Keywords[i]=enabled[i].name;
            Array.Sort(Keywords,StringComparer.Ordinal);
            AlphaClip=m&&(m.IsKeywordEnabled("_ALPHATEST_ON")||ScalarEnabled("_AlphaClip"));
            Transparent=Queue>=3000||(m&&m.HasProperty("_Surface")&&m.GetFloat("_Surface")>.5f);
        }

        // Authored base tint (before metallic splitting) and the shaded emission tint.
        // Unity uploads ordinary Color properties as linear in a Linear project, while
        // the installed shaders' HDR emission property goes to the shader unchanged.
        internal bool TryGetDiffuseSurface(out Vector4 diffuse,out Vector4 emission,out string failure)
        {
            diffuse=emission=Vector4.zero;
            failure="";
            if(Kind==Model.Unsupported||Transparent||AlphaClip)
            {
                failure="only opaque, unclipped URP Lit and OpenPBR surfaces are supported";
                return false;
            }

            bool urp=Kind==Model.UrpLit;
            bool emits=!urp||Keyword("_EMISSION");
            string unsupportedMap=null;
            if((urp||ScalarEnabled("_BaseActive"))&&HasTexture("_BaseMap"))
                unsupportedMap="_BaseMap";
            else if(emits&&(urp||ScalarEnabled("_EmissionActive"))&&HasTexture("_EmissionMap"))
                unsupportedMap="_EmissionMap";
            else if((urp?Keyword("_NORMALMAP"):ScalarEnabled("_NormalActive"))&&HasTexture("_BumpMap"))
                unsupportedMap="_BumpMap";
            else if(urp&&(Keyword("_DETAIL_MULX2")||Keyword("_DETAIL_SCALED"))&&
                    (HasTexture("_DetailAlbedoMap")||HasTexture("_DetailNormalMap")))
                unsupportedMap="detail maps";
            else if(urp&&Keyword("_PARALLAXMAP")&&HasTexture("_ParallaxMap"))
                unsupportedMap="_ParallaxMap";
            else if(urp&&Keyword("_METALLICSPECGLOSSMAP")&&
                    HasTexture(Keyword("_SPECULAR_SETUP")?"_SpecGlossMap":"_MetallicGlossMap"))
                unsupportedMap="metallic/specular map";
            else if(!urp&&ScalarEnabled("_MetalActive")&&
                    HasTexture(Keyword("_OPENPBR_PACKED")?"_PackedMap":"_MetallicGlossMap"))
                unsupportedMap="metallic map";
            if(unsupportedMap!=null)
            {
                failure=$"textured surface attribute {unsupportedMap} is outside the scalar diagnostic";
                return false;
            }

            var albedo=((Color)Colors[0]).linear;
            float metal=Scalars[Array.IndexOf(ScalarNames,"_Metallic")];
            float diffuseFraction=1f-Mathf.Clamp01(metal);
            if(urp&&Keyword("_SPECULAR_SETUP"))
            {
                Color specular=((Color)Colors[1]).linear;
                diffuseFraction=1f-Mathf.Clamp01(specular.maxColorComponent);
            }
            diffuse=new Vector4(albedo.r*diffuseFraction,albedo.g*diffuseFraction,albedo.b*diffuseFraction,1f);
            if(emits)
                emission=new Vector4(Colors[2].x,Colors[2].y,Colors[2].z,0f);
            if(!FiniteRgb(diffuse)||!FiniteRgb(emission))
            {
                failure="nonfinite or negative surface color";
                return false;
            }
            return true;
        }

        internal void GetReflectionSurface(out Vector4 tint, out Vector4 emission,
            out TextureSlot baseMap, out TextureSlot emissionMap, out float cutoff)
        {
            bool lit = Kind == Model.UrpLit;
            bool autodesk = Kind == Model.Autodesk;
            bool emits = !lit || Keyword("_EMISSION");
            tint = ((Color)Colors[0]).linear * (1f - Mathf.Clamp01(Scalar("_Metallic")));
            tint.w = Colors[0].w;
            cutoff = AlphaClip ? Scalar("_Cutoff", .5f) : -1;
            emission = emits ? Colors[2] : Vector4.zero;
            baseMap = lit || autodesk || ScalarEnabled("_BaseActive") ? Textures[0] : default;
            emissionMap = emits && (lit || autodesk || ScalarEnabled("_EmissionActive"))
                ? Textures[Array.IndexOf(TextureNames,"_EmissionMap")] : default;
        }

        internal void BindCapture(MaterialPropertyBlock block, bool hasTangents)
        {
            bool lit = Kind == Model.UrpLit;
            bool autodesk = Kind == Model.Autodesk;
            bool supported = Kind != Model.Unsupported;
            bool packed = !lit && Keyword("_OPENPBR_PACKED");
            bool specular = lit && Keyword("_SPECULAR_SETUP");
            block.SetVector("_BurpeSurfaceTint", supported ? (Vector4)((Color)Colors[0]).linear : Vector4.zero);
            block.SetVector("_BurpeSurfaceEmission", supported && (!lit || Keyword("_EMISSION")) ? Colors[2] : Vector4.zero);
            block.SetVector("_BurpeSurfaceMetal", new Vector4(
                specular ? ((Color)Colors[1]).linear.maxColorComponent : Scalar("_Metallic"),
                lit || autodesk ? 0 : Scalar(packed ? "_PackedMetal" : "_MetalnessChannel"),
                packed ? Scalar("_PackedMetalInvert") : 0, specular ? 1 : 0));
            block.SetVector("_BurpeSurfaceFlags", new Vector4(1, supported && AlphaClip ? Scalar("_Cutoff") : -1,
                Scalar("_BumpScale",1f), Scalar("_Cull",2f)));
            BindMap(block, "_BurpeBaseMap", "_BaseMap", supported && (lit || autodesk || ScalarEnabled("_BaseActive") || AlphaClip));
            BindMap(block, "_BurpeMetalMap", packed ? "_PackedMap" : specular ? "_SpecGlossMap" : "_MetallicGlossMap",
                supported && (autodesk || (lit ? Keyword("_METALLICSPECGLOSSMAP") : ScalarEnabled("_MetalActive"))));
            BindMap(block, "_BurpeNormalMap", "_BumpMap", hasTangents && supported &&
                (autodesk || (lit ? Keyword("_NORMALMAP") : ScalarEnabled("_NormalActive"))));
            BindMap(block, "_BurpeEmitMap", "_EmissionMap",
                supported && (autodesk || (lit ? Keyword("_EMISSION") : ScalarEnabled("_EmissionActive"))));
        }

        private float Scalar(string name, float fallback=0)
        {
            float value = Scalars[Array.IndexOf(ScalarNames, name)];
            return float.IsFinite(value) ? value : fallback;
        }

        private void BindMap(MaterialPropertyBlock block, string target, string source, bool enabled)
        {
            var slot = Textures[Array.IndexOf(TextureNames, source)];
            enabled &= slot.Texture && slot.Texture.dimension == UnityEngine.Rendering.TextureDimension.Tex2D;
            block.SetTexture(target, enabled ? slot.Texture : Texture2D.whiteTexture);
            block.SetVector(target + "ST", new Vector4(slot.Scale.x, slot.Scale.y, slot.Offset.x, slot.Offset.y));
            block.SetFloat(target + "Active", enabled ? 1 : 0);
        }

        private bool ScalarEnabled(string name)=>Scalars[Array.IndexOf(ScalarNames,name)]>.5f;
        private bool HasTexture(string name)=>Textures[Array.IndexOf(TextureNames,name)].Texture!=null;
        private bool Keyword(string name)=>Array.BinarySearch(Keywords,name,StringComparer.Ordinal)>=0;
        private static bool FiniteRgb(Vector4 value)=>float.IsFinite(value.x)&&float.IsFinite(value.y)&&
            float.IsFinite(value.z)&&value.x>=0f&&value.y>=0f&&value.z>=0f;
        public bool Same(BurpeMaterialSnapshot b)
        {
            if(b==null||Material!=b.Material||Shader!=b.Shader||Kind!=b.Kind||Queue!=b.Queue||
                AlphaClip!=b.AlphaClip||Transparent!=b.Transparent||Keywords.Length!=b.Keywords.Length)return false;
            for(int i=0;i<Scalars.Length;i++)if(!Scalars[i].Equals(b.Scalars[i]))return false;
            for(int i=0;i<Colors.Length;i++)if(!Colors[i].Equals(b.Colors[i]))return false;
            for(int i=0;i<Textures.Length;i++)if(!Textures[i].Same(b.Textures[i]))return false;
            for(int i=0;i<Keywords.Length;i++)if(Keywords[i]!=b.Keywords[i])return false;
            return true;
        }
    }
}
