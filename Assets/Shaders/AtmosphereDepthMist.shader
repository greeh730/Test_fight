Shader "Custom/AtmosphereDepthMist"
{
    Properties
    {
        [MainTexture] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _MistColor ("Mist Color (Mid/Top)", Color) = (0.22, 0.36, 0.58, 1.0)
        _BottomColor ("Mist Color (Bottom)", Color) = (0.12, 0.22, 0.40, 1.0)
        _Density ("Base Haze Density", Range(0.0, 0.8)) = 0.18
        _BottomBoost ("Floor Mist Density", Range(0.0, 0.8)) = 0.24
        _BottomHeight ("Floor Mist Height", Range(0.05, 1.0)) = 0.45
        _NoiseScale ("Cloud Scale (World)", Range(0.05, 2.0)) = 0.35
        _NoiseStrength ("Cloud Variation", Range(0.0, 1.0)) = 0.48
        _DriftSpeed ("Drift Speed (XY)", Vector) = (0.16, 0.03, 0.0, 0.0)
        _EdgeFade ("Edge Softness", Range(0.0, 0.25)) = 0.04
        [HideInInspector] _LevelMask ("Level Interior", 2D) = "white" {}
        [HideInInspector] _UseLevelMask ("Use Level Interior", Float) = 0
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
        Blend SrcAlpha OneMinusSrcAlpha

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
                float2 worldXY     : TEXCOORD1;
                half4 color        : COLOR;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_LevelMask);
            SAMPLER(sampler_LevelMask);
            float _UseLevelMask;
            float4 _LevelBounds;
            float4x4 _LevelWorldToLocal;

            float _AbyssDisableDarkening;

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Color;
                half4 _MistColor;
                half4 _BottomColor;
                float _Density;
                float _BottomBoost;
                float _BottomHeight;
                float _NoiseScale;
                float _NoiseStrength;
                float4 _DriftSpeed;
                float _EdgeFade;
            CBUFFER_END

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float valueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);

                float a = hash21(i);
                float b = hash21(i + float2(1.0, 0.0));
                float c = hash21(i + float2(0.0, 1.0));
                float d = hash21(i + float2(1.0, 1.0));

                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float fbmMist(float2 p)
            {
                float v = 0.0;
                float amp = 0.55;
                v += amp * valueNoise(p);
                p = p * 2.03 + float2(17.1, 31.7);
                amp *= 0.5;
                v += amp * valueNoise(p);
                p = p * 2.01 + float2(11.3, 7.9);
                amp *= 0.5;
                v += amp * valueNoise(p);
                return v;
            }

            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionHCS = TransformWorldToHClip(posWS);
                o.uv = TRANSFORM_TEX(input.uv, _MainTex);
                o.worldXY = posWS.xy;
                o.color = input.color * _Color;
                return o;
            }

            half4 frag(Varyings input) : SV_Target
            {
                if (_AbyssDisableDarkening > 0.5)
                {
                    discard;
                }

                half texAlpha = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv).a;
                if (_UseLevelMask > 0.5)
                {
                    float2 local = mul(_LevelWorldToLocal, float4(input.worldXY, 0.0, 1.0)).xy;
                    float2 maskUV = (local - _LevelBounds.xy) / _LevelBounds.zw;
                    if (any(maskUV < 0.0) || any(maskUV >= 1.0)) discard;
                    clip(SAMPLE_TEXTURE2D(_LevelMask, sampler_LevelMask, maskUV).r - 0.5);
                }

                float2 uv1 = input.worldXY * _NoiseScale + _Time.y * _DriftSpeed.xy;
                float2 uv2 = input.worldXY * (_NoiseScale * 1.7) - _Time.y * (_DriftSpeed.xy * 0.6) + float2(5.2, 9.4);
                float clouds = lerp(fbmMist(uv1), fbmMist(uv2), 0.4);
                float cloudFactor = lerp(1.0, saturate(clouds * 1.35), _NoiseStrength);

                float bottomGrad = 1.0 - smoothstep(0.0, max(0.01, _BottomHeight), input.uv.y);
                float alpha = (_Density + _BottomBoost * bottomGrad) * cloudFactor;

                // Soft perimeter fade so mist plane never shows hard edges
                float ef = max(0.0001, _EdgeFade);
                float edgeX = smoothstep(0.0, ef, input.uv.x) * smoothstep(1.0, 1.0 - ef, input.uv.x);
                float edgeY = smoothstep(0.0, ef, input.uv.y) * smoothstep(1.0, 1.0 - ef, input.uv.y);
                alpha *= edgeX * edgeY;

                half3 mistRgb = lerp(_MistColor.rgb, _BottomColor.rgb, bottomGrad);
                half4 outCol;
                outCol.rgb = mistRgb * input.color.rgb;
                outCol.a = saturate(alpha) * texAlpha * input.color.a;
                return outCol;
            }
            ENDHLSL
        }
    }
}
