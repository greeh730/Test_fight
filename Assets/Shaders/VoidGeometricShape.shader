Shader "Custom/VoidGeometricShape"
{
    Properties
    {
        [MainTexture] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)

        [Header(Shape Type 0 Tri 1 Diamond 2 Square)]
        _ShapeType ("Shape Type", Float) = 0
        _EdgeSoftness ("Contour AA Softness", Range(0.001, 0.05)) = 0.006

        [Header(Core and Depth)]
        _CoreColor ("Core Color", Color) = (0.75, 0.90, 1.0, 1)
        _EdgeColor ("Rim Color", Color) = (0.20, 0.55, 1.0, 1)
        _CoreEmission ("Core Emission (HDR)", Range(0.0, 10.0)) = 2.25
        _EdgeBrightness ("Rim Brightness", Range(0.05, 3.0)) = 0.78
        _DepthPower ("Depth Falloff Power", Range(0.2, 5.0)) = 1.65

        [Header(Corona Light Halo)]
        _CoronaColor ("Corona Color", Color) = (0.26, 0.62, 1.0, 1)
        _CoronaIntensity ("Corona Intensity (HDR)", Range(0.0, 4.0)) = 0.52
        _CoronaFalloff ("Corona Falloff", Range(1.0, 16.0)) = 5.4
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

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _ShapeType;
                float _EdgeSoftness;
                half4 _CoreColor;
                half4 _EdgeColor;
                float _CoreEmission;
                float _EdgeBrightness;
                float _DepthPower;
                half4 _CoronaColor;
                float _CoronaIntensity;
                float _CoronaFalloff;
            CBUFFER_END

            float ndot(float2 a, float2 b)
            {
                return a.x * b.x - a.y * b.y;
            }

            float sdEquilateralTriangle(float2 p, float r)
            {
                const float k = 1.7320508;
                p.x = abs(p.x) - r;
                p.y = p.y + r / k;
                if (p.x + k * p.y > 0.0)
                {
                    p = float2(p.x - k * p.y, -k * p.x - p.y) * 0.5;
                }
                p.x -= clamp(p.x, -2.0 * r, 0.0);
                return -length(p) * sign(p.y);
            }

            float sdRhombus(float2 p, float2 b)
            {
                p = abs(p);
                float h = clamp(ndot(b - 2.0 * p, b) / dot(b, b), -1.0, 1.0);
                float d = length(p - 0.5 * b * float2(1.0 - h, 1.0 + h));
                return d * sign(p.x * b.y + p.y * b.x - b.x * b.y);
            }

            float sdBox(float2 p, float2 b)
            {
                float2 d = abs(p) - b;
                return length(max(d, 0.0)) + min(max(d.x, d.y), 0.0);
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
                float2 p = IN.uv * 2.0 - 1.0;

                float sd;
                float maxDepth;
                if (_ShapeType < 0.5)
                {
                    // Triangle
                    sd = sdEquilateralTriangle(p - float2(0.0, -0.05), 0.43);
                    maxDepth = 0.248;
                }
                else if (_ShapeType < 1.5)
                {
                    // Diamond / Rhombus
                    sd = sdRhombus(p, float2(0.32, 0.46));
                    maxDepth = 0.263;
                }
                else
                {
                    // Square
                    sd = sdBox(p, float2(0.36, 0.36));
                    maxDepth = 0.36;
                }

                float aa = max(fwidth(sd) * 1.25, _EdgeSoftness);
                float shapeMask = 1.0 - smoothstep(-aa, aa, sd);

                float normDepth = saturate(-sd / maxDepth);
                float depthFactor = pow(normDepth, _DepthPower);

                float3 bodyRgb = lerp(_EdgeColor.rgb * _EdgeBrightness, _CoreColor.rgb * _CoreEmission, depthFactor);

                float r = length(p);
                float edgeFade = 1.0 - smoothstep(0.66, 0.99, r);
                float outerDist = max(0.0, sd) / 0.58;
                float corona = exp(-outerDist * _CoronaFalloff) * edgeFade * (1.0 - shapeMask);
                float3 coronaRgb = _CoronaColor.rgb * (_CoronaIntensity * corona);

                float3 finalRgb = (bodyRgb * shapeMask + coronaRgb) * IN.color.rgb * IN.color.a;
                float finalAlpha = saturate(shapeMask + corona * 0.35) * IN.color.a;

                return half4(finalRgb, finalAlpha);
            }
            ENDHLSL
        }
    }
}
