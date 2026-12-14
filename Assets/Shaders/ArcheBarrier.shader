Shader "Custom/ArcheBarrier"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Input { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct Output { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            Output vert(Input v)
            {
                Output o;
                o.pos = TransformObjectToHClip(v.vertex.xyz);
                o.uv = v.uv;
                return o;
            }
            float hash(float2 p) { return frac(sin(dot(p,float2(27.1,63.7))) * 43758.5); }
            float noise(float2 p)
            {
                float2 i=floor(p), f=frac(p);
                f=f*f*(3-2*f);
                return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),
                            lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y);
            }
            half4 frag(Output i) : SV_Target
            {
                float2 p=floor(i.uv*float2(64,160))/float2(64,160);
                float t=_Time.y;
                float2 flow=p*float2(4,10)-float2(0,t*.7);
                float smoke=noise(flow+2*noise(flow*.6+t*.15));
                float2 q=abs(p*2-1);
                float edge=max(q.x,q.y*q.y*q.y);
                float ridge=.84+.12*(noise(p*float2(21,46)+floor(t*8)*.41)-.5);
                float d=abs(edge-ridge);
                float arc=1-smoothstep(.008,.045,d);
                float halo=exp(-14*d);
                float3 core=lerp(float3(.009,.004,.017),float3(.16,.035,.23),smoke*smoke);
                float3 color=core+halo*float3(.26,.035,.49)+arc*float3(.90,.40,1.25);
                return half4(color,1-smoothstep(ridge,ridge+.12,edge));
            }
            ENDHLSL
        }
    }
}
