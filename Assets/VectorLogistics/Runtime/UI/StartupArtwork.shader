Shader "VectorLogistics/StartupArtwork"
{
    Properties
    {
        [PerRendererData] _MainTex("Game mark", 2D) = "white" {}
        _Aspect("Window aspect", Float) = 1.7778
        _Reveal("Mark reveal", Range(0,1)) = 1
        _Sweep("Light sweep", Float) = 2
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
            float _Aspect, _Reveal, _Sweep;
            CBUFFER_END

            struct Attributes { float4 position : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings { float4 position : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.position=TransformObjectToHClip(input.position.xyz);
                output.uv=input.uv;
                output.color=input.color;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p=(input.uv-float2(.5,.65))*float2(_Aspect,1);
                float2 haloPosition=p*float2(1,1.18);
                half halo=exp2(-16*dot(haloPosition,haloPosition));
                half3 field=half3(.0018,.0031,.0085)+halo*half3(.004,.009,.024);
                float side=abs(input.uv.x-.5);
                float bevel=saturate((side-.34)*32)*.024;
                half engraving=1-smoothstep(.0006,.0025,abs(input.uv.y-(.593+bevel)));
                engraving+=.5*(1-smoothstep(.0006,.002,abs(input.uv.y-.526)));
                field+=engraving*smoothstep(.16,.32,side)*half3(.009,.022,.039);

                float2 markUv=p/lerp(.685,.72,_Reveal)+.5;
                half4 mark=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,markUv);
                half light=1-smoothstep(.012,.15,abs(markUv.x+.30*markUv.y-_Sweep));
                half3 lit=mark.rgb*(.82+.23*markUv.y)+light*half3(.33,.38,.43);
                return half4(lerp(field,lit,mark.a*_Reveal),input.color.a);
            }
            ENDHLSL
        }
    }
}
