using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace VectorLogistics.Runtime
{
    public enum WeatherKind { Clear,Rain,Snow,Storm }

    public readonly struct WeatherFrame
    {
        public readonly WeatherKind Kind;
        public readonly float Strength,Flash;
        public readonly long Strike;
        public WeatherFrame(WeatherKind kind,float strength,long strike=0,float flash=0)
        {Kind=kind;Strength=strength;Strike=strike;Flash=flash;}
        public float Rain=>Kind==WeatherKind.Rain||Kind==WeatherKind.Storm?Strength:0;
        public float Snow=>Kind==WeatherKind.Snow?Strength:0;
        public float Storm=>Kind==WeatherKind.Storm?Strength:0;
    }

    public static class WeatherTimeline
    {
        private const int FrontUnits=720, FirstFront=100, TicksPerUnit=4, StrikeTicks=7;

        internal static float Noise(uint seed,uint index)
        {
            unchecked
            {
                uint h=seed+index*0x9e3779b9u;
                h=(h^(h>>16))*0x7feb352du;
                h=(h^(h>>15))*0x846ca68bu;
                return ((h^(h>>16))&0xffffffu)/16777216f;
            }
        }

        public static WeatherFrame At(uint seed,double tick)
        {
            if(tick<FirstFront*TicksPerUnit)return default;
            double time=tick/TicksPerUnit-FirstFront;
            long front=(long)(time/FrontUnits);
            float local=(float)(time-front*FrontUnits);
            var kind=(WeatherKind)(1+((seed%3+(uint)(front%3))%3));
            float onset=28+Noise(seed,(uint)front)*38;
            float strength=Mathf.SmoothStep(0,1,(local-onset)/124)*
                (1-Mathf.SmoothStep(0,1,(local-548)/132));
            if(strength<=0)return default;
            long strike=0;
            if(kind==WeatherKind.Storm)
            {
                float first=244+Noise(seed,(uint)front+432)*32;
                float second=483+Noise(seed,(uint)front+864)*33;
                if(local>=first&&local<first+StrikeTicks/(float)TicksPerUnit)strike=front*2+1;
                else if(local>=second&&local<second+StrikeTicks/(float)TicksPerUnit)strike=front*2+2;
            }
            return new WeatherFrame(kind,strength,strike);
        }
    }

    public sealed class WorldWeather : MonoBehaviour
    {
        public const int LowParticles=360,MediumParticles=1080;
        private const float RainVolumeHeight=54, RainFallSpeed=21, MaximumRainStep=.05f;
        private static readonly int ModeId=Shader.PropertyToID("_WeatherMode");
        private static readonly int VolumeId=Shader.PropertyToID("_WeatherVolume");
        private static readonly int MotionId=Shader.PropertyToID("_WeatherMotion");
        private static readonly int TintId=Shader.PropertyToID("_WeatherTint");
        private Material material;
        private Mesh particles;
        private MeshRenderer renderer;
        private LineRenderer bolt,branch;
        private readonly Vector3[] boltPoints=new Vector3[9],branchPoints=new Vector3[4];
        private MaterialPropertyBlock block;
        private long lastStrike,placedStrike;
        private float pulse,rainFallDistance;
        private int particleCount;
        public WeatherFrame Current {get;private set;}
        public int VisibleParticles=>renderer!=null&&renderer.enabled?particleCount:0;
        public bool BoltVisible=>bolt!=null&&bolt.enabled;
        public bool Detailed {get;private set;}
#if UNITY_EDITOR || VL_INTERNAL_BUILD
        public WeatherFrame? DiagnosticFrame;
        public int? DiagnosticMotion;
#endif

        private void Awake(){block=new MaterialPropertyBlock();}

        public void Initialize(Material sharedMaterial) {material=sharedMaterial;}

        public void ResetWeather()
        {
            lastStrike=placedStrike=0;
            pulse=0;
            rainFallDistance=0;
            Current=default;
            SetParticles(false);
            SetBolt(false);
        }

        public WeatherFrame Present(uint seed,double tick,WorldView world,CameraController camera,
            bool enabled,bool medium,int motion)
        {
            Detailed=medium;
            if(!enabled||world==null){ResetWeather();return Current;}
            var frame=WeatherTimeline.At(seed,tick);
#if UNITY_EDITOR || VL_INTERNAL_BUILD
            if(DiagnosticFrame.HasValue)frame=DiagnosticFrame.Value;
#endif
            if(frame.Kind==WeatherKind.Clear){ResetWeather();return Current;}

            Vector3 focus=camera.Target;
            focus.y=world.GroundHeight(focus)-.3f;
            if(frame.Strike!=0&&frame.Strike!=lastStrike&&motion==0)
            {
                lastStrike=frame.Strike;
                pulse=.24f;
                if(medium){PlaceBolt(seed,lastStrike,world,camera,focus);placedStrike=lastStrike;}
            }
            if(motion>0)pulse=0;
            float flash=pulse/.24f;
            pulse=Mathf.Max(0,pulse-Time.unscaledDeltaTime);
            Current=new WeatherFrame(frame.Kind,frame.Strength,frame.Strike,flash);
            SetBolt(medium&&flash>0&&placedStrike==lastStrike,flash);
            if(motion==2){SetParticles(false);return Current;}

            EnsureParticles();
            int count=medium?MediumParticles:LowParticles;
            if(motion==1)count/=2;
            if(count!=particleCount)
            {
                var section=new SubMeshDescriptor(0,count*6){bounds=particles.bounds,vertexCount=count*4};
                particles.SetSubMesh(0,section,MeshUpdateFlags.DontRecalculateBounds);
                particleCount=count;
            }
            renderer.transform.position=focus;
            float width=Mathf.Clamp(camera.Distance*1.7f,32,350);
            bool snow=frame.Kind==WeatherKind.Snow;
            float height=snow?Mathf.Clamp(camera.Distance*.54f,18,80):RainVolumeHeight;
            if(!snow)
                rainFallDistance=Mathf.Repeat(rainFallDistance+Mathf.Min(Time.unscaledDeltaTime,MaximumRainStep)*
                    RainFallSpeed*(motion==1?.6f:1),RainVolumeHeight);
            block.Clear();
            block.SetFloat(ModeId,snow?1:0);
            block.SetVector(VolumeId,new Vector4(width,height,frame.Strength,medium?1:0));
            block.SetVector(MotionId,new Vector4(Time.unscaledTime,motion==1?.6f:1,frame.Kind==WeatherKind.Storm?1:0,rainFallDistance));
            renderer.SetPropertyBlock(block);
            SetParticles(true);
            return Current;
        }

        private void EnsureParticles()
        {
            if(renderer!=null)return;
            var obj=new GameObject("Weather volume",typeof(MeshFilter),typeof(MeshRenderer));
            obj.transform.SetParent(transform,false);
            renderer=obj.GetComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            renderer.lightProbeUsage=LightProbeUsage.Off;
            var points=new Vector3[MediumParticles*4];
            var uv=new Vector2[points.Length];
            var indices=new int[MediumParticles*6];
            for(uint i=0;i<MediumParticles;i++)
            {
                int v=(int)i*4,t=(int)i*6;
                var p=new Vector3(WeatherTimeline.Noise(37,i*3),WeatherTimeline.Noise(37,i*3+1),WeatherTimeline.Noise(37,i*3+2));
                points[v]=points[v+1]=points[v+2]=points[v+3]=p;
                uv[v]=Vector2.zero;uv[v+1]=Vector2.right;uv[v+2]=Vector2.one;uv[v+3]=Vector2.up;
                indices[t]=v;indices[t+1]=v+1;indices[t+2]=v+2;indices[t+3]=v;indices[t+4]=v+2;indices[t+5]=v+3;
            }
            particles=new Mesh{name="Weather volume quads",vertices=points,uv=uv};
            particles.SetTriangles(indices,0,false);
            particles.bounds=new Bounds(Vector3.zero,new Vector3(372,184,372));
            obj.GetComponent<MeshFilter>().sharedMesh=particles;
        }

        private LineRenderer Line(string name,int count,float width)
        {
            var line=new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(transform,false);
            line.sharedMaterial=material;
            line.positionCount=count;
            line.startWidth=width;
            line.endWidth=width*.32f;
            line.shadowCastingMode=ShadowCastingMode.Off;
            line.receiveShadows=false;
            line.lightProbeUsage=LightProbeUsage.Off;
            return line;
        }

        private void PlaceBolt(uint seed,long strike,WorldView world,CameraController camera,Vector3 focus)
        {
            if(bolt==null)
            {
                bolt=Line("Distant lightning",boltPoints.Length,.59f);
                branch=Line("Lightning branch",branchPoints.Length,.26f);
            }
            var forward=camera.transform.forward;
            forward.y=0;
            forward.Normalize();
            var right=camera.transform.right;
            float distance=Mathf.Clamp(camera.Distance,25,135);
            uint id=(uint)strike*13;
            float side=WeatherTimeline.Noise(seed,id)>.5f?1:-1;
            var foot=focus+forward*(distance*.31f)+right*(side*distance*.37f);
            foot.y=world.GroundHeight(foot)+1;
            float height=distance*.38f;
            for(int i=0;i<boltPoints.Length;i++)
            {
                float u=i/(float)(boltPoints.Length-1);
                float jitter=(WeatherTimeline.Noise(seed,id+(uint)i+1)-.5f)*distance*.15f;
                boltPoints[i]=foot+Vector3.up*(height*(1-u))+right*(jitter+side*distance*.16f*(1-u));
            }
            for(int i=0;i<branchPoints.Length;i++)
            {
                float u=i/(float)(branchPoints.Length-1);
                branchPoints[i]=boltPoints[3]+right*(side*distance*.15f*u)+Vector3.down*(height*.26f*u);
            }
            bolt.SetPositions(boltPoints);
            branch.SetPositions(branchPoints);
        }

        private void SetParticles(bool visible){if(renderer!=null)renderer.enabled=visible;}
        private void SetBolt(bool visible,float strength=0)
        {
            if(bolt==null)return;
            bolt.enabled=branch.enabled=visible;
            if(!visible)return;
            block.Clear();
            block.SetFloat(ModeId,2);
            block.SetColor(TintId,new Color(.64f,.78f,.95f,strength*.82f));
            bolt.SetPropertyBlock(block);
            branch.SetPropertyBlock(block);
        }
        private void OnDestroy(){if(particles!=null)Destroy(particles);}
    }
}
