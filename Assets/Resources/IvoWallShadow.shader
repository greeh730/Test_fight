Shader "Hidden/IvoWallShadow"
{
    Properties
    {
        [PerRendererData] _MainTex ("Canvas Texture", 2D) = "white" {}
        _SolidCells ("Solid Cells", 2D) = "black" {}
        _ShadowColor ("Shadow Color", Color) = (0.0235294, 0.0431373, 0.101961, 1)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" }
        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "UnityCG.cginc"

            sampler2D _SolidCells;
            half4 _ShadowColor;
            float _ShowCameraBackgroundInVoid;
            float4 _GridSize;

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 cellUV : TEXCOORD0;
                half opacity : TEXCOORD1;
            };

            Varyings Vert(float4 position : POSITION, float2 uv : TEXCOORD0, half4 color : COLOR)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(position);
                output.cellUV = uv;
                output.opacity = color.a;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.cellUV;
                half opacity = smoothstep(0.0, 1.0, input.opacity);
                if (any(uv < 0.0) || any(uv >= 1.0))
                {
                    clip(0.5 - _ShowCameraBackgroundInVoid);
                    return half4(_ShadowColor.rgb, opacity);
                }

                half2 occupancy = tex2D(_SolidCells, uv).rg;
                clip(0.5 - occupancy.r);
                if (occupancy.g > 0.5)
                    return half4(_ShadowColor.rgb, opacity);
                clip(0.5 - _ShowCameraBackgroundInVoid);

                float2 cell = uv * _GridSize.xy;
                float2 baseCell = floor(cell);
                float distanceToSolid = 1.0;
                [unroll] for (int y = -1; y <= 1; y++)
                {
                    [unroll] for (int x = -1; x <= 1; x++)
                    {
                        float2 neighbor = baseCell + float2(x, y);
                        float2 center = neighbor + 0.5;
                        if (tex2D(_SolidCells, center * _GridSize.zw).r > 0.5)
                        {
                            float2 delta = max(abs(cell - center) - 0.5, 0.0);
                            distanceToSolid = min(distanceToSolid, length(delta));
                        }
                    }
                }
                return half4(_ShadowColor.rgb, opacity * smoothstep(0.0, 1.0, distanceToSolid));
            }
            ENDHLSL
        }
    }
}
