Shader "VectorLogistics/WeatherParticles"
{
    Properties
    {
        _WeatherMode("Kind",Float)=0
        _WeatherVolume("Volume",Vector)=(100,40,1,0)
        _WeatherMotion("Motion",Vector)=(0,1,0,0)
        _WeatherTint("Bolt",Color)=(.64,.78,.95,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+8" }
        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float4 _WeatherVolume,_WeatherMotion;
            half4 _WeatherTint;
            float _WeatherMode;
            CBUFFER_END
            float _VLNight;

            struct A { float3 positionOS:POSITION; float2 uv:TEXCOORD0; };
            struct V { float4 position:SV_POSITION; float2 uv:TEXCOORD0; half alpha:TEXCOORD1; half variation:TEXCOORD2; };

            V Vert(A i)
            {
                V o;
                o.uv=i.uv;
                o.variation=i.positionOS.x;
                if(_WeatherMode>1.5)
                {
                    o.position=TransformObjectToHClip(i.positionOS);
                    o.alpha=_WeatherTint.a;
                    return o;
                }

                float snow=_WeatherMode;
                float width=_WeatherVolume.x,height=_WeatherVolume.y;
                float time=_WeatherMotion.x*_WeatherMotion.y;
                float wind=1+_WeatherMotion.z*1.65;
                float3 focus=TransformObjectToWorld(float3(0,0,0));
                float2 drift=float2(.8,.38)*wind*time;
                if(snow>.5&&_WeatherVolume.w>.5)drift+=float2(sin(time*1.14+i.positionOS.y*18),cos(time*.89+i.positionOS.x*15))*.72;
                float2 tile=frac(i.positionOS.xz+(drift-focus.xz)/width)-.5;
                // The rain grid is fixed in world height. Focus moves its visible window, not the drops.
                float dropDistance=snow>.5?time*2.5:_WeatherMotion.w+focus.y;
                float fall=frac(i.positionOS.y-dropDistance/height);
                float3 world=focus+float3(tile.x*width,fall*height,tile.y*width);
                float3 axis=normalize(lerp(float3(-.15*wind,1,-.08*wind),UNITY_MATRIX_V[1].xyz,snow));
                float3 across=normalize(cross(axis,_WorldSpaceCameraPos-world)+float3(.00001,0,0));
                float scale=lerp(.72,1.34,i.positionOS.x);
                float2 size=lerp(float2(.07,.69+_WeatherMotion.z*.26),float2(.22,.20),snow)*scale;
                float2 offset=(i.uv*2-1)*size;
                o.position=TransformWorldToHClip(world+across*offset.x+axis*offset.y);
                float boundsFade=(1-smoothstep(.39,.50,max(abs(tile.x),abs(tile.y))))*
                    smoothstep(.01,.13,fall)*(1-smoothstep(.86,1,fall));
                o.alpha=boundsFade*smoothstep(5,13,distance(_WorldSpaceCameraPos,world))*_WeatherVolume.z;
                return o;
            }

            half4 Frag(V i):SV_Target
            {
                if(_WeatherMode>1.5)return half4(_WeatherTint.rgb,i.alpha);
                half2 p=i.uv*2-1;
                half shape;
                half3 color;
                if(_WeatherMode>.5)
                {
                    if(_WeatherVolume.w>.5)p.x+=p.y*p.y*(i.variation-.5)*.55;
                    shape=1-smoothstep(.36,1,dot(p,p));
                    color=half3(.89,.94,1);
                }
                else
                {
                    half taper=1-abs(p.y)*.48;
                    shape=(1-smoothstep(.20,taper,abs(p.x)))*(1-smoothstep(.42,1,abs(p.y)));
                    color=half3(.56,.72,.85);
                }
                color*=lerp(1,.72,_VLNight);
                return half4(color,i.alpha*shape*lerp(.66,.98,_WeatherMode));
            }
            ENDHLSL
        }
    }
}
