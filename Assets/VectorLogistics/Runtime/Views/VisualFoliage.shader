Shader "VectorLogistics/Foliage"
{
    Properties { _BaseMap("Palette",2D)="white"{} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            float _VLWindTime,_VLWindStrength;half4 _VLAmbient,_VLWeather;
            struct A {float4 positionOS:POSITION;float3 normalOS:NORMAL;float2 uv:TEXCOORD0;half4 color:COLOR;UNITY_VERTEX_INPUT_INSTANCE_ID};
            struct V {float4 positionCS:SV_POSITION;float2 uv:TEXCOORD0;half3 light:TEXCOORD1;half fog:TEXCOORD2;};
            V Vert(A i)
            {
                UNITY_SETUP_INSTANCE_ID(i); V o;float3 p=TransformObjectToWorld(i.positionOS.xyz);
                float phase=p.x*.13+p.z*.19;
                float gust=.65+.35*sin(_VLWindTime*.43+phase*.37);
                float bend=(sin(_VLWindTime*1.35+phase)*.17+sin(_VLWindTime*.61+phase*.6)*.21)*gust;
                float weight=i.color.a*i.color.a;
                float flutter=sin(_VLWindTime*4.8+phase*4.7)*.025*i.color.r*weight;
                p.xz+=(float2(1,.43)*bend*weight+float2(.3,1)*flutter)*i.color.g*_VLWindStrength*(1+_VLWeather.z*.43);
                o.positionCS=TransformWorldToHClip(p);o.uv=i.uv;half3 n=TransformObjectToWorldNormal(i.normalOS);Light l=GetMainLight();
                o.light=max(SampleSH(n),_VLAmbient.rgb*.65)+l.color*(.28+.5*saturate(dot(n,l.direction)));o.fog=ComputeFogFactor(o.positionCS.z);return o;
            }
            half4 Frag(V i):SV_Target{return half4(MixFog(SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb*i.light,i.fog),1);}
            ENDHLSL
        }
    }
}
