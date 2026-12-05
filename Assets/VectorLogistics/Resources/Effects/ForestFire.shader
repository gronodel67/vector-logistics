Shader "VectorLogistics/ForestFire"
{
    Properties
    {
        _FireMode("Layer",Float)=0
        _Fire("Time, flame, smoke",Vector)=(0,1,1,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Cull Off
        ZWrite Off
        Blend One OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float4 _Fire;
            float _FireMode;
            CBUFFER_END
            float _VLNight;
            float4 _VLWeather;

            struct Input { float3 center:POSITION; float2 uv:TEXCOORD0; float4 data:TEXCOORD1; };
            struct Varying
            {
                float4 position:SV_POSITION;
                float2 uv:TEXCOORD0;
                float seed:TEXCOORD1;
                float age:TEXCOORD2;
                half opacity:TEXCOORD3;
            };

            float Hash(float2 p)
            {
                float3 q=frac(float3(p.xyx)*.1031);
                q+=dot(q,q.yzx+33.33);
                return frac((q.x+q.y)*q.z);
            }

            float Noise(float2 p)
            {
                float2 cell=floor(p), f=frac(p);
                f=f*f*(3-2*f);
                return lerp(lerp(Hash(cell),Hash(cell+float2(1,0)),f.x),
                    lerp(Hash(cell+float2(0,1)),Hash(cell+1),f.x),f.y);
            }

            Varying Vert(Input input)
            {
                Varying o;
                o.uv=input.uv;
                o.seed=input.data.z;
                o.age=0;
                float width=input.data.x, height=input.data.y;
                float2 corner=input.uv*2-1;
                float3 center=TransformObjectToWorld(input.center);
                float distanceToCamera=distance(center,_WorldSpaceCameraPos);
                float3 cameraRight=UNITY_MATRIX_V[0].xyz;
                float3 cameraUp=UNITY_MATRIX_V[1].xyz;
                float3 right=normalize(float3(cameraRight.x,0,cameraRight.z));
                float3 wind=float3(.78,0,.37)*(1+_VLWeather.z*.9);
                float time=_Fire.x, seed=input.data.z, sequence=input.data.w;

                if(_FireMode<.5)
                {
                    center+=float3(corner.x,0,corner.y)*width*1.42;
                    o.opacity=lerp(.55,.85,_VLNight)*_Fire.y;
                }
                else if(_FireMode<1.5)
                {
                    float flutter=.89+.105*sin(time*8+seed*46)+.078*sin(time*13.4+seed*21);
                    float y=input.uv.y;
                    center+=right*(corner.x*width+y*y*(seed-.37)*1.1)+wind*(y*y*1.12);
                    center.y+=y*height*flutter*lerp(.51,1,_Fire.y);
                    o.opacity=_Fire.y*lerp(1,.82,saturate(sequence));
                }
                else if(_FireMode<2.5)
                {
                    float age=frac(sequence+time*lerp(.21,.31,seed)+seed*.14);
                    float lift=lerp(height*.57,height*2.5+3.9,age);
                    center+=wind*(.72+age*age*15.3)+right*sin(age*6+seed*45)*(.38+age*1.05);
                    center.y+=lift;
                    float2 scale=float2(width*(.72+age*1.24),width*(.77+age*.93));
                    float angle=(seed-.5)*1.22+age*(seed-.43);
                    float2 rolled=float2(corner.x*cos(angle)-corner.y*sin(angle),corner.x*sin(angle)+corner.y*cos(angle));
                    center+=cameraRight*rolled.x*scale.x+cameraUp*rolled.y*scale.y;
                    o.age=age;
                    o.opacity=(.13+smoothstep(0,.15,age)*.52)*(1-smoothstep(.48,1,age))*_Fire.z;
                }
                else
                {
                    float age=frac(sequence+time*lerp(.37,.77,seed)+seed*.09);
                    center+=wind*(age*age*6)+right*sin(age*5+seed*37)*(.2+age*.9);
                    center.y+=height*(.31+age*1.24);
                    center+=cameraRight*corner.x*lerp(.035,.085,seed)+cameraUp*corner.y*(.075+age*.11);
                    o.opacity=smoothstep(0,.12,age)*(1-smoothstep(.49,1,age))*_Fire.y;
                }
                o.opacity*=1-smoothstep(135,350,distanceToCamera);
                o.position=TransformWorldToHClip(center);
                return o;
            }

            half4 Frag(Varying i):SV_Target
            {
                float2 p=i.uv*2-1;
                half alpha;
                half3 color;
                if(_FireMode<.5)
                {
                    float breakup=Noise(p*4.2+i.seed*15);
                    float d=length(p*float2(1.03,.90))+(breakup-.5)*.22;
                    alpha=(1-smoothstep(.08,.94,d))*i.opacity;
                    color=lerp(half3(.051,.029,.02),half3(.63,.18,.023),1-smoothstep(.10,.70,d));
                }
                else if(_FireMode<1.5)
                {
                    float y=i.uv.y;
                    float t=_Fire.x, s=i.seed*19;
                    float curl=Noise(float2(y*4.7-t*2.3,s))-.5;
                    float flicker=Noise(float2(p.x*3.2+s,y*6.9-t*3.9));
                    float baseWidth=.94*pow(1-y,.59)+.025;
                    float taper=baseWidth*(.63+.57*flicker);
                    float rim=1-abs(p.x+(y+.12)*curl*1.16)/max(.035,taper);
                    float heel=smoothstep(.015,.17,y+max(0,rim)*.056-flicker*.039);
                    float edge=smoothstep(.015,.24,rim)*heel*(1-smoothstep(.76,.995,y));
                    float inner=smoothstep(.38,.92,rim)*(1-smoothstep(.36,.80,y))*(.76+.24*flicker);
                    color=lerp(half3(.88,.11,.013),half3(1,.49,.044),smoothstep(.07,.72,rim));
                    color=lerp(color,half3(1,.87,.40),inner*.87);
                    alpha=edge*i.opacity;
                }
                else if(_FireMode<2.5)
                {
                    float s=i.seed*29;
                    float lobes=Noise(p*2.8+float2(s,19-s));
                    float ash=Noise(p*7.3+float2(s,13-s));
                    float oval=length(p*float2(1.12,1.04));
                    float shell=oval+(lobes-.52)*.32+(ash-.5)*.14;
                    alpha=(1-smoothstep(.44,.99,shell))*i.opacity*(.74+.26*ash);
                    float shade=saturate(.14-lobes*.27+ash*.33-p.y*.13-p.x*.11);
                    half3 coal=lerp(half3(.094,.083,.077),half3(.061,.068,.086),_VLNight*.75);
                    half3 ashLight=lerp(half3(.42,.392,.357),half3(.30,.337,.395),saturate(i.age+.38*_VLNight));
                    color=lerp(coal,ashLight,shade*1.62);
                    color+=half3(.18,.064,.014)*(1-smoothstep(0,.35,i.age))*(.5+.5*_VLNight);
                }
                else
                {
                    float spark=1-smoothstep(.18,1.0,length(p));
                    alpha=spark*i.opacity;
                    color=lerp(half3(1,.34,.045),half3(1,.88,.46),spark);
                }
                return half4(color*alpha,alpha);
            }
            ENDHLSL
        }
    }
}
