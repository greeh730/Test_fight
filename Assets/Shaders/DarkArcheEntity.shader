Shader "Custom/DarkArcheEntity"
{
    Properties
    {
        [MainTexture] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)

        [Header(Pixel Art and Silhouette)]
        _PixelSnap ("Pixel Grid Snap (0 Smooth, 1 Pixel)", Range(0.0, 1.0)) = 1.0
        _PixelResolution ("Pixel Grid Resolution", Range(24.0, 160.0)) = 64.0
        _BaseRadius ("Base Radius", Range(0.18, 0.65)) = 0.36
        _MorphAmplitude ("Tendril Morph Amplitude", Range(0.02, 0.35)) = 0.14
        _VerticalStretch ("Vertical Elongation", Range(0.7, 1.5)) = 1.12
        _EdgeSoftness ("Edge Softness", Range(0.005, 0.12)) = 0.03

        [Header(Living Motion)]
        _FlowSpeed ("Energy Flow Speed", Range(0.1, 4.0)) = 1.15
        _SwirlStrength ("Vortex Swirl Strength", Range(0.0, 4.0)) = 1.55
        _RiseSpeed ("Upward Wisp Drift", Range(0.0, 3.0)) = 0.95
        _NoiseScale ("Turbulence Scale", Range(1.5, 10.0)) = 3.6
        _TimeOffset ("Time Offset", Float) = 0.0
        _CustomTime ("Custom Time (-1 uses _Time.y)", Float) = -1.0

        [Header(Dark Arche Palette)]
        _VoidCoreColor ("Void Abyss Core", Color) = (0.015, 0.008, 0.028, 1)
        _MidArcheColor ("Deep Arche Indigo", Color) = (0.16, 0.05, 0.34, 1)
        _RimEnergyColor ("Rim Energy Violet", Color) = (0.58, 0.22, 0.98, 1)
        _ThreadColor ("Inner Spectral Thread", Color) = (0.86, 0.68, 1.0, 1)
        _RimEmission ("Rim HDR Emission", Range(0.2, 6.0)) = 2.1
        _ThreadEmission ("Thread HDR Emission", Range(0.2, 6.0)) = 1.65
        _CoreDensity ("Core Darkness Density", Range(0.2, 1.8)) = 1.05

        [Header(Outer Aura and Sparks)]
        _AuraIntensity ("Outer Aura Intensity", Range(0.0, 2.0)) = 0.72
        _AuraFalloff ("Outer Aura Falloff", Range(1.5, 10.0)) = 4.5
        _EdgeSparkAmount ("Detached Edge Wisps", Range(0.0, 1.0)) = 0.55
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

        HLSLINCLUDE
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
            float _PixelSnap;
            float _PixelResolution;
            float _BaseRadius;
            float _MorphAmplitude;
            float _VerticalStretch;
            float _EdgeSoftness;
            float _FlowSpeed;
            float _SwirlStrength;
            float _RiseSpeed;
            float _NoiseScale;
            float _TimeOffset;
            float _CustomTime;
            half4 _VoidCoreColor;
            half4 _MidArcheColor;
            half4 _RimEnergyColor;
            half4 _ThreadColor;
            float _RimEmission;
            float _ThreadEmission;
            float _CoreDensity;
            float _AuraIntensity;
            float _AuraFalloff;
            float _EdgeSparkAmount;
        CBUFFER_END

        float hash21(float2 p)
        {
            float3 p3 = frac(float3(p.xyx) * 0.1031);
            p3 += dot(p3, p3.yzx + 33.33);
            return frac((p3.x + p3.y) * p3.z);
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

        float fbm(float2 p)
        {
            float value = 0.0;
            float amp = 0.5;
            float2x2 rot = float2x2(0.80, -0.60, 0.60, 0.80);
            for (int i = 0; i < 4; i++)
            {
                value += amp * valueNoise(p);
                p = mul(rot, p) * 2.03 + float2(13.7, 7.1);
                amp *= 0.5;
            }
            return value;
        }

        Varyings VertCommon(Attributes IN)
        {
            Varyings OUT;
            OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
            OUT.uv = IN.uv;
            OUT.color = IN.color * _Color;
            return OUT;
        }

        half4 FragCommon(Varyings IN) : SV_Target
        {
            float t = (_CustomTime >= 0.0 ? _CustomTime : _Time.y) + _TimeOffset;
            float flowT = t * _FlowSpeed;

            // Optional crisp pixel-art grid snapping
            float2 snappedUV = (floor(IN.uv * _PixelResolution) + 0.5) / _PixelResolution;
            float2 uv = lerp(IN.uv, snappedUV, _PixelSnap);

            // Centered coordinates [-1..1], slightly elongated vertically
            float2 p = uv * 2.0 - 1.0;
            float2 shapeP = float2(p.x, p.y / max(_VerticalStretch, 0.25));

            float r = length(shapeP);
            float angle = atan2(shapeP.y, shapeP.x);

            // Organic vortex swirl strongest near center/mid-rim
            float swirlAngle = _SwirlStrength * exp(-r * 1.9) * sin(flowT * 0.65 + r * 2.5) + _SwirlStrength * 0.35 * (1.0 - saturate(r));
            float s = sin(swirlAngle);
            float c = cos(swirlAngle);
            float2 swirledP = float2(shapeP.x * c - shapeP.y * s, shapeP.x * s + shapeP.y * c);

            // Domain-warped FBM for perpetually writhing dark energy
            float2 drift = float2(sin(flowT * 0.55) * 0.28, -flowT * _RiseSpeed);
            float2 warp = float2(
                fbm(swirledP * _NoiseScale + drift),
                fbm(swirledP * _NoiseScale - drift * 0.75 + float2(5.2, 1.3))
            );

            float energyField = fbm(swirledP * (_NoiseScale * 1.15) + (warp - 0.5) * 2.2 + float2(0.0, -flowT * _RiseSpeed * 1.25));
            float fineDetail = fbm(swirledP * (_NoiseScale * 2.4) - (warp - 0.5) * 1.6 + float2(flowT * 0.4, -flowT * _RiseSpeed * 1.6));

            // Dynamic silhouette lobes + rising wisp pull at the top
            float topPull = smoothstep(-0.2, 0.9, shapeP.y) * 0.075 * (0.5 + 0.5 * sin(flowT * 1.7 + shapeP.x * 4.0));
            float lobeWave = sin(angle * 3.0 - flowT * 1.4) * 0.035 + cos(angle * 5.0 + flowT * 2.1) * 0.025;
            float dynamicRadius = _BaseRadius + lobeWave + topPull + (energyField - 0.48) * _MorphAmplitude * 2.2;

            float dist = r - dynamicRadius;
            float coreMask = 1.0 - smoothstep(-_EdgeSoftness, _EdgeSoftness, dist);

            // Deep dark void core vs swirling internal Arche currents
            float innerDepth = saturate((-dist / max(_BaseRadius, 0.05)) * _CoreDensity);
            float outerShell = pow(saturate(1.0 - innerDepth), 1.85);
            float currentRidge = 1.0 - abs(energyField * 2.0 - 1.0);
            float threadMask = pow(saturate(currentRidge), 4.2) * smoothstep(0.08, 0.72, outerShell);
            float secondaryVein = pow(saturate(1.0 - abs(fineDetail * 2.0 - 1.0)), 5.0) * smoothstep(0.18, 0.85, outerShell);

            // Luminous dark-Arche rim contour
            float rimMask = exp(-abs(dist) * 20.0) * (0.45 + 0.55 * energyField);

            // Detached crackling / floating pixel wisps just outside the main mass
            float outerBand = smoothstep(0.32, 0.0, dist) * step(0.0, dist);
            float wispNoise = fbm(swirledP * (_NoiseScale * 2.8) + float2(0.0, -flowT * _RiseSpeed * 2.2));
            float detachedWisp = smoothstep(0.76 - _EdgeSparkAmount * 0.16, 0.84, wispNoise) * outerBand;

            // Soft abyssal outer aura
            float quadFade = 1.0 - smoothstep(0.68, 0.98, length(p));
            float outerDist = max(0.0, dist);
            float aura = exp(-outerDist * _AuraFalloff) * (1.0 - coreMask) * _AuraIntensity * (0.65 + 0.35 * energyField);

            // Compose Dark Arche colors: pitch-black abyss core, dark indigo turbulence, glowing violet rim/tendrils
            float3 rgb = _VoidCoreColor.rgb;
            float midMix = saturate(outerShell * 0.72 + energyField * 0.28 * outerShell);
            rgb = lerp(rgb, _MidArcheColor.rgb, midMix * coreMask);

            // Add glowing violet rim + inner energy threads concentrated away from the abyssal center
            rgb += _RimEnergyColor.rgb * (_RimEmission * (rimMask * 0.78 + aura * 0.32));
            rgb += _ThreadColor.rgb * (_ThreadEmission * (threadMask * 0.68 + secondaryVein * 0.45) * coreMask);
            rgb += lerp(_VoidCoreColor.rgb, _RimEnergyColor.rgb * (_RimEmission * 0.55), 0.55) * detachedWisp;

            // Outside core: dark smoky indigo-violet aura
            float3 auraRgb = lerp(_VoidCoreColor.rgb * 1.5 + _MidArcheColor.rgb * 0.6, _RimEnergyColor.rgb * (_RimEmission * 0.42), saturate(energyField));
            rgb = lerp(auraRgb, rgb, saturate(coreMask + rimMask * 0.75 + detachedWisp));

            float alpha = saturate(coreMask + rimMask * 0.65 + aura * 0.6 + detachedWisp * 0.85) * quadFade * IN.color.a;

            return half4(rgb * IN.color.rgb, alpha);
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex VertCommon
            #pragma fragment FragCommon
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex VertCommon
            #pragma fragment FragCommon
            ENDHLSL
        }
    }
}
