Shader "UI/GlitchDash"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Intensity ("Glitch Intensity", Range(0, 1)) = 0.0
        _TimeSeed ("Time Seed", Float) = 0.0
        _Direction ("Dash Direction", Float) = 1.0
        _ScanlineDensity ("Scanline Density", Float) = 140.0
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

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex   : SV_POSITION;
                fixed4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            fixed4 _Color;
            float _Intensity;
            float _TimeSeed;
            float _Direction;
            float _ScanlineDensity;

            v2f vert(appdata_t IN)
            {
                v2f OUT;
                OUT.vertex = UnityObjectToClipPos(IN.vertex);
                OUT.texcoord = IN.texcoord;
                OUT.color = IN.color * _Color;
                return OUT;
            }

            float hash21(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                float intensity = saturate(_Intensity);
                if (intensity <= 0.001) return fixed4(0, 0, 0, 0);

                float2 uv = IN.texcoord;
                float dir = (_Direction >= 0.0) ? 1.0 : -1.0;

                float coarseRow = floor(uv.y * 28.0);
                float fineRow = floor(uv.y * _ScanlineDensity);
                float rowRand = hash21(float2(coarseRow, floor(_TimeSeed * 24.0)));
                float fineRand = hash21(float2(fineRow, floor(_TimeSeed * 36.0)));

                float tearOffset = (rowRand - 0.5) * 0.18 * intensity;
                float u = uv.x + tearOffset;

                float diagWave1 = sin(uv.y * 15.0 + u * 3.8 * dir + _TimeSeed * 14.0);
                float diagWave2 = sin(uv.y * 27.0 - u * 5.2 * dir + _TimeSeed * 9.0 + rowRand * 6.28);
                float streakField = smoothstep(0.15, 0.95, (diagWave1 * 0.6 + diagWave2 * 0.4) * 0.5 + 0.5);

                float scanline = step(0.32, frac(uv.y * _ScanlineDensity));
                float pixelDots = lerp(0.75, 1.0, step(0.25, frac(u * 260.0)));

                float phase = frac(u * 1.65 * dir + uv.y * 0.85 + rowRand * 0.55 + _TimeSeed * 2.2);
                float r = smoothstep(0.05, 0.35, sin(phase * 6.2831 + 0.0) * 0.5 + 0.5);
                float g = smoothstep(0.05, 0.35, sin(phase * 6.2831 + 2.094) * 0.5 + 0.5);
                float b = smoothstep(0.05, 0.35, sin(phase * 6.2831 + 4.188) * 0.5 + 0.5);

                float rShift = smoothstep(0.2, 0.85, sin((u + 0.03 * intensity) * 18.0 + rowRand * 5.0) * 0.5 + 0.5);
                float bShift = smoothstep(0.2, 0.85, sin((u - 0.03 * intensity) * 18.0 + rowRand * 5.0) * 0.5 + 0.5);
                float3 rainbowCol = float3(max(r, rShift * 0.85), g, max(b, bShift * 0.85));

                float burstBand = step(0.84 - 0.25 * intensity, fineRand);
                float streakMask = saturate(streakField * 0.85 + burstBand * 0.65);

                float3 baseDark = float3(0.02, 0.01, 0.05);
                float3 finalRgb = lerp(baseDark, rainbowCol * 1.35, streakMask * scanline * pixelDots);

                finalRgb += float3(0.45, 0.9, 1.0) * burstBand * 0.25 * intensity;

                float alpha = saturate((0.28 + 0.72 * streakMask * scanline) * intensity);
                return fixed4(finalRgb, alpha) * IN.color;
            }
            ENDCG
        }
    }
}
