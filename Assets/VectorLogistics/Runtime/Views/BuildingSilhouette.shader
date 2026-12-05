Shader "VectorLogistics/BuildingSilhouette"
{
    Properties { [MainColor] _BaseColor("Tint",Color)=(.26,.75,.76,.3) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-10" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            CBUFFER_END
            struct A{float4 position:POSITION;float3 normal:NORMAL;};
            struct V{float4 position:SV_POSITION;float3 normal:TEXCOORD0;float3 view:TEXCOORD1;};
            V Vert(A i){V o;float3 world=TransformObjectToWorld(i.position.xyz);o.position=TransformWorldToHClip(world);o.normal=TransformObjectToWorldNormal(i.normal);o.view=GetWorldSpaceViewDir(world);return o;}
            half4 Frag(V i):SV_Target{half edge=pow(1-saturate(abs(dot(normalize(i.normal),normalize(i.view)))),2);return half4(_BaseColor.rgb*(.72+.28*abs(i.normal.y)),_BaseColor.a+edge*.18);}
            ENDHLSL
        }
    }
}
