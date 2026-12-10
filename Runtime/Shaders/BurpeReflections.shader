Shader "Hidden/BURP-E/Reflections"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
        #define _SCREENSPACEREFLECTIONS_OFF 1
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/GBufferInput.hlsl"
        #include "BurpeWorldTracing.hlsl"

        TEXTURE2D_X(_BurpeG0); TEXTURE2D_X(_BurpeG1); TEXTURE2D_X(_BurpeG2);
        TEXTURE2D_X(_BurpeDepth); TEXTURE2D_X(_BurpeMotion);
        TEXTURE2D_X(_BurpeHistory); TEXTURE2D_X(_BurpeHistoryGeometry);
        TEXTURE2D_X(_BurpeResolved);
        float4 _BurpeParams; // intensity, ray range, thickness, pixel stride
        int _BurpeSteps,_BurpeSamples,_BurpeDiffuseSamples,_BurpeFrame,_BurpeDebugMode;
        int _BurpeWorldEnabled,_BurpeScreenEnabled,_BurpeDiffuseMode,_BurpeHistoryValid,_BurpeSpecularOnly;
        float3 _BurpePreviousCamera;
        float _BurpeDiffuseStrength;
        struct Receiver { float3 p,n; float depth,roughness,ao; uint flags; BRDFData brdf; };

        float DepthAt(float2 uv){return SAMPLE_TEXTURE2D_X(_BurpeDepth,sampler_PointClamp,uv).r;}
        bool SkyDepth(float d)
        {
            #if UNITY_REVERSED_Z
            return d<=0.000001;
            #else
            return d>=0.999999;
            #endif
        }
        float3 PositionAt(float2 uv,float d)
        {
            #if !UNITY_REVERSED_Z
            d=lerp(UNITY_NEAR_CLIP_VALUE,1,d);
            #endif
            return ComputeWorldSpacePosition(uv,d,UNITY_MATRIX_I_VP);
        }
        bool Inside(float2 uv){return all(uv>0.001)&&all(uv<0.999);}
        float Eye(float3 p){return -TransformWorldToView(p).z;}
        float Footprint(float3 p)
        {
            // Projection-derived world length of one pixel at the receiver.
            return max(0.001,2*max(Eye(p),_ProjectionParams.y)/
                   max(abs(((float4x4)UNITY_MATRIX_P)._m11)*_ScaledScreenParams.y,1));
        }
        bool ReadReceiver(float2 uv,out Receiver s)
        {
            s=(Receiver)0;
            float depth=DepthAt(uv);if(SkyDepth(depth))return false;
            float4 a=SAMPLE_TEXTURE2D_X(_BurpeG0,sampler_PointClamp,uv);
            float4 b=SAMPLE_TEXTURE2D_X(_BurpeG1,sampler_PointClamp,uv);
            float4 c=SAMPLE_TEXTURE2D_X(_BurpeG2,sampler_PointClamp,uv);
            GBufferData gb=(GBufferData)0;
            gb.baseColor=a.rgb;gb.specularColor=b.rgb;gb.smoothness=c.a;
            gb.materialFlags=UnpackGBufferMaterialFlags(a.a);gb.occlusion=b.a;
            float3 normal=UnpackGBufferNormal(c.rgb);
            if(dot(normal,normal)<.25||b.a<0.0001)return false;
            // Non-Lit SimpleLit RGB specular is not a metallic-workflow GBuffer.
            if((gb.materialFlags&kMaterialFlagSpecularSetup)==0&&max(b.g,b.b)>0.0001)return false;
            gb.normalWS=SafeUnit(normal);
            s.brdf=GBufferDataToBRDFData(gb);
            s.flags=gb.materialFlags;s.ao=b.a;s.n=gb.normalWS;
            s.roughness=1-saturate(c.a);s.p=PositionAt(uv,depth);s.depth=depth;
            return true;
        }
        bool SpecularReceiver(Receiver s)
        {
            if((s.flags&kMaterialFlagSpecularHighlightsOff)!=0)return false;
            if(_BurpeSpecularOnly!=0&&(s.flags&kMaterialFlagSpecularSetup)==0)return false;
            return true;
        }
        float3 Probe(float3 d,Receiver s,float2 uv,float roughness)
        {
            // Native 6000.6 per-pixel clustered probe lookup, not a guessed local cubemap.
            #if USE_CLUSTER_LIGHT_LOOP
            return GlossyEnvironmentReflection(d,s.p,roughness,1,uv);
            #else
            return WorldSky(d,roughness*(1.7-0.7*roughness)*6);
            #endif
        }
        bool NativeCompositionAvailable()
        {
            #if USE_CLUSTER_LIGHT_LOOP
            return _REFLECTION_PROBE_BLENDING;
            #else
            return false;
            #endif
        }

        uint BurpeHash(uint x)
        {
            x^=x>>16;x*=0x7feb352du;x^=x>>15;x*=0x846ca68bu;return x^(x>>16);
        }
        float BurpeRandom(uint x){return (BurpeHash(x)&0x00ffffffu)*(1.0/16777216.0);}
        float2 Sample2D(uint seed,int k,int count)
        {
            // Cranley-Patterson rotation of a low-discrepancy sequence;
            // independent frame/pixel seed is accumulated by the temporal pass.
            return frac(float2((k+.5)/count,(k+.5)*.61803398875)+float2(BurpeRandom(seed),BurpeRandom(seed^0x68bc21ebu)));
        }
        void Basis(float3 n,out float3 t,out float3 b)
        { t=SafeUnit(cross(abs(n.z)<.999?float3(0,0,1):float3(1,0,0),n));b=cross(n,t); }
        float3 CosineDirection(float3 n,float2 u)
        {
            float3 t,b;Basis(n,t,b);float a=2*PI*u.x;
            return SafeUnit(sqrt(u.y)*(t*cos(a)+b*sin(a))+n*sqrt(1-u.y));
        }
        float3 GGXDirection(float3 n,float3 v,float roughness,float2 u,float3 f0,out float3 w)
        {
            // GGX VNDF importance sampling. The distribution/PDF cancels analytically;
            // the remaining throughput is Schlick Fresnel times correlated Smith G2/G1.
            float a=max(.001,roughness*roughness),a2=a*a;
            float3 t,b;Basis(n,t,b);
            float3 localV=float3(dot(v,t),dot(v,b),max(.0001,dot(v,n)));
            float3 vh=SafeUnit(float3(a*localV.xy,localV.z));
            float lensq=dot(vh.xy,vh.xy);
            float3 t1=lensq>1e-8?float3(-vh.y,vh.x,0)*rsqrt(lensq):float3(1,0,0);
            float3 t2=cross(vh,t1);
            float rad=sqrt(u.x),phi=2*PI*u.y;
            float x=rad*cos(phi),y=rad*sin(phi);
            y=lerp(sqrt(saturate(1-x*x)),y,.5*(1+vh.z));
            float3 nh=x*t1+y*t2+sqrt(saturate(1-x*x-y*y))*vh;
            float3 m=SafeUnit(float3(a*nh.xy,max(0,nh.z)));
            float3 h=SafeUnit(t*m.x+b*m.y+n*m.z);
            float3 l=reflect(-v,h);
            float NoL=saturate(dot(n,l)),NoV=max(.0001,saturate(dot(n,v))),VoH=saturate(dot(v,h));
            float sv=sqrt(NoV*NoV*(1-a2)+a2),sl=sqrt(NoL*NoL*(1-a2)+a2);
            float g=NoL*(NoV+sv)/max(NoL*sv+NoV*sl,1e-5);
            w=NoL>0&&VoH>0?(f0+(1-f0)*pow(1-VoH,5))*saturate(g):0;
            return l;
        }

        struct ScreenHit { float t; float2 uv; float confidence; };
        bool ValidateScreen(float3 origin,float3 dir,float2 uv,float maxT,out ScreenHit hit)
        {
            hit=(ScreenHit)0;
            if(!Inside(uv))return false;
            Receiver source;if(!ReadReceiver(uv,source))return false;
            float3 relative=source.p-origin;
            float t=dot(relative,dir);
            float tolerance=max(Footprint(source.p)*2.0,.003);
            float separation=length(relative-dir*t);
            if(t<=.015||t>maxT||separation>min(_BurpeParams.z,tolerance)||dot(source.n,-dir)<=.015)return false;
            // The previous camera-view specular radiance is not valid hit lighting
            // for a different viewing direction. Only use screen radiance on diffuse-ish hits.
            float f=max(source.brdf.specular.r,max(source.brdf.specular.g,source.brdf.specular.b));
            float reliability=(1-smoothstep(.08,.3,f))*smoothstep(.15,.45,source.roughness);
            float2 edge=min(uv,1-uv);
            hit.t=t;hit.uv=uv;hit.confidence=reliability*saturate(min(edge.x,edge.y)*20);
            return hit.confidence>.01;
        }
        bool TraceScreenDDA(float3 origin,float3 ray,float maxT,out ScreenHit hit)
        {
            hit=(ScreenHit)0;
            float3 a=TransformWorldToView(origin),b=TransformWorldToView(origin+ray*maxT);
            float nearZ=-_ProjectionParams.y*1.01;
            if(a.z>=nearZ)return false;
            if(b.z>=nearZ)b=lerp(a,b,saturate((nearZ-a.z)/(b.z-a.z)));
            float4 ca=mul(UNITY_MATRIX_P,float4(a,1)),cb=mul(UNITY_MATRIX_P,float4(b,1));
            if(ca.w<=0||cb.w<=0)return false;
            // Use the inverse of Unity ComputeWorldSpacePosition's NDC convention.
            float2 ua=ComputeNormalizedDeviceCoordinatesWithZ(a,UNITY_MATRIX_P).xy;
            float2 ub=ComputeNormalizedDeviceCoordinatesWithZ(b,UNITY_MATRIX_P).xy;
            if(!Inside(ua))return false;
            float2 delta=ub-ua;
            float pixelLength=max(abs(delta.x)*_ScaledScreenParams.x,abs(delta.y)*_ScaledScreenParams.y);
            if(pixelLength<2)return false;
            float stepT=max(1,_BurpeParams.w)/pixelLength;
            float k0=rcp(ca.w),k1=rcp(cb.w);
            float z0=-a.z*k0,z1=-b.z*k1;
            float prev=0;bool hadFront=false;
            [loop] for(int j=1;j<=_BurpeSteps;j++)
            {
                float t=min(1,j*stepT);float2 suv=ua+delta*t;
                if(!Inside(suv))break;
                float sd=DepthAt(suv);
                if(SkyDepth(sd)){hadFront=false;prev=t;if(t>=1)break;continue;}
                float rz=lerp(z0,z1,t)/lerp(k0,k1,t);
                float sceneZ=Eye(PositionAt(suv,sd));
                if(rz<sceneZ)hadFront=true;
                else if(hadFront)
                {
                    float lo=prev,hi=t;
                    [unroll] for(int k=0;k<5;k++)
                    {
                        float mid=(lo+hi)*.5;float2 mu=ua+delta*mid;
                        float md=DepthAt(mu);
                        float mz=lerp(z0,z1,mid)/lerp(k0,k1,mid);
                        if(SkyDepth(md)||mz<Eye(PositionAt(mu,md)))lo=mid;else hi=mid;
                    }
                    if(ValidateScreen(origin,ray,ua+delta*hi,maxT,hit))return true;
                    hadFront=false;
                }
                prev=t;if(t>=1)break;
            }
            return false;
        }
        struct RayResult { float3 radiance; float coverage; int source; float distance; };
        RayResult ResolveRay(float3 origin,float3 ray,float roughness,bool allowScreen)
        {
            RayResult result=(RayResult)0;
            WorldHit world;world.t=_BurpeParams.y;world.tri=-1;world.bary=0;
            bool hasWorld=false;
            if(_BurpeWorldEnabled!=0)hasWorld=TraceWorld(origin,ray,.004,_BurpeParams.y,false,world);
            // First establish real world hit distance. The screen can refine this same hit,
            // or provide a closer visible object absent from the baked scene. Never add both.
            ScreenHit screen=(ScreenHit)0;bool hasScreen=false;
            if(allowScreen&&_BurpeScreenEnabled!=0)
            {
                float maxT=hasWorld?min(_BurpeParams.y,world.t+max(.01,Footprint(origin+ray*world.t)*2)):_BurpeParams.y;
                hasScreen=TraceScreenDDA(origin,ray,maxT,screen);
                if(!hasScreen&&hasWorld)
                {
                    float3 p=origin+ray*world.t;
                    if(Eye(p)>_ProjectionParams.y)
                        hasScreen=ValidateScreen(origin,ray,ComputeNormalizedDeviceCoordinatesWithZ(p,UNITY_MATRIX_VP).xy,maxT,screen);
                }
            }
            if(hasWorld)
            {
                // Mip from projected ray footprint; specular angular spread is integrated by the rays,
                // not by displaying several unfiltered copies of a sharp image.
                float lod=clamp(log2(max(1,world.t*.5)),0,5);
                WorldSurface surface=EvaluateWorldSurface(world,origin,ray,lod);
                result.radiance=ShadeWorld(surface,-ray);
                result.coverage=1;result.source=2;result.distance=world.t;
                if(hasScreen)
                {
                    float tolerance=max(.015,Footprint(surface.p)*2);
                    if(screen.t<world.t-tolerance)
                    {
                        result.radiance=SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_LinearClamp,screen.uv).rgb;
                        result.coverage=screen.confidence;result.source=1;result.distance=screen.t;
                    }
                    else if(abs(screen.t-world.t)<=tolerance)
                    {
                        result.radiance=lerp(result.radiance,SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_LinearClamp,screen.uv).rgb,screen.confidence);
                        result.source=3;
                    }
                }
            }
            else if(hasScreen)
            {
                result.radiance=SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_LinearClamp,screen.uv).rgb;
                result.coverage=screen.confidence;result.source=1;result.distance=screen.t;
            }
            return result;
        }

        float3 DiffuseTransport(Receiver s,uint seed)
        {
            float3 sum=0;int count=max(1,_BurpeDiffuseSamples);
            float3 origin=s.p+s.n*max(.003,Footprint(s.p)*.4);
            [loop] for(int k=0;k<count;k++)
            {
                float3 l=CosineDirection(s.n,Sample2D(seed^0xe6546b64u,k,count));
                RayResult hit=ResolveRay(origin,l,1,false);
                sum+=hit.coverage>0?hit.radiance:WorldSky(l,0);
            }
            // Cosine importance sampling cancels Lambert's cosine/pi in the estimator.
            return sum/count;
        }

        float4 TraceFragment(Varyings input):SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            float2 uv=input.texcoord;
            Receiver s;
            if(!ReadReceiver(uv,s))return 0;
            float3 v=GetWorldSpaceNormalizeViewDir(s.p);
            if(dot(s.n,v)<=0)return 0;
            if(_BurpeDebugMode==1)return float4(s.roughness.xxx,1);
            if(_BurpeDebugMode==2)return float4(s.brdf.specular,1);
            if(_BurpeDebugMode==3)return float4(s.n*.5+.5,1);
            uint2 pixel=(uint2)floor(input.positionCS.xy);
            uint seed=BurpeHash(pixel.x+pixel.y*65537u)^BurpeHash((uint)_BurpeFrame*1664525u);
            float3 origin=s.p+s.n*max(.003,Footprint(s.p)*.4);
            float3 mirror=reflect(-v,s.n);
            if(_BurpeDebugMode==4||_BurpeDebugMode==5||_BurpeDebugMode==6)
            {
                WorldHit h;
                if(_BurpeWorldEnabled==0)return 0;
                if(!TraceWorld(origin,mirror,.004,_BurpeParams.y,false,h))return 0;
                if(_BurpeDebugMode==4)return float4(1,1,1,1);
                WorldSurface surface=EvaluateWorldSurface(h,origin,mirror,0);
                if(_BurpeDebugMode==5)return float4(surface.albedo,1);
                return float4(ShadeWorld(surface,-mirror),1);
            }
            if(_BurpeDebugMode==8)
                return float4(DiffuseTransport(s,seed),1);
            float3 correction=0;
            if(_BurpeDiffuseMode!=0&&_BurpeWorldEnabled!=0)
                correction=(DiffuseTransport(s,seed)-WorldAmbient(s.n))*s.brdf.diffuse*s.ao*_BurpeDiffuseStrength;
            if(!SpecularReceiver(s))return float4(correction,1);
            int count=s.roughness<.025?1:clamp(_BurpeSamples,1,16);
            float3 env=Probe(mirror,s,uv,s.roughness);
            float3 sum=0,totalWeight=0,hitWeight=0;
            float3 sources=0;
            [loop] for(int k=0;k<count;k++)
            {
                float3 weight,ray;
                if(s.roughness<.025)
                {
                    ray=mirror;weight=1;
                }
                else ray=GGXDirection(s.n,v,s.roughness,Sample2D(seed,k,count),saturate(s.brdf.specular),weight);
                totalWeight+=weight;
                if(max(weight.r,max(weight.g,weight.b))<=0)continue;
                RayResult hit=ResolveRay(origin,ray,s.roughness,true);
                if(hit.coverage>0)
                {
                    sum+=weight*hit.coverage*hit.radiance;
                    hitWeight+=weight*hit.coverage;
                    if(hit.source==1)sources.g+=hit.coverage;
                    else if(hit.source==2)sources.b+=hit.coverage;
                    else {sources.g+=hit.coverage*.5;sources.b+=hit.coverage*.5;}
                }
                sources.r+=1-hit.coverage;
            }
            if(_BurpeDebugMode==7)return float4(sources/count,1);
            float3 normalizedDelta=(sum-env*hitWeight)/max(totalWeight,1e-5);
            float3 response=EnvironmentBRDFSpecular(s.brdf,Pow4(1-saturate(dot(s.n,v))));
            if(_BurpeDebugMode==9)return float4(abs(normalizedDelta*response*s.ao),1);
            // Don't subtract a made-up environment contribution on non-clustered renderers.
            // The world-only diagnostics remain available regardless of composition support.
            if(NativeCompositionAvailable())
                correction+=normalizedDelta*response*s.ao*_BurpeParams.x;
            return float4(correction,1);
        }

        // Pack oct normal and perceptual roughness into an exactly representable 24-bit integer.
        float PackGeometry(float3 n,float r)
        {
            float2 oct=saturate(PackNormalOctQuadEncode(n)*.5+.5);
            uint2 q=(uint2)round(oct*255);
            return (float)(q.x|(q.y<<8)|((uint)round(saturate(r)*255)<<16));
        }
        void UnpackGeometry(float data,out float3 n,out float r)
        {
            uint q=(uint)round(data);
            n=UnpackNormalOctQuadEncode(float2(q&255u,(q>>8)&255u)/255*2-1);
            r=((q>>16)&255u)/255.0;
        }
        struct TemporalOutput { float4 color:SV_Target0; float4 geometry:SV_Target1; };
        TemporalOutput TemporalFragment(Varyings input)
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            TemporalOutput o;o.color=0;o.geometry=float4(0,0,0,-1);
            float2 uv=input.texcoord;
            float4 center=SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_PointClamp,uv);
            Receiver s;if(center.a<.5||!ReadReceiver(uv,s))return o;
            o.geometry=float4(s.p,PackGeometry(s.n,s.roughness));
            // Debug views and deterministic near mirrors never accumulate stochastic history.
            if(_BurpeDebugMode!=0||s.roughness<.025){o.color=float4(center.rgb,1);return o;}
            float3 sum=center.rgb,sum2=center.rgb*center.rgb;float total=1;
            float tolerance=max(.004,Footprint(s.p)*2);
            [unroll] for(int y=-1;y<=1;y++)
            [unroll] for(int x=-1;x<=1;x++)
            {
                if(x==0&&y==0)continue;
                float2 tap=uv+float2(x,y)/_ScaledScreenParams.xy;
                if(!Inside(tap))continue;
                Receiver q;if(!ReadReceiver(tap,q))continue;
                float4 sample=SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_PointClamp,tap);
                if(sample.a<.5||abs(q.roughness-s.roughness)>.07||dot(q.n,s.n)<.94||
                   abs(dot(q.p-s.p,s.n))>tolerance||length(q.brdf.specular-s.brdf.specular)>.1)continue;
                float w=exp2(-abs(dot(q.p-s.p,s.n))/tolerance*4)*pow(saturate(dot(q.n,s.n)),16);
                sum+=sample.rgb*w;sum2+=sample.rgb*sample.rgb*w;total+=w;
            }
            float3 mean=sum/total;
            float3 deviation=sqrt(max(0,sum2/total-mean*mean));
            float3 current=lerp(center.rgb,mean,saturate(s.roughness*2));
            float count=1;
            if(_BurpeHistoryValid!=0)
            {
                float2 motion=SAMPLE_TEXTURE2D_X(_BurpeMotion,sampler_PointClamp,uv).xy;
                float2 prevUV=uv-motion;
                if(Inside(prevUV))
                {
                    float4 geo=SAMPLE_TEXTURE2D_X(_BurpeHistoryGeometry,sampler_PointClamp,prevUV);
                    float4 old=SAMPLE_TEXTURE2D_X(_BurpeHistory,sampler_PointClamp,prevUV);
                    if(geo.a>=0&&old.a>=1&&distance(geo.xyz,s.p)<max(.015,tolerance*2))
                    {
                        float3 n;float r;UnpackGeometry(geo.a,n,r);
                        float3 oldView=SafeUnit(_BurpePreviousCamera-s.p);
                        float3 view=GetWorldSpaceNormalizeViewDir(s.p);
                        float viewAgreement=dot(oldView,view);
                        if(dot(n,s.n)>.95&&abs(r-s.roughness)<.04&&viewAgreement>lerp(.9995,.95,s.roughness))
                        {
                            float3 margin=deviation*2.5+.005;
                            float3 history=clamp(old.rgb,mean-margin,mean+margin);
                            count=min(old.a+1,lerp(4,16,s.roughness));
                            current=lerp(current,history,(count-1)/count);
                        }
                    }
                }
            }
            o.color=float4(current,count);
            return o;
        }
        float4 CompositeFragment(Varyings input):SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            float4 resolved=SAMPLE_TEXTURE2D_X(_BurpeResolved,sampler_PointClamp,input.texcoord);
            if(_BurpeDebugMode!=0)return float4(resolved.rgb,1);
            float4 color=SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_LinearClamp,input.texcoord);
            return float4(max(0,color.rgb+resolved.rgb),color.a);
        }
        ENDHLSL
        Pass
        {
            Name "WorldAndScreenTrace"
            ZWrite Off ZTest Always Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment TraceFragment
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ REFLECTION_PROBE_ROTATION
            ENDHLSL
        }
        Pass
        {
            Name "TemporalReconstruction"
            ZWrite Off ZTest Always Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment TemporalFragment
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            ENDHLSL
        }
        Pass
        {
            Name "Composite"
            ZWrite Off ZTest Always Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment CompositeFragment
            ENDHLSL
        }
    }
    FallBack Off
}
