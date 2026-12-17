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
        float4 _BurpeDiffuse, _BurpeEmission;
        float3 _BurpeLightDirection, _BurpeLightColor;
        float _BurpeTexelArea;
        int _BurpeMapSize;
        Texture2D<float4> _BurpePositions, _BurpeNormals, _BurpeFlux;
        Texture2D<float> _BurpeVisibilityDepth;
        float3 _BurpeLightEye;
        float _BurpeVisibilityTexel, _BurpeMaximumDistance, _BurpeIntensity;
        int _BurpeVisibilitySize, _BurpeVisibilitySteps;
        static const float InvPi = 0.31830988618;

        struct Attributes { float3 position : POSITION; float3 normal : NORMAL; };
        struct Varyings
        {
            float4 clip : SV_POSITION;
            float3 position : TEXCOORD0;
            float3 normal : TEXCOORD1;
        };

        Varyings Vert(Attributes input)
        {
            Varyings output;
            output.position = TransformObjectToWorld(input.position);
            output.normal = TransformObjectToWorldNormal(input.normal);
            output.clip = mul(_BurpeViewProjection, float4(output.position, 1.0));
            return output;
        }

        struct ReflectiveSample
        {
            float4 positionArea : SV_Target0;
            float4 normal : SV_Target1;
            float4 flux : SV_Target2;
        };

        ReflectiveSample Capture(Varyings input)
        {
            ReflectiveSample output = (ReflectiveSample)0;
            float3 normal = SafeNormalize(input.normal);
            float facing = dot(normal, _BurpeLightDirection);
            // Keep back-facing blockers in depth. Only a sampled facing surface emits flux.
            if (facing <= 0.0) return output;
            // Projected light-texel area already contains the source cosine. Limit
            // deprojection for emissive area at grazing incidence (cosine >= 0.1).
            float area = _BurpeTexelArea / max(facing, 0.1);
            output.positionArea = float4(input.position, area);
            output.normal = float4(normal, 1.0);
            output.flux = float4(_BurpeDiffuse.rgb * _BurpeLightColor * (_BurpeTexelArea * InvPi)
                                  + _BurpeEmission.rgb * area, 1.0);
            return output;
        }

        float VisibilityDepth(Varyings input) : SV_Target
        {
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
            float3 receiverNormal = SafeNormalize(input.normal);
            [loop] for (int y = 0; y < _BurpeMapSize; y++)
            [loop] for (int x = 0; x < _BurpeMapSize; x++)
            {
                int3 coord = int3(x, y, 0);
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
                float form = receiverCos * sourceCos / max(distanceSquared, source.w * InvPi);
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
            return float4(Gather(input, true) * _BurpeIntensity,
                          -mul(_BurpeReceiverView, float4(input.position, 1)).z);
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
