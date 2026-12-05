Shader "VectorLogistics/Water"
{
    Properties { _DetailMap("Silt and fine ripples",2D)="gray"{} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+12" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile_local_fragment _ _WATER_DETAIL
            #pragma multi_compile_local _ _ULTRA_WATER
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #if defined(_ULTRA_WATER)
                #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
                #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #endif
            TEXTURE2D(_DetailMap); SAMPLER(sampler_DetailMap);
            float _VLWaterTime;
            half _VLNight;
            half4 _VLWeather;

            struct A {float4 p:POSITION;float4 field:TEXCOORD0;float2 tangent:TEXCOORD1;};
            struct V {float4 p:SV_POSITION;float3 world:TEXCOORD0;float4 field:TEXCOORD1;half2 flow:TEXCOORD2;half fog:TEXCOORD3;};
            V Vert(A i)
            {
                V o;
                VertexPositionInputs p=GetVertexPositionInputs(i.p.xyz);
                o.p=p.positionCS;
                o.world=p.positionWS;
                o.field=i.field;
                o.flow=TransformObjectToWorldDir(float3(i.tangent.x,0,i.tangent.y)).xz;
                o.fog=ComputeFogFactor(o.p.z);
                return o;
            }

            half4 Frag(V i):SV_Target
            {
                float depth=i.field.z;
                clip(depth-.001);
                float2 field=i.field.xy;
                half current=i.field.w;
                float time=_VLWaterTime;
                half distanceFade=1-smoothstep(95,290,distance(i.world,_WorldSpaceCameraPos));
                float2 waveA=lerp(float2(.46,.83),float2(1.18,.37),current);
                float2 waveB=lerp(float2(-.87,.33),float2(-1.63,.53),current);
                float twist=sin(field.y*.14+field.x*.21-time*.27);
                float phaseA=dot(field,waveA)+twist*.64-time*lerp(.70,1.43,current);
                float phaseB=dot(field,waveB)-twist*.40-time*lerp(.94,1.91,current);
                half2 slope=waveA*cos(phaseA)*.078+waveB*cos(phaseB)*.051;
                half crest=.5+.5*sin(phaseA);
                half day=1-_VLNight;
                half4 floorTex=SAMPLE_TEXTURE2D(_DetailMap,sampler_DetailMap,i.world.xz*.071+slope*.026);
                half3 silt=lerp(half3(.16,.157,.091),half3(.32,.267,.153),floorTex.g);
                half3 basin=lerp(half3(.030,.123,.130),half3(.021,.088,.117),current);
                half absorption=1-exp2(-depth*3.7);
                half3 color=lerp(silt,basin,absorption);
                half bank=1-smoothstep(.018,.21,depth);

                #if defined(_WATER_DETAIL)
                    float2 drift=float2(.07,lerp(.018,.18,current))*time;
                    half4 ripple=SAMPLE_TEXTURE2D(_DetailMap,sampler_DetailMap,field*float2(.145,.085)-drift);
                    float2 waveC=lerp(float2(1.19,1.46),float2(2.7,.71),current);
                    float phaseC=dot(field,waveC)+twist+sin(field.y*.39+field.x*.27-time*.42)*.62-time*2.24;
                    slope+=(waveC*cos(phaseC)*.029+(ripple.ba-.5)*.37)*distanceFade;
                    half brightCrest=smoothstep(.74,.99,.5+.5*cos(phaseC+sin(phaseB)*.52));
                    half brokenReflection=brightCrest*smoothstep(.38,.73,ripple.r+sin(phaseA)*.12);
                    color+=half3(.10,.135,.15)*brokenReflection*lerp(.52,1,current)*distanceFade*day*(1-_VLWeather.x*.67);
                    // Refracted light is visible chiefly through the shallow, lit edge.
                    half caustic=pow(saturate(.46+.34*sin(phaseB*1.7)+.31*sin(phaseC*.87+phaseA)),4);
                    color+=caustic*(1-absorption)*distanceFade*day*half3(.11,.118,.072);
                    half ribbon=smoothstep(.53,.80,ripple.g+crest*.20);
                    half foam=bank*ribbon*lerp(.08,.40,current)*distanceFade;
                    color=lerp(color,half3(.57,.70,.70),foam*lerp(.18,.91,day));
                    if(_VLWeather.x>.01&&_VLWeather.w>.5)
                    {
                        float2 grid=i.world.xz*.88;
                        float random=frac(sin(dot(floor(grid),float2(28.13,51.27)))*12348.67);
                        float age=frac(time*1.55+random);
                        float radius=length(frac(grid)-.5);
                        half ring=(1-smoothstep(.012,.046,abs(radius-age*.39)))*(1-age);
                        color+=ring*_VLWeather.x*distanceFade*half3(.090,.145,.17);
                    }
                #endif

                half2 flow=normalize(i.flow);
                half2 across=half2(flow.y,-flow.x);
                half2 gradient=(across*slope.x+flow*slope.y)*lerp(.64,1,distanceFade)*(1+_VLWeather.z*.33);
                half3 normal=normalize(half3(-gradient.x,1,-gradient.y));
                half3 view=GetWorldSpaceNormalizeViewDir(i.world);
                half3 reflected=reflect(-view,normal);
                half fresnel=.025+.67*Pow4(1-saturate(dot(normal,view)));
                half horizon=1-saturate(reflected.y);
                half3 sky=lerp(half3(.18,.32,.43),half3(.43,.53,.58),horizon);
                sky=lerp(sky,half3(.28,.33,.36),_VLWeather.x*.72);
                Light sun=GetMainLight();
                half3 halfAngle=SafeNormalize(sun.direction+view);
                half highlight=saturate(dot(normal,halfAngle));
                half gleam=pow(highlight,34)*.27;
                #if defined(_ULTRA_WATER)
                    float2 uv=GetNormalizedScreenSpaceUV(i.p);
                    float surfaceDepth=-TransformWorldToView(i.world).z;
                    float below=LinearEyeDepth(SampleSceneDepth(uv),_ZBufferParams)-surfaceDepth;
                    float nominalPath=depth/max(.38,dot(view,half3(0,1,0)));
                    float path=clamp(below,0,nominalPath*1.7);
                    float2 lens=clamp(uv+gradient*.0035*min(path,1.7),.001,.999);
                    float bent=LinearEyeDepth(SampleSceneDepth(lens),_ZBufferParams)-surfaceDepth;
                    half3 refracted=lerp(SampleSceneColor(uv),SampleSceneColor(lens),smoothstep(.04,.35,bent));
                    half3 probe=GlossyEnvironmentReflection(reflected,i.world,.10+_VLWeather.x*.22,1);
                    sky=lerp(sky,max(sky*.35,probe),.25);
                    half3 transmittance=exp2(-nominalPath*half3(.78,.40,.28));
                    half refraction=smoothstep(.02,.24,below)*(1-smoothstep(.95,3.0,depth))*.62*distanceFade;
                    color=lerp(color,refracted*transmittance+basin*(1-transmittance),refraction);
                    half wash=bank*smoothstep(.40,.73,crest+floorTex.r*.36);
                    color=lerp(color,half3(.68,.79,.77),wash*distanceFade*lerp(.12,.45,day));
                    fresnel=.0204+.9796*pow(1-saturate(dot(normal,view)),5);
                #endif
                #if defined(_WATER_DETAIL)
                    gleam+=pow(highlight,92)*.22*distanceFade;
                #endif
                color=lerp(color,sky,saturate(fresnel+lerp(.075,.16,absorption)));
                half broadCrest=smoothstep(.64,.99,crest);
                color+=sky*((crest-.35)*(.055+.035*current)+broadCrest*.048)*distanceFade;
                color*=lerp(half3(.27,.40,.58),half3(.91,1,1),day)*(1-_VLWeather.x*.29);
                color+=sun.color*gleam*(1-_VLWeather.x*.74);
                return half4(MixFog(color,i.fog),1);
            }
            ENDHLSL
        }
    }
}
