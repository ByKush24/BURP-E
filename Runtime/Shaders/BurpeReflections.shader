// SPDX-License-Identifier: Apache-2.0
Shader "Hidden/BURP-E/Reflections"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/GBufferCommon.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
        #include "BurpeReflectionCommon.hlsl"

        TEXTURE2D_FLOAT(_BurpeTraceDepth);
        TEXTURE2D_FLOAT(_BurpeDepthHierarchy);
        TEXTURE2D(_BurpeTraceNormals);
        TEXTURE2D(_BurpeTraceFlags);
        TEXTURE2D(_BurpeRadianceMips);
        float4 _BurpeTraceSettings;
        float4 _BurpeDepthLayout[8];

        float ReadDepth(float2 uv)
        {
            return SAMPLE_TEXTURE2D_LOD(_BurpeTraceDepth, sampler_PointClamp, uv, 0).r;
        }

        bool IsSky(float depth)
        {
            #if UNITY_REVERSED_Z
                return depth <= 0.000001;
            #else
                return depth >= 0.999999;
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
        ENDHLSL

        Pass
        {
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Fragment
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT

            // Traverse projected cell boundaries. Descend only where the ray's
            // perspective-correct depth interval can cross the closest depth.
            bool TraceScreen(float3 origin, float3 ray, float2 receiverUV, float2 size,
                             out float2 hitUV, out float travel, out float confidence)
            {
                hitUV = 0; travel = 0; confidence = 0;
                float3 a = TransformWorldToView(origin);
                float3 b = TransformWorldToView(origin + ray * _BurpeTraceSettings.z);
                float nearZ = -_ProjectionParams.y * 1.01;
                if (a.z >= nearZ) return false;
                if (b.z > nearZ) b = lerp(a,b,(nearZ-a.z)/(b.z-a.z));

                float4 ca = mul(UNITY_MATRIX_P,float4(a,1));
                float4 cb = mul(UNITY_MATRIX_P,float4(b,1));
                float2 start = ComputeScreenPos(ca).xy / ca.w * size;
                float2 end = ComputeScreenPos(cb).xy / cb.w * size;
                float2 span = end - start;
                float major = max(abs(span.x),abs(span.y));
                if (major < 2) return false;
                float2 direction = step(0,span);
                float2 inverse = (direction * 2 - 1) / max(abs(span),1e-5);
                float2 limit = (lerp(.01,size-.01,direction)-start)*inverse;
                float endT = min(1,min(limit.x,limit.y));
                if (any(start < 0) || any(start >= size)) return false;

                float2 reciprocalW = rcp(float2(ca.w,cb.w));
                float2 eyeOverW = -float2(a.z,b.z) * reciprocalW;
                float t = 1.5 / major;
                float epsilon = .003 / major;
                int level = 2;
                [loop] for (int i = 0; i < (int)_BurpeTraceSettings.y && t < endT; ++i)
                {
                    float2 p = start + span*t;
                    if (any(p < 0) || any(p >= size)) break;
                    int cellSize = 1 << (level+1);
                    int2 cell = int2(p / cellSize);
                    float2 exitCell = ((float2(cell)+direction)*cellSize-start)*inverse;
                    if (abs(span.x) < 1e-5) exitCell.x = 2;
                    if (abs(span.y) < 1e-5) exitCell.y = 2;
                    float nextT = max(t+epsilon, min(endT,min(exitCell.x,exitCell.y)));
                    float2 uv = ((float2(cell)+.5)*cellSize)/size;
                    float rawDepth;
                    if (level < 0)
                        rawDepth = LOAD_TEXTURE2D(_BurpeTraceDepth,cell).r;
                    else
                    {
                        float4 layout = _BurpeDepthLayout[level];
                        cell = min(cell,int2(layout.zw)-1);
                        rawDepth = LOAD_TEXTURE2D(_BurpeDepthHierarchy,cell+int2(layout.xy)).r;
                    }

                    float z = EyeDepthAt(uv,rawDepth);
                    float z0 = lerp(eyeOverW.x,eyeOverW.y,t)/lerp(reciprocalW.x,reciprocalW.y,t);
                    float z1 = lerp(eyeOverW.x,eyeOverW.y,nextT)/lerp(reciprocalW.x,reciprocalW.y,nextT);
                    if (IsSky(rawDepth) || max(z0,z1) < z - .001)
                    {
                        t = nextT + epsilon;
                        level = min(4,level+1);
                        continue;
                    }
                    if (level >= 0)
                    {
                        level--;
                        continue;
                    }

                    float thickness = min(_BurpeTraceSettings.w,max(.012, z * 5 / size.y));
                    if (min(z0,z1) <= z + thickness)
                    {
                        float3 hit = WorldAt(uv,rawDepth);
                        float3 delta = hit-origin;
                        float distanceAlongRay = dot(delta,ray);
                        float separation = length(delta-distanceAlongRay*ray);
                        float facing = dot(DecodeNormal(uv),-ray);
                        if (distanceAlongRay > .025 && separation <= thickness && facing > .025 &&
                            length((uv-receiverUV)*size) > 2)
                        {
                            hitUV = uv;
                            travel = distanceAlongRay;
                            float2 edge = min(uv, 1-uv);
                            confidence = max(.15, smoothstep(0,.035,min(edge.x,edge.y))) *
                                lerp(.45,1,smoothstep(.025,.20,facing));
                            return true;
                        }
                    }
                    t = nextT + epsilon;
                }
                return false;
            }

            struct Output
            {
                half4 radiance : SV_Target0;
                half4 direction : SV_Target1;
            };

            Output Fragment(Varyings input)
            {
                Output output = (Output)0;
                uint width,height;
                _BurpeTraceDepth.GetDimensions(width,height);
                float2 uv = BurpeDepthTexelUV(input.texcoord,uint2(width,height));
                float depth = ReadDepth(uv);
                float4 packed = SAMPLE_TEXTURE2D_LOD(_BurpeTraceNormals,sampler_PointClamp,uv,0);
                float roughness = 1-packed.a;
                float3 surface = WorldAt(uv,depth);
                // Use the geometric normal for the origin and hemisphere restriction.
                float3 normal = DecodeNormal(uv);
                float3 geometric = SafeNormalize(cross(ddy(surface),ddx(surface)));
                if (dot(geometric,normal) < 0) geometric = -geometric;
                if (dot(geometric,normal) < .45) geometric = normal;
                uint flags = UnpackGBufferMaterialFlags(
                    SAMPLE_TEXTURE2D_LOD(_BurpeTraceFlags,sampler_PointClamp,uv,0).a);
                if (IsSky(depth) || roughness >= _BurpeTraceSettings.x || dot(normal,normal) < .5 ||
                    (flags & kMaterialFlagSpecularHighlightsOff) != 0) return output;

                float3 view = GetWorldSpaceNormalizeViewDir(surface);
                float3 ray = BurpeGlossyRay(normal,view,roughness,floor(input.positionCS.xy));
                if (dot(ray,geometric) <= 0.001)
                {
                    output.radiance.a = -2;
                    return output;
                }
                // Reconstruct the same quantized direction and geometric offset in the BVH.
                float4 encoded = float4(PackNormalOctQuadEncode(ray),PackNormalOctQuadEncode(geometric));
                output.direction = f16tof32(f32tof16(encoded));
                ray = UnpackNormalOctQuadEncode(output.direction.xy);
                geometric = UnpackNormalOctQuadEncode(output.direction.zw);
                float3 origin = surface + geometric * BurpeReflectionBias(surface,_WorldSpaceCameraPos);

                float2 hit;
                float travel, confidence;
                if (TraceScreen(origin,ray,uv,float2(width,height),hit,travel,confidence))
                {
                    float eye = EyeDepthAt(hit,ReadDepth(hit));
                    float scale = abs(UNITY_MATRIX_P[1][1])*height*.5;
                    float footprint = BurpeRadianceFootprint(roughness,travel,scale,unity_OrthoParams.w > .5 ? 1 : eye);
                    float3 full = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture,sampler_LinearClamp,hit,0).rgb;
                    float3 filtered = SAMPLE_TEXTURE2D_LOD(_BurpeRadianceMips,sampler_TrilinearClamp,
                        hit,clamp(log2(footprint*.5),0,6)).rgb;
                    output.radiance = half4(lerp(full,filtered,smoothstep(1,3,footprint)),confidence);
                }
                else output.radiance.a = -1;
                return output;
            }
            ENDHLSL
        }

        Pass
        {
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Routes
            half4 Routes(Varyings input) : SV_Target
            {
                float route = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, input.texcoord, 0).a;
                if (route > 2) return half4(1, 0, .75, 1);
                if (route > 1) return half4(1, .25, 0, 1);
                if (route > 0) return half4(0, 1, 0, 1);
                if (route < 0) return half4(0, .1, 1, 1);
                return half4(0, 0, 0, 1);
            }
            ENDHLSL
        }

        Pass
        {
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment ClosestDepth
            float ClosestDepth(Varyings input) : SV_Target
            {
                uint width,height;
                _BlitTexture.GetDimensions(width,height);
                uint2 corner = uint2(input.positionCS.xy)*2;
                uint2 limit = uint2(width,height)-1;
                float4 depths = float4(LOAD_TEXTURE2D_X(_BlitTexture,min(corner,limit)).r,
                    LOAD_TEXTURE2D_X(_BlitTexture,min(corner+uint2(1,0),limit)).r,
                    LOAD_TEXTURE2D_X(_BlitTexture,min(corner+uint2(0,1),limit)).r,
                    LOAD_TEXTURE2D_X(_BlitTexture,min(corner+uint2(1,1),limit)).r);
                #if UNITY_REVERSED_Z
                    return max(max(depths.x,depths.y),max(depths.z,depths.w));
                #else
                    return min(min(depths.x,depths.y),min(depths.z,depths.w));
                #endif
            }
            ENDHLSL
        }

        Pass
        {
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Reconstruct
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            static const float2 taps[8] = {
                float2(1,0),float2(0,1),float2(-1,0),float2(0,-1),
                float2(.707,.707),float2(-.707,.707),float2(-.707,-.707),float2(.707,-.707)
            };
            float HitConfidence(float route) { return route > 2 ? route-2 : route > 1 ? route-1 : saturate(route); }

            half4 Reconstruct(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                float4 center = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture,sampler_PointClamp,uv,0);
                if (center.a == 0) return 0;
                float depth = ReadDepth(uv);
                if (IsSky(depth)) return 0;
                float roughness = 1-SAMPLE_TEXTURE2D_LOD(_BurpeTraceNormals,sampler_PointClamp,uv,0).a;
                float confidence = HitConfidence(center.a);
                if (roughness < .045) return half4(center.rgb,confidence);
                float eye = EyeDepthAt(uv,depth);
                float3 position = WorldAt(uv,depth);
                float3 normal = DecodeNormal(uv);
                uint width,height;
                _BlitTexture.GetDimensions(width,height);
                float radius = lerp(1.0,1.8,saturate(roughness*roughness*1.8));
                float total = center.a < -1.5 ? 0 : 1;
                float valid = confidence;
                float3 radiance = center.rgb * valid;
                [unroll] for(int i=0;i<8;i++)
                {
                    float2 sampleUV = uv + round(taps[i] * (i < 4 ? 1 : radius)) / float2(width,height);
                    float4 tap = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture,sampler_PointClamp,sampleUV,0);
                    if (tap.a == 0 || tap.a < -1.5 || any(sampleUV <= 0) || any(sampleUV >= 1)) continue;
                    float sampleDepth = ReadDepth(sampleUV);
                    if (IsSky(sampleDepth)) continue;
                    float3 other = WorldAt(sampleUV,sampleDepth);
                    float sampleRoughness = 1-SAMPLE_TEXTURE2D_LOD(_BurpeTraceNormals,sampler_PointClamp,sampleUV,0).a;
                    float w = exp2(-abs(dot(other-position,normal))/max(.019, eye*.008)) *
                        smoothstep(.45,lerp(.995,.87,saturate(roughness*2)),dot(normal,DecodeNormal(sampleUV))) *
                        saturate(1-abs(roughness-sampleRoughness)*7) *
                        saturate(1-abs(EyeDepthAt(sampleUV,sampleDepth)-eye)/max(.1,eye*.13));
                    w *= smoothstep(.045,.32,roughness);
                    total += w;
                    float hit = HitConfidence(tap.a);
                    valid += w*hit;
                    radiance += tap.rgb*(w*hit);
                }
                return half4(radiance/max(.0001,valid),saturate(valid/total));
            }
            ENDHLSL
        }
    }
}
