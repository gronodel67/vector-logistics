Shader "VectorLogistics/WorldFence"
{
    Properties { _FenceEmphasis("Placement emphasis", Range(0,1))=0 _FenceWaterRail("Waterline rail",Float)=1.035 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        Cull Off
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        CBUFFER_START(UnityPerMaterial)
        half _FenceEmphasis;
        float _FenceWaterRail;
        CBUFFER_END
        half _VLNight;
        half4 _VLAmbient,_VLWeather;

        struct Attributes
        {
            float4 position:POSITION;
            float3 normal:NORMAL;
            half4 color:COLOR;
            float4 pattern:TEXCOORD0;
            half2 part:TEXCOORD1;
        };

        // Preserve the cutout in the visible fence and the camera depth buffer.
        void CutFence(float4 pattern,half mode)
        {
            if(mode<.5)return;
            float2 grid=float2(pattern.x,pattern.z)*4.25;
            float2 edge=abs(frac(grid+.5)-.5);
            float2 width=clamp(fwidth(grid)*.37,float2(.080,.071),float2(.22,.22));
            half open=min(edge.x-width.x,edge.y-width.y);
            if(mode>1.5)
            {
                float rail=abs(pattern.y-_FenceWaterRail)-.049;
                float rack=pattern.x*2.95;
                float bars=abs(frac(rack+.5)-.5)-clamp(fwidth(rack)*.39,.119,.24);
                open=pattern.y<_FenceWaterRail?bars:open;
                open=min(open,rail);
            }
            else open=min(open,abs(pattern.z-.164)-.048);
            clip(-open);
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_local_fragment _ _FENCE_DETAIL

            struct Varyings
            {
                float4 position:SV_POSITION;
                float3 world:TEXCOORD0;
                half3 normal:TEXCOORD1;
                float4 pattern:TEXCOORD2;
                half2 part:TEXCOORD3;
                half fog:TEXCOORD4;
                half4 color:COLOR;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                VertexPositionInputs p=GetVertexPositionInputs(input.position.xyz);
                o.position=p.positionCS;
                o.world=p.positionWS;
                o.normal=TransformObjectToWorldNormal(input.normal);
                o.color=input.color;
                o.pattern=input.pattern;
                o.part=input.part;
                o.fog=ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i,FRONT_FACE_TYPE front:FRONT_FACE_SEMANTIC):SV_Target
            {
                CutFence(i.pattern,i.part.x);
                half3 normal=normalize(i.normal)*IS_FRONT_VFACE(front,1,-1);
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
                half diffuse=saturate(dot(normal,sun.direction))*sun.shadowAttenuation;
                half3 color=i.color.rgb;
                half3 ambient=max(SampleSH(normal),_VLAmbient.rgb*.78);
                half3 lit=color*(ambient+sun.color*(.22+diffuse*.62));
                half reflector=step(.5,i.part.y)*(1-step(1.5,i.part.y));
                lit+=reflector*color*(.14+_FenceEmphasis*.38+_VLNight*.22);
                #if defined(_FENCE_DETAIL)
                    half materialVariation=.5+.5*sin(i.world.x*17+i.world.z*29+i.world.y*21);
                    lit*=lerp(.93,1.07,materialVariation);
                    half concrete=step(1.5,i.part.y)*(1-step(2.5,i.part.y));
                    half3 view=GetWorldSpaceNormalizeViewDir(i.world);
                    half3 halfAngle=SafeNormalize(sun.direction+view);
                    half spec=pow(saturate(dot(normal,halfAngle)),26)*sun.shadowAttenuation;
                    lit+=sun.color*spec*lerp(.085,.015,concrete)*(1+_VLWeather.x*.65);
                #endif
                lit*=1-_VLWeather.x*.12;
                return half4(MixFog(lit,i.fog),1);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowVert
            #pragma fragment DepthFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            float3 _LightDirection,_LightPosition;
            struct DepthVaryings {float4 position:SV_POSITION;half mode:TEXCOORD0;};
            DepthVaryings ShadowVert(Attributes i)
            {
                DepthVaryings o;
                float3 world=TransformObjectToWorld(i.position.xyz);
                float3 normal=TransformObjectToWorldNormal(i.normal);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 direction=normalize(_LightPosition-world);
                #else
                    float3 direction=_LightDirection;
                #endif
                o.position=TransformWorldToHClip(ApplyShadowBias(world,normal,direction));
                #if UNITY_REVERSED_Z
                    o.position.z=min(o.position.z,UNITY_NEAR_CLIP_VALUE);
                #else
                    o.position.z=max(o.position.z,UNITY_NEAR_CLIP_VALUE);
                #endif
                o.mode=i.part.x;
                return o;
            }
            // Only the solid posts and rails cast shadows. The thin procedural
            // grid aliases into large patches in the directional shadow map.
            half4 DepthFrag(DepthVaryings i):SV_Target {clip(.5-i.mode);return 0;}
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            struct DepthVaryings {float4 position:SV_POSITION;float4 pattern:TEXCOORD0;half mode:TEXCOORD1;};
            DepthVaryings DepthVert(Attributes i)
            {
                DepthVaryings o;
                o.position=TransformObjectToHClip(i.position.xyz);
                o.pattern=i.pattern;
                o.mode=i.part.x;
                return o;
            }
            half4 DepthFrag(DepthVaryings i):SV_Target {CutFence(i.pattern,i.mode);return i.position.z;}
            ENDHLSL
        }
    }
}
