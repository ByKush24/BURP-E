#ifndef BURPE_WORLD_TRACING_INCLUDED
#define BURPE_WORLD_TRACING_INCLUDED
// Shared scene-space geometry and hit-lighting library. Data layout matches BurpeWorldAsset.
StructuredBuffer<float4> _BurpeNodes, _BurpeTriangles, _BurpeMaterials;
TEXTURE2D_ARRAY(_BurpeWorldMaps); SAMPLER(sampler_BurpeWorldMaps);
int _BurpeNodeCount, _BurpeLightCount;
float4 _BurpeLightPos[16], _BurpeLightColor[16], _BurpeLightDir[16], _BurpeLightCone[16];
float4 _BurpeSH[7];
TEXTURECUBE(_BurpeWorldSky); SAMPLER(sampler_BurpeWorldSky);
float4 _BurpeWorldSkyHDR;
float _BurpeHasWorldSky;

struct WorldHit { float t; float2 bary; int tri; };
struct WorldSurface { float3 p,n,ng,albedo,f0,emission; float roughness,metallic; bool unlit; };

float3 SafeUnit(float3 v) { return v*rsqrt(max(dot(v,v),1e-20)); }
float Channel(float4 v,int c) { return c==0?v.r:c==1?v.g:c==2?v.b:v.a; }
float4 WorldMap(float index,float2 uv,float4 st,float lod)
{
    if(index<0) return 1;
    return SAMPLE_TEXTURE2D_ARRAY_LOD(_BurpeWorldMaps,sampler_BurpeWorldMaps,uv*st.xy+st.zw,(int)index,lod);
}
bool BoxHit(float3 p,float3 d,float3 lo,float3 hi,float maxT)
{
    if(any(lo>hi))return false;
    float nearT=0,farT=maxT;
    [unroll] for(int a=0;a<3;a++)
    {
        if(abs(d[a])<1e-8)
        { if(p[a]<lo[a]||p[a]>hi[a]) return false; }
        else
        {
            float x=(lo[a]-p[a])/d[a],y=(hi[a]-p[a])/d[a];
            nearT=max(nearT,min(x,y));farT=min(farT,max(x,y));
            if(farT<nearT)return false;
        }
    }
    return true;
}
bool TriangleHit(int idx,float3 p,float3 d,float tMin,float tMax,out float distance,out float2 bary)
{
    int i=idx*8;
    distance=0;bary=0;
    if(_BurpeTriangles[i+7].w<.5)return false;
    float3 a=_BurpeTriangles[i].xyz,b=_BurpeTriangles[i+1].xyz,c=_BurpeTriangles[i+2].xyz;
    float3 e1=b-a,e2=c-a,h=cross(d,e2);
    float det=dot(e1,h);distance=0;bary=0;
    if(abs(det)<1e-8)return false;
    float inv=rcp(det);float3 s=p-a;
    float u=dot(s,h)*inv;if(u<0||u>1)return false;
    float3 q=cross(s,e1);float v=dot(d,q)*inv;if(v<0||u+v>1)return false;
    distance=dot(e2,q)*inv;bary=float2(u,v);
    return distance>tMin&&distance<tMax;
}
float2 TriangleUV(int idx,float2 b)
{
    int i=idx*8;float4 uv=_BurpeTriangles[i+6];
    return uv.xy*(1-b.x-b.y)+uv.zw*b.x+_BurpeTriangles[i+7].xy*b.y;
}
bool OpaqueHit(int idx,float2 bary)
{
    int m=(int)_BurpeTriangles[idx*8].w*12;
    float cutoff=_BurpeMaterials[m+1].w;
    if(cutoff<0)return true;
    float4 base=_BurpeMaterials[m]*WorldMap(_BurpeMaterials[m+7].x,TriangleUV(idx,bary),_BurpeMaterials[m+2],0);
    return base.a>=cutoff;
}
bool TraceWorld(float3 p,float3 d,float tMin,float tMax,bool anyHit,out WorldHit hit)
{
    hit.t=tMax;hit.bary=0;hit.tri=-1;
    int node=0;
    [loop] while(node<_BurpeNodeCount)
    {
        int i=node*3;float4 lo=_BurpeNodes[i],hi=_BurpeNodes[i+1];int count=(int)_BurpeNodes[i+2].x;
        int escape=(int)hi.w;
        if(escape<=node||escape>_BurpeNodeCount)break;
        if(!BoxHit(p,d,lo.xyz,hi.xyz,hit.t)){node=escape;continue;}
        if(count==0){node++;continue;}
        int first=(int)lo.w;
        [loop] for(int k=0;k<count;k++)
        {
            float t;float2 uv;
            if(TriangleHit(first+k,p,d,tMin,hit.t,t,uv)&&OpaqueHit(first+k,uv))
            {
                hit.t=t;hit.bary=uv;hit.tri=first+k;
                if(anyHit)return true;
            }
        }
        node=escape;
    }
    return hit.tri>=0;
}
WorldSurface EvaluateWorldSurface(WorldHit hit,float3 origin,float3 direction,float lod)
{
    WorldSurface s=(WorldSurface)0;int i=hit.tri*8;int m=(int)_BurpeTriangles[i].w*12;
    float3 a=_BurpeTriangles[i].xyz,b=_BurpeTriangles[i+1].xyz,c=_BurpeTriangles[i+2].xyz;
    float2 uv=TriangleUV(hit.tri,hit.bary);
    float3 bary=float3(1-hit.bary.x-hit.bary.y,hit.bary);
    s.p=origin+direction*hit.t;
    s.ng=SafeUnit(cross(b-a,c-a));
    if(dot(s.ng,direction)>0)s.ng=-s.ng;
    s.n=SafeUnit(_BurpeTriangles[i+3].xyz*bary.x+_BurpeTriangles[i+4].xyz*bary.y+_BurpeTriangles[i+5].xyz*bary.z);
    if(dot(s.n,s.ng)<0)s.n=-s.n;
    float4 indices=_BurpeMaterials[m+7],params0=_BurpeMaterials[m+8],channels=_BurpeMaterials[m+9],params1=_BurpeMaterials[m+10],spec=_BurpeMaterials[m+11];
    s.albedo=max(0,_BurpeMaterials[m].rgb*WorldMap(indices.x,uv,_BurpeMaterials[m+2],lod).rgb);
    float4 metal=WorldMap(indices.y,uv,_BurpeMaterials[m+3],lod);
    s.metallic=indices.y>=0&&spec.w<0.5?saturate(lerp(Channel(metal,(int)channels.x),1-Channel(metal,(int)channels.x),params1.z)):saturate(params0.y);
    float r=params0.z;
    if(indices.z>=0)
    {
        float raw=Channel(WorldMap(indices.z,uv,_BurpeMaterials[m+4],lod),(int)channels.y);
        r=channels.w>0.5?1-raw*(1-params0.z):lerp(raw,1-raw,channels.z);
    }
    s.roughness=saturate(r);
    s.f0=spec.w>0.5?saturate(indices.y>=0?metal.rgb:spec.rgb):lerp((params1.x*params1.y).xxx,saturate(s.albedo),s.metallic);
    s.emission=_BurpeMaterials[m+1].rgb*WorldMap(params0.x,uv,_BurpeMaterials[m+6],lod).rgb;
    s.unlit=params1.w>0.5;
    // Reconstruct tangent basis from triangle edges and the normal-map UV transform.
    if(indices.w>=0)
    {
        float4 uv01=_BurpeTriangles[i+6];float2 uv2=_BurpeTriangles[i+7].xy;
        float2 du=(uv01.zw-uv01.xy)*_BurpeMaterials[m+5].xy;
        float2 dv=(uv2-uv01.xy)*_BurpeMaterials[m+5].xy;
        float det=du.x*dv.y-du.y*dv.x;
        if(abs(det)>1e-8)
        {
            float3 t=((b-a)*dv.y-(c-a)*du.y)/det;
            float3 bit=((c-a)*du.x-(b-a)*dv.x)/det;
            t=SafeUnit(t-s.n*dot(s.n,t));float handed=dot(cross(s.n,t),bit)<0?-1:1;
            float3 normalTS=UnpackNormalScale(WorldMap(indices.w,uv,_BurpeMaterials[m+5],lod),params0.w);
            float3 mapped=SafeUnit(t*normalTS.x+cross(s.n,t)*handed*normalTS.y+s.n*normalTS.z);
            if(dot(mapped,s.ng)>0.001)s.n=mapped;
        }
    }
    return s;
}
float3 WorldAmbient(float3 n)
{
    float4 x=float4(n,1),y=n.xyzz*n.yzzx;
    return max(0,float3(dot(_BurpeSH[0],x),dot(_BurpeSH[1],x),dot(_BurpeSH[2],x))
        +float3(dot(_BurpeSH[3],y),dot(_BurpeSH[4],y),dot(_BurpeSH[5],y))+_BurpeSH[6].rgb*(n.x*n.x-n.y*n.y));
}
float3 WorldSky(float3 d,float lod)
{
    if(_BurpeHasWorldSky<0.5)return 0;
    return max(0,DecodeHDREnvironment(SAMPLE_TEXTURECUBE_LOD(_BurpeWorldSky,sampler_BurpeWorldSky,d,lod),_BurpeWorldSkyHDR));
}
// Cook-Torrance GGX with correlated Smith visibility and Schlick dielectric/conductor Fresnel.
float3 WorldDirectBRDF(WorldSurface s,float3 v,float3 l)
{
    float NoL=saturate(dot(s.n,l)),NoV=max(1e-4,saturate(dot(s.n,v)));
    if(NoL<=0)return 0;
    float3 h=SafeUnit(l+v);
    float NoH=saturate(dot(s.n,h)),VoH=saturate(dot(v,h));
    float alpha=max(0.002,s.roughness*s.roughness),a2=alpha*alpha;
    float d=NoH*NoH*(a2-1)+1;
    float D=a2/max(1e-7,PI*d*d);
    float vis=0.5/max(1e-5,NoL*sqrt(NoV*NoV*(1-a2)+a2)+NoV*sqrt(NoL*NoL*(1-a2)+a2));
    float3 F=s.f0+(1-s.f0)*pow(1-VoH,5);
    float3 diffuse=(1-F)*s.albedo*(1-s.metallic)*INV_PI;
    return (diffuse+D*vis*F)*NoL;
}
float3 ShadeWorld(WorldSurface s,float3 v)
{
    if(s.unlit)return s.albedo+s.emission;
    float3 diffuse=s.albedo*(1-s.metallic)*(1-s.f0);
    float3 color=s.emission+diffuse*WorldAmbient(s.n);
    // Prefiltered sky for the hit's indirect specular, not the camera's screen highlight.
    float NoV=saturate(dot(s.n,v));
    float3 F=s.f0+(1-s.f0)*pow(1-NoV,5);
    color+=WorldSky(reflect(-v,s.n),s.roughness*(1.7-0.7*s.roughness)*6)*F;
    [loop] for(int j=0;j<_BurpeLightCount;j++)
    {
        float4 p=_BurpeLightPos[j],c=_BurpeLightColor[j],dir=_BurpeLightDir[j],cone=_BurpeLightCone[j];
        float3 l;float range,atten;
        if(p.w<0.5){l=dir.xyz;range=10000;atten=1;}
        else
        {
            float3 to=p.xyz-s.p;float d2=max(dot(to,to),1e-5);
            range=sqrt(d2);l=to/range;
            float f=saturate(1-pow(range/max(c.w,0.001),4));atten=f*f/d2;
            if(p.w>1.5)atten*=pow(saturate((dot(-l,dir.xyz)-cone.x)*cone.y),2);
        }
        if(atten<=0||dot(s.ng,l)<=0||dot(s.n,l)<=0)continue;
        WorldHit blocker;
        if(cone.z>0.5&&TraceWorld(s.p+s.ng*0.003,l,0.002,max(0.002,range-0.003),true,blocker))continue;
        color+=WorldDirectBRDF(s,v,l)*c.rgb*atten;
    }
    return max(0,color);
}
#endif
