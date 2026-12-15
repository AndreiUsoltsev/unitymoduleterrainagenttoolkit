Shader "AmberPass/Cirque Lake" {
Properties{_Reflection ("Alpine reflections",Cube)=""{}}
SubShader{Tags{"RenderType"="Opaque" "RenderPipeline"="UniversalPipeline"}
Pass{ Cull Off
HLSLPROGRAM
#pragma vertex vert
#pragma fragment frag
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
TEXTURECUBE(_Reflection);SAMPLER(sampler_Reflection);
struct O{float4 pos:SV_POSITION; float3 w:TEXCOORD0; float depth:TEXCOORD1;};
O vert(float4 p:POSITION,float4 c:COLOR){O o;o.w=TransformObjectToWorld(p.xyz);o.pos=TransformWorldToHClip(o.w);o.depth=c.r;return o;}
float hash(float2 p){float3 q=frac(p.xyx*float3(.1031,.1030,.0973)); q+=dot(q,q.yzx+33.33);return frac((q.x+q.y)*q.z);}
float valueNoise(float2 p){
 float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);
 return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y);}
float field(float2 p){float s=0,w=.54; for(int i=0;i<6;i++){s+=w*valueNoise(p);p=mul(float2x2(1.63,-1.27,1.27,1.63),p)+7.3;w*=.48;}return s;}
half4 frag(O i):SV_Target{
 float3 eye=normalize(_WorldSpaceCameraPos-i.w);
 float2 p=i.w.xz;
 float2 q=p*float2(.45,2.5);
 float2 ripple=float2(valueNoise(q+4),valueNoise(q*1.52))-.5;
 float2 wave=ripple*.046+(float2(valueNoise(p*.36),valueNoise(p*.27+7))-.5)*.045;
 float3 normal=normalize(float3(wave.x,1,wave.y));
 float3 R=reflect(-eye,normal);
 float3 ref=SAMPLE_TEXTURECUBE_LOD(_Reflection,sampler_Reflection,R,0.8).rgb;
 float fresnel=pow(1-saturate(dot(eye,normal)),3);
 float3 bed=lerp(float3(.22,.58,.45),float3(.009,.17,.225),smoothstep(0,.64,i.depth));
 bed+=float3(.01,.095,.07)*valueNoise(p*.12);
 float3 c=lerp(bed,ref*float3(.73,.88,.94),.14+fresnel*.63);
 c+=float3(1,.9,.68)*smoothstep(.87,.99,valueNoise(q*1.8))*.24;
 c=lerp(c,float3(.47,.67,.78),1-exp(-length(i.w-_WorldSpaceCameraPos)*.00072));
 return half4(c,1);
}
ENDHLSL
}
}
}