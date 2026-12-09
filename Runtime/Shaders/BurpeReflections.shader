Shader "Hidden/BURP-E/Reflections"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        HLSLINCLUDE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"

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
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/EntityLighting.hlsl"
            int _BurpeRayCount;
            float _BurpeHasCapture, _BurpeCaptureBox, _BurpeDeltaResolve;
            float4 _BurpeCapturePosition, _BurpeCaptureMin, _BurpeCaptureMax, _BurpeCaptureHDR;
            TEXTURECUBE(_BurpeCapture); SAMPLER(sampler_BurpeCapture);
            TEXTURECUBE(_BurpeSky); SAMPLER(sampler_BurpeSky);
            float4 _BurpeSkyHDR;
            float _BurpeHasSky, _BurpeLocalCapture, _BurpeIrradianceStrength, _BurpeIrradianceDebug;
            int _BurpeIrradianceSamples;
            float3 SkyRadiance(float3 d)
            {
                if (_BurpeHasSky < 0.5) return 0;
                return DecodeHDREnvironment(SAMPLE_TEXTURECUBE_LOD(_BurpeSky,sampler_BurpeSky,d,0),_BurpeSkyHDR);
            }
            bool InCapture(float3 p)
            {
                return _BurpeLocalCapture>0.5 && all(p>=_BurpeCaptureMin.xyz) && all(p<=_BurpeCaptureMax.xyz);
            }

            // GGX visible-normal importance sampling (Heitz). The VNDF PDF
            // cancels the NDF and the incident Smith term, leaving F*G2/G1.
            float3 GGXDirection(float3 n, float3 v, float roughness, float2 xi, float3 f0, out float3 weight)
            {
                float alpha=max(0.001,roughness*roughness), a2=alpha*alpha;
                float3 t=normalize(cross(abs(n.z)<0.999?float3(0,0,1):float3(1,0,0),n));
                float3 b=cross(n,t);
                float3 localV=float3(dot(v,t),dot(v,b),max(0.0001,dot(v,n)));
                float3 vh=normalize(float3(alpha*localV.xy,localV.z));
                float lensq=dot(vh.xy,vh.xy);
                float3 t1=lensq>1e-7?float3(-vh.y,vh.x,0)*rsqrt(lensq):float3(1,0,0);
                float3 t2=cross(vh,t1);
                float r=sqrt(xi.y), phi=6.283185307*xi.x;
                float p1=r*cos(phi), p2=r*sin(phi);
                float blend=0.5*(1+vh.z);
                p2=lerp(sqrt(saturate(1-p1*p1)),p2,blend);
                float3 nh=p1*t1+p2*t2+sqrt(saturate(1-p1*p1-p2*p2))*vh;
                float3 hLocal=normalize(float3(alpha*nh.xy,max(0,nh.z)));
                float3 h=normalize(t*hLocal.x+b*hLocal.y+n*hLocal.z);
                float3 l=reflect(-v,h);
                float NoL=saturate(dot(n,l)), NoV=max(0.0001,saturate(dot(n,v)));
                float VoH=saturate(dot(v,h));
                float sv=sqrt(NoV*NoV*(1-a2)+a2);
                float sl=sqrt(NoL*NoL*(1-a2)+a2);
                float denom=NoL*sv+NoV*sl;
                float gRatio=NoL*(NoV+sv)/max(denom,0.0001);
                float3 F=f0+(1-f0)*pow(1-VoH,5);
                weight=NoL>0&&VoH>0?F*saturate(gRatio):0;
                return l;
            }

            float3 CaptureRadiance(float3 p, float3 direction)
            {
                if (_BurpeHasCapture < 0.5) return 0;
                if (_BurpeLocalCapture>0.5 && !InCapture(p)) return SkyRadiance(direction);
                float3 d = direction;
                if (_BurpeCaptureBox > 0.5 &&
                    all(p >= _BurpeCaptureMin.xyz) && all(p <= _BurpeCaptureMax.xyz))
                {
                    float3 inv = (step(0,d)*2-1)/max(abs(d),1e-6);
                    float3 farT = max((_BurpeCaptureMin.xyz-p)*inv,(_BurpeCaptureMax.xyz-p)*inv);
                    float t = min(farT.x,min(farT.y,farT.z));
                    d = p + direction*max(t,0.0) - _BurpeCapturePosition.xyz;
                }
                float4 encoded = SAMPLE_TEXTURECUBE_LOD(_BurpeCapture,sampler_BurpeCapture,d,0);
                return DecodeHDREnvironment(encoded,_BurpeCaptureHDR);
            }
            // Cosine importance-sampled diffuse irradiance difference. The Lambertian
            // cosine and 1/pi cancel against the sampling PDF.
            float3 LocalIrradiance(float3 p,float3 n)
            {
                if (!InCapture(p) || _BurpeHasSky<0.5) return 0;
                float3 t=normalize(cross(abs(n.z)<0.999?float3(0,0,1):float3(1,0,0),n));
                float3 b=cross(n,t);
                int count=clamp(_BurpeIrradianceSamples,4,32);
                float3 sum=0;
                [loop] for(int i=0;i<count;i++)
                {
                    float u=(i+0.5)/count;
                    float phi=6.283185307*frac((i+0.5)*0.61803398875);
                    float3 d=t*cos(phi)*sqrt(u)+b*sin(phi)*sqrt(u)+n*sqrt(1-u);
                    sum+=CaptureRadiance(p,d)-SkyRadiance(d);
                }
                return sum/count;
            }
            TEXTURE2D_X(_BurpeG0);
            TEXTURE2D_X(_BurpeG1);
            TEXTURE2D_X(_BurpeG2);
            TEXTURE2D_X(_BurpeCorrection);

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

            float3 DecodeNormal(float2 uv)
            {
                float3 n=SAMPLE_TEXTURE2D_X(_BurpeG2,sampler_PointClamp,uv).rgb;
                #if defined(_GBUFFER_NORMALS_OCT)
                n=UnpackNormalOctQuadEncode(Unpack888ToFloat2(n)*2-1);
                #endif
                return n*rsqrt(max(dot(n,n),1e-8));
            }
            bool DebugActive()
            {
                return _BurpeDebug>0.5 || _BurpeDebugSmoothness>0.5 || _BurpeDebugMaterial>0.5 || _BurpeDebugSource>0.5 || _BurpeIrradianceDebug>0.5;
            }

            bool TraceScreen(float3 origin, float3 ray, float2 receiverUV, out float2 hitUV, out float hitError)
            {
                hitUV=0; hitError=0;
                float3 endPoint = origin + ray * _BurpeSettings.z;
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
                float count = min(_BurpeSettings.y, max(1.0, ceil(pixels/2.0)));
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
                        float3 hp=WorldAt(hu,hd);
                        float3 hn=DecodeNormal(hu);
                        float travel=dot(hp-origin,ray);
                        float separation=length(hp-origin-ray*travel);
                        float footprint=max(0.003,EyeDepthAt(hu,hd)*4.0/max(_ScaledScreenParams.y,1));
                        if(!IsSky(hd) && error>=0 && error<min(_BurpeSettings.w,footprint*2) &&
                           travel>0.02 && separation<min(_BurpeSettings.w,footprint*2) && dot(hn,-ray)>0.02 &&
                           length((hu-receiverUV)*_ScaledScreenParams.xy)>2.0)
                        { hitUV=hu; hit=1; hitError=error; break; }
                        front=false;
                    }
                    prevT=t;
                }
                return hit > 0.5;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float4 baseColor = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
                bool debug = DebugActive();
                float depth = SampleSceneDepth(uv);
                if (IsSky(depth)) return debug ? half4(0,0,0,1) : half4(0,0,0,0);
                float4 g2 = SAMPLE_TEXTURE2D_X(_BurpeG2, sampler_PointClamp, uv);
                float4 g0 = SAMPLE_TEXTURE2D_X(_BurpeG0, sampler_PointClamp, uv);
                float4 g1 = SAMPLE_TEXTURE2D_X(_BurpeG1, sampler_PointClamp, uv);
                float smoothness = saturate(g2.a);
                float roughness = 1-smoothness;
                uint flags = (uint)round(g0.a*255.0);
                float metallic = saturate((g1.r-0.04)/0.96);
                float3 f0 = (flags & 8u)!=0u ? g1.rgb : lerp(0.04.xxx,g0.rgb,metallic);
                if (_BurpeDebugSmoothness > 0.5) return half4(smoothness.xxx,1);
                if (_BurpeDebugMaterial > 3.5 && _BurpeDebugMaterial < 4.5) return half4(roughness.xxx,1);
                if (_BurpeDebugMaterial > 4.5 && _BurpeDebugMaterial < 5.5)
                {
                    // Ten discrete bins survive display gamma and tone mapping better than grayscale.
                    float bin = min(9.0,floor(roughness*10));
                    return half4(saturate(float3(1.5-abs(bin-7)/3,1.5-abs(bin-4)/3,1.5-abs(bin-1)/3)),1);
                }
                if (_BurpeDebugMaterial > 0.5 && _BurpeDebugMaterial < 1.5) return half4(f0,1);
                if (_BurpeDebugMaterial > 1.5 && _BurpeDebugMaterial < 2.5) return half4(g1.aaa,1);
                float3 n;
                #if defined(_GBUFFER_NORMALS_OCT)
                    n = UnpackNormalOctQuadEncode(Unpack888ToFloat2(g2.rgb)*2-1);
                #else
                    n = g2.rgb;
                #endif
                if (dot(n,n)<0.1) return debug ? half4(0,0,0,1) : half4(0,0,0,0);
                n = normalize(n);
                if (_BurpeDebugMaterial > 2.5 && _BurpeDebugMaterial < 3.5) return half4(n*0.5+0.5,1);
                float3 p = WorldAt(uv,depth);
                float3 diffuse = (flags&8u)!=0u ? g0.rgb*(1-max(f0.r,max(f0.g,f0.b))) : g0.rgb*(1-saturate(g1.r));
                float3 irradianceDelta=0;
                if ((_BurpeIrradianceStrength>0 || _BurpeIrradianceDebug>0.5) && InCapture(p))
                    irradianceDelta=LocalIrradiance(p,n);
                if (_BurpeIrradianceDebug>0.5) return half4(max(0,irradianceDelta),1);
                float3 diffuseCorrection=diffuse*irradianceDelta*_BurpeIrradianceStrength*g1.a;
                // A cleared GBuffer or a material whose packed specular is disabled is not a valid specular receiver.
                if (max(g1.r,max(g1.g,g1.b)) < 0.0001 || g1.a <= 0.0001)
                    return debug ? half4(0,0,0,1) : half4(diffuseCorrection,1);
                float3 v = GetWorldSpaceNormalizeViewDir(p);
                if (dot(n,v) <= 0) return debug ? half4(0,0,0,1) : half4(0,0,0,0);
                float3 origin = p+n*max(0.005,min(0.025,EyeDepthAt(uv,depth)*0.002));
                int count = roughness < 0.025 ? 1 : clamp(_BurpeRayCount,1,16);
                float3 correction = 0;
                float2 pixel=floor(uv*_ScaledScreenParams.xy);
                float2 rotation=frac(float2(dot(pixel,float2(0.06711056,0.00583715)),dot(pixel,float2(0.754877666,0.569840296)))*float2(52.9829189,1));
                float screenHits = 0, worldHits = 0, captureHits = 0;
                [loop] for(int k=0;k<count;k++)
                {
                    float2 xi = count==1 ? float2(0,0) : frac(float2((k+0.5)*0.61803398875,(k+0.5)/count)+rotation);
                    float3 weight;
                    float3 ray = GGXDirection(n,v,roughness,xi,saturate(f0),weight);
                    if (max(weight.r,max(weight.g,weight.b))<=0) continue;
                    float3 baseline = CaptureRadiance(p,ray);
                    float3 incoming = baseline;
                    float confidence = 0;
                    float2 hitUV; float error;
                    bool hit = false;
                    if (_BurpeScreenSpace > 0.5)
                        hit = TraceScreen(origin,ray,uv,hitUV,error);
                    if (hit)
                    {
                        float2 edge = min(hitUV,1-hitUV);
                        confidence = saturate(min(edge.x,edge.y)*12)*saturate(1-error/max(_BurpeSettings.w,0.001));
                        incoming = SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_LinearClamp,hitUV).rgb;
                        screenHits += confidence;
                    }
                    else if (_BurpeProxyCount > 0)
                    {
                        float3 proxy;
                        if (TraceWorld(origin,ray,proxy))
                        { incoming=proxy; confidence=1; worldHits+=1; }
                    }
                    if (confidence<1 && _BurpeHasCapture>0.5) captureHits += 1-confidence;
                    // Only correct directions for which new radiance is known; unresolved directions
                    // retain the existing environment contribution. Never normalize by hit count.
                    float3 delta = incoming - (_BurpeDeltaResolve>0.5 ? baseline : 0);
                    correction += delta*weight*confidence;
                }
                if (_BurpeDebug > 0.5) return half4((screenHits/count).xxx,1);
                if (_BurpeDebugSource > 0.5) return half4(captureHits/count,screenHits/count,worldHits/count,1);
                if (_BurpeDebugMaterial > 5.5) return half4(abs(correction/count),1);
                return half4(diffuseCorrection+correction/count*_BurpeSettings.x*g1.a,1);
            }
            // Reconstruct the signed indirect correction separately from direct lighting.
            half4 Resolve(Varyings input):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv=input.texcoord;
                float4 center=SAMPLE_TEXTURE2D_X(_BurpeCorrection,sampler_PointClamp,uv);
                if(DebugActive()) return center;
                float4 baseColor=SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_LinearClamp,uv);
                if(center.a<0.5) return baseColor;
                float depth=SampleSceneDepth(uv);
                float roughness=1-saturate(SAMPLE_TEXTURE2D_X(_BurpeG2,sampler_PointClamp,uv).a);
                if(roughness<0.035) return half4(max(0,baseColor.rgb+center.rgb),baseColor.a);
                float3 p=WorldAt(uv,depth), n=DecodeNormal(uv);
                float3 f=SAMPLE_TEXTURE2D_X(_BurpeG1,sampler_PointClamp,uv).rgb;
                float eye=EyeDepthAt(uv,depth);
                float radius=lerp(1.5,9.0,saturate(roughness*2));
                float3 sum=center.rgb; float total=1;
                [unroll] for(int i=0;i<24;i++)
                {
                    float phi=i*2.39996323;
                    float2 tap=uv+float2(cos(phi),sin(phi))*sqrt((i+0.5)/24.0)*radius/_ScaledScreenParams.xy;
                    if(any(tap<=0)||any(tap>=1)) continue;
                    float4 c=SAMPLE_TEXTURE2D_X(_BurpeCorrection,sampler_PointClamp,tap);
                    if(c.a<0.5) continue;
                    float d=SampleSceneDepth(tap);
                    if(IsSky(d)) continue;
                    float3 q=WorldAt(tap,d), m=DecodeNormal(tap);
                    float r=1-saturate(SAMPLE_TEXTURE2D_X(_BurpeG2,sampler_PointClamp,tap).a);
                    float3 g=SAMPLE_TEXTURE2D_X(_BurpeG1,sampler_PointClamp,tap).rgb;
                    float plane=abs(dot(q-p,n));
                    float tolerance=max(0.004,eye*2.0/_ScaledScreenParams.y);
                    float w=exp2(-plane/tolerance*4)*pow(saturate(dot(n,m)),32)
                         *exp2(-abs(r-roughness)*32-dot(f-g,f-g)*32);
                    sum+=c.rgb*w; total+=w;
                }
                return half4(max(0,baseColor.rgb+sum/total),baseColor.a);
            }
        ENDHLSL
        Pass
        {
            Name "Trace"
            ZWrite Off ZTest Always Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            ENDHLSL
        }
        Pass
        {
            Name "Reconstruct"
            ZWrite Off ZTest Always Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Resolve
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            ENDHLSL
        }
    }
}
