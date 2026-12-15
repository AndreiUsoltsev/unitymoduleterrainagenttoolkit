Shader "AmberPass/Faceted" {
Properties{_ShadowField("Shade",2D)="white"{} _Warmth("Light wrap",Range(0,1))=.25 _BaseMap("White",2D)="white"{} _BaseColor("Color", Color)=(1,1,1,1) _Cull("Cull",Float)=0}
SubShader{
 Tags{"RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry"}
 Pass{
 Tags{"LightMode"="UniversalForwardOnly"} Cull Off
 HLSLPROGRAM
 #pragma target 3.5
 #pragma vertex vert
 #pragma fragment frag
 #pragma multi_compile_instancing
 #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
 #pragma multi_compile_fragment _ _SHADOWS_SOFT
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
 TEXTURE2D(_ShadowField);SAMPLER(sampler_ShadowField);
 float _Warmth;
 struct In {float4 pos:POSITION; float3 normal:NORMAL; float4 c:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID};
 struct Out {float4 pos:SV_POSITION;float3 world:TEXCOORD0;half3 n:TEXCOORD1;half3 c:TEXCOORD2;};
 Out vert(In v){
  UNITY_SETUP_INSTANCE_ID(v);
  Out o;o.world=TransformObjectToWorld(v.pos.xyz);o.pos=TransformWorldToHClip(o.world);
  o.n=TransformObjectToWorldNormal(v.normal);o.c=v.c.rgb*v.c.rgb;return o;
 }
 half4 frag(Out i):SV_Target{
   float3 n=normalize(i.n); float3 view=normalize(_WorldSpaceCameraPos-i.world);
   Light l=GetMainLight(TransformWorldToShadowCoord(i.world));
   float ao=clamp(.65+n.y*.35,.27,1);
   float ndl=dot(l.direction,n);
   float diffuse=saturate((ndl+_Warmth)/(1+_Warmth));
   float back=saturate(dot(-view,l.direction));
   float3 direct=(diffuse+_Warmth*.41*back)*l.color*lerp(.13,1,l.shadowAttenuation);
   float3 rgb=i.c*(direct+float3(.29,.375,.52)*ao+.072);
   if(_Warmth>.65){
    float2 uv=(i.world.xz+float2(256,170))/512;
    float2 sh=SAMPLE_TEXTURE2D(_ShadowField,sampler_ShadowField,uv).rg;
    rgb*=lerp(float3(.64,.74,.77),float3(.87,.86,.89),smoothstep(.62,.98,i.c.b))*sh.r*lerp(.43,1,sh.g);
   }
   float dist=length(i.world-_WorldSpaceCameraPos);
   float haze=1-exp(-max(0,dist-18)*.00118);
   float3 fog=lerp(float3(.295,.51,.73),float3(.88,.738,.54),pow(back,3.8));
   return half4(lerp(rgb,fog,haze),1);
 }
 ENDHLSL
 }
 UsePass "Universal Render Pipeline/Lit/ShadowCaster"
 UsePass "Universal Render Pipeline/Lit/DepthOnly"
 UsePass "Universal Render Pipeline/Lit/DepthNormals"
}
}