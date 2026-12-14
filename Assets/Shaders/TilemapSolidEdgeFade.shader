Shader "Custom/TilemapSolidEdgeFade"
{
    Properties
    {
        _MainTex("Diffuse", 2D) = "white" {}
        _MaskTex("Mask", 2D) = "white" {}
        _NormalMap("Normal Map", 2D) = "bump" {}
        [MaterialToggle] _ZWrite("ZWrite", Float) = 0

        _FadeStart("Fade Start (Inner Tile 0..1)", Range(0.05, 1.0)) = 0.5
        _FadeEnd("Fade End (Outer Edge 0..1)", Range(0.0, 0.95)) = 0.04
        _FadeColor("Fade Color", Color) = (0, 0, 0, 1)
        _AlphaFadeStrength("Alpha Fade", Range(0.0, 1.0)) = 0.0

        [Header(Pixel Art Lighting)]
        _PixelLightBlend("Pixel Light Effect", Range(0.0, 1.0)) = 1.0
        _LightPPU("Light Pixel PPU", Float) = 64.0
        _LightSteps("Light Steps (Bands)", Range(2, 16)) = 6
        _LightMaxRange("Light Quantize Range", Range(0.25, 3.0)) = 1.2
        _LightGamma("Band Distribution (Gamma)", Range(0.3, 2.5)) = 1.0
        _ThresholdShift("Contour Shift", Range(-0.5, 0.5)) = 0.0
        _MinLightFloor("Shadow Ambient Keep", Range(0.0, 1.0)) = 0.65

        [HideInInspector] _EdgeMaskTex("Edge Mask Tex", 2D) = "black" {}
        [HideInInspector] _CornerMaskTex("Corner Mask Tex", 2D) = "black" {}
        [HideInInspector] _MaskOrigin("Mask Origin (XY)", Vector) = (0, 0, 0, 0)
        [HideInInspector] _MaskSize("Mask Size (XY)", Vector) = (1, 1, 1, 1)
        [HideInInspector] _GridOrigin("Grid Origin (XY)", Vector) = (0, 0, 0, 0)
        [HideInInspector] _CellSize("Cell Size (XY)", Vector) = (1, 1, 1, 1)

        // Legacy properties
        [HideInInspector] _Color("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor("RendererColor", Color) = (1,1,1,1)
        [HideInInspector] _AlphaTex("External Alpha", 2D) = "white" {}
        [HideInInspector] _EnableExternalAlpha("Enable External Alpha", Float) = 0
    }

    SubShader
    {
        Tags {"Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off
        ZWrite [_ZWrite]

        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex LitVertex
            #pragma fragment LitFragment

            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"

            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY
            #pragma multi_compile _ SKINNED_SPRITE

            struct Attributes
            {
                COMMON_2D_INPUTS
                half4 color        : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_LIT_OUTPUTS
                float3 worldPos    : TEXCOORD3;
                half4 color        : COLOR;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Lit2DCommon.hlsl"
            #include "Assets/Shaders/Include/PixelArtLighting2D.hlsl"

            TEXTURE2D(_EdgeMaskTex);
            SAMPLER(sampler_EdgeMaskTex);
            TEXTURE2D(_CornerMaskTex);
            SAMPLER(sampler_CornerMaskTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _FadeColor;
                float _FadeStart;
                float _FadeEnd;
                float _AlphaFadeStrength;
                float4 _MaskOrigin;
                float4 _MaskSize;
                float4 _GridOrigin;
                float4 _CellSize;
                float _PixelLightBlend;
                float _LightPPU;
                float _LightSteps;
                float _LightMaxRange;
                float _LightGamma;
                float _ThresholdShift;
                float _MinLightFloor;
            CBUFFER_END

            float ComputeTileEdgeFade(float2 worldXY)
            {
                float2 maskUV = (worldXY - _MaskOrigin.xy) / max(float2(0.0001, 0.0001), _MaskSize.xy);
                if (maskUV.x < 0.0 || maskUV.x > 1.0 || maskUV.y < 0.0 || maskUV.y > 1.0)
                    return 1.0;

                half4 edgeMask = SAMPLE_TEXTURE2D(_EdgeMaskTex, sampler_EdgeMaskTex, maskUV);
                half4 cornerMask = SAMPLE_TEXTURE2D(_CornerMaskTex, sampler_CornerMaskTex, maskUV);
                float2 cellFrac = frac((worldXY - _GridOrigin.xy) / max(float2(0.0001, 0.0001), _CellSize.xy));

                float fadeL = edgeMask.r > 0.5 ? smoothstep(_FadeEnd, _FadeStart, cellFrac.x) : 1.0;
                float fadeR = edgeMask.g > 0.5 ? smoothstep(_FadeEnd, _FadeStart, 1.0 - cellFrac.x) : 1.0;
                float fadeB = edgeMask.b > 0.5 ? smoothstep(_FadeEnd, _FadeStart, cellFrac.y) : 1.0;
                float fadeT = edgeMask.a > 0.5 ? smoothstep(_FadeEnd, _FadeStart, 1.0 - cellFrac.y) : 1.0;

                float fadeBL = cornerMask.r > 0.5 ? smoothstep(_FadeEnd, _FadeStart, length(float2(cellFrac.x, cellFrac.y))) : 1.0;
                float fadeBR = cornerMask.g > 0.5 ? smoothstep(_FadeEnd, _FadeStart, length(float2(1.0 - cellFrac.x, cellFrac.y))) : 1.0;
                float fadeTL = cornerMask.b > 0.5 ? smoothstep(_FadeEnd, _FadeStart, length(float2(cellFrac.x, 1.0 - cellFrac.y))) : 1.0;
                float fadeTR = cornerMask.a > 0.5 ? smoothstep(_FadeEnd, _FadeStart, length(float2(1.0 - cellFrac.x, 1.0 - cellFrac.y))) : 1.0;

                return fadeL * fadeR * fadeB * fadeT * fadeBL * fadeBR * fadeTL * fadeTR;
            }

            Varyings LitVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings o = CommonLitVertex(input);
                o.worldPos = TransformObjectToWorld(input.positionOS);
                o.color = input.color * _Color * unity_SpriteColor;
                return o;
            }

            half4 LitFragment(Varyings input) : SV_Target
            {
                float fade = _AbyssDisableDarkening > 0.5 ? 1.0 : ComputeTileEdgeFade(input.worldPos.xy);
                half4 tint = input.color;
                tint.a *= lerp(1.0, fade, _AlphaFadeStrength);

                const half4 main = tint * SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                const half4 mask = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv);
                const half3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, input.uv));

                SurfaceData2D surfaceData;
                InputData2D inputData;
                InitializeSurfaceData(main.rgb, main.a, mask, normalTS, surfaceData);
                InitializeInputData(input.uv, input.lightingUV, inputData);

            #if defined(DEBUG_DISPLAY)
                SETUP_DEBUG_TEXTURE_DATA_2D_NO_TS(inputData, input.positionWS, input.positionCS, _MainTex);
                surfaceData.normalWS = input.normalWS;
            #endif

                half4 lit = PixelArtCombinedShapeLight(
                    surfaceData,
                    inputData,
                    input.worldPos,
                    _LightPPU,
                    _LightSteps,
                    _LightMaxRange,
                    _LightGamma,
                    _ThresholdShift,
                    _MinLightFloor,
                    _PixelLightBlend);
                lit.rgb = lerp(_FadeColor.rgb * lit.a, lit.rgb, fade);
                return lit;
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "NormalsRendering"}

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex NormalsRenderingVertex
            #pragma fragment NormalsRenderingFragment

            #pragma multi_compile_instancing
            #pragma multi_compile _ SKINNED_SPRITE

            struct Attributes
            {
                COMMON_2D_NORMALS_INPUTS
                float4 color        : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_NORMALS_OUTPUTS
                half4   color           : COLOR;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Normals2DCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _FadeColor;
                float _FadeStart;
                float _FadeEnd;
                float _AlphaFadeStrength;
                float4 _MaskOrigin;
                float4 _MaskSize;
                float4 _GridOrigin;
                float4 _CellSize;
                float _PixelLightBlend;
                float _LightPPU;
                float _LightSteps;
                float _LightMaxRange;
                float _LightGamma;
                float _ThresholdShift;
                float _MinLightFloor;
            CBUFFER_END

            Varyings NormalsRenderingVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings o = CommonNormalsVertex(input);
                o.color = input.color * _Color * unity_SpriteColor;
                return o;
            }

            half4 NormalsRenderingFragment(Varyings input) : SV_Target
            {
                SetUpSpriteInstanceProperties();
                return CommonNormalsFragment(input, input.color);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" "Queue"="Transparent" "RenderType"="Transparent"}

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex UnlitVertex
            #pragma fragment UnlitFragment

            struct Attributes
            {
                COMMON_2D_INPUTS
                half4 color : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_OUTPUTS
                float2 worldXY : TEXCOORD1;
                half4 color : COLOR;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/2DCommon.hlsl"

            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY SKINNED_SPRITE

            TEXTURE2D(_EdgeMaskTex);
            SAMPLER(sampler_EdgeMaskTex);
            TEXTURE2D(_CornerMaskTex);
            SAMPLER(sampler_CornerMaskTex);

            float _AbyssDisableDarkening;

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _FadeColor;
                float _FadeStart;
                float _FadeEnd;
                float _AlphaFadeStrength;
                float4 _MaskOrigin;
                float4 _MaskSize;
                float4 _GridOrigin;
                float4 _CellSize;
                float _PixelLightBlend;
                float _LightPPU;
                float _LightSteps;
                float _LightMaxRange;
                float _LightGamma;
                float _ThresholdShift;
                float _MinLightFloor;
            CBUFFER_END

            float ComputeTileEdgeFadeUnlit(float2 worldXY)
            {
                float2 maskUV = (worldXY - _MaskOrigin.xy) / max(float2(0.0001, 0.0001), _MaskSize.xy);
                if (maskUV.x < 0.0 || maskUV.x > 1.0 || maskUV.y < 0.0 || maskUV.y > 1.0)
                    return 1.0;

                half4 edgeMask = SAMPLE_TEXTURE2D(_EdgeMaskTex, sampler_EdgeMaskTex, maskUV);
                half4 cornerMask = SAMPLE_TEXTURE2D(_CornerMaskTex, sampler_CornerMaskTex, maskUV);
                float2 cellFrac = frac((worldXY - _GridOrigin.xy) / max(float2(0.0001, 0.0001), _CellSize.xy));

                float fadeL = edgeMask.r > 0.5 ? smoothstep(_FadeEnd, _FadeStart, cellFrac.x) : 1.0;
                float fadeR = edgeMask.g > 0.5 ? smoothstep(_FadeEnd, _FadeStart, 1.0 - cellFrac.x) : 1.0;
                float fadeB = edgeMask.b > 0.5 ? smoothstep(_FadeEnd, _FadeStart, cellFrac.y) : 1.0;
                float fadeT = edgeMask.a > 0.5 ? smoothstep(_FadeEnd, _FadeStart, 1.0 - cellFrac.y) : 1.0;

                float fadeBL = cornerMask.r > 0.5 ? smoothstep(_FadeEnd, _FadeStart, length(float2(cellFrac.x, cellFrac.y))) : 1.0;
                float fadeBR = cornerMask.g > 0.5 ? smoothstep(_FadeEnd, _FadeStart, length(float2(1.0 - cellFrac.x, cellFrac.y))) : 1.0;
                float fadeTL = cornerMask.b > 0.5 ? smoothstep(_FadeEnd, _FadeStart, length(float2(cellFrac.x, 1.0 - cellFrac.y))) : 1.0;
                float fadeTR = cornerMask.a > 0.5 ? smoothstep(_FadeEnd, _FadeStart, length(float2(1.0 - cellFrac.x, 1.0 - cellFrac.y))) : 1.0;

                return fadeL * fadeR * fadeB * fadeT * fadeBL * fadeBR * fadeTL * fadeTR;
            }

            Varyings UnlitVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings o = CommonUnlitVertex(input);
                o.worldXY = TransformObjectToWorld(input.positionOS).xy;
                o.color = input.color * _Color * unity_SpriteColor;
                return o;
            }

            half4 UnlitFragment(Varyings input) : SV_Target
            {
                float fade = _AbyssDisableDarkening > 0.5 ? 1.0 : ComputeTileEdgeFadeUnlit(input.worldXY);
                half4 tint = input.color;
                tint.a *= lerp(1.0, fade, _AlphaFadeStrength);
                half4 col = CommonUnlitFragment(input, tint);
                col.rgb = lerp(_FadeColor.rgb * col.a, col.rgb, fade);
                return col;
            }
            ENDHLSL
        }
    }
}
