Shader "UI/StunBlur"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _BlurAmount ("Blur Amount", Range(0, 1)) = 0
        _MaxBlurRadius ("Max Blur Radius (UV)", Range(0.001, 0.09)) = 0.05
        _AspectY ("Aspect Y/X", Float) = 0.5625
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv     : TEXCOORD0;
                fixed4 color  : COLOR;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 uv     : TEXCOORD0;
                fixed4 color  : COLOR;
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _Color;
            float _BlurAmount;
            float _MaxBlurRadius;
            float _AspectY;

            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.color = v.color * _Color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float amt = saturate(_BlurAmount);
                float r = _MaxBlurRadius * amt;

                // Keep the smear round regardless of screen aspect.
                float2 asp = float2(max(_AspectY, 0.05), 1.0);

                float2 uv = i.uv;

                // 37-tap radial gaussian: 1 centre + 3 rings x 12 directions.
                fixed4 sum = tex2D(_MainTex, uv) * 0.16;

                #define TAP(dx, dy, w) sum += tex2D(_MainTex, uv + float2(dx, dy) * asp * r) * (w);

                // Ring 1 (0.42 r)
                TAP( 1.000,  0.000, 0.045)
                TAP( 0.866,  0.500, 0.045)
                TAP( 0.500,  0.866, 0.045)
                TAP( 0.000,  1.000, 0.045)
                TAP(-0.500,  0.866, 0.045)
                TAP(-0.866,  0.500, 0.045)
                TAP(-1.000,  0.000, 0.045)
                TAP(-0.866, -0.500, 0.045)
                TAP(-0.500, -0.866, 0.045)
                TAP( 0.000, -1.000, 0.045)
                TAP( 0.500, -0.866, 0.045)
                TAP( 0.866, -0.500, 0.045)

                // Ring 2 (0.72 r)
                TAP( 0.720,  0.000, 0.018)
                TAP( 0.624,  0.360, 0.018)
                TAP( 0.360,  0.624, 0.018)
                TAP( 0.000,  0.720, 0.018)
                TAP(-0.360,  0.624, 0.018)
                TAP(-0.624,  0.360, 0.018)
                TAP(-0.720,  0.000, 0.018)
                TAP(-0.624, -0.360, 0.018)
                TAP(-0.360, -0.624, 0.018)
                TAP( 0.000, -0.720, 0.018)
                TAP( 0.360, -0.624, 0.018)
                TAP( 0.624, -0.360, 0.018)

                // Ring 3 (1.0 r)
                TAP( 1.000,  0.000, 0.0085)
                TAP( 0.866,  0.500, 0.0085)
                TAP( 0.500,  0.866, 0.0085)
                TAP( 0.000,  1.000, 0.0085)
                TAP(-0.500,  0.866, 0.0085)
                TAP(-0.866,  0.500, 0.0085)
                TAP(-1.000,  0.000, 0.0085)
                TAP(-0.866, -0.500, 0.0085)
                TAP(-0.500, -0.866, 0.0085)
                TAP( 0.000, -1.000, 0.0085)
                TAP( 0.500, -0.866, 0.0085)
                TAP( 0.866, -0.500, 0.0085)

                #undef TAP

                sum /= 1.018; // weight normalisation
                sum.rgb *= i.color.rgb;
                sum.a = saturate(amt * 1.2) * i.color.a;
                return sum;
            }
            ENDCG
        }
    }
}
