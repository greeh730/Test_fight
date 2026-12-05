Shader "UI/StunBlur"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _BlurAmount ("Blur Amount", Range(0, 1)) = 0
        _MaxBlurRadius ("Max Blur Radius (UV)", Range(0.001, 0.03)) = 0.012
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
                float r = _MaxBlurRadius * saturate(_BlurAmount);
                float2 uv = i.uv;

                // 9-tap + outer diagonal ring for smooth concussion blur
                fixed4 sum = tex2D(_MainTex, uv) * 0.16;
                sum += tex2D(_MainTex, uv + float2( r,  0)) * 0.10;
                sum += tex2D(_MainTex, uv + float2(-r,  0)) * 0.10;
                sum += tex2D(_MainTex, uv + float2( 0,  r)) * 0.10;
                sum += tex2D(_MainTex, uv + float2( 0, -r)) * 0.10;

                float d = r * 0.75;
                sum += tex2D(_MainTex, uv + float2( d,  d)) * 0.11;
                sum += tex2D(_MainTex, uv + float2(-d,  d)) * 0.11;
                sum += tex2D(_MainTex, uv + float2( d, -d)) * 0.11;
                sum += tex2D(_MainTex, uv + float2(-d, -d)) * 0.11;

                sum.rgb *= i.color.rgb;
                sum.a = saturate(_BlurAmount * 1.15) * i.color.a;
                return sum;
            }
            ENDCG
        }
    }
}
