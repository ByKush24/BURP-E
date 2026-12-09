Shader "Hidden/BURP-E/Reflections"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            ZWrite Off ZTest Always Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            float4 _BurpeSettings;
            float _BurpeDebug;

            bool IsSky(float depth)
            {
            #if UNITY_REVERSED_Z
                return depth <= 0.00001;
            #else
                return depth >= 0.99999;
            #endif
            }

            float3 WorldAt(float2 uv, float depth)
            {
            #if !UNITY_REVERSED_Z
                depth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, depth);
            #endif
                return ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                half4 baseColor = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
                float depth = SampleSceneDepth(uv);
                if (IsSky(depth)) return _BurpeDebug > 0.5 ? half4(0,0,0,1) : baseColor;
                float3 p = WorldAt(uv, depth);
                float3 n = normalize(SampleSceneNormals(uv));
                float3 v = GetWorldSpaceNormalizeViewDir(p);
                float3 ray = reflect(-v, n);
                float stride = _BurpeSettings.z / max(1.0, _BurpeSettings.y);
                float3 origin = p + n * max(0.03, _BurpeSettings.w * 0.25);
                float2 hitUV = 0;
                float hit = 0;
                float previousDelta = -1;
                [loop] for (int i = 0; i < (int)_BurpeSettings.y; ++i)
                {
                    float3 q = origin + ray * (stride * (i + 1));
                    float4 clip = TransformWorldToHClip(q);
                    if (clip.w <= 0) break;
                    float4 screen = ComputeScreenPos(clip);
                    float2 sampleUV = screen.xy / screen.w;
                    if (any(sampleUV <= 0.001) || any(sampleUV >= 0.999)) break;
                    float sceneDepth = SampleSceneDepth(sampleUV);
                    if (IsSky(sceneDepth)) { previousDelta = -1; continue; }
                    float3 scene = WorldAt(sampleUV, sceneDepth);
                    float delta = -TransformWorldToView(q).z + TransformWorldToView(scene).z;
                    if (delta >= 0 && delta < _BurpeSettings.w && previousDelta < 0)
                    {
                        hitUV = sampleUV;
                        hit = 1;
                        break;
                    }
                    previousDelta = delta;
                }
                if (_BurpeDebug > 0.5) return half4(hit, hit, hit, 1);
                if (hit == 0) return baseColor;
                float2 edge = min(hitUV, 1 - hitUV);
                float fade = saturate(min(edge.x, edge.y) * 12);
                float fresnel = 0.04 + 0.96 * pow(1 - saturate(dot(n,v)), 5);
                half3 reflected = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, hitUV).rgb;
                return half4(lerp(baseColor.rgb, reflected, saturate(_BurpeSettings.x * fresnel * fade)), baseColor.a);
            }
            ENDHLSL
        }
    }
}
