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

        Texture2D<float> _BurpeTraceDepth;
        Texture2D<float4> _BurpeRadianceMips;
        TEXTURE2D_FLOAT(_BurpeDepthHierarchy);
        TEXTURE2D(_BurpeTraceNormals);
        TEXTURE2D(_BurpeTraceFlags);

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
            float2 ProjectPixel(float4 clip, float2 size)
            {
                float2 uv = clip.xy / clip.w * .5 + .5;
                #if UNITY_UV_STARTS_AT_TOP
                    uv.y = 1 - uv.y;
                #endif
                return uv * size;
            }

            // Convert projected DDA progress to metres along the original unit ray.
            float RayT(float t, float2 invW, float range)
            {
                return range * (t * invW.y) / lerp(invW.x, invW.y, t);
            }

            float4 TraceScreen(float3 origin, float3 ray, float2 receiverUV, float2 size, float roughness)
            {
                float3 a = TransformWorldToView(origin);
                float3 v = TransformWorldToViewDir(ray, false);
                float nearZ = -_ProjectionParams.y * 1.001;
                if (a.z >= nearZ) return float4(0,0,0,BURPE_NEAR);
                float range = _BurpeTraceSettings.z;
                if (v.z > 0) range = min(range,(nearZ-a.z)/v.z);
                float4 ca = mul(UNITY_MATRIX_P,float4(a,1));
                float4 cb = mul(UNITY_MATRIX_P,float4(a + v*range,1));
                float2 start = ProjectPixel(ca,size);
                float2 span = ProjectPixel(cb,size) - start;
                float major = max(abs(span.x),abs(span.y));
                if (any(start < 0) || any(start >= size)) return float4(0,0,0,BURPE_EXIT);
                if (major < .01) return float4(0,0,0,BURPE_UNCERTAIN);
                float2 direction = step(0,span);
                float2 inverse = (direction * 2 - 1) / max(abs(span),1e-6);
                float2 invW = rcp(float2(ca.w,cb.w));
                float t = 0, travelled = 0, safe = 0;
                int level = 1;
                [loop] for (int i = 0; i < (int)_BurpeTraceSettings.y; ++i)
                {
                    float2 p = start + span*t;
                    // Select the outgoing cell at a boundary without advancing ray t.
                    int cellSize = 1 << (level+1);
                    int2 cell = int2(floor(p / cellSize));
                    float2 boundary = (float2(cell)+direction)*cellSize;
                    float2 exits = (boundary-start)*inverse;
                    if (exits.x <= t) cell.x += direction.x > 0 ? 1 : -1;
                    if (exits.y <= t) cell.y += direction.y > 0 ? 1 : -1;
                    if (any(cell < 0) || any(cell*cellSize >= size))
                        return float4(safe,travelled,0,BURPE_EXIT);
                    boundary = min((float2(cell)+direction)*cellSize,size);
                    exits = (boundary-start)*inverse;
                    if (abs(span.x)<1e-6) exits.x = 2;
                    if (abs(span.y)<1e-6) exits.y = 2;
                    float nextT = min(1,min(exits.x,exits.y));
                    if (nextT <= t) return float4(safe,travelled,0,BURPE_UNCERTAIN);
                    float end = RayT(nextT,invW,range);
                    float2 uv = (float2(cell)+.5)*cellSize/size;
                    float raw;
                    if (level < 0) raw = LOAD_TEXTURE2D(_BurpeTraceDepth,cell).r;
                    else
                    {
                        float4 layout = _BurpeDepthLayout[level];
                        raw = LOAD_TEXTURE2D(_BurpeDepthHierarchy,cell+int2(layout.xy)).r;
                    }
                    float z = EyeDepthAt(uv,raw);
                    float farZ = -a.z - min(travelled*v.z,end*v.z);
                    float tolerance = max(.001, z / size.y);
                    if (!IsSky(raw) && farZ >= z - tolerance)
                    {
                        if (level >= 0) { --level; continue; }
                        // A thick depth slab can accept a foreground silhouette at several
                        // different depths. Intersect the sampled tangent plane in this cell.
                        float3 n = DecodeNormal(uv);
                        float facing = dot(n,-ray);
                        float3 delta = WorldAt(uv,raw)-origin;
                        float hitT = -dot(delta,n)/max(.0001,facing);
                        float slack = min(_BurpeTraceSettings.w,tolerance*.25);
                        bool receiver = all(abs((uv-receiverUV)*size)<.5);
                        if (!receiver && facing > .0001 && hitT > .006 &&
                            hitT >= travelled-slack && hitT <= end+slack &&
                            abs(-a.z-v.z*hitT-z) <= _BurpeTraceSettings.w)
                        {
                            float scale = abs(UNITY_MATRIX_P[1][1])*size.y*.5;
                            float footprint = BurpeRadianceFootprint(roughness,hitT,scale,unity_OrthoParams.w > .5 ? 1 : z);
                            float3 color = BurpeVisibleColor(_BlitTexture,_BurpeRadianceMips,
                                _BurpeTraceDepth,uv,size,raw,footprint);
                            return float4(color,BurpeHit(hitT,0));
                        }
                        // Never march behind an occluder to accept a second apparent hit.
                        if (farZ >= z && !receiver)
                            return float4(safe,travelled,0,BURPE_UNCERTAIN);
                        // Within the launch texel the biased ray is on the outside
                        // of its own surface. Extend only while in front of depth.
                        if (safe == travelled && farZ < z - .0005) safe = end;
                    }
                    else if (safe == travelled) safe = end;
                    t = nextT;
                    travelled = end;
                    if (t >= 1) return float4(safe,travelled,0,range < _BurpeTraceSettings.z ? BURPE_NEAR : BURPE_RANGE);
                    level = min(5,level+1);
                }
                return float4(safe,travelled,0,BURPE_LIMIT);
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
                float3 ray = reflect(-view,normal);
                if (dot(ray,geometric) <= 0.001)
                {

                    return output;
                }
                // Reconstruct the same quantized direction and geometric offset in the BVH.
                float4 encoded = float4(PackNormalOctQuadEncode(ray),PackNormalOctQuadEncode(geometric));
                output.direction = f16tof32(f32tof16(encoded));
                ray = UnpackNormalOctQuadEncode(output.direction.xy);
                geometric = UnpackNormalOctQuadEncode(output.direction.zw);
                float3 origin = surface + geometric * BurpeReflectionBias(surface,_WorldSpaceCameraPos);

                output.radiance = TraceScreen(origin,ray,uv,float2(width,height),roughness);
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
                if (route >= 32) return half4(1, 0, .75, 1);
                if (route >= 16) return half4(1, .25, 0, 1);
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
            half4 Reconstruct(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                float4 center = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture,sampler_PointClamp,uv,0);
                if (center.a <= 0) return 0;
                float roughness = 1-SAMPLE_TEXTURE2D_LOD(_BurpeTraceNormals,sampler_PointClamp,uv,0).a;
                float depth = ReadDepth(uv);
                float eye = EyeDepthAt(uv,depth);
                float travel = BurpeTravel(center.a);
                uint width,height;
                _BlitTexture.GetDimensions(width,height);
                float scale = abs(UNITY_MATRIX_P[1][1])*height*.5;
                float footprint = BurpeRadianceFootprint(roughness,travel,scale,unity_OrthoParams.w > .5 ? 1 : eye+travel);
                if (roughness < .045 || footprint <= 1) return half4(center.rgb,1);
                float3 position = WorldAt(uv,depth);
                float3 normal = DecodeNormal(uv);
                float radius = min(5, sqrt(footprint));
                float total = 1;
                float3 radiance = center.rgb;
                [unroll] for(int i=0;i<8;i++)
                {
                    float2 offset = round(taps[i] * (i < 4 ? max(1,radius*.4) : radius));
                    float2 sampleUV = uv + offset / float2(width,height);
                    float4 tap = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture,sampler_PointClamp,sampleUV,0);
                    if (tap.a <= 0 || any(sampleUV <= 0) || any(sampleUV >= 1)) continue;
                    float dt = abs(BurpeTravel(tap.a)-travel);
                    float distWeight = saturate(1-dt/max(.055,travel*.12));
                    if (distWeight == 0) continue;
                    float3 other = WorldAt(sampleUV,ReadDepth(sampleUV));
                    float sampleRoughness = 1-SAMPLE_TEXTURE2D_LOD(_BurpeTraceNormals,sampler_PointClamp,sampleUV,0).a;
                    float w = exp2(-abs(dot(other-position,normal))/max(.004,eye*.002)) *
                        smoothstep(.91,.999,dot(normal,DecodeNormal(sampleUV))) *
                        saturate(1-abs(roughness-sampleRoughness)*12) *
                        saturate(1-length(other-position)/max(.08,eye*.08));
                    w *= distWeight * smoothstep(1,4,footprint);
                    total += w;
                    radiance += tap.rgb*w;
                }
                return half4(radiance/total,1);
            }
            ENDHLSL
        }
    }
}
