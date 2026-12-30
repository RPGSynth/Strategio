#include "../Assets/Strategio/Resin.hlsl"
Texture2D glyphs : register(t0);
SamplerState filtering : register(s0);

TableVaryings VS(float2 pos : POSITION, float2 uv : TEXCOORD0, float4 color : COLOR0, float4 fx : TEXCOORD1)
{
    TableVaryings o;
    o.position=float4(pos,0,1);
    o.uv=uv;
    o.tint=color;
    o.fx=fx;
    return o;
}

float4 PS(TableVaryings i) : SV_Target
{
    return paint(i,glyphs.SampleBias(filtering,i.uv,-.55).r);
}
