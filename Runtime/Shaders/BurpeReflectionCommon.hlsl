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

// Heitz's visible GGX normal sampling. The pattern is fixed in screen pixels and the
// spatial resolve integrates neighboring samples from the same material and surface.
float3 BurpeGlossyRay(float3 normal, float3 view, float roughness, float2 pixel)
{
    float3 mirror = reflect(-view, normal);
    if (roughness < .045) return mirror;

    float alpha = max(.002, roughness * roughness);
    float3 x = normalize(cross(abs(normal.z) < .999 ? float3(0,0,1) : float3(1,0,0), normal));
    float3 y = cross(normal, x);
    float3 localView = float3(dot(view,x), dot(view,y), max(.001,dot(view,normal)));
    float3 stretched = normalize(float3(alpha * localView.xy, localView.z));
    float len2 = dot(stretched.xy, stretched.xy);
    float3 t1 = len2 > 1e-6 ? float3(-stretched.y,stretched.x,0) * rsqrt(len2) : float3(1,0,0);
    float3 t2 = cross(stretched,t1);

    float2 sequence = frac(float2(dot(pixel,float2(.06711056,.00583715)) * 52.9829189,
                                 dot(pixel,float2(.75487766,.56984029))));
    // Radiance mips integrate the lobe footprint around this direction.
    // Sample the central visible GGX lobe rather than tracing its noisy tails.
    float radius = sqrt(sequence.y * .42);
    float phi = TWO_PI * sequence.x;
    float p1 = radius * cos(phi);
    float p2 = lerp(sqrt(saturate(1-p1*p1)), radius*sin(phi), .5+.5*stretched.z);
    float3 h = p1*t1 + p2*t2 + sqrt(saturate(1-p1*p1-p2*p2))*stretched;
    h = normalize(float3(alpha*h.xy,max(0,h.z)));
    return reflect(-view, normalize(h.x*x+h.y*y+h.z*normal));
}
#endif
