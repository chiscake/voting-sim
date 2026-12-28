// Clear tinted glass with a screen-space blur of the opaque scene behind it.
// Needs "Opaque Texture" enabled on the URP asset.
Shader "VotingSim/FrostedGlassBlur"
{
    Properties
    {
        _BaseColor ("Tint (A = strength)", Color) = (0.75, 0.88, 0.95, 0.18)
        _BlurRadius ("Blur Radius (m)", Range(0, 0.03)) = 0.015
        _Smoothness ("Smoothness", Range(0, 1)) = 0.92
        _Reflection ("Reflection", Range(0, 1)) = 0.6
        _SideShade ("Side Face Shade", Range(0.6, 1)) = 0.88
        _EdgeColor ("Edge Color (A = strength)", Color) = (0.85, 0.97, 1, 0.75)
        _EdgeWidth ("Edge Width (m)", Range(0, 0.03)) = 0.006
        _BoundsCenter ("Box Center (object)", Vector) = (0, 0.425, 0, 0)
        _BoundsExtents ("Box Half Size (object)", Vector) = (0.21, 0.435, 0.26, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-10" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }

            // The pass outputs the final color itself; depth keeps the nearest glass face on top.
            ZWrite On
            Cull Back
            Offset 1, 1

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _EdgeColor;
                float4 _BoundsCenter;
                float4 _BoundsExtents;
                float _BlurRadius;
                float _EdgeWidth;
                half _Smoothness;
                half _Reflection;
                half _SideShade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 positionOS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float3 normalOS : TEXCOORD3;
                float fogFactor : TEXCOORD4;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.positionOS = input.positionOS.xyz;
                output.normalOS = input.normalOS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half3 BlurredScene(float2 uv, float2 radius, float2 pixel)
            {
                // Golden-angle disc, rotated per pixel to hide banding.
                const int SampleCount = 48; // enough to keep a wide blur from looking grainy
                float rotation = InterleavedGradientNoise(pixel, 0) * TWO_PI;
                half3 sum = 0;
                for (int i = 0; i < SampleCount; i++)
                {
                    float angle = i * 2.39996323 + rotation;
                    float2 dir;
                    sincos(angle, dir.y, dir.x);
                    sum += SampleSceneColor(uv + dir * radius * sqrt((i + 0.5) / SampleCount));
                }
                return sum / SampleCount;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float3 normalWS = normalize(input.normalWS);
                float3 viewWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float2 uv = GetNormalizedScreenSpaceUV(input.positionCS);

                // Constant blur size in meters on the glass surface.
                float depth = max(-TransformWorldToView(input.positionWS).z, 0.2);
                float2 radius = _BlurRadius * 0.5 * float2(UNITY_MATRIX_P._m00, abs(UNITY_MATRIX_P._m11)) / depth;
                half3 color = BlurredScene(uv, radius, input.positionCS.xy);

                color = lerp(color, color * _BaseColor.rgb + _BaseColor.rgb * 0.12, _BaseColor.a);

                // Different shade per face direction so the walls do not merge.
                float3 faceOS = abs(normalize(input.normalOS));
                color *= lerp(1.0, _SideShade, faceOS.x);

                half fresnel = pow(1.0 - saturate(dot(normalWS, viewWS)), 4.0);
                half3 reflection = GlossyEnvironmentReflection(
                    reflect(-viewWS, normalWS), input.positionWS, 1.0 - _Smoothness, 1.0, uv);
                color = lerp(color, reflection, saturate((0.04 + fresnel) * _Reflection));

                Light light = GetMainLight();
                float3 halfDir = SafeNormalize(float3(light.direction) + viewWS);
                half specular = pow(saturate(dot(normalWS, halfDir)), exp2(10.0 * _Smoothness + 1.0));
                color += light.color * specular * 0.5;

                // Bright polished edges: two of the three coordinates are near the box bounds.
                float3 toBound = _BoundsExtents.xyz - abs(input.positionOS - _BoundsCenter.xyz);
                float3 near = 1.0 - smoothstep(_EdgeWidth * 0.5, _EdgeWidth + fwidth(input.positionOS), toBound);
                half edge = saturate(near.x * near.y + near.y * near.z + near.x * near.z);
                color = lerp(color, _EdgeColor.rgb, edge * _EdgeColor.a);

                return half4(MixFog(color, input.fogFactor), 1);
            }
            ENDHLSL
        }
    }
}
