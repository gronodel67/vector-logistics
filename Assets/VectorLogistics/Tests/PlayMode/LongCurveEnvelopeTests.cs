using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;
namespace VectorLogistics.Tests
{
    public sealed class LongCurveEnvelopeTests
    {
        private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
        private static readonly MethodInfo Clear=typeof(PresentationTraffic).GetMethod("Clear",Flags),Sweep=typeof(PresentationTraffic).GetMethod("Sweep",Flags),Index=typeof(PresentationTraffic).GetMethod("IndexAgent",Flags),Solid=typeof(PresentationTraffic).GetMethod("SolidLocal",Flags);
        // Frozen .86 full subsegment algorithm, including its original margins,
        // land grid and exit policy. Only the new broad phase is absent.
        private static bool Original(PresentationTraffic traffic,PresentationTraffic.Agent a,Vector2 from,float fromYaw,Vector2 to,float toYaw,bool dynamic,Func<Vector2,bool> land)
        {
            float angle=Mathf.DeltaAngle(fromYaw,toYaw);int count=Mathf.Max(1,Mathf.CeilToInt(Vector2.Distance(from,to)/.18f),Mathf.CeilToInt(Mathf.Abs(angle)/3));
            float radius=new Vector2(a.Body.extents.x,a.Body.extents.z).magnitude+new Vector2(a.Body.center.x,a.Body.center.z).magnitude;
            float arc=radius*Mathf.Abs(angle)*Mathf.Deg2Rad/(2*count);var halfTranslation=(to-from)/(2*count);
            for(int i=1;i<=count;i++)
            {
                float t=(i-.5f)/count;float yaw=fromYaw+angle*t;float radians=yaw*Mathf.Deg2Rad;var right=new Vector2(Mathf.Cos(radians),-Mathf.Sin(radians));var forward=new Vector2(-right.y,right.x);
                var swept=new Vector2(Mathf.Abs(Vector2.Dot(halfTranslation,right)),Mathf.Abs(Vector2.Dot(halfTranslation,forward)))+Vector2.one*arc;
                if(!(bool)Clear.Invoke(traffic,new object[]{a,Vector2.Lerp(from,to,t),yaw,dynamic,false,swept,true})||!land(Vector2.Lerp(from,to,i/(float)count)))return false;
            }
            return true;
        }
        private static T Field<T>(PresentationTraffic traffic,string name)=>(T)typeof(PresentationTraffic).GetField(name,Flags).GetValue(traffic);
        private static PresentationTraffic.Agent Actor(PresentationTraffic traffic,long id,Bounds body,Vector2 p,float yaw,bool machine,float height)
        {
            var a=new PresentationTraffic.Agent{Id=id,Body=body,Position=p,Raw=p,Goal=p,Yaw=yaw,DesiredYaw=yaw,Machine=machine,Fresh=false};a.CurrentBox=a.At(p,yaw,height);
            Field<Dictionary<long,PresentationTraffic.Agent>>(traffic,"agents").Add(id,a);Field<List<PresentationTraffic.Agent>>(traffic,"ordered").Add(a);Index.Invoke(traffic,new object[]{a});return a;
        }

