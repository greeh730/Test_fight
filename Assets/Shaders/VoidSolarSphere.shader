Shader "Custom/VoidSolarSphere"
{
    Properties
    {
        [MainTexture] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)

        [Header(Sphere Geometry)]
        _SphereRadius ("Sphere Radius (UV 0..1)", Range(0.15, 0.85)) = 0.42
        _EdgeSoftness ("Contour AA Softness", Range(0.001, 0.05)) = 0.006

        [Header(Solar Core and Depth)]
        _CoreColor ("Core Color", Color) = (1, 1, 1, 1)
        _EdgeColor ("Rim Color", Color) = (0.76, 0.85, 1.0, 1)
        _CoreEmission ("Core Emission (HDR)", Range(0.0, 10.0)) = 3.2
        _EdgeBrightness ("Rim Brightness", Range(0.05, 3.0)) = 0.58
        _DepthPower ("Depth Falloff Power", Range(0.1, 5.0)) = 1.85

        [Header(Corona Light Halo)]
        _CoronaColor ("Corona Color", Color) = (0.85, 0.92, 1.0, 1)
        _CoronaIntensity ("Corona Intensity (HDR)", Range(0.0, 4.0)) = 0.55
        _CoronaFalloff ("Corona Falloff", Range(1.0, 16.0)) = 5.5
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
                float _SphereRadius;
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
                // Centered coordinates [-1..1]
                float2 p = IN.uv * 2.0 - 1.0;
                float r = length(p);

                // Anti-aliased crisp sphere contour mask
                float aa = max(fwidth(r) * 1.25, _EdgeSoftness);
                float sphereMask = 1.0 - smoothstep(_SphereRadius - aa, _SphereRadius + aa, r);

                // 3D spherical depth inside the sphere: 1 at center -> 0 at contour
                float normR = saturate(r / max(_SphereRadius, 0.001));
                float sphereZ = sqrt(saturate(1.0 - normR * normR));
                float depthFactor = pow(sphereZ, _DepthPower);

                // Brightest white core fading toward a slightly cooler, clearly defined rim
                float3 sphereRgb = lerp(_EdgeColor.rgb * _EdgeBrightness, _CoreColor.rgb * _CoreEmission, depthFactor);

                // Outer solar corona fading cleanly to zero before quad edge (r = 1.0)
                float outerDist = max(0.0, r - _SphereRadius) / max(1.0 - _SphereRadius, 0.001);
                float edgeFade = 1.0 - smoothstep(0.65, 1.0, r);
                float corona = exp(-outerDist * _CoronaFalloff) * edgeFade * (1.0 - sphereMask);
                float3 coronaRgb = _CoronaColor.rgb * (_CoronaIntensity * corona);

                // Premultiplied alpha: opaque sphere core + additive light halo outside
                float3 finalRgb = (sphereRgb * sphereMask + coronaRgb) * IN.color.rgb * IN.color.a;
                float finalAlpha = saturate(sphereMask + corona * 0.35) * IN.color.a;

                return half4(finalRgb, finalAlpha);
            }
            ENDHLSL
        }
    }
}
