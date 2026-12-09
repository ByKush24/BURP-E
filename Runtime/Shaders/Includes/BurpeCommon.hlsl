#ifndef BURPE_COMMON_INCLUDED
#define BURPE_COMMON_INCLUDED
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

float3 BurpeReconstructWorldPosition(float2 uv, float rawDepth, float4x4 inverseViewProjection)
{
#if !UNITY_REVERSED_Z
    rawDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, rawDepth);
#endif
    return ComputeWorldSpacePosition(uv, rawDepth, inverseViewProjection);
}

#endif
