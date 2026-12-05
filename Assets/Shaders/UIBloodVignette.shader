Shader "UI/BloodVignette"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)

        _Severity ("Severity", Range(0, 1)) = 0
        _InnerRadius ("Inner Clear Radius", Range(0.05, 1.4)) = 0.86
        _OuterRadius ("Outer Saturate Radius", Range(0.15, 1.5)) = 1.24
        _Pulse ("Pulse", Range(0, 1)) = 0
        _EdgeNoiseAmount ("Edge Noise Amount", Range(0, 0.35)) = 0.14
        _DarkColor ("Outer Vignette Color", Color) = (0.60, 0.45, 0.04, 1)
        _BrightColor ("Inner Bright Color", Color) = (0.98, 0.88, 0.15, 1)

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
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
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
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "Default"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex        : SV_POSITION;
                fixed4 color         : COLOR;
                float2 texcoord      : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            fixed4 _Color;
            fixed4 _TextureSampleAdd;
            float4 _ClipRect;
            float4 _MainTex_ST;

            float _Severity;
            float _InnerRadius;
            float _OuterRadius;
            float _Pulse;
            float _EdgeNoiseAmount;
            fixed4 _DarkColor;
            fixed4 _BrightColor;

            v2f vert(appdata_t v)
            {
                v2f OUT;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.worldPosition = v.vertex;
                OUT.vertex = UnityObjectToClipPos(OUT.worldPosition);
                OUT.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);
                OUT.color = v.color * _Color;
                return OUT;
            }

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

            float fbm(float2 p)
            {
                float v = 0.0;
                float amp = 0.55;
                v += amp * valueNoise(p);
                p = p * 2.13 + float2(7.3, 13.7);
                amp *= 0.5;
                v += amp * valueNoise(p);
                p = p * 2.07 + float2(3.1, 5.9);
                amp *= 0.5;
                v += amp * valueNoise(p);
                return v;
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                half4 texSample = tex2D(_MainTex, IN.texcoord) + _TextureSampleAdd;

                // UV centered in [-1, 1] across the whole screen
                float2 centered = IN.texcoord * 2.0 - 1.0;
                float2 absC = abs(centered);

                // Superellipse distance tracks screen edges + corners smoothly
                float squircleDist = pow(pow(absC.x, 2.5) + pow(absC.y, 2.5), 0.4);

                // Organic bloody tendrils & blotches creeping inward from edges (seamless across all angles)
                float2 dir = centered / max(length(centered), 0.0001);
                float streakNoise = fbm(dir * 3.8 + float2(squircleDist * 1.6, -squircleDist * 1.1));
                float fineNoise = fbm(centered * 4.2 + float2(1.7, -2.3));
                float combinedNoise = (streakNoise * 0.6 + fineNoise * 0.4) - 0.5;

                float perturbedDist = squircleDist + combinedNoise * _EdgeNoiseAmount * lerp(0.55, 1.10, _Severity);

                float pulseShift = _Pulse * 0.055 * _Severity;
                float innerR = max(0.05, _InnerRadius - pulseShift);
                float outerR = max(innerR + 0.16, _OuterRadius - pulseShift * 0.5);

                float edgeMask = smoothstep(innerR, outerR, perturbedDist);

                // Darker veins + vivid crimson glow near low HP and pulse peaks
                float blotch = saturate(0.86 + combinedNoise * 0.30 + _Pulse * 0.10 * _Severity);
                float brightFactor = saturate(0.14 + _Severity * 0.68 + _Pulse * 0.20 * _Severity + edgeMask * 0.24 * _Severity);
                half3 bloodRgb = lerp(_DarkColor.rgb, _BrightColor.rgb, brightFactor);

                half alpha = saturate(edgeMask * blotch) * texSample.a * IN.color.a;
                half4 color = half4(bloodRgb * IN.color.rgb, alpha);

                #ifdef UNITY_UI_CLIP_RECT
                color.a *= UnityGet2DClipping(IN.worldPosition.xy, _ClipRect);
                #endif

                #ifdef UNITY_UI_ALPHACLIP
                clip(color.a - 0.001);
                #endif

                return color;
            }
            ENDCG
        }
    }
}