        [TestCase(false,.0000152587890625f)][TestCase(true,.0000152587890625f)]
        [TestCase(false,.5f)][TestCase(true,.5f)]
        [TestCase(false,35f)][TestCase(true,35f)]
        public void ALongEmptyCurveUsesOneConservativeEnvelopeAndRetainsEveryLandSample(bool machine,float turn)
        {
            var frame=new GameObject("Long padded curve with a near-zero or real turn");int landCalls=0;
            bool Land(Vector2 p){landCalls++;return true;}
            var traffic=new PresentationTraffic(frame.transform,_=>0,Land){ContinuousActorReservations=true};
            try
            {
                traffic.Begin();traffic.Solid(new Bounds(new Vector3(300,2,300),new Vector3(1,4,1)),900);
                var from=new Vector2(32,32);var to=new Vector2(192,32);
                var body=machine?new Bounds(new Vector3(.0015000105f,1.6244249f,.8375f),new Vector3(1.0485f,1.824425f,2.4875f)*2):new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
                var a=Actor(traffic,26,body,from,90,machine,0);
                Assert.That(Original(traffic,a,from,90,to,90+turn,true,Land),Is.True);int originalSamples=landCalls;landCalls=0;
                long before=Field<long>(traffic,"solidQuerySerial");
                Assert.That((bool)Sweep.Invoke(traffic,new object[]{a,from,90f,to,90f+turn,true}),Is.True);
                long queries=Field<long>(traffic,"solidQuerySerial")-before;
                Assert.That(landCalls,Is.EqualTo(originalSamples),"Retain all original midpoint and endpoint land samples");
                Assert.That(queries,Is.LessThanOrEqualTo(2),"A proven empty long curve must not repeat hundreds of spatial body queries");
            }
            finally{Object.DestroyImmediate(frame);}
        }
        [TestCase(false,false)][TestCase(false,true)][TestCase(true,false)][TestCase(true,true)]
        public void LongCurvesMatchTheFrozenFullSweepWithThinObstaclesAndTerrain(bool machine,bool dense)
        {
            var frame=new GameObject("Frozen long-sweep comparison");int scene=0,accepted=0,rejected=0;var random=new System.Random(104739);
            float Next(float min,float max)=>min+(float)random.NextDouble()*(max-min);
            float Height(Vector3 p)=>Mathf.Sin(p.x*.17f)*.5f+Mathf.Cos(p.z*.13f)*.25f;
            Vector2 from=new Vector2(32,32),to=Vector2.zero;
            bool Land(Vector2 p)=>scene%11!=0||Mathf.Abs(p.x-(from.x+to.x)*.5f)>.04f||Mathf.Abs(p.y-32)>2;
            var traffic=new PresentationTraffic(frame.transform,Height,Land){ContinuousActorReservations=dense};
            try
            {
                for(scene=0;scene<48;scene++)
                {
                    traffic.Begin();Field<Dictionary<long,PresentationTraffic.Agent>>(traffic,"agents").Clear();Field<List<PresentationTraffic.Agent>>(traffic,"ordered").Clear();Field<Dictionary<Vector2Int,List<PresentationTraffic.Agent>>>(traffic,"actorBins").Clear();Field<Dictionary<long,PresentationTraffic.Box>>(traffic,"roadEntries").Clear();
                    to=new Vector2(Next(48,290),32+Next(-5,5));var middle=(from+to)*.5f;
                    float yaw=90+Next(-10,10),turn=scene%3==0?.0000152587890625f:Next(-80,80);
                    var body=new Bounds(new Vector3(Next(-.8f,.8f),1.5f,Next(-.8f,.8f)),new Vector3(Next(.8f,3),3,Next(2,5)));
                    var a=Actor(traffic,1,body,from,yaw,machine,Height(new Vector3(from.x,0,from.y)));
                    var obstacle=new PresentationTraffic.Box{Center=middle+new Vector2(Next(-2,2),Next(-2,2)),Half=new Vector2(scene%2==0?.006f:1.4f,Next(.006f,1.5f)),Yaw=Next(-180,180),Bottom=-1,Top=4.5f};
                    switch(scene%8)
                    {
                        case 1:obstacle.Center+=new Vector2(0,30);Solid.Invoke(traffic,new object[]{obstacle,900L,false});break;
                        case 2:obstacle.Bottom=12;obstacle.Top=13;Solid.Invoke(traffic,new object[]{obstacle,900L,false});break;
                        case 3:Solid.Invoke(traffic,new object[]{obstacle,900L,false});break;
                        case 4:traffic.MovingSolid(new Bounds(new Vector3(middle.x,1.5f,middle.y),new Vector3(.012f,3,3)),901);break;
                        case 5:Actor(traffic,2,new Bounds(new Vector3(0,1.1f,-.1f),new Vector3(1.98f,2.3f,3.5f)),middle,Next(-180,180),false,Height(new Vector3(middle.x,0,middle.y)));break;
                        case 6:obstacle.Bottom=-100;obstacle.Top=300;Field<Dictionary<long,PresentationTraffic.Box>>(traffic,"roadEntries")[902]=obstacle;break;
                        case 7:traffic.RailCorridor(new Vector3(middle.x,0,middle.y-4),new Vector3(middle.x,0,middle.y+4),false);break;
                    }
                    bool dynamic=scene%3!=0;
                    bool expected=Original(traffic,a,from,yaw,to,yaw+turn,dynamic,Land);
                    bool actual=(bool)Sweep.Invoke(traffic,new object[]{a,from,yaw,to,yaw+turn,dynamic});
                    Assert.That(actual,Is.EqualTo(expected),"Long sweep scene "+scene+", machine="+machine+", dense="+dense);
                    if(actual)accepted++;else rejected++;
                }
                Assert.That(accepted,Is.GreaterThan(5));Assert.That(rejected,Is.GreaterThan(5));
            }
            finally{Object.DestroyImmediate(frame);}
        }
    }
}
