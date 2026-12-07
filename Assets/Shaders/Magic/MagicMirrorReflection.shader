Shader "Custom/MagicMirrorReflection"
{
    Properties
    {
        [MainTexture] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (0.72, 0.88, 1.0, 0.72)
        _AccentColor ("Glass Glint Color", Color) = (0.86, 0.56, 1.0, 1.0)
        _Emission ("HDR Emission", Range(0.5, 4.0)) = 1.65
        _MirrorPlaneY ("Mirror Plane World Y", Float) = 0.0
        _ReflectionDepth ("Reflection World Depth", Float) = 1.4
        _RippleAmp ("Ripple Amplitude (UV)", Range(0.0, 0.04)) = 0.008
        _Flash ("Echo Flash", Range(0.0, 1.0)) = 0.0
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
                float3 worldPos    : TEXCOORD1;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Color;
                half4 _AccentColor;
                float _Emission;
                float _MirrorPlaneY;
                float _ReflectionDepth;
                float _RippleAmp;
                float _Flash;
                float _UnscaledTime;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 worldPos = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.worldPos = worldPos;
                OUT.positionHCS = TransformWorldToHClip(worldPos);
                OUT.uv = TRANSFORM_TEX(IN.uv, _MainTex);
                OUT.color = IN.color * _Color;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float t = _UnscaledTime > 0.001 ? _UnscaledTime : _Time.y;
                float depthBelow = _MirrorPlaneY - IN.worldPos.y;
                float clipMask = smoothstep(-0.02, 0.04, depthBelow);
                clip(clipMask - 0.002);

                float depth01 = saturate(max(0.0, depthBelow) / max(0.15, _ReflectionDepth));
                float ripple = sin(depthBelow * 16.0 - t * 3.4) * _RippleAmp * (0.35 + 0.65 * depth01) * (1.0 + _Flash * 2.0);
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv + float2(ripple, 0.0));

                float fadeDown = pow(saturate(1.0 - depth01), 1.25);
                float luma = dot(tex.rgb, float3(0.299, 0.587, 0.114));
                float detail = lerp(0.55, 1.25, saturate(luma * 1.15));

                float glintWave = sin(IN.worldPos.x * 5.0 - depthBelow * 6.0 - t * 2.6) * 0.5 + 0.5;
                float glint = pow(saturate(glintWave), 4.0) * 0.45;

                float3 tintGrad = lerp(IN.color.rgb, _AccentColor.rgb, depth01 * 0.72);
                float3 glassRgb = tintGrad * detail + _AccentColor.rgb * glint;
                float3 flashGold = float3(1.0, 0.94, 0.72);
                float3 finalRgb = lerp(glassRgb, flashGold, _Flash * 0.65) * (_Emission + _Flash * 0.85);

                float finalAlpha = saturate(tex.a * IN.color.a * clipMask * fadeDown * (1.0 + _Flash * 0.35));
                return half4(finalRgb * finalAlpha, finalAlpha);
            }
            ENDHLSL
        }
    }
}
