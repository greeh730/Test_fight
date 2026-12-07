Shader "Custom/MagicPixelRift"
{
    Properties
    {
        [MainTexture] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)

        [Header(Rift Colors)]
        _CoreColor ("Core Color", Color) = (0.02, 0.005, 0.04, 1)
        _RimColor ("Rim Color", Color) = (0.85, 0.28, 1.0, 1)
        _AuraColor ("Aura Color", Color) = (0.48, 0.08, 0.90, 1)
        _GlowColor ("Outer Smooth Glow Color", Color) = (0.58, 0.14, 1.0, 1)

        [Header(HDR Emission)]
        _CoreEmission ("Core Emission", Range(0.0, 6.0)) = 0.0
        _RimEmission ("Rim Emission (HDR)", Range(0.2, 6.0)) = 2.8
        _AuraEmission ("Aura Emission (HDR)", Range(0.1, 4.0)) = 1.45
        _GlowIntensity ("Smooth Halo Intensity", Range(0.0, 3.0)) = 1.15

        [Header(Pixelation and Noise)]
        _PixelDensity ("Pixel Grid Density", Range(12, 96)) = 32
        _NoiseScale ("Noise Scale", Range(1.0, 12.0)) = 4.2
        _FlowSpeed ("Flow Speed", Range(0.0, 6.0)) = 1.6
        _CoreRadius ("Core Radius", Range(0.05, 0.55)) = 0.25
        _RimThickness ("Rim Thickness", Range(0.03, 0.35)) = 0.13
        _AuraThickness ("Aura Thickness", Range(0.04, 0.45)) = 0.22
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
                half4 _RimColor;
                half4 _AuraColor;
                half4 _GlowColor;
                float _CoreEmission;
                float _RimEmission;
                float _AuraEmission;
                float _GlowIntensity;
                float _PixelDensity;
                float _NoiseScale;
                float _FlowSpeed;
                float _CoreRadius;
                float _RimThickness;
                float _AuraThickness;
                float _UnscaledTime;
            CBUFFER_END

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);

                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));

                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float Fbm(float2 p)
            {
                float sum = 0.0;
                float amp = 0.55;
                sum += ValueNoise(p) * amp;
                p = p * 2.03 + float2(17.1, 31.7);
                amp *= 0.5;
                sum += ValueNoise(p) * amp;
                p = p * 2.07 + float2(11.3, 23.9);
                amp *= 0.5;
                sum += ValueNoise(p) * amp;
                return sum;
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

                // Smooth coordinates for soft volumetric outer glow
                float2 pSmooth = IN.uv * 2.0 - 1.0;
                float2 pSmoothElong = float2(pSmooth.x, pSmooth.y * 0.84);
                float rSmooth = length(pSmoothElong);

                // Pixel-quantized coordinates for crisp pixel-art rift edges
                float density = max(8.0, _PixelDensity);
                float2 puv = (floor(IN.uv * density) + 0.5) / density;
                float2 p = puv * 2.0 - 1.0;
                float2 pElong = float2(p.x, p.y * 0.84);

                float ang = atan2(pElong.y, pElong.x);
                float swirlAngle = ang + length(pElong) * 1.8 - t * _FlowSpeed * 0.55;
                float2 noiseUv = float2(pElong.x * _NoiseScale, pElong.y * _NoiseScale - t * _FlowSpeed * 0.85);
                float2 noiseUv2 = float2(cos(swirlAngle), sin(swirlAngle)) * (length(pElong) * _NoiseScale * 0.85) + float2(0.0, -t * _FlowSpeed * 0.6);

                float n1 = Fbm(noiseUv);
                float n2 = Fbm(noiseUv2 + 5.7);
                float distort = (n1 - 0.5) * 0.28 + (n2 - 0.5) * 0.16;

                float rPix = length(pElong) + distort;

                // Crisp pixel-art layered masks
                float coreMask = 1.0 - step(_CoreRadius, rPix);
                float rimOuter = _CoreRadius + _RimThickness + (n2 - 0.45) * 0.06;
                float rimMask = saturate((1.0 - step(rimOuter, rPix)) - coreMask);

                float auraOuter = rimOuter + _AuraThickness + (n1 - 0.45) * 0.10;
                float auraMask = saturate((1.0 - step(auraOuter, rPix)) - coreMask - rimMask);

                // Keep pixel flames inside quad bounds
                float quadMask = 1.0 - smoothstep(0.78, 0.98, length(pSmooth));
                rimMask *= quadMask;
                auraMask *= quadMask;

                // Inner hot pixel edge highlight between dark core and neon rim
                float hotRimBand = saturate(1.0 - abs(rPix - (_CoreRadius + _RimThickness * 0.32)) / max(0.02, _RimThickness * 0.42)) * rimMask;
                float3 coreRgb = _CoreColor.rgb * max(_CoreEmission, 0.02);
                float3 rimRgb = lerp(_RimColor.rgb, float3(1.0, 0.92, 1.0), hotRimBand * 0.45) * _RimEmission;
                float3 auraRgb = _AuraColor.rgb * (_AuraEmission * (0.65 + 0.35 * n2));

                // Smooth non-pixelated volumetric glow halo over world tiles
                float haloFalloff = exp(-max(0.0, rSmooth - _CoreRadius * 0.7) * 3.4);
                float haloEdgeFade = 1.0 - smoothstep(0.65, 1.0, rSmooth);
                float halo = haloFalloff * haloEdgeFade * (1.0 - coreMask * 0.85);
                float3 haloRgb = _GlowColor.rgb * (_GlowIntensity * halo);

                float3 rgb = coreRgb * coreMask + rimRgb * rimMask + auraRgb * auraMask + haloRgb;
                float alpha = saturate(coreMask + rimMask * 0.96 + auraMask * 0.62 + halo * 0.38);

                rgb *= IN.color.rgb * IN.color.a;
                alpha *= IN.color.a;

                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
