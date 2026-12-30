#ifndef STRATEGIO_RESIN
#define STRATEGIO_RESIN
// Local coordinates are in half tile widths. Everything, including type,
// is batched together so a large board needs only one draw.
struct TableVaryings
{
    float4 position : SV_POSITION;
    float2 uv : TEXCOORD0;
    float4 tint : COLOR0;
    float4 fx : TEXCOORD1;
};

float noise21(float2 p)
{
    float3 q = frac(p.xyx * float3(.1031,.1030,.0973));
    q += dot(q,q.yzx+33.33);
    return frac((q.x+q.y)*q.z);
}
float valueNoise(float2 p)
{
    float2 f = frac(p);
    float2 i = floor(p);
    f = f*f*(3-2*f);
    return lerp(lerp(noise21(i),noise21(i+float2(1,0)),f.x),
                lerp(noise21(i+float2(0,1)),noise21(i+1),f.x),f.y);
}
float roundBox(float2 p, float2 b, float radius)
{
    float2 d = abs(p)-b+radius;
    return min(max(d.x,d.y),0)+length(max(d,0))-radius;
}
float cover(float dist)
{
    return saturate(.5-dist/max(.0001,fwidth(dist)));
}
float sq(float x) { return x*x; }
float gauss(float x,float w) { return exp2(-sq(x/w)); }

float3 cloth(float2 uv, float2 px,float center)
{
    float2 v=(uv-float2(center,.42))*float2(1.43,1);
    float halo=exp2(-dot(v,v)*4.3);
    float cloud=.55*valueNoise(uv*5.8)+.3*valueNoise(uv*16)+.15*valueNoise(uv*53);
    float3 col=lerp(float3(.028,.052,.098),float3(.091,.179,.269),halo);
    col += (.064*cloud-.026)*float3(.55,.78,1);
    col += .019*(noise21(px)-.5)+.003*cos((px.x+px.y)*3.14);
    return col;
}

// Polished, pigmented resin. The projected slab is the union of a rounded
// square swept along the view direction. Its face, bevel and vertical walls
// share one continuous normal field and the same two reflected softboxes.
float4 resin(float2 p, float4 tint, float seed, float depth, float time)
{
    float2 t = p-clamp((p.x+p.y)*.5,0,depth);
    float d = roundBox(p,1,.225);
    float side = roundBox(t,1,.225);
    float2 q=abs(p)-.775;
    float2 n=normalize(max(q,.0001))*sign(p);
    if(max(q.x,q.y)<0) n=q.x>q.y ? float2(sign(p.x),0) : float2(0,sign(p.y));
    float bevel=smoothstep(-.167,.013,d);
    float3 normal=normalize(float3(n*bevel+.125*p,1.0-bevel*.84));
    float3 view=normalize(float3(depth*.94,depth*.94,1));
    float3 refl=reflect(-view,normal);
    float3 light=normalize(float3(-.72,-.34,.83));
    float headlight=saturate(dot(normal,light));
    float shift=sin(time*.61+seed)*.035;
    float2 u=p+float2(seed*3.1,-seed);
    float fleck=valueNoise(u*4.8+.7*valueNoise(u*2.7));
    float swirl=valueNoise(u*1.85+fleck*.42);
    float cloud=.35*(swirl-.5)+.12*(fleck-.5);
    float angle=p.x*.48+p.y*.76;
    float3 dye=tint.rgb;
    float3 deep=dye*dye*float3(.63,.59,.65);
    float3 lit=lerp(deep,dye, .44+.68*headlight+cloud-.13*angle);
    float rim=gauss(d+.158,.042);
    float caustic=gauss(d+.235,.19)*saturate(.6+angle);
    lit += dye*(.125*rim+.24*caustic);
    lit+=.09*swirl*swirl;
    float window=gauss(refl.x+.62+shift,.098)*gauss(refl.y+.43,.69);
    float stripe=gauss(refl.y+.64,.066)*gauss(refl.x,.56);
    float key=pow(saturate(dot(refl,light)),35);
    float fresnel=pow(1-saturate(dot(normal,view)),3);
    float gloss=.27*window+.32*stripe+.62*key+.21*fresnel;
    // Refraction at the rolled edge and a broad studio reflection over the face.
    float soft=1-smoothstep(-.6,-.49,p.y+.32*p.x-.12*p.x*p.x+shift);
    gloss+=soft*.103*(1-bevel)+.07*gauss(angle+.55,.55);
    gloss+=gauss(d+.079,.025)*(.17+.46*saturate(-angle));
    gloss+=smoothstep(.955,.999,noise21(floor(u*23)))*gauss(fleck-.56,.1)*.27;
    float3 face=lerp(lit,float3(1,.995,.96),saturate(gloss));
    float3 wall=lerp(deep*.63,dye*.86,saturate(.46+(p.y-p.x)*.18+cloud));
    wall+=dye*.29*gauss(side+.095,.044)+.22*gauss(p.x-p.y,.118);
    wall*=1-.64*smoothstep(-.065,0,side);
    float3 finalColor=lerp(wall,face,cover(d+.006));
    return float4(finalColor,tint.a*cover(side));
}

// Unmarked jet-black glass with a narrow polished edge. Preserve the
// bevel at board overview scale without lifting the black of the face.
float4 obsidian(float2 p, float4 tint, float seed, float depth, float time)
{
    float4 slab = resin(p, tint, seed, depth, time);
    float d = roundBox(p,1,.225);
    float edge = gauss(d+.117, max(.035,.48*fwidth(d)));
    float light = .12+.25*saturate(-p.x*.48-p.y*.68);
    slab.rgb = .78*slab.rgb + edge*light*float3(.88,.93,1);
    return slab;
}

float4 paint(TableVaryings i,float glyph)
{
    float mode=i.fx.x;
    float2 p=i.uv;
    float4 col=i.tint;
    if(mode<.5) col.a*=glyph;
    else if(mode<2.5)
    {
        float d=roundBox(p,i.fx.yz,i.fx.w);
        float mask=cover(d);
        if(mode>1.5) mask-=cover(d+(mode-2)*100);
        col.a*=mask;
    }
    else if(mode<3.5) col.rgb=cloth(p,i.position.xy,i.fx.y);
    else if(mode<4.5)
    {
        float d=roundBox(p,1,i.fx.y);
        col.rgb*=1+i.fx.z*(.25*sin(p.x*3-p.y*1.7)+.33*sin(p.y*8+p.x*4)+.11*noise21(i.position.xy));
        col.a*=cover(d);
    }
    else if(mode<5.5)
    {
        float d=roundBox(p,1,.128);
        float slope=dot(p,float2(.46,.54));
        float highlight=gauss(d+.036,.03)*saturate(.38-slope);
        col.rgb*=.92-.12*slope+.042*sin(i.fx.y*49.7)+.054*noise21(i.position.xy);
        col.rgb+=float3(.13,.16,.19)*highlight;
        col.rgb*=1-.4*smoothstep(-.11,.02,d);
        col.a*=cover(d);
    }
    else if(mode<6.5) col=resin(p,col,i.fx.y,i.fx.z,i.fx.w);
    else if(mode<7.5) col.a*=1-smoothstep(-i.fx.y,i.fx.y,roundBox(p,1,.18));
    else if(mode<8.5) col.a*=max(0,exp2(-6*dot(p,p))-.016);
    else if(mode<9.5)
    {
        float2 n=sqrt(abs(p));
        col.a*=cover(n.x+n.y-1);
    }
    else col=obsidian(p,col,i.fx.y,i.fx.z,i.fx.w);
    return col;
}
#endif
