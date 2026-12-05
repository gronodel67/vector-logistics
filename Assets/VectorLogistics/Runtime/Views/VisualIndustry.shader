Shader "VectorLogistics/Industry"
{
    Properties { [MainTexture] _BaseMap("Palette",2D)="white"{} [MainColor] _BaseColor("Tint",Color)=(1,1,1,1) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap);SAMPLER(sampler_BaseMap);
            float _VLNight;half4 _VLAmbient;
            CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;float4 _BaseMap_ST;
            CBUFFER_END
            struct A{float4 position:POSITION;float3 normal:NORMAL;float2 uv:TEXCOORD0;UNITY_VERTEX_INPUT_INSTANCE_ID};
            struct V{float4 position:SV_POSITION;float3 world:TEXCOORD0;half3 normal:TEXCOORD1;float2 uv:TEXCOORD2;half fog:TEXCOORD3;};
            V Vert(A i){UNITY_SETUP_INSTANCE_ID(i);V o;VertexPositionInputs p=GetVertexPositionInputs(i.position.xyz);o.position=p.positionCS;o.world=p.positionWS;o.normal=TransformObjectToWorldNormal(i.normal);o.uv=i.uv;o.fog=ComputeFogFactor(p.positionCS.z);return o;}
            half4 Frag(V i):SV_Target
            {
                half3 n=normalize(i.normal);Light light=GetMainLight(TransformWorldToShadowCoord(i.world));
                half3 illumination=max(SampleSH(n),_VLAmbient.rgb*.7)+light.color*saturate(dot(n,light.direction))*light.shadowAttenuation;
                half3 color=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb*_BaseColor.rgb;
                half glass=step(3,floor(i.uv.x*8))*step(floor(i.uv.x*8),3)*step(2,floor(i.uv.y*4))*step(floor(i.uv.y*4),2);
                half3 emission=glass*_VLNight*half3(.62,.36,.15);
                return half4(MixFog(color*illumination+emission,i.fog),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Simple Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Simple Lit/DepthOnly"
    }
}
