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
