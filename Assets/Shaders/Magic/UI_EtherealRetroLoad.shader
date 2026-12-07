Shader "UI/EtherealRetroLoad"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _Progress ("Wipe Progress (0..1)", Range(0, 1)) = 0.0
        _Phase ("Phase (0=Off, 1=Cover, 2=Reveal)", Float) = 0.0
        _Direction ("Direction (1=TopToBottom, -1=BottomToTop)", Float) = 1.0
        _BandCount ("Horizontal Strip Count", Float) = 32.0
        _PixelCols ("Pixel Columns", Float) = 128.0
        _TimeSeed ("Unscaled Time", Float) = 0.0
        _BgColor ("Loaded Void Color", Color) = (0.02, 0.015, 0.04, 1.0)
        _StripeA ("Retro Data Color A", Color) = (1.0, 0.88, 0.25, 1.0)
        _StripeB ("Retro Data Color B", Color) = (0.58, 0.24, 1.0, 1.0)
        _StripeC ("Retro Scan Head Color", Color) = (0.96, 0.98, 1.0, 1.0)
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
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
            float _Progress;
            float _Phase;
            float _Direction;
            float _BandCount;
            float _PixelCols;
            float _TimeSeed;
            fixed4 _BgColor;
            fixed4 _StripeA;
            fixed4 _StripeB;
            fixed4 _StripeC;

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
                if (_Phase < 0.5) return fixed4(0, 0, 0, 0);

                float2 uv = IN.texcoord;
                float bandCount = max(8.0, _BandCount);
                float pixelCols = max(16.0, _PixelCols);

                float bandIdx = floor(uv.y * bandCount);
                float bandCenter = (bandIdx + 0.5) / bandCount;
                float bandNorm = (_Direction >= 0.0) ? (1.0 - bandCenter) : bandCenter;

                float interlace = fmod(bandIdx, 2.0) * 0.045;
                float bandJitter = hash21(float2(bandIdx, 3.7)) * 0.075;
                float localT = saturate((_Progress * 1.32 - (bandNorm * 0.86 + interlace + bandJitter)) / 0.22);

                // Межстрочные CRT сканлайны внутри полос
                float scan = lerp(0.84, 1.0, step(0.32, frac(uv.y * bandCount * 2.0)));
                float colIdx = floor(uv.x * pixelCols);
                float chunkIdx = floor(uv.x * (pixelCols * 0.25));
                float chunkU = chunkIdx / max(1.0, pixelCols * 0.25);

                // Лёгкий шум/тики данных на полностью загруженном кадре
                float frameTick = floor(_TimeSeed * 20.0);
                float dataSpark = step(0.975, hash21(float2(colIdx, bandIdx + frameTick * 0.13))) * 0.09;
                fixed3 coveredRgb = _BgColor.rgb * scan + lerp(_StripeB.rgb, _StripeA.rgb, fmod(bandIdx, 2.0)) * dataSpark;

                if (_Phase < 1.5)
                {
                    // Phase 1: Закрытие полосами (0 -> 1)
                    if (localT <= 0.001) return fixed4(0, 0, 0, 0);
                    if (localT >= 0.999) return fixed4(coveredRgb, 1.0) * IN.color;

                    float blockJitter = hash21(float2(colIdx, bandIdx)) * 0.16;
                    float edgeCoord = saturate(chunkU * 0.82 + blockJitter);
                    float front = localT * 1.18;

                    if (edgeCoord > front) return fixed4(0, 0, 0, 0);

                    float distFromHead = front - edgeCoord;
                    if (distFromHead < 0.08)
                    {
                        return fixed4(_StripeC.rgb, 1.0) * IN.color;
                    }
                    if (distFromHead < 0.24)
                    {
                        float barSel = fmod(chunkIdx + bandIdx + floor(_TimeSeed * 18.0), 2.0);
                        fixed3 dataCol = lerp(_StripeA.rgb, _StripeB.rgb, barSel) * scan;
                        return fixed4(dataCol, 1.0) * IN.color;
                    }
                    return fixed4(coveredRgb, 1.0) * IN.color;
                }
                else
                {
                    // Phase 2: Открытие нового мира полосами (0 -> 1)
                    if (localT <= 0.001) return fixed4(coveredRgb, 1.0) * IN.color;
                    if (localT >= 0.999) return fixed4(0, 0, 0, 0);

                    float blockJitter = hash21(float2(colIdx, bandIdx + 19.3)) * 0.16;
                    float edgeCoord = saturate(chunkU * 0.82 + blockJitter);
                    float front = localT * 1.18;

                    if (edgeCoord < front - 0.18) return fixed4(0, 0, 0, 0);

                    if (edgeCoord <= front)
                    {
                        float distFromHead = front - edgeCoord;
                        if (distFromHead < 0.07)
                        {
                            return fixed4(_StripeC.rgb, 1.0) * IN.color;
                        }
                        float barSel = fmod(chunkIdx + bandIdx + floor(_TimeSeed * 18.0), 2.0);
                        fixed3 dataCol = lerp(_StripeA.rgb, _StripeB.rgb, barSel) * scan;
                        return fixed4(dataCol, 0.92) * IN.color;
                    }

                    return fixed4(coveredRgb, 1.0) * IN.color;
                }
            }
            ENDCG
        }
    }
}
