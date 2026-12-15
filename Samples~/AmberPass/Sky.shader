Shader "AmberPass/Alpine Air" {
SubShader {Tags{"Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" "RenderPipeline"="UniversalPipeline"}
Cull Off ZWrite Off
Pass {
HLSLPROGRAM
#pragma vertex vert
#pragma fragment frag
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
struct VS {float4 pos:SV_POSITION;float3 dir:TEXCOORD0;};
VS vert(float4 p:POSITION){VS o;o.pos=TransformObjectToHClip(p.xyz);o.dir=p.xyz;return o;}
float hash(float2 p){float3 q=frac(p.xyx*float3(.1031,.1030,.0973)); q+=dot(q,q.yzx+33.33);return frac((q.x+q.y)*q.z);}
float valueNoise(float2 p){
 float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);
 return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y);}
float field(float2 p){float s=0,w=.54; for(int i=0;i<6;i++){s+=w*valueNoise(p);p=mul(float2x2(1.63,-1.27,1.27,1.63),p)+7.3;w*=.48;}return s;}
half4 frag(VS i):SV_Target{
 float3 d=normalize(i.dir);
 float3 sun=normalize(float3(-.72,.44,.49));
 float mu=saturate(dot(d,sun));
 float3 c=lerp(float3(1,.854,.62),float3(.147,.463,.745),smoothstep(-.05,.34,d.y));
 c=lerp(c,float3(.032,.19,.47),smoothstep(.15,.83,d.y));
 float2 uv=d.xz/max(.055,d.y+.085);
 float v=field(uv*float2(1.65,2.4)+27.6);
 float clouds=smoothstep(.53,.744,v)*smoothstep(.01,.13,d.y);
 float3 vapor=lerp(float3(.55,.65,.76),float3(1.025,.98,.89),smoothstep(.38,.57,field(uv*float2(1.65,2.4)+27.6+float2(-.07,.1))));
 c=lerp(c,vapor,clouds*.94);
 c+=float3(1,.68,.32)*(.49*pow(mu,7)+.87*pow(mu,96)+3*pow(mu,1800)+4*smoothstep(.9998,.99986,mu));
 return half4(c,1);
}
ENDHLSL
}
}
}