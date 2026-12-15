Shader "AmberPass/Sunlit Basin"
{
    Properties
    {
        _ValleyShade ("Ambient & cast shadows", 2D) = "white" {}
        [Toggle] _Triplanar ("Triplanar projection", Float) = 1
        _Sharpness ("Projection sharpness", Range(1,16)) = 4
        [Toggle] _MicroHeight ("Blend by mask height", Float) = 1
        _Transition ("Blend transition", Range(0.001,1)) = 0.2
        [HideInInspector] _TerrainSize ("Terrain size", Vector) = (1,1,1,0)
        [HideInInspector] _Control ("Layer weights", 2D) = "red" {}
        [HideInInspector] _TerrainHolesTexture ("Holes", 2D) = "white" {}
        [HideInInspector] _MainTex ("Base", 2D) = "grey" {}
        [HideInInspector] _BaseColor ("Base color", Color) = (1,1,1,1)
        [HideInInspector] _Splat0 ("Diffuse 0", 2D) = "grey" {}
        [HideInInspector] _Normal0 ("Normal 0", 2D) = "bump" {}
        [HideInInspector] _Mask0 ("Mask 0", 2D) = "grey" {}
        [HideInInspector] _Smoothness0 ("Smoothness 0", Float) = 0.2
        [HideInInspector] _Metallic0 ("Metallic 0", Float) = 0
        [HideInInspector] _Splat1 ("Diffuse 1", 2D) = "grey" {}
        [HideInInspector] _Normal1 ("Normal 1", 2D) = "bump" {}
        [HideInInspector] _Mask1 ("Mask 1", 2D) = "grey" {}
        [HideInInspector] _Smoothness1 ("Smoothness 1", Float) = 0.2
        [HideInInspector] _Metallic1 ("Metallic 1", Float) = 0
        [HideInInspector] _Splat2 ("Diffuse 2", 2D) = "grey" {}
        [HideInInspector] _Normal2 ("Normal 2", 2D) = "bump" {}
        [HideInInspector] _Mask2 ("Mask 2", 2D) = "grey" {}
        [HideInInspector] _Smoothness2 ("Smoothness 2", Float) = 0.2
        [HideInInspector] _Metallic2 ("Metallic 2", Float) = 0
        [HideInInspector] _Splat3 ("Diffuse 3", 2D) = "grey" {}
        [HideInInspector] _Normal3 ("Normal 3", 2D) = "bump" {}
        [HideInInspector] _Mask3 ("Mask 3", 2D) = "grey" {}
        [HideInInspector] _Smoothness3 ("Smoothness 3", Float) = 0.2
        [HideInInspector] _Metallic3 ("Metallic 3", Float) = 0
    }

    SubShader
    {
        Tags { "Queue"="Geometry-100" "RenderType"="Opaque" "TerrainCompatible"="True" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "ReliefForward"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex SplatmapVert
            #pragma fragment ReliefFragment
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling nomatrices nolightprobe nolightmap
            #pragma multi_compile_fragment _ _ALPHATEST_ON
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile_fog
            #if UNITY_VERSION >= 600010
                #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #else
                #pragma multi_compile _ _FORWARD_PLUS
            #endif
            #include "Packages/com.unity.render-pipelines.universal/Shaders/Terrain/TerrainLitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/Terrain/TerrainLitPasses.hlsl"

            TEXTURE2D(_ValleyShade); SAMPLER(sampler_ValleyShade);
            float4 _TerrainSize;
            float _Triplanar, _Sharpness, _MicroHeight, _Transition;

            struct LayerSample
            {
                half3 color;
                half4 mask;
                half3 perturbation;
            };

            LayerSample SampleLayer(TEXTURE2D_PARAM(baseTex, baseSampler), TEXTURE2D_PARAM(maskTex, maskSampler),
                TEXTURE2D_PARAM(normalTex, normalSampler), float3 world, half3 axis, float4 tile,
                half4 tint, half4 remapScale, half4 remapOffset, half hasMask, half smoothness,
                half metallic, half normalScale)
            {
                LayerSample result;
                float2 repeat = tile.xy / max(_TerrainSize.xz,0.001);
                float2 top = world.xz * repeat + tile.zw;
                half4 base = SAMPLE_TEXTURE2D(baseTex,baseSampler,top);
                half4 mask = SAMPLE_TEXTURE2D(maskTex,maskSampler,top);
                half2 normalY = UnpackNormalScale(SAMPLE_TEXTURE2D(normalTex,normalSampler,top),normalScale).xy;
                result.perturbation = half3(normalY.x,0,normalY.y);
                if (_Triplanar > 0.5)
                {
                    float2 side = world.zy * repeat + tile.zw;
                    float2 front = world.xy * repeat + tile.zw;
                    base = base*axis.y + SAMPLE_TEXTURE2D(baseTex,baseSampler,side)*axis.x
                         + SAMPLE_TEXTURE2D(baseTex,baseSampler,front)*axis.z;
                    mask = mask*axis.y + SAMPLE_TEXTURE2D(maskTex,maskSampler,side)*axis.x
                         + SAMPLE_TEXTURE2D(maskTex,maskSampler,front)*axis.z;
                    half2 normalX = UnpackNormalScale(SAMPLE_TEXTURE2D(normalTex,normalSampler,side),normalScale).xy;
                    half2 normalZ = UnpackNormalScale(SAMPLE_TEXTURE2D(normalTex,normalSampler,front),normalScale).xy;
                    result.perturbation = result.perturbation*axis.y + half3(0,normalX.y,normalX.x)*axis.x
                                        + half3(normalZ.xy,0)*axis.z;
                }
                result.color = base.rgb*tint.rgb;
                result.mask = lerp(half4(metallic,1,0.5,smoothness),mask*remapScale+remapOffset,hasMask);
                return result;
            }

            half4 ReliefFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.uvMainAndLM.xy;
                #ifdef _ALPHATEST_ON
                    ClipHoles(uv);
                #endif
                float2 at = (uv*(_Control_TexelSize.zw-1)+0.5)*_Control_TexelSize.xy;
                float4 control = SAMPLE_TEXTURE2D(_Control,sampler_Control,at);
                InputData lighting;
                InitializeInputData(input,half3(0,0,1),lighting);
                half3 n = normalize(lighting.normalWS);
                float3 axis = pow(abs(n),_Sharpness);
                axis /= max(dot(axis,1.0.xxx),1e-8);
                float3 pos = float3(uv.x*_TerrainSize.x,input.positionWS.y,uv.y*_TerrainSize.z);
                LayerSample layers[4];
                layers[0] = SampleLayer(TEXTURE2D_ARGS(_Splat0,sampler_Splat0), TEXTURE2D_ARGS(_Mask0,sampler_Mask0),
                    TEXTURE2D_ARGS(_Normal0,sampler_Normal0),pos,axis,_Splat0_ST,_DiffuseRemapScale0,
                    _MaskMapRemapScale0,_MaskMapRemapOffset0,_LayerHasMask0,_Smoothness0,_Metallic0,_NormalScale0);
                layers[1] = SampleLayer(TEXTURE2D_ARGS(_Splat1,sampler_Splat0), TEXTURE2D_ARGS(_Mask1,sampler_Mask0),
                    TEXTURE2D_ARGS(_Normal1,sampler_Normal0),pos,axis,_Splat1_ST,_DiffuseRemapScale1,
                    _MaskMapRemapScale1,_MaskMapRemapOffset1,_LayerHasMask1,_Smoothness1,_Metallic1,_NormalScale1);
                layers[2] = SampleLayer(TEXTURE2D_ARGS(_Splat2,sampler_Splat0), TEXTURE2D_ARGS(_Mask2,sampler_Mask0),
                    TEXTURE2D_ARGS(_Normal2,sampler_Normal0),pos,axis,_Splat2_ST,_DiffuseRemapScale2,
                    _MaskMapRemapScale2,_MaskMapRemapOffset2,_LayerHasMask2,_Smoothness2,_Metallic2,_NormalScale2);
                layers[3] = SampleLayer(TEXTURE2D_ARGS(_Splat3,sampler_Splat0), TEXTURE2D_ARGS(_Mask3,sampler_Mask0),
                    TEXTURE2D_ARGS(_Normal3,sampler_Normal0),pos,axis,_Splat3_ST,_DiffuseRemapScale3,
                    _MaskMapRemapScale3,_MaskMapRemapOffset3,_LayerHasMask3,_Smoothness3,_Metallic3,_NormalScale3);
                if (_MicroHeight > 0.5)
                {
                    float4 heights = float4(layers[0].mask.b,layers[1].mask.b,layers[2].mask.b,layers[3].mask.b);
                    float4 surface = heights * control;
                    float peak = max(max(surface.x,surface.y),max(surface.z,surface.w));
                    control *= saturate((surface-peak)/max(_Transition,0.001)+1);
                }
                control /= max(dot(control,1.0.xxxx),1e-6);
                half3 color = 0, bump = 0;
                half4 material = 0;
                [unroll] for (int i = 0; i < 4; i++)
                {
                    color += control[i]*layers[i].color;
                    material += control[i]*layers[i].mask;
                    bump += control[i]*layers[i].perturbation;
                }
                lighting.normalWS = normalize(n+bump-n*dot(n,bump));
                half4 atlas = SAMPLE_TEXTURE2D(_ValleyShade,sampler_ValleyShade,uv);
                float3 N = lighting.normalWS;
                Light l = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                float NoL = saturate(dot(N,l.direction));
                float3 base = color * lerp(float3(0.82,0.93,0.86),float3(1.11,1.03,0.89),atlas.b);
                float3 ambient = float3(.28,.35,.48)*(.65+.35*N.y);
                float3 radiance = base * atlas.r * (ambient+l.color*min(atlas.g,l.shadowAttenuation)*(NoL*.87+.065));
                float d=distance(input.positionWS,_WorldSpaceCameraPos);
                float bias=saturate(dot(normalize(input.positionWS-_WorldSpaceCameraPos),l.direction));
                float3 mist=lerp(float3(.295,.51,.73),float3(.88,.738,.54),pow(bias,3.8));
                float haze=1-exp(-max(0,d-18)*.00118);
                return half4(lerp(radiance,mist,haze),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Terrain/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Terrain/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Terrain/Lit/DepthNormals"
        UsePass "Universal Render Pipeline/Terrain/Lit/SceneSelectionPass"
        UsePass "Universal Render Pipeline/Terrain/Lit/Meta"
        UsePass "Hidden/Nature/Terrain/Utilities/PICKING"
    }
    Dependency "BaseMapShader" = "Hidden/Universal Render Pipeline/Terrain/Lit (Base Pass)"
    Dependency "BaseMapGenShader" = "Hidden/Universal Render Pipeline/Terrain/Lit (Basemap Gen)"
    FallBack "Universal Render Pipeline/Terrain/Lit"
}
