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
        float4x4 _BurpeViewProjection;
        float4 _BurpeDiffuse, _BurpeEmission;
        float3 _BurpeLightDirection, _BurpeLightColor;
        float _BurpeTexelArea;
        int _BurpeMapSize;
        Texture2D<float4> _BurpePositions, _BurpeNormals, _BurpeFlux;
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

        float4 Indirect(Varyings input) : SV_Target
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
                float3 direction = delta * rsqrt(distanceSquared);
                float receiverCos = saturate(dot(receiverNormal, direction));
                if (receiverCos <= 0.0) continue;
                float sourceCos = saturate(dot(_BurpeNormals.Load(coord).xyz, -direction));
                // Finite-area near-field bound. Secondary occlusion is not estimated
                // by this diagnostic, so this gather is scoped to open fixtures.
                float form = receiverCos * sourceCos / max(distanceSquared, source.w * InvPi);
                irradiance += _BurpeFlux.Load(coord).rgb * form;
            }
            return float4(_BurpeDiffuse.rgb * (irradiance * InvPi), 1.0);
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
    }
    Fallback Off
}
