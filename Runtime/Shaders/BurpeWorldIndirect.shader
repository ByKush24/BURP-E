// SPDX-License-Identifier: Apache-2.0
Shader "Hidden/BURP-E/World Indirect"
{
    SubShader
    {
        Cull Off
        ZWrite On
        ZTest LEqual

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        float4x4 _BurpeViewProjection, _BurpeReceiverView, _BurpeLightVP;
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"
        float4 _BurpeDiffuse, _BurpeEmission;
        float4 _BurpeSurfaceTint, _BurpeSurfaceEmission, _BurpeSurfaceMetal, _BurpeSurfaceFlags;
        TEXTURE2D(_BurpeBaseMap); SAMPLER(sampler_BurpeBaseMap);
        TEXTURE2D(_BurpeMetalMap); SAMPLER(sampler_BurpeMetalMap);
        TEXTURE2D(_BurpeNormalMap); SAMPLER(sampler_BurpeNormalMap);
        TEXTURE2D(_BurpeEmitMap); SAMPLER(sampler_BurpeEmitMap);
        float4 _BurpeBaseMapST, _BurpeMetalMapST, _BurpeNormalMapST, _BurpeEmitMapST;
        float _BurpeBaseMapActive, _BurpeMetalMapActive, _BurpeNormalMapActive, _BurpeEmitMapActive;
        int _BurpeLocalLightCount;
        float4 _BurpeLocalPositions[32], _BurpeLocalColors[32], _BurpeLocalDirections[32], _BurpeLocalCones[32];
        float _BurpePreserveAmbient;
        float4 _BurpeGatherOffsets[121];
        int _BurpeGatherCount;
        float3 _BurpeLightDirection, _BurpeLightColor;
        float _BurpeTexelArea;
        int _BurpeMapSize;
        Texture2D<float4> _BurpePositions, _BurpeNormals, _BurpeFlux;
        Texture2D<float> _BurpeVisibilityDepth;
        float3 _BurpeLightEye;
        float _BurpeVisibilityTexel, _BurpeMaximumDistance, _BurpeIntensity;
        int _BurpeVisibilitySize, _BurpeVisibilitySteps;
        static const float InvPi = 0.31830988618;

        struct Attributes
        {
            float3 position : POSITION;
            float3 normal : NORMAL;
            float4 tangent : TANGENT;
            float2 uv : TEXCOORD0;
        };
        struct Varyings
        {
            float4 clip : SV_POSITION;
            float3 position : TEXCOORD0;
            float3 normal : TEXCOORD1;
            float4 tangent : TEXCOORD2;
            float2 uv : TEXCOORD3;
        };

        Varyings Vert(Attributes input)
        {
            Varyings output;
            output.position = TransformObjectToWorld(input.position);
            output.normal = TransformObjectToWorldNormal(input.normal);
            output.uv = input.uv;
            output.tangent = float4(TransformObjectToWorldDir(input.tangent.xyz, false),
                                    input.tangent.w * GetOddNegativeScale());
            output.clip = mul(_BurpeViewProjection, float4(output.position, 1.0));
            return output;
        }

        float2 MapUV(float2 uv, float4 st) { return uv * st.xy + st.zw; }

        float4 CapturedBase(Varyings input)
        {
            float4 base = _BurpeSurfaceTint;
            if (_BurpeBaseMapActive > 0.5)
                base *= SAMPLE_TEXTURE2D(_BurpeBaseMap, sampler_BurpeBaseMap, MapUV(input.uv, _BurpeBaseMapST));
            if (_BurpeSurfaceFlags.y >= 0) clip(base.a - _BurpeSurfaceFlags.y);
            return base;
        }

        float3 SurfaceNormal(Varyings input)
        {
            float3 normal = SafeNormalize(input.normal);
            if (dot(normal, normal) < .1)
                normal = SafeNormalize(cross(ddy(input.position), ddx(input.position)));
            if (_BurpeNormalMapActive > 0.5)
            {
                float3 tangent = SafeNormalize(input.tangent.xyz);
                float3 bitangent = cross(normal, tangent) * input.tangent.w;
                float3 mapped = UnpackNormalScale(SAMPLE_TEXTURE2D(_BurpeNormalMap, sampler_BurpeNormalMap,
                    MapUV(input.uv, _BurpeNormalMapST)), _BurpeSurfaceFlags.z);
                normal = SafeNormalize(TransformTangentToWorld(mapped, float3x3(tangent, bitangent, normal)));
            }
            return normal;
        }

        float3 LocalIrradiance(float3 position, float3 normal)
        {
            float3 lighting = 0;
            [loop] for (int i = 0; i < _BurpeLocalLightCount; i++)
            {
                float3 delta = _BurpeLocalPositions[i].xyz - position;
                float distance2 = max(dot(delta, delta), .01);
                float3 direction = delta * rsqrt(distance2);
                float range = saturate(1 - distance2 * _BurpeLocalPositions[i].w);
                float cone = saturate(dot(-direction, _BurpeLocalDirections[i].xyz) *
                                      _BurpeLocalCones[i].x + _BurpeLocalCones[i].y);
                lighting += _BurpeLocalColors[i].rgb * (range * range * cone * cone / distance2)
                            * saturate(dot(normal, direction));
            }
            return lighting;
        }

        struct ReflectiveSample
        {
            float4 positionArea : SV_Target0;
            float4 normal : SV_Target1;
            float4 flux : SV_Target2;
        };

        float2 LightUV(float3 position);

        ReflectiveSample Capture(Varyings input)
        {
            ReflectiveSample output = (ReflectiveSample)0;
            float3 geometricNormal = SafeNormalize(input.normal);
            if (dot(geometricNormal, geometricNormal) < .1)
                geometricNormal = SafeNormalize(cross(ddy(input.position), ddx(input.position)));
            float facing = dot(geometricNormal, _BurpeLightDirection);
            float3 diffuse = _BurpeDiffuse.rgb;
            float3 emission = _BurpeEmission.rgb;
            float3 normal = geometricNormal;
            if (_BurpeSurfaceFlags.x > .5)
            {
                diffuse = CapturedBase(input).rgb;
                float metal = _BurpeSurfaceMetal.x;
                if (_BurpeMetalMapActive > 0.5)
                {
                    float4 v = SAMPLE_TEXTURE2D(_BurpeMetalMap, sampler_BurpeMetalMap, MapUV(input.uv, _BurpeMetalMapST));
                    metal = _BurpeSurfaceMetal.w > .5 ? Max3(v.r,v.g,v.b) : v[(int)_BurpeSurfaceMetal.y];
                    metal = lerp(metal, 1 - metal, _BurpeSurfaceMetal.z);
                }
                diffuse *= 1 - saturate(metal);
                emission = _BurpeSurfaceEmission.rgb;
                if (_BurpeEmitMapActive > .5)
                    emission *= SAMPLE_TEXTURE2D(_BurpeEmitMap, sampler_BurpeEmitMap, MapUV(input.uv, _BurpeEmitMapST)).rgb;
                normal = SurfaceNormal(input);
            }
            // An exterior roof may hide every emitter in a room. Inside the
            // projected footprint of a sheltered lamp, peel the layer above
            // the lamp, retaining the original depth for directional shadows.
            float sunVisibility = 1;
            if (_BurpeLocalLightCount > 0)
            {
                float z = dot(input.position - _BurpeLightEye,-_BurpeLightDirection);
                float bias = _BurpeVisibilityTexel;
                [loop] for (int j=0; j<_BurpeLocalLightCount; ++j)
                {
                    float3 lamp = _BurpeLocalPositions[j].xyz;
                    float3 delta = lamp - input.position;
                    float3 lateral = delta - dot(delta,_BurpeLightDirection)*_BurpeLightDirection;
                    if (dot(lateral,lateral)*_BurpeLocalPositions[j].w > 1) continue;
                    float2 uv = LightUV(lamp);
                    if (any(uv < 0) || any(uv >= 1)) continue;
                    float lampZ = dot(lamp-_BurpeLightEye,-_BurpeLightDirection);
                    float roof = _BurpeVisibilityDepth.Load(int3(int2(uv*_BurpeVisibilitySize),0));
                    if (roof > 0 && roof + bias < lampZ && z < lampZ-bias) discard;
                }
                float front = _BurpeVisibilityDepth.Load(int3(int2(LightUV(input.position)*_BurpeVisibilitySize),0));
                if (front > 0 && front + bias < z) sunVisibility = 0;
            }
            if (facing <= 0.0) return output;
            float area = _BurpeTexelArea / max(facing, 0.1);
            float3 outgoing = emission + diffuse * InvPi *
                (_BurpeLightColor * sunVisibility * saturate(dot(normal, _BurpeLightDirection)) + LocalIrradiance(input.position, normal));
            output.positionArea = float4(input.position, area);
            output.normal = float4(normal, 1.0);
            output.flux = float4(outgoing * area, 1.0);
            return output;
        }

        float VisibilityDepth(Varyings input) : SV_Target
        {
            if (_BurpeSurfaceFlags.x > .5) CapturedBase(input);
            return dot(input.position - _BurpeLightEye, -_BurpeLightDirection);
        }

        float2 LightUV(float3 position)
        {
            float2 uv = mul(_BurpeLightVP, float4(position, 1)).xy * 0.5 + 0.5;
            #if UNITY_UV_STARTS_AT_TOP
                uv.y = 1 - uv.y;
            #endif
            return uv;
        }

        // Short depth-buffer rays in light space can test blockers outside the camera.
        // A finite depth slab prevents treating everything behind the first surface as solid.
        bool Occluded(float3 receiver, float3 receiverNormal, float3 source, float3 sourceNormal)
        {
            float bias = max(0.008, _BurpeVisibilityTexel * 0.35);
            receiver += receiverNormal * bias;
            source += sourceNormal * bias;
            float2 a = LightUV(receiver);
            float2 b = LightUV(source);
            float2 footprint = abs(b - a) * _BurpeVisibilitySize;
            int steps = min(_BurpeVisibilitySteps, max(1, (int)ceil(max(footprint.x, footprint.y))));
            float from = dot(receiver - _BurpeLightEye, -_BurpeLightDirection);
            float to = dot(source - _BurpeLightEye, -_BurpeLightDirection);
            float depthHalfStep = abs(to - from) / (2 * steps);
            // Cover motion within the capped ray interval as well as the depth texel footprint.
            float thickness = max(_BurpeVisibilityTexel * 1.5, 0.75 * length(source - receiver) / steps);
            [loop] for (int i = 0; i < steps; i++)
            {
                float t = (i + 0.5) / steps;
                // Do not mistake the emitter or receiver footprint for a blocker.
                if (min(t,1-t) * max(footprint.x,footprint.y) < .75) continue;
                float2 uv = lerp(a, b, t);
                if (any(uv < 0) || any(uv >= 1)) continue;
                float front = _BurpeVisibilityDepth.Load(int3((int2)(uv * _BurpeVisibilitySize), 0));
                float depth = lerp(from, to, t);
                float nearDepth = depth - depthHalfStep;
                float farDepth = depth + depthHalfStep;
                if (front > 0 && front + bias < farDepth &&
                    front + thickness > nearDepth)
                    return true;
            }
            return false;
        }

        float3 Gather(Varyings input, bool secondaryVisibility)
        {
            float3 irradiance = 0.0;
            float3 receiverNormal = secondaryVisibility ? SurfaceNormal(input) : SafeNormalize(input.normal);
            int2 center = int2(LightUV(input.position)*_BurpeMapSize);
            int count = secondaryVisibility ? _BurpeGatherCount : _BurpeMapSize*_BurpeMapSize;
            [loop] for (int i = 0; i < count; ++i)
            {
                int3 coord;
                float represented = 1;
                if (secondaryVisibility)
                {
                    float3 sampleCell = _BurpeGatherOffsets[i].xyz;
                    coord = int3(center + int2(sampleCell.xy),0);
                    if (any(coord.xy < 0) || any(coord.xy >= _BurpeMapSize)) continue;
                    represented = sampleCell.z;
                }
                else coord = int3(i % _BurpeMapSize,i / _BurpeMapSize,0);
                float4 source = _BurpePositions.Load(coord);
                if (source.w <= 0.0) continue;
                float3 delta = source.xyz - input.position;
                float distanceSquared = dot(delta, delta);
                if (distanceSquared <= 1e-8) continue;
                if (secondaryVisibility && distanceSquared >= _BurpeMaximumDistance * _BurpeMaximumDistance) continue;
                float3 direction = delta * rsqrt(distanceSquared);
                float receiverCos = saturate(dot(receiverNormal, direction));
                if (receiverCos <= 0.0) continue;
                float3 sourceNormal = _BurpeNormals.Load(coord).xyz;
                float sourceCos = saturate(dot(sourceNormal, -direction));
                if (sourceCos <= 0.0) continue;
                float3 flux = _BurpeFlux.Load(coord).rgb;
                if (!any(flux > 0)) continue;
                if (secondaryVisibility && _BurpeVisibilitySteps > 0 &&
                    Occluded(input.position, receiverNormal, source.xyz, sourceNormal)) continue;
                float area = source.w * represented;
                float form = receiverCos * sourceCos * represented / max(distanceSquared, area * InvPi);
                if (secondaryVisibility)
                    form *= 1.0 - smoothstep(0.64, 1.0, distanceSquared / (_BurpeMaximumDistance * _BurpeMaximumDistance));
                irradiance += flux * form;
            }
            return irradiance * InvPi;
        }

        float4 Indirect(Varyings input) : SV_Target
        {
            return float4(_BurpeDiffuse.rgb * Gather(input, false), 1.0);
        }

        float4 Receiver(Varyings input) : SV_Target
        {
            // The camera can be inside an FPS head or body. Match material
            // culling instead of letting the back of that mesh replace all receivers.
            float facing = dot(input.normal, GetWorldSpaceNormalizeViewDir(input.position));
            if ((_BurpeSurfaceFlags.w == 2 && facing < 0) ||
                (_BurpeSurfaceFlags.w == 1 && facing > 0)) discard;
            CapturedBase(input);
            float depth = -mul(_BurpeReceiverView, float4(input.position, 1)).z;
            float2 uv = LightUV(input.position);
            if (any(uv < 0) || any(uv >= 1)) return 0;
            return float4(Gather(input, true) * _BurpeIntensity, _BurpePreserveAmbient > .5 ? -depth : depth);
        }
        ENDHLSL

        Pass
        {
            Name "Capture"
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Capture
            ENDHLSL
        }
        Pass
        {
            Name "Indirect"
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Indirect
            ENDHLSL
        }

        Pass
        {
            Name "Visibility"
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment VisibilityDepth
            ENDHLSL
        }

        Pass
        {
            Name "Receiver"
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Receiver
            ENDHLSL
        }
    }
    Fallback Off
}
