Shader "UI/DialogueFrame"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)

        _ThemeMode ("Theme (0=Dungeon, 1=DarkArche, 2=Robert)", Float) = 0
        _RectSize ("Rect (W, H, Bleed, PixelSize)", Vector) = (960, 196, 24, 3)
        _AnimTime ("Animation Time", Float) = 0
        _IsNamePlate ("Compact Plate (0/1)", Float) = 0
        _SpeakerColor ("Speaker Accent Color", Color) = (0.65, 0.88, 1.0, 1.0)

        _ColorGold ("Robert Gold", Color) = (0.86, 0.68, 0.24, 1.0)
        _ColorGreen ("Robert Green", Color) = (0.28, 0.74, 0.45, 1.0)
        _ColorViolet ("Robert Violet", Color) = (0.58, 0.34, 0.90, 1.0)
        _ColorRed ("Robert Red", Color) = (0.82, 0.26, 0.32, 1.0)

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
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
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

            float _ThemeMode;
            float4 _RectSize;
            float _AnimTime;
            float _IsNamePlate;
            fixed4 _SpeakerColor;

            fixed4 _ColorGold;
            fixed4 _ColorGreen;
            fixed4 _ColorViolet;
            fixed4 _ColorRed;

            float Hash21(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            float Hash11(float p)
            {
                p = frac(p * 0.1031);
                p *= p + 33.33;
                p *= p + p;
                return frac(p);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(
                    lerp(Hash21(i), Hash21(i + float2(1.0, 0.0)), u.x),
                    lerp(Hash21(i + float2(0.0, 1.0)), Hash21(i + float2(1.0, 1.0)), u.x),
                    u.y);
            }

            float Fbm(float2 p)
            {
                float v = 0.0;
                float amp = 0.5;
                for (int i = 0; i < 3; i++)
                {
                    v += amp * ValueNoise(p);
                    p = p * 2.07 + float2(13.1, 7.7);
                    amp *= 0.5;
                }
                return v;
            }

            float BoxSD(float2 pos, float2 size, float cornerCut)
            {
                float2 halfSize = size * 0.5;
                float2 q = abs(pos - halfSize) - halfSize;
                float boxSd = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0);
                if (cornerCut > 0.0)
                {
                    float chamfer = (q.x + q.y + cornerCut) * 0.70710678;
                    boxSd = max(boxSd, chamfer);
                }
                return boxSd;
            }

            fixed3 EvaluateRobertPalette(float t)
            {
                float s = frac(t) * 4.0;
                if (s < 1.0) return lerp(_ColorGold.rgb, _ColorGreen.rgb, s);
                if (s < 2.0) return lerp(_ColorGreen.rgb, _ColorViolet.rgb, s - 1.0);
                if (s < 3.0) return lerp(_ColorViolet.rgb, _ColorRed.rgb, s - 2.0);
                return lerp(_ColorRed.rgb, _ColorGold.rgb, s - 3.0);
            }

            v2f vert(appdata_t IN)
            {
                v2f OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.worldPosition = IN.vertex;
                OUT.vertex = UnityObjectToClipPos(IN.vertex);
                OUT.texcoord = IN.texcoord;
                OUT.color = IN.color * _Color;
                return OUT;
            }

            fixed4 RenderDungeon(float2 px, float2 size, float p, float compact)
            {
                bool isTinyBadge = size.y < 34.0;
                float cornerCut = isTinyBadge ? p * 1.5 : (compact > 0.5 ? p * 2.0 : p * 3.0);
                float borderThick = isTinyBadge ? p * 1.8 : (compact > 0.5 ? p * 3.0 : p * 5.0);

                float sd = BoxSD(px + p * 0.5, size, cornerCut);
                float shadowSd = BoxSD(px - float2(p * 2.0, -p * 2.0) + p * 0.5, size, cornerCut);

                if (sd > 0.0)
                {
                    if (shadowSd <= 0.0)
                    {
                        return fixed4(0.01, 0.012, 0.02, 0.80);
                    }
                    return fixed4(0, 0, 0, 0);
                }

                float gradY = saturate(px.y / max(1.0, size.y));

                // Внутренняя подложка под текст
                if (sd < -borderThick)
                {
                    fixed3 bgTop = fixed3(0.048, 0.058, 0.088);
                    fixed3 bgBot = fixed3(0.020, 0.025, 0.042);
                    fixed3 bg = lerp(bgBot, bgTop, gradY);

                    // Тонкая тень и слабый акцент прямо под каменной рамкой
                    if (sd >= -borderThick - p)
                    {
                        bg = lerp(fixed3(0.015, 0.018, 0.030), _SpeakerColor.rgb * 0.25, 0.22);
                    }
                    return fixed4(bg, 0.96);
                }

                // Каменная кладка с трещинами по периметру рамки
                float distLeft = px.x;
                float distRight = size.x - p - px.x;
                float distBot = px.y;
                float distTop = size.y - p - px.y;
                float minH = min(distLeft, distRight);
                float minV = min(distBot, distTop);
                bool horizontalRun = minV <= minH;

                float brickLen = compact > 0.5 ? p * 7.0 : p * 11.0;
                float rowCoord = horizontalRun ? (distBot < distTop ? distBot : distTop) : (distLeft < distRight ? distLeft : distRight);
                float alongCoord = horizontalRun ? px.x : px.y;
                float sideId = horizontalRun ? (distBot < distTop ? 1.0 : 2.0) : (distLeft < distRight ? 3.0 : 4.0);

                float courseIdx = floor(rowCoord / (p * 2.5));
                float stagger = fmod(courseIdx, 2.0) * (brickLen * 0.5);
                float shiftedAlong = alongCoord + stagger;
                float brickIdx = floor(shiftedAlong / brickLen);
                float localAlong = shiftedAlong - brickIdx * brickLen;

                float2 brickId = float2(brickIdx + sideId * 37.0, courseIdx + sideId * 13.0);
                float brickRnd = Hash21(brickId);
                float brickCrackRnd = Hash21(brickId + float2(5.1, 9.7));

                // Межблочный шов (1 пиксель)
                bool isMortar = localAlong < p * 0.9 || (rowCoord > p * 2.0 && rowCoord < p * 3.0 && compact < 0.5);

                // Мелкие сколы по внешнему контуру
                float chipNoise = Hash21(floor(px / p) + float2(19.0, 41.0));
                if (sd > -p * 1.1 && chipNoise > 0.87)
                {
                    if (shadowSd <= 0.0) return fixed4(0.01, 0.012, 0.02, 0.80);
                    return fixed4(0, 0, 0, 0);
                }

                fixed3 stoneBase = lerp(fixed3(0.095, 0.120, 0.175), fixed3(0.165, 0.205, 0.290), brickRnd);

                // Трещины через часть каменных блоков
                bool isCrack = false;
                if (brickCrackRnd > 0.58 && !isMortar)
                {
                    float crackCenter = brickLen * (0.28 + 0.44 * Hash21(brickId + 3.1));
                    float crackSlope = (Hash21(brickId + 8.4) > 0.5) ? 1.0 : -1.0;
                    float crackDist = abs((localAlong - crackCenter) - (rowCoord - p * 2.0) * crackSlope);
                    if (crackDist < p * 0.95)
                    {
                        isCrack = true;
                    }
                }

                if (isMortar || isCrack)
                {
                    stoneBase = fixed3(0.032, 0.040, 0.062);
                }
                else
                {
                    // Пиксельный рельеф камня: верхний/левый блик и нижняя/правая тень
                    bool topOrLeftEdge = (distTop < p * 1.2) || (distLeft < p * 1.2) || (localAlong >= p && localAlong < p * 1.9);
                    bool botOrRightEdge = (distBot < p * 1.2) || (distRight < p * 1.2) || (sd <= -borderThick + p * 1.1);
                    if (topOrLeftEdge)
                    {
                        stoneBase += fixed3(0.065, 0.080, 0.115);
                    }
                    else if (botOrRightEdge)
                    {
                        stoneBase *= 0.62;
                    }
                }

                // Лёгкая внутренняя фаска с оттенком говорящего (без неона)
                if (sd <= -borderThick + p * 1.1 && !isMortar && !isCrack)
                {
                    stoneBase = lerp(stoneBase, _SpeakerColor.rgb * 0.55, 0.35);
                }

                return fixed4(stoneBase, 0.98);
            }

            fixed4 RenderDarkArche(float2 px, float2 size, float p, float compact)
            {
                bool isTinyBadge = size.y < 34.0;
                float borderThick = isTinyBadge ? p * 1.8 : (compact > 0.5 ? p * 3.0 : p * 4.5);
                float cornerCut = isTinyBadge ? p * 1.5 : (compact > 0.5 ? p * 2.0 : p * 3.0);
                float sd = BoxSD(px + p * 0.5, size, cornerCut);

                float2 flowUv = px * 0.028;
                float n1 = Fbm(flowUv + float2(_AnimTime * 0.35, -_AnimTime * 0.85));
                float n2 = Fbm(flowUv * 1.7 + float2(-_AnimTime * 0.45, -_AnimTime * 0.55));
                float swirl = n1 * 0.65 + n2 * 0.35;

                float wobbleAmp = isTinyBadge ? p * 1.1 : (compact > 0.5 ? p * 2.2 : p * 3.5);
                float organicSd = sd + (swirl - 0.48) * wobbleAmp;

                // Свисающие тёмные капли-языки по нижнему и боковому краю
                float dripMask = (px.y < p * 2.0 && !isTinyBadge) ? ValueNoise(float2(px.x * 0.08, _AnimTime * 1.4)) * p * 3.2 : 0.0;
                float outerSd = organicSd - dripMask;

                // Отделённые тёмные искры/клубы вокруг внешнего контура
                float wispNoise = ValueNoise(px * 0.065 + float2(sin(_AnimTime * 0.7) * 0.5, -_AnimTime * 1.3));
                bool outerWisp = outerSd > 0.0 && outerSd < p * 3.5 && wispNoise > 0.66;

                float shadowSd = BoxSD(px - float2(p * 1.8, -p * 1.8) + p * 0.5, size, cornerCut);

                if (outerSd > 0.0 && !outerWisp)
                {
                    if (shadowSd <= 0.0)
                    {
                        return fixed4(0.01, 0.005, 0.02, 0.72);
                    }
                    return fixed4(0, 0, 0, 0);
                }

                if (outerWisp)
                {
                    float wAlpha = saturate(1.0 - organicSd / (p * 3.5)) * 0.72;
                    fixed3 wispCol = lerp(fixed3(0.08, 0.02, 0.18), fixed3(0.42, 0.14, 0.78), swirl);
                    return fixed4(wispCol, wAlpha);
                }

                float gradY = saturate(px.y / max(1.0, size.y));

                // Спокойный тёмно-пустотный центр под текстом
                if (sd < -borderThick - p * 1.5 && organicSd < -borderThick)
                {
                    fixed3 coreTop = fixed3(0.038, 0.022, 0.068);
                    fixed3 coreBot = fixed3(0.014, 0.008, 0.028);
                    fixed3 interior = lerp(coreBot, coreTop, gradY);

                    // Едва заметная текучая тень по краю подложки
                    float rimFade = saturate((-organicSd - borderThick) / (p * 5.0));
                    interior = lerp(fixed3(0.09, 0.03, 0.22), interior, rimFade);
                    return fixed4(interior, 0.96);
                }

                // Живой край из тёмной Архе (палитра DarkArcheEntity)
                fixed3 voidCore = fixed3(0.02, 0.01, 0.04);
                fixed3 deepIndigo = fixed3(0.16, 0.05, 0.34);
                fixed3 rimViolet = fixed3(0.54, 0.20, 0.90);
                fixed3 innerThread = fixed3(0.76, 0.54, 0.96);

                float edgeBand = 1.0 - saturate(abs(organicSd + p * 1.2) / (p * 3.2));
                fixed3 col = lerp(voidCore, deepIndigo, swirl);
                col = lerp(col, rimViolet, edgeBand * (0.45 + 0.55 * n2));

                if (edgeBand > 0.72 && n1 > 0.62)
                {
                    col = lerp(col, innerThread, 0.55);
                }

                return fixed4(col, 0.98);
            }

            fixed4 RenderRobertAnomaly(float2 px, float2 size, float p, float compact)
            {
                bool isTinyBadge = size.y < 34.0;
                float qTime = floor(_AnimTime * 10.5) / 10.5;
                float burstTick = floor(_AnimTime * 3.2);
                float isBurst = step(0.48, Hash11(burstTick * 7.13));

                float borderThick = isTinyBadge ? p * 1.8 : (compact > 0.5 ? p * 2.5 : p * 4.0);
                float cornerCut = isTinyBadge ? p * 1.5 : (compact > 0.5 ? p * 2.0 : p * 3.0);

                float baseSd = BoxSD(px + p * 0.5, size, cornerCut);

                // Горизонтальные "лагающие" полосы ТОЛЬКО по периметру рамки (центр текста остаётся стабильным!)
                float bandY = floor(px.y / (p * 3.0));
                float bandRand = Hash21(float2(bandY, qTime * 4.1));
                float maxShift = isBurst > 0.5 ? (compact > 0.5 ? p * 2.5 : p * 4.0) : p * 1.2;
                float sliceShift = (bandRand > 0.66) ? floor(((bandRand - 0.66) * 3.0 - 0.5) * 2.0 * maxShift / p) * p : 0.0;

                float2 glitchedPx = px + float2(sliceShift, 0.0);
                float glitchSd = BoxSD(glitchedPx + p * 0.5, size, cornerCut);

                // Стабильный тёмный центр для идеальной читаемости текста
                if (baseSd < -borderThick)
                {
                    float gradY = saturate(px.y / max(1.0, size.y));
                    fixed3 bg = lerp(fixed3(0.018, 0.018, 0.030), fixed3(0.042, 0.040, 0.068), gradY);

                    // Тихая внутренняя каёмка
                    if (baseSd >= -borderThick - p)
                    {
                        float perimT = (px.x + px.y) * 0.002 + qTime * 0.14;
                        fixed3 rimTint = EvaluateRobertPalette(perimT);
                        bg = lerp(bg, rimTint * 0.45, 0.45);
                    }
                    return fixed4(bg, 0.96);
                }

                // Случайные отрывающиеся пиксельные блоки снаружи от аномалии
                float2 blockCell = floor(px / (p * 2.0));
                float blockNoise = Hash21(blockCell + float2(qTime * 6.0, qTime * 2.3));
                bool glitchPixel = glitchSd > 0.0 && glitchSd < p * 3.0 && blockNoise > (isBurst > 0.5 ? 0.78 : 0.88);

                float shadowSd = BoxSD(px - float2(p * 1.8, -p * 1.8) + p * 0.5, size, cornerCut);

                if (glitchSd > 0.0 && !glitchPixel)
                {
                    if (shadowSd <= 0.0)
                    {
                        return fixed4(0.01, 0.01, 0.02, 0.78);
                    }
                    return fixed4(0, 0, 0, 0);
                }

                float perimCoord = (px.x * 0.8 + px.y * 1.2) / max(120.0, size.x * 0.85) + qTime * 0.22;
                fixed3 threadCol = EvaluateRobertPalette(perimCoord);

                if (glitchPixel)
                {
                    fixed3 sparkCol = EvaluateRobertPalette(perimCoord + blockNoise);
                    return fixed4(sparkCol * 1.15, 0.85);
                }

                // Основная тёмная рамка с дискретными светящимися цветными прожилками
                fixed3 frameDark = fixed3(0.045, 0.042, 0.072);
                float edgeMask = 1.0 - saturate(abs(glitchSd + p * 1.2) / (p * 2.5));
                float shimmer = step(0.50, Hash21(floor(px / p) + floor(qTime * 7.0)));

                fixed3 borderCol = lerp(frameDark, threadCol * 1.05, edgeMask * 0.78 + shimmer * 0.28);
                return fixed4(borderCol, 0.97);
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                float2 size = max(float2(8.0, 8.0), _RectSize.xy);
                float p = max(1.0, _RectSize.w);
                float2 px = floor(IN.texcoord / p) * p;

                fixed4 col;
                if (_ThemeMode < 0.5)
                {
                    col = RenderDungeon(px, size, p, _IsNamePlate);
                }
                else if (_ThemeMode < 1.5)
                {
                    col = RenderDarkArche(px, size, p, _IsNamePlate);
                }
                else
                {
                    col = RenderRobertAnomaly(px, size, p, _IsNamePlate);
                }

                col.a *= IN.color.a;
                col.rgb *= IN.color.rgb;

                #ifdef UNITY_UI_CLIP_RECT
                col.a *= UnityGet2DClipping(IN.worldPosition.xy, _ClipRect);
                #endif

                #ifdef UNITY_UI_ALPHACLIP
                clip(col.a - 0.001);
                #endif

                return col;
            }
            ENDCG
        }
    }
}
