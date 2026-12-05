Shader "VectorLogistics/ActivityMist"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            half4 _VLAmbient;
            struct A {float4 position:POSITION;half4 color:COLOR;float2 uv:TEXCOORD0;};
            struct V {float4 position:SV_POSITION;half4 color:COLOR;float2 uv:TEXCOORD0;half fog:TEXCOORD1;};
            V Vert(A i){V o;o.position=TransformObjectToHClip(i.position.xyz);o.color=i.color;o.uv=i.uv;o.fog=ComputeFogFactor(o.position.z);return o;}
            half4 Frag(V i):SV_Target
            {
                float2 p=i.uv*2-1;half alpha=saturate(1-dot(p,p));alpha=alpha*alpha*i.color.a;
                half3 lit=max(_VLAmbient.rgb,GetMainLight().color*.45);
                return half4(MixFog(i.color.rgb*lit,i.fog),alpha);
            }
            ENDHLSL
        }
    }
}
