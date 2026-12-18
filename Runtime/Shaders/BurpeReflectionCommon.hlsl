// SPDX-License-Identifier: Apache-2.0
#ifndef BURPE_REFLECTION_COMMON
#define BURPE_REFLECTION_COMMON

float BurpeReflectionBias(float3 position, float3 eye)
{
    return max(.003, distance(position, eye) * .0005);
}

float BurpeRadianceFootprint(float roughness, float travel, float projectionPixels, float eyeDepth)
{
    return max(1, roughness * roughness * travel * projectionPixels / max(eyeDepth, .1));
}

float2 BurpeDepthTexelUV(float2 uv, uint2 size)
{
    return (min(uint2(uv * size), size - 1u) + .5) / size;
}

// Both routes use the same visible radiance footprint. A foreground or
// background discontinuity at its corners falls back to the exact hit. The
// subsequent receiver-space filter still has distance and surface information.
float3 BurpeVisibleColor(Texture2D<float4> source, Texture2D<float4> mips, Texture2D<float> depthTex,
                         float2 uv, float2 size, float depth, float footprint)
{
    float3 exact = source.SampleLevel(sampler_PointClamp,uv,0).rgb;
    if (footprint <= 1) return exact;
    float lod = clamp(log2(footprint*.5),0,4);
    float2 radius = exp2(ceil(lod)+1) / size;
    if (any(uv < radius) || any(uv >= 1-radius)) return exact;
    float4 corners = float4(depthTex.SampleLevel(sampler_PointClamp,uv+radius,0),
                            depthTex.SampleLevel(sampler_PointClamp,uv-radius,0),
                            depthTex.SampleLevel(sampler_PointClamp,uv+float2(radius.x,-radius.y),0),
                            depthTex.SampleLevel(sampler_PointClamp,uv+float2(-radius.x,radius.y),0));
    // Opposite corners on a planar surface have symmetric device depth.
    float2 error = abs((corners.xz+corners.yw)*.5-depth);
    float tolerance = max(1e-6,min(depth,1-depth)*.015);
    if (any(error > tolerance)) return exact;
    return lerp(exact,mips.SampleLevel(sampler_TrilinearClamp,uv,lod).rgb,smoothstep(1,4,footprint));
}

// Positive alpha stores log distance and a route tag. Miss RGB carries the
// certified prefix, traversal stop and reserved zero. Negative alpha records why.
#define BURPE_EXIT -1
#define BURPE_LIMIT -2
#define BURPE_UNCERTAIN -3
#define BURPE_NEAR -4
#define BURPE_RANGE -5
float BurpeHit(float travel, float route)
{
    return route * 16 + min(15.99, log2(1 + travel));
}
float BurpeTravel(float packed)
{
    return exp2(packed - floor(packed / 16) * 16) - 1;
}
#endif
