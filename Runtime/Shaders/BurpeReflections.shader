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
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            float4 _BurpeSettings;
            float _BurpeDebug;
            float _BurpeMinSmoothness, _BurpeDebugSmoothness, _BurpeDebugMaterial;
            int _BurpeProxyCount;
            float _BurpeScreenSpace, _BurpeDebugSource;
            float4 _BurpeProxyCenters[16], _BurpeProxyExtents[16], _BurpeProxyRadiance[16];
            bool TraceWorld(float3 origin, float3 ray, out float3 radiance)
            {
                float nearest = _BurpeSettings.z;
                bool found = false;
                radiance = 0;
                float3 inv = (step(0,ray)*2-1)/max(abs(ray),1e-6);
                [loop] for(int i=0;i<_BurpeProxyCount;i++)
                {
                    float3 c = _BurpeProxyCenters[i].xyz;
                    float3 e = _BurpeProxyExtents[i].xyz;
                    float3 a = (c-e-origin)*inv, b = (c+e-origin)*inv;
                    float3 lo = min(a,b), hi = max(a,b);
                    float enter = max(lo.x,max(lo.y,lo.z));
                    float leave = min(hi.x,min(hi.y,hi.z));
                    if(enter > 0.01 && leave >= enter && enter < nearest)
                    {
                        nearest = enter;
                        radiance = _BurpeProxyRadiance[i].rgb;
                        found = true;
                    }
                }
                return found;
            }
            // Split-sum environment BRDF fit (GGX, Epic/Karis formulation).
            float3 IntegratedSpecular(float3 f0, float roughness, float NoV)
            {
                float4 c0 = float4(-1,-0.0275,-0.572,0.022);
                float4 c1 = float4(1,0.0425,1.04,-0.04);
                float4 r = roughness*c0+c1;
                float a004 = min(r.x*r.x,exp2(-9.28*NoV))*r.x+r.y;
                float2 ab = float2(-1.04,1.04)*a004+r.zw;
                return saturate(f0*ab.x+ab.y);
            }
            float3 SampleGGXReflection(float3 n, float3 v, float roughness, float2 xi)
            {
                float alpha = max(0.001,roughness*roughness);
                float phi = 6.2831853*xi.x;
                float cosTheta = sqrt((1-xi.y)/(1+(alpha*alpha-1)*xi.y));
                float sinTheta = sqrt(saturate(1-cosTheta*cosTheta));
                float3 t = normalize(cross(abs(n.z)<0.999?float3(0,0,1):float3(1,0,0),n));
                float3 h = normalize(t*cos(phi)*sinTheta+cross(n,t)*sin(phi)*sinTheta+n*cosTheta);
                return reflect(-v,h);
            }
            TEXTURE2D_X(_BurpeG0);
            TEXTURE2D_X(_BurpeG1);
            TEXTURE2D_X(_BurpeG2);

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
                if (unity_OrthoParams.w > 0.5)
                    return -TransformWorldToView(WorldAt(uv, depth)).z;
                return LinearEyeDepth(depth, _ZBufferParams);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                half4 baseColor = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
                float depth = SampleSceneDepth(uv);
                if (IsSky(depth)) return (_BurpeDebug > 0.5 || _BurpeDebugSmoothness > 0.5 || _BurpeDebugMaterial > 0.5 || _BurpeDebugSource > 0.5) ? half4(0,0,0,1) : baseColor;
                float4 g2 = SAMPLE_TEXTURE2D_X(_BurpeG2, sampler_PointClamp, uv);
                float smoothness = saturate(g2.a);
                float4 g0 = SAMPLE_TEXTURE2D_X(_BurpeG0, sampler_PointClamp, uv);
                float4 g1 = SAMPLE_TEXTURE2D_X(_BurpeG1, sampler_PointClamp, uv);
                uint flags = (uint)round(g0.a * 255.0);
                float metallic = saturate((g1.r - 0.04) / 0.96);
                float3 f0 = (flags & 8u) != 0u ? g1.rgb : lerp(0.04.xxx, g0.rgb, metallic);
                float reflectivity = max(f0.r,max(f0.g,f0.b));
                // Direct specular disable does not disable indirect reflections.
                if (_BurpeDebugSmoothness > 0.5) return half4(smoothness.xxx, 1);
                if (_BurpeDebugMaterial > 0.5 && _BurpeDebugMaterial < 1.5) return half4(f0,1);
                if (_BurpeDebugMaterial > 1.5 && _BurpeDebugMaterial < 2.5) return half4(g1.aaa,1);
                // Screen-space single-ray coverage is evaluated separately from BRDF energy.
                if (_BurpeDebugMaterial < 0.5 && reflectivity <= 0.0001)
                    return (_BurpeDebug > 0.5 || _BurpeDebugSource > 0.5) ? half4(0,0,0,1) : baseColor;
                float3 p = WorldAt(uv, depth);
                float3 n;
                #if defined(_GBUFFER_NORMALS_OCT)
                    n = UnpackNormalOctQuadEncode(Unpack888ToFloat2(g2.rgb) * 2.0 - 1.0);
                #else
                    n = g2.rgb;
                #endif
                n = normalize(n);
                if (_BurpeDebugMaterial > 2.5) return half4(n*0.5+0.5,1);
                float3 v = GetWorldSpaceNormalizeViewDir(p);
                float roughness = 1-smoothness;
                // Broad lobes cannot be represented by the current single-direction SSR estimator.
                // Retain URP indirect lighting (and world sampling) where SSR lacks angular coverage.
                float screenCoverage = 1.0 - smoothstep(0.35, 0.8, roughness);
                bool traceScreen = _BurpeScreenSpace > 0.5 && screenCoverage > 0.001;
                float3 specularResponse = IntegratedSpecular(f0,roughness,saturate(dot(n,v)));
                float3 ray = reflect(-v, n);
                float3 origin = p + n * max(0.005, min(0.025, EyeDepthAt(uv, depth) * 0.002));
                float3 endPoint = origin + ray * _BurpeSettings.z;
                float3 a = TransformWorldToView(origin);
                float3 b = TransformWorldToView(endPoint);
                float nearZ = -_ProjectionParams.y * 1.01;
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
                if (endT <= 0.0001) endT = 0;
                float2 span = dir*endT*_ScaledScreenParams.xy;
                float pixels = max(abs(span.x),abs(span.y));
                float count = min(_BurpeSettings.y, max(1.0, ceil(pixels/2.0)));
                float ka = rcp(ca.w), kb = rcp(cb.w);
                float za = -a.z*ka, zb = -b.z*kb;
                float2 hitUV = 0;
                float hit = 0;
                float prevT = 0;
                float hitError = 0;
                bool front = false;
                [loop] for (int i=1; i <= (int)count && traceScreen && endT > 0.0001; ++i)
                {
                    float t = endT*i/count;
                    float2 suv = lerp(ua,ub,t);
                    if (any(suv <= 0.001) || any(suv >= 0.999)) break;
                    float sd = SampleSceneDepth(suv);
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
                            float md=SampleSceneDepth(mu);
                            float mz=lerp(za,zb,m)/lerp(ka,kb,m);
                            if(IsSky(md) || mz-EyeDepthAt(mu, md)<0) lo=m;
                            else hi=m;
                        }
                        float2 hu=lerp(ua,ub,hi);
                        float hd=SampleSceneDepth(hu);
                        float hz=lerp(za,zb,hi)/lerp(ka,kb,hi);
                        float error=hz-EyeDepthAt(hu, hd);
                        if(!IsSky(hd) && error>=0 && error<_BurpeSettings.w &&
                           length((hu-uv)*_ScaledScreenParams.xy)>2.0)
                        { hitUV=hu; hit=1; hitError=error; break; }
                        front=false;
                    }
                    prevT=t;
                }
                if (_BurpeDebug > 0.5) return half4(hit, hit, hit, 1);
                if (hit == 0)
                {
                    float3 worldRadiance = 0;
                    bool worldHit = false;
                    if (_BurpeProxyCount > 0)
                    {
                        float total = 0;
                        [loop] for(int k=0;k<12;k++)
                        {
                            float2 xi = float2(frac(k*0.61803398875),(k+0.5)/12.0);
                            float3 direction = SampleGGXReflection(n,v,roughness,xi);
                            float w = saturate(dot(n,direction));
                            float3 sampleRadiance;
                            if(w>0 && TraceWorld(origin,direction,sampleRadiance))
                            { worldRadiance += sampleRadiance*w; worldHit = true; }
                            total += w;
                        }
                        worldRadiance /= max(total,0.0001);
                    }
                    if (_BurpeDebugSource > 0.5) return worldHit ? half4(0,0.6,1,1) : half4(0,0,0,1);
                    if (!worldHit) return baseColor;
                    return half4(baseColor.rgb + worldRadiance * saturate(_BurpeSettings.x*specularResponse*g1.a),baseColor.a);
                }
                if (_BurpeDebugSource > 0.5) return half4(0,1,0,1);
                float2 edge = min(hitUV, 1 - hitUV);
                float fade = saturate(min(edge.x, edge.y) * 12) * saturate(min(min(uv.x,1-uv.x),min(uv.y,1-uv.y))*12);

                // Add a screen-space specular contribution without attenuating direct or diffuse lighting.
                // Probe replacement requires a separately available indirect specular term.
                float2 radius = roughness*roughness*min(96.0,8.0+length((hitUV-uv)*_ScaledScreenParams.xy)*0.35)/_ScaledScreenParams.xy;
                float3 reflected = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, hitUV).rgb;
                float filterCoverage = 1.0;
                if (roughness > 0.08)
                {
                    float centerDepth = EyeDepthAt(hitUV, SampleSceneDepth(hitUV));
                    float weight = 1;
                    [unroll] for(int k=0;k<12;k++)
                    {
                        float angle = k*2.39996323;
                        float2 axis = float2(cos(angle),sin(angle))*sqrt((k+0.5)/12.0);
                        float2 tap = hitUV + axis*radius;
                        if (any(tap <= 0.001) || any(tap >= 0.999)) continue;
                        float td = SampleSceneDepth(tap);
                        float dz = abs(EyeDepthAt(tap, td)-centerDepth);
                        float w = IsSky(td)?0:exp2(-dz/max(0.02,centerDepth*0.025));
                        reflected += SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_LinearClamp,tap).rgb*w;
                        weight += w;
                    }
                    reflected /= weight;
                    // Missing samples indicate incomplete lobe support, not brighter radiance.
                    filterCoverage = lerp(1.0, weight / 13.0, smoothstep(0.08,0.5,roughness));
                }
                return half4(baseColor.rgb + reflected * saturate(_BurpeSettings.x * specularResponse * fade * screenCoverage * filterCoverage * g1.a * saturate(1-hitError/max(_BurpeSettings.w,0.001))), baseColor.a);
            }
            ENDHLSL
        }
    }
}
