Shader "Strategio/Polished Resin"
{
    Properties { _Glyphs ("Glyph sheet", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue"="Overlay" "RenderType"="Transparent" }
        Pass
        {
            Cull Off ZTest Always ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 4.0
            #pragma vertex tableVert
            #pragma fragment tableFrag
            #include "UnityCG.cginc"
            #include "../Resin.hlsl"
            sampler2D _Glyphs;

            TableVaryings tableVert(float3 p : POSITION, float2 uv : TEXCOORD0,
                float4 rgba : TEXCOORD1, float4 fx : TEXCOORD2)
            {
                TableVaryings o;
                o.position=float4(p.x,p.y*_ProjectionParams.x,0,1);
                o.uv=uv;
                o.tint=rgba;
                o.fx=fx;
                return o;
            }
            float4 tableFrag(TableVaryings i) : SV_Target
            {
                float4 col=paint(i,tex2D(_Glyphs,i.uv).r);
                #ifndef UNITY_COLORSPACE_GAMMA
                col.rgb=GammaToLinearSpace(saturate(col.rgb));
                #endif
                return col;
            }
            ENDCG
        }
    }
}
