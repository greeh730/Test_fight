Shader "Custom/VoidGlitchEntity"
{
    Properties
    {
        [MainTexture] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)

        [Header(Lag and Shape Morphing)]
        _GlitchFPS ("Lag Frame Rate (Hz)", Range(4.0, 30.0)) = 11.0
        _BaseRadius ("Base Radius", Range(0.2, 0.7)) = 0.45
        _MorphStrength ("Shape Morph Aggression", Range(0.05, 0.55)) = 0.28
        _SliceTearAmount ("Scanline Tear Strength", Range(0.0, 0.35)) = 0.14
        _BlockNoiseScale ("Glitch Block Resolution", Range(12.0, 96.0)) = 42.0

        [Header(Black and Crimson Palette)]
        _VoidBlackColor ("Void Core Color", Color) = (0.01, 0.01, 0.015, 1)
        _CharcoalColor ("Charcoal Tangled Noise", Color) = (0.14, 0.11, 0.12, 1)
        _CrimsonColor ("Aggressive Crimson", Color) = (0.85, 0.06, 0.12, 1)
        _CrimsonEmission ("Crimson Glitch Intensity", Range(0.5, 4.0)) = 1.85
        _OuterNoiseAmount ("Outer Crackling Noise", Range(0.0, 1.0)) = 0.55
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
                half4 color        : COLOR;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _GlitchFPS;
                float _BaseRadius;
                float _MorphStrength;
                float _SliceTearAmount;
                float _BlockNoiseScale;
                half4 _VoidBlackColor;
                half4 _CharcoalColor;
                half4 _CrimsonColor;
                float _CrimsonEmission;
                float _OuterNoiseAmount;
            CBUFFER_END

            float hash12(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            float hash11(float p)
            {
                p = frac(p * 0.1031);
                p *= p + 33.33;
                p *= p + p;
                return frac(p);
            }

            float valueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = hash12(i);
                float b = hash12(i + float2(1.0, 0.0));
                float c = hash12(i + float2(0.0, 1.0));
                float d = hash12(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                OUT.color = IN.color * _Color;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // Quantized stepped time for unmistakable "laggy" frame stutters
                float qTime = floor(_Time.y * _GlitchFPS) / _GlitchFPS;
                float tickSeed = floor(_Time.y * _GlitchFPS);

                float2 p = IN.uv * 2.0 - 1.0;

                // Horizontal scanline slice tears that jump every lag frame
                float bandY = floor((p.y + 1.0) * 16.0);
                float bandRand = hash12(float2(bandY, tickSeed));
                float tearTrigger = step(0.72, bandRand);
                p.x += (hash12(float2(bandY + 7.1, tickSeed * 1.3)) * 2.0 - 1.0) * _SliceTearAmount * tearTrigger;

                // Aggressive angular morphing lobes
                float angle = atan2(p.y, p.x);
                float r = length(p);

                float lobe1 = sin(angle * 3.0 + qTime * 7.3) * 0.5 + 0.5;
                float lobe2 = sin(angle * 5.0 - qTime * 11.1 + hash11(tickSeed) * 6.28) * 0.5 + 0.5;
                float lobe3 = cos(angle * 9.0 + qTime * 17.7);
                float radialNoise = valueNoise(float2(cos(angle) * 2.4 + qTime * 3.2, sin(angle) * 2.4 - qTime * 2.8));

                float dynamicRadius = _BaseRadius
                    + (lobe1 - 0.5) * _MorphStrength * 0.9
                    + (lobe2 - 0.5) * _MorphStrength * 0.7
                    + lobe3 * _MorphStrength * 0.25
                    + (radialNoise - 0.5) * _MorphStrength * 0.85;

                // Blocky pixel distortion near edge
                float2 blockUv = floor(p * _BlockNoiseScale) / _BlockNoiseScale;
                float blockHash = hash12(blockUv + float2(tickSeed * 0.37, tickSeed * 0.71));

                float distToRim = r - dynamicRadius;
                float insideCore = 1.0 - smoothstep(-0.04, 0.03, distToRim);

                // Chaotic tangled veins & static inside the mass
                float swirlA = valueNoise(p * 7.5 + float2(qTime * 2.1, -qTime * 1.7));
                float swirlB = valueNoise(p * 15.0 - float2(qTime * 4.3, qTime * 3.1));
                float veinMask = smoothstep(0.42, 0.48, abs(swirlA - 0.5) * 2.0);
                float redVein = (1.0 - veinMask) * step(0.42, swirlB);

                // Jagged dark-charcoal edge tangles & crimson glitches
                float rimBand = smoothstep(0.18, 0.0, abs(distToRim)) * step(0.32, swirlB + blockHash * 0.45);
                float crimsonGlitch = step(0.84, blockHash) * smoothstep(0.28, -0.15, distToRim);

                // Surrounding strange crackling static outside the blob
                float outerZone = smoothstep(0.45, 0.02, distToRim) * step(0.0, distToRim);
                float outerStatic = step(0.91 - _OuterNoiseAmount * 0.12, blockHash) * outerZone;
                float outerRedSpec = step(0.955, blockHash) * outerZone;

                // Combine Void Black + Dark Charcoal Tangling + Aggressive Crimson
                float3 rgb = _VoidBlackColor.rgb;
                rgb = lerp(rgb, _CharcoalColor.rgb, saturate(rimBand * 0.85 + swirlA * 0.45 * insideCore));
                rgb = lerp(rgb, _CrimsonColor.rgb * _CrimsonEmission, saturate(redVein * 0.85 + crimsonGlitch));
                rgb = lerp(rgb, _CharcoalColor.rgb * 1.45, outerStatic * (1.0 - insideCore));
                rgb = lerp(rgb, _CrimsonColor.rgb * (_CrimsonEmission * 1.2), outerRedSpec * (1.0 - insideCore));

                // Fade cleanly before quad bounds (r = 1.0)
                float quadFade = 1.0 - smoothstep(0.75, 0.98, r);
                float alpha = saturate(insideCore + rimBand * 0.85 + outerStatic * 0.75 + outerRedSpec) * quadFade * IN.color.a;

                return half4(rgb * IN.color.rgb, alpha);
            }
            ENDHLSL
        }
    }
}
