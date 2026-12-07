Shader "Custom/MagicEnergyThread"
{
    Properties
    {
        [MainTexture] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)

        [Header(Thread Colors and HDR)]
        _CoreColor ("Core Color", Color) = (1.0, 0.94, 1.0, 1.0)
        _EdgeColor ("Edge Color", Color) = (0.78, 0.25, 1.0, 1.0)
        _CoreEmission ("Core Emission (HDR)", Range(0.5, 6.0)) = 2.5
        _EdgeEmission ("Edge Emission (HDR)", Range(0.2, 5.0)) = 1.8

        [Header(Flow and Dynamics)]
        _ScrollSpeed ("Scroll Speed", Range(-14.0, 14.0)) = 4.5
        _PixelSteps ("Pixel Steps", Range(8.0, 96.0)) = 28.0
        _Tension ("Tension (0..1)", Range(0.0, 1.0)) = 0.0
        _PulsePos ("Transfer Pulse Pos", Range(-0.5, 1.5)) = -1.0
        _PulseWidth ("Transfer Pulse Width", Range(0.02, 0.45)) = 0.14
        _PulseColor ("Transfer Pulse Color", Color) = (1.0, 0.92, 0.45, 1.0)
        _UnscaledTime ("Custom Time", Float) = 0.0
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
        }

        Cull Off
        Lighting Off
        ZWrite Off
        Blend One OneMinusSrcAlpha

        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                half4 color       : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv          : TEXCOORD0;
                half4 color        : COLOR;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Color;
                half4 _CoreColor;
                half4 _EdgeColor;
                float _CoreEmission;
                float _EdgeEmission;
                float _ScrollSpeed;
                float _PixelSteps;
                float _Tension;
                float _PulsePos;
                float _PulseWidth;
                half4 _PulseColor;
                float _UnscaledTime;
            CBUFFER_END

            float Hash11(float p)
            {
                p = frac(p * 0.1031);
                p *= p + 33.33;
                p *= p + p;
                return frac(p);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = TRANSFORM_TEX(IN.uv, _MainTex);
                OUT.color = IN.color * _Color;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float t = _UnscaledTime > 0.001 ? _UnscaledTime : _Time.y;
                float uPix = floor(IN.uv.x * max(4.0, _PixelSteps)) / max(4.0, _PixelSteps);

                // Normalized cross-ribbon coordinate: 0 at center, 1 at outer border
                float yDist = abs(IN.uv.y - 0.5) * 2.0;

                float flowWave1 = sin(uPix * 26.0 - t * (_ScrollSpeed + _Tension * 6.0));
                float flowWave2 = sin(IN.uv.x * 16.0 + t * (_ScrollSpeed * 0.7));
                float flicker = 0.82 + 0.18 * (0.5 + 0.5 * flowWave1);
                float edgeJitter = (Hash11(uPix * 37.0 + floor(t * (10.0 + _Tension * 12.0))) - 0.5) * (0.24 + _Tension * 0.20);

                float coreWidth = lerp(0.30, 0.48, _Tension);
                float coreMask = 1.0 - smoothstep(coreWidth - 0.10, coreWidth + 0.10, yDist);
                float auraMask = saturate(1.0 - smoothstep(0.35, 1.0, yDist + edgeJitter * 0.45));

                // Traveling pulse surge (Soul Link damage transfer / tension flash)
                float pulseDist = abs(IN.uv.x - _PulsePos);
                float pulseMask = (_PulsePos >= -0.2 && _PulsePos <= 1.2)
                    ? exp(-pow(pulseDist / max(0.02, _PulseWidth), 2.0))
                    : 0.0;

                // Crisp tip taper
                float tipFade = smoothstep(0.0, 0.04, IN.uv.x) * smoothstep(1.0, 0.96, IN.uv.x);

                float3 colBase = lerp(_EdgeColor.rgb * _EdgeEmission, _CoreColor.rgb * _CoreEmission, coreMask);
                colBase *= flicker * (0.85 + 0.15 * flowWave2 + _Tension * 0.55);

                float3 pulseRgb = _PulseColor.rgb * (3.6 * pulseMask * (0.5 + 0.5 * auraMask));
                float3 finalRgb = (colBase * auraMask + pulseRgb) * IN.color.rgb * IN.color.a * tipFade;
                float finalAlpha = saturate(auraMask * 0.90 + coreMask * 0.4 + pulseMask * 0.6) * IN.color.a * tipFade;

                return half4(finalRgb, finalAlpha);
            }
            ENDHLSL
        }
    }
}
