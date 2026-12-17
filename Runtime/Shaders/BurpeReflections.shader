// SPDX-License-Identifier: Apache-2.0
Shader "Hidden/BURP-E/Reflections"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            ZTest Always ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Fragment
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/GBufferCommon.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            TEXTURE2D_FLOAT(_BurpeTraceDepth);
            TEXTURE2D(_BurpeTraceNormals);
            TEXTURE2D(_BurpeTraceFlags);
            float4 _BurpeTraceSettings;

            float ReadDepth(float2 uv)
            {
                return SAMPLE_TEXTURE2D_LOD(_BurpeTraceDepth, sampler_PointClamp, uv, 0).r;
            }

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

            float EyeDepthAt(float2 uv, float depth)
            {
                return unity_OrthoParams.w > 0.5 ? -TransformWorldToView(WorldAt(uv, depth)).z :
                    LinearEyeDepth(depth, _ZBufferParams);
            }

            float3 DecodeNormal(float2 uv)
            {
                return SafeNormalize(UnpackGBufferNormal(
                    SAMPLE_TEXTURE2D_LOD(_BurpeTraceNormals, sampler_PointClamp, uv, 0).rgb));
            }

            // Perspective-correct screen march and binary refinement from the archived BURP-E SSR.
            bool TraceScreen(float3 origin, float3 ray, float2 receiverUV, out float2 hitUV, out float hitError)
            {
                hitUV=0; hitError=0;
                float3 endPoint = origin + ray * _BurpeTraceSettings.z;
                float3 a = TransformWorldToView(origin);
                float3 b = TransformWorldToView(endPoint);
                float nearZ = -_ProjectionParams.y * 1.01;
                if (a.z >= nearZ) return false;
                if (b.z > nearZ)
                    b = lerp(a, b, saturate((nearZ-a.z)/(b.z-a.z)));
                float4 ca = mul(UNITY_MATRIX_P, float4(a,1));
                float4 cb = mul(UNITY_MATRIX_P, float4(b,1));
                float2 ua = ComputeScreenPos(ca).xy / ca.w;
                float2 ub = ComputeScreenPos(cb).xy / cb.w;
                float2 dir = ub-ua;
                float2 boundary = lerp(float2(0.001,0.001),float2(0.999,0.999),step(0,dir));
                float2 limit = (boundary-ua)/(dir + (step(0,dir)*2-1)*1e-6);
                float endT = saturate(min(limit.x,limit.y));
                if (any(ua<=0) || any(ua>=1)) return false;
                if (endT <= 0.0001) endT = 0;
                float2 span = dir*endT*_ScaledScreenParams.xy;
                float pixels = max(abs(span.x),abs(span.y));
                float count = min(_BurpeTraceSettings.y, max(1.0, ceil(pixels/2.0)));
                float ka = rcp(ca.w), kb = rcp(cb.w);
                float za = -a.z*ka, zb = -b.z*kb;
                hitUV = 0;
                float hit = 0;
                float prevT = 0;
                hitError = 0;
                bool front = false;
                [loop] for (int i=1; i <= (int)count && endT > 0.0001; ++i)
                {
                    float t = endT*i/count;
                    float2 suv = lerp(ua,ub,t);
                    if (any(suv <= 0.001) || any(suv >= 0.999)) break;
                    float sd = ReadDepth(suv);
                    if (IsSky(sd)) { front=false; prevT=t; continue; }
                    float rz = lerp(za,zb,t)/lerp(ka,kb,t);
                    float delta = rz - EyeDepthAt(suv, sd);
                    if (delta < 0) front=true;
                    else if (front)
                    {
                        float lo=prevT, hi=t;
                        [unroll] for(int j=0;j<5;++j)
                        {
                            float m=(lo+hi)*0.5;
                            float2 mu=lerp(ua,ub,m);
                            float md=ReadDepth(mu);
                            float mz=lerp(za,zb,m)/lerp(ka,kb,m);
                            if(IsSky(md) || mz-EyeDepthAt(mu, md)<0) lo=m;
                            else hi=m;
                        }
                        float2 hu=lerp(ua,ub,hi);
                        float hd=ReadDepth(hu);
                        float hz=lerp(za,zb,hi)/lerp(ka,kb,hi);
                        float error=hz-EyeDepthAt(hu, hd);
                        float3 hp=WorldAt(hu,hd);
                        float3 hn=DecodeNormal(hu);
                        float travel=dot(hp-origin,ray);
                        float separation=length(hp-origin-ray*travel);
                        float footprint=max(0.003,EyeDepthAt(hu,hd)*4.0/max(_ScaledScreenParams.y,1));
                        if(!IsSky(hd) && error>=0 && error<min(_BurpeTraceSettings.w,footprint*2) &&
                           travel>0.02 && separation<min(_BurpeTraceSettings.w,footprint*2) && dot(hn,-ray)>0.02 &&
                           length((hu-receiverUV)*_ScaledScreenParams.xy)>2.0)
                        { hitUV=hu; hit=1; hitError=error; break; }
                        front=false;
                    }
                    prevT=t;
                }
                return hit > 0.5;
            }


            half4 Fragment(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                float depth = ReadDepth(uv);
                if (IsSky(depth)) return 0;
                float4 packedNormal = SAMPLE_TEXTURE2D_LOD(_BurpeTraceNormals, sampler_PointClamp, uv, 0);
                uint flags = UnpackGBufferMaterialFlags(
                    SAMPLE_TEXTURE2D_LOD(_BurpeTraceFlags, sampler_PointClamp, uv, 0).a);
                float3 normal = DecodeNormal(uv);
                if (packedNormal.a < 0.15 || dot(normal, normal) < .5 ||
                    (flags & kMaterialFlagSpecularHighlightsOff) != 0)
                    return 0;

                float3 surface = WorldAt(uv, depth);
                float3 direction = reflect(-GetWorldSpaceNormalizeViewDir(surface), normal);
                float3 origin = surface + normal * max(.015, EyeDepthAt(uv, depth) * .001);
                float2 hit;
                float error;
                if (TraceScreen(origin, direction, uv, hit, error))
                    return half4(SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, hit, 0).rgb, 1);
                return half4(0, 0, 0, -1);
            }
            ENDHLSL
        }
        Pass
        {
            ZTest Always ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Routes
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            half4 Routes(Varyings input) : SV_Target
            {
                float route = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, input.texcoord, 0).a;
                if (route > 1.5) return half4(1, .25, 0, 1);
                if (route > 0) return half4(0, 1, 0, 1);
                if (route < 0) return half4(0, .1, 1, 1);
                return half4(0, 0, 0, 1);
            }
            ENDHLSL
        }
    }
}
