Shader "VectorLogistics/WorldOverlay"
{
    Properties { [MainColor] _BaseColor("Tint",Color)=(.26,.75,.76,.8) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            CBUFFER_END
            struct A{float4 position:POSITION;};struct V{float4 position:SV_POSITION;};
            V Vert(A i){V o;o.position=TransformObjectToHClip(i.position.xyz);return o;}
            half4 Frag(V i):SV_Target{return _BaseColor;}
            ENDHLSL
        }
    }
}
