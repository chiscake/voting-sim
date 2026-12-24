// Lit World Space UI for thin printed shapes (ballot separator rules, checkbox frames and fills).
// Same lighting as "VotingSim/WorldUI URP Lit", plus analytic anti-aliasing for untextured quads.
//
// Why: without MSAA a solid Image quad is shaded only where it covers a pixel centre. A rule 1.2 canvas
// units thick (~0.25 mm) or a checkbox frame 2 units thick (~0.42 mm) is well under one pixel in the hand
// and on the table, so depending on the camera it drops out entirely (a whole checkbox edge disappears)
// or breaks into dashes when it runs diagonally across the pixel grid.
//
// BallotSheetView writes per-vertex data (needs Canvas.additionalShaderChannels TexCoord1):
//   TEXCOORD0.xy = vertex position relative to the rect centre, in canvas units (rect local space)
//   TEXCOORD1.xy = half size of the rect, in canvas units
//   TEXCOORD1.z  = > 0.5 marks the quad as expanded (straight edges only)
// The vertex shader pushes the expanded corners outwards by ~1.5 px (screen-space, capped) so the
// transparent margin around the shape always covers the pixel centres next to a sub-pixel edge; the
// fragment shader then shades each pixel by the analytic coverage of the true rectangle (box filter via
// fwidth), and for _FrameWidth > 0 subtracts the coverage of the inner rectangle to draw a frame.
Shader "VotingSim/WorldUI URP Lit AA"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _AmbientBoost ("Ambient Boost", Range(0, 4)) = 1
        _FrameWidth ("Frame Width (canvas units, 0 = filled rect)", Float) = 0
        _ExpandPixels ("Edge Expansion (pixels)", Range(0, 4)) = 1.5

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255

        _ColorMask ("Color Mask", Float) = 15

        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        // Standard depth test: stacked ballot sheets must never show lower sheets' UI through the paper above.
        ZTest LEqual
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Color;
                half _AmbientBoost;
                float _FrameWidth;
                float _ExpandPixels;
            CBUFFER_END

            // Set per CanvasRenderer by uGUI (e.g. (1,1,1,0) for alpha-only font textures); not a material property.
            half4 _TextureSampleAdd;
            float4 _ClipRect;

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float4 uv0 : TEXCOORD0;
                float4 uv1 : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 shape : TEXCOORD0;      // xy: position relative to rect centre, zw: rect half size (canvas units)
                half4 color : COLOR;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                float3 positionOS : TEXCOORD3;
                half fogFactor : TEXCOORD4;
                float shapeFlags : TEXCOORD6;            // x: expanded quad flag (constant per quad)
                #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                float4 shadowCoord : TEXCOORD5;
                #endif
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // Approximate size of one screen pixel in world units at world position posWS.
            float WorldUnitsPerPixel(float3 posWS)
            {
                float pixel = 1.0 / max(_ScreenParams.y, 1.0);
                if (unity_OrthoParams.w > 0.5)
                    return 2.0 * unity_OrthoParams.y * pixel;
                float viewDepth = max(-TransformWorldToView(posWS).z, 1e-4);
                return 2.0 * viewDepth * pixel / max(abs(UNITY_MATRIX_P._m11), 1e-5);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 positionOS = input.positionOS.xyz;
                float2 local = input.uv0.xy;
                float2 halfSize = max(input.uv1.xy, 0.0);
                float expanded = input.uv1.z;

                if (expanded > 0.5)
                {
                    // Canvas units -> world units along the graphic's own axes (includes canvas scaling).
                    float worldPerUnitX = length(TransformObjectToWorldDir(float3(1.0, 0.0, 0.0), false));
                    float worldPerUnitY = length(TransformObjectToWorldDir(float3(0.0, 1.0, 0.0), false));
                    float wupp = WorldUnitsPerPixel(TransformObjectToWorld(positionOS));
                    float2 unitsPerPixel = wupp / max(float2(worldPerUnitX, worldPerUnitY), 1e-7);

                    // Margin of ~_ExpandPixels px, never wider than the shape itself (bounds overlap with neighbours).
                    float2 margin = min(_ExpandPixels * unitsPerPixel, max(halfSize, 0.5 * unitsPerPixel));
                    float2 dir = sign(local);
                    positionOS.xy += dir * margin;
                    local += dir * margin;
                }

                VertexPositionInputs pos = GetVertexPositionInputs(positionOS);
                output.positionCS = pos.positionCS;
                output.positionWS = pos.positionWS;
                output.positionOS = positionOS;
                output.shape = float4(local, halfSize);
                output.shapeFlags = expanded;
                output.color = input.color * _Color;
                // Printed face of a World Space Canvas is its local -Z.
                output.normalWS = TransformObjectToWorldNormal(float3(0.0, 0.0, -1.0));
                output.fogFactor = ComputeFogFactor(pos.positionCS.z);

                #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                output.shadowCoord = GetShadowCoord(pos);
                #endif
                return output;
            }

            // Box-filtered coverage of an axis-aligned rectangle centred at the origin.
            float RectCoverage(float2 p, float2 halfSize, float2 fw)
            {
                float2 c = saturate((halfSize - abs(p)) / fw + 0.5);
                return c.x * c.y;
            }

            half LambertTerm(Light light, half3 normalWS)
            {
                return light.distanceAttenuation * light.shadowAttenuation * saturate(dot(normalWS, light.direction));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half4 albedo = input.color;

                if (input.shapeFlags > 0.5)
                {
                    float2 p = input.shape.xy;
                    float2 halfSize = input.shape.zw;
                    float2 fw = max(fwidth(p), 1e-5);
                    float coverage = RectCoverage(p, halfSize, fw);
                    if (_FrameWidth > 0.0)
                    {
                        float2 innerHalf = halfSize - _FrameWidth;
                        if (innerHalf.x > 0.0 && innerHalf.y > 0.0)
                            coverage -= RectCoverage(p, innerHalf, fw);
                    }
                    albedo.a *= saturate(coverage);
                }
                else
                {
                    // No per-vertex shape data (unexpected mesh): draw like the plain lit UI shader.
                    albedo *= SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, float2(0.5, 0.5)) + _TextureSampleAdd;
                }

                #ifdef UNITY_UI_CLIP_RECT
                float2 clipInside = step(_ClipRect.xy, input.positionOS.xy) * step(input.positionOS.xy, _ClipRect.zw);
                albedo.a *= clipInside.x * clipInside.y;
                #endif

                #ifdef UNITY_UI_ALPHACLIP
                clip(albedo.a - 0.001h);
                #endif

                half3 normalWS = normalize(input.normalWS);

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                inputData.shadowCoord = input.shadowCoord;
                #elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                #else
                inputData.shadowCoord = float4(0, 0, 0, 0);
                #endif

                half4 shadowMask = half4(1, 1, 1, 1);
                AmbientOcclusionFactor aoFactor;
                aoFactor.indirectAmbientOcclusion = 1.0h;
                aoFactor.directAmbientOcclusion = 1.0h;

                half3 lighting = SampleSHPixel(half3(0, 0, 0), normalWS) * _AmbientBoost;

                Light mainLight = GetMainLight(inputData.shadowCoord, input.positionWS, shadowMask);
                #ifdef _LIGHT_LAYERS
                uint meshRenderingLayers = GetMeshRenderingLayer();
                if (IsMatchingLightLayer(mainLight.layerMask, meshRenderingLayers))
                #endif
                {
                    lighting += mainLight.color * LambertTerm(mainLight, normalWS);
                }

                #if defined(_ADDITIONAL_LIGHTS) || defined(_ADDITIONAL_LIGHTS_VERTEX)
                uint pixelLightCount = GetAdditionalLightsCount();

                #if USE_CLUSTER_LIGHT_LOOP
                // Forward+: additional directional lights are not part of the cluster list.
                [loop] for (uint dirLightIndex = 0; dirLightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); dirLightIndex++)
                {
                    Light dirLight = GetAdditionalLight(dirLightIndex, inputData, shadowMask, aoFactor);
                    #ifdef _LIGHT_LAYERS
                    if (IsMatchingLightLayer(dirLight.layerMask, meshRenderingLayers))
                    #endif
                    {
                        lighting += dirLight.color * LambertTerm(dirLight, normalWS);
                    }
                }
                #endif

                LIGHT_LOOP_BEGIN(pixelLightCount)
                    Light light = GetAdditionalLight(lightIndex, inputData, shadowMask, aoFactor);
                    #ifdef _LIGHT_LAYERS
                    if (IsMatchingLightLayer(light.layerMask, meshRenderingLayers))
                    #endif
                    {
                        lighting += light.color * LambertTerm(light, normalWS);
                    }
                LIGHT_LOOP_END
                #endif

                half3 rgb = albedo.rgb * lighting;
                rgb = MixFog(rgb, InitializeInputDataFog(float4(input.positionWS, 1.0), input.fogFactor));
                return half4(rgb, albedo.a);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
