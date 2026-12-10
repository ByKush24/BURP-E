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
        public enum Model{Unsupported,UrpLit,OpenPbr}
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
            Kind=name=="Universal Render Pipeline/Lit"?Model.UrpLit:name=="ByKush/OpenPBR Realtime"?Model.OpenPbr:Model.Unsupported;
            Queue=m?m.renderQueue:0;
            Scalars=new float[ScalarNames.Length];Colors=new Vector4[ColorNames.Length];Textures=new TextureSlot[TextureNames.Length];
            for(int i=0;i<Scalars.Length;i++)Scalars[i]=m&&m.HasProperty(ScalarNames[i])?m.GetFloat(ScalarNames[i]):float.NaN;
            for(int i=0;i<Colors.Length;i++)Colors[i]=m&&m.HasProperty(ColorNames[i])?(Vector4)m.GetColor(ColorNames[i]):Vector4.zero;
            for(int i=0;i<Textures.Length;i++)
            {
                string p=TextureNames[i];
                if(m&&m.HasProperty(p))Textures[i]=new TextureSlot(m.GetTexture(p),m.GetTextureScale(p),m.GetTextureOffset(p));
            }
            var enabled=m?m.enabledKeywords:Array.Empty<UnityEngine.Rendering.LocalKeyword>();
            Keywords=new string[enabled.Length];for(int i=0;i<enabled.Length;i++)Keywords[i]=enabled[i].name;
            Array.Sort(Keywords,StringComparer.Ordinal);
            AlphaClip=m&&m.IsKeywordEnabled("_ALPHATEST_ON");
            Transparent=Queue>=3000||(m&&m.HasProperty("_Surface")&&m.GetFloat("_Surface")>.5f);
        }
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
