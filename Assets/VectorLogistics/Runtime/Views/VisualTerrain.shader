Shader "VectorLogistics/VisualTerrain"
{
    Properties { _BaseColor("Tint",Color)=(1,1,1,1) _DetailMap("Ground surface",2D)="gray"{} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_local_fragment _ _GROUND_RELIEF
            #pragma multi_compile_local_fragment _ _ULTRA_SURFACE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            half4 _VLAmbient;
            half4 _VLWeather;
            TEXTURE2D(_DetailMap); SAMPLER(sampler_DetailMap);
            CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            CBUFFER_END
            struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; half4 color:COLOR; };
            struct Varyings { float4 positionCS:SV_POSITION; float3 positionWS:TEXCOORD0; half3 normalWS:TEXCOORD1; float2 field:TEXCOORD2; half4 color:COLOR; half fog:TEXCOORD3; };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs positions=GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS=positions.positionCS;
                output.positionWS=positions.positionWS;
                output.normalWS=TransformObjectToWorldNormal(input.normalOS);
                output.field=input.positionOS.xz;
                output.color=input.color;
                output.fog=ComputeFogFactor(positions.positionCS.z);
                return output;
            }
            half4 Frag(Varyings input):SV_Target
            {
                half3 normal=normalize(input.normalWS);
                half4 broad=SAMPLE_TEXTURE2D(_DetailMap,sampler_DetailMap,input.field*.014);
                half4 grain=SAMPLE_TEXTURE2D(_DetailMap,sampler_DetailMap,input.field*.097+broad.gr*.23);
                half patch=lerp(broad.r,grain.r,.26);
                half dry=smoothstep(.34,.62,patch);
                half soil=smoothstep(.58,.74,patch)*smoothstep(.66,.98,normal.y);
                half3 tint=lerp(input.color.rgb,input.color.rgb*half3(1.44,1.21,.74),dry);
                tint=lerp(tint,half3(.32,.225,.113),soil*.85);

                half rock=max(1-smoothstep(.55,.92,normal.y),smoothstep(9,34,input.positionWS.y));
                half3 slate=lerp(half3(.235,.245,.242),half3(.33,.318,.281),patch);
                tint=lerp(tint,slate,rock);
                half shore=1-smoothstep(1.03,1.72,input.positionWS.y+(patch-.5)*.40);
                half3 silt=lerp(half3(.22,.171,.106),half3(.38,.318,.209),smoothstep(.86,1.36,input.positionWS.y));
                tint=lerp(tint,silt,shore);
                tint*=lerp(.77,1.23,grain.g);
                half wet=_VLWeather.x*lerp(.22,.43,grain.g);
                tint*=1-wet;
                half snowCover=_VLWeather.y*smoothstep(.28,.69,patch)*smoothstep(.60,.93,normal.y);
                tint=lerp(tint,half3(.65,.73,.80)*lerp(.81,1.06,grain.g),snowCover*.81);

                #if defined(_ULTRA_SURFACE)
                    // Preserve the existing terrain envelope and blend stone by
                    // surface inclination using all three world-aligned projections.
                    half3 weights=abs(normal);
                    weights*=weights;
                    weights/=max(dot(weights,half3(1,1,1)),.001);
                    float3 metres=input.positionWS*.29;
                    half4 mineral=
                        SAMPLE_TEXTURE2D(_DetailMap,sampler_DetailMap,metres.zy)*weights.x+
                        SAMPLE_TEXTURE2D(_DetailMap,sampler_DetailMap,metres.xz)*weights.y+
                        SAMPLE_TEXTURE2D(_DetailMap,sampler_DetailMap,metres.xy)*weights.z;
                    half slope=1-smoothstep(.36,.83,normal.y);
                    half strata=lerp(mineral.r,grain.r,.35);
                    half3 exposed=lerp(half3(.15,.15,.14),half3(.39,.36,.31),strata);
                    tint=lerp(tint,exposed,slope*.68*(1-snowCover));
                    half puddle=wet*smoothstep(.54,.71,grain.r)*smoothstep(.86,.995,normal.y);
                    tint*=1-puddle*.38;
                    tint=lerp(tint,half3(.76,.80,.83)*lerp(.79,1.03,mineral.r),
                        snowCover*smoothstep(.42,.76,mineral.g)*.44);
                #endif

                #if defined(_GROUND_RELIEF)
                    // An independent rotated scale breaks up the grain near the camera.
                    float2 fineUv=float2(input.field.x+input.field.y,input.field.y-input.field.x)*.164;
                    half4 fine=SAMPLE_TEXTURE2D(_DetailMap,sampler_DetailMap,fineUv);
                    half nearDetail=1-smoothstep(35,135,distance(_WorldSpaceCameraPos,input.positionWS));
                    half2 gradient=(grain.ba-.5)+(fine.ba-.5)*.55;
                    half3 relief=TransformObjectToWorldDir(half3(-gradient.x,0,-gradient.y),false);
                    normal=normalize(normal+relief*nearDetail*.48);
                    tint*=1+(fine.g-.5)*nearDetail*.46;
                #endif

                Light light=GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                half3 illumination=max(SampleSH(normal),_VLAmbient.rgb*.65)+light.color*saturate(dot(normal,light.direction))*light.shadowAttenuation*.72;
                #if defined(_GROUND_RELIEF)
                    if(wet>.01)
                    {
                        half3 halfAngle=normalize(light.direction+GetWorldSpaceNormalizeViewDir(input.positionWS));
                        illumination+=light.color*pow(saturate(dot(normal,halfAngle)),14)*wet*.24;
                    }
                #endif
                return half4(MixFog(tint*_BaseColor.rgb*illumination,input.fog),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Simple Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Simple Lit/DepthOnly"
    }
}
