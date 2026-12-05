using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;
namespace VectorLogistics.Tests
{
    public sealed class LongSweepTests
    {
        private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
        private static readonly MethodInfo Sweep=typeof(PresentationTraffic).GetMethod("Sweep",Flags),Index=typeof(PresentationTraffic).GetMethod("IndexAgent",Flags),Solid=typeof(PresentationTraffic).GetMethod("SolidLocal",Flags);
        // The frozen complete .86 reference in the preceding fixture does not
        // contain either broad-phase optimization.
        private static readonly MethodInfo Original=typeof(EmptySweepEnvelopeTests).GetMethod("Original",BindingFlags.Static|BindingFlags.NonPublic);
        private static T Field<T>(PresentationTraffic t,string n)=>(T)typeof(PresentationTraffic).GetField(n,Flags).GetValue(t);
        private static PresentationTraffic.Agent Actor(PresentationTraffic t,long id,Bounds body,Vector2 p,float yaw,bool machine,float height)
        {
            var a=new PresentationTraffic.Agent{Id=id,Body=body,Position=p,Raw=p,Goal=p,Yaw=yaw,DesiredYaw=yaw,Machine=machine,Fresh=false};a.CurrentBox=a.At(p,yaw,height);
            Field<Dictionary<long,PresentationTraffic.Agent>>(t,"agents").Add(id,a);Field<List<PresentationTraffic.Agent>>(t,"ordered").Add(a);Index.Invoke(t,new object[]{a});return a;
        }
        [TestCase(false,false)][TestCase(false,true)][TestCase(true,false)][TestCase(true,true)]
        public void LongStraightSweepsKeepTheOriginalTerrainThinObstacleAndReservationResults(bool machine,bool dense)
        {
            var frame=new GameObject("Long sweep rotated local frame");frame.transform.SetPositionAndRotation(new Vector3(7,0,-3),Quaternion.Euler(0,37,0));int scene=0;float hole=0;int accepted=0,rejected=0;
            float Height(Vector3 p)=>Mathf.Sin(p.x*.011f)*.3f;
            bool Land(Vector2 p)=>scene%10!=4||Mathf.Abs(p.x-hole)>.00001f;
            bool MachineLand(Vector2 p)=>Land(p)&&(scene%10!=5||Mathf.Abs(p.x-hole)>.00001f);
            float Ground(Vector2 p)=>Height(frame.transform.TransformPoint(new Vector3(p.x,0,p.y)));
            var traffic=new PresentationTraffic(frame.transform,Height,Land,MachineLand){ContinuousActorReservations=dense};
            try
            {
                for(scene=0;scene<60;scene++)
                {
                    traffic.Begin();Field<Dictionary<long,PresentationTraffic.Agent>>(traffic,"agents").Clear();Field<List<PresentationTraffic.Agent>>(traffic,"ordered").Clear();Field<Dictionary<Vector2Int,List<PresentationTraffic.Agent>>>(traffic,"actorBins").Clear();Field<Dictionary<long,PresentationTraffic.Box>>(traffic,"roadEntries").Clear();
                    var from=new Vector2(32,64);var to=new Vector2(232+scene*.1f,64);float yaw=90;int count=Mathf.CeilToInt(Vector2.Distance(from,to)/.18f);hole=Vector2.Lerp(from,to,103.5f/count).x;
                    var body=machine?new Bounds(new Vector3(.0015000105f,1.6244249f,.8375f),new Vector3(1.0485f,1.824425f,2.4875f)*2):new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
                    var a=Actor(traffic,26,body,from,yaw,machine,Ground(from));bool dynamic=scene%3!=0;
                    var middle=Vector2.Lerp(from,to,.5f);var obstacle=new PresentationTraffic.Box{Center=middle,Half=new Vector2(.005f,2),Bottom=Ground(middle),Top=Ground(middle)+5};
                    if(scene%10==1)Solid.Invoke(traffic,new object[]{obstacle,100L,false});
                    if(scene%10==2){obstacle.Yaw=33;obstacle.Center.y+=1.2f;obstacle.Half=new Vector2(.01f,.8f);Solid.Invoke(traffic,new object[]{obstacle,100L,false});}
                    if(scene%10==3){obstacle.Bottom=Ground(middle)+body.max.y+.5f;obstacle.Top=obstacle.Bottom+.1f;Solid.Invoke(traffic,new object[]{obstacle,100L,false});}
                    if(scene%10==6)
                    {
                        var position=frame.transform.TransformPoint(new Vector3(middle.x,0,middle.y));traffic.MovingSolid(new Bounds(new Vector3(position.x,Ground(middle)+1,position.z),new Vector3(1,2,1)),999);
                    }
                    if(scene%10==7)traffic.RailCorridor(frame.transform.TransformPoint(new Vector3(middle.x,0,60)),frame.transform.TransformPoint(new Vector3(middle.x,0,68)),true);
                    if(scene%10==8)Actor(traffic,27,new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f)),middle,0,false,Ground(middle));
                    if(scene%10==9)Field<Dictionary<long,PresentationTraffic.Box>>(traffic,"roadEntries")[10000]=new PresentationTraffic.Box{Center=middle,Half=new Vector2(1,1),Bottom=-100,Top=300};
                    bool expected=(bool)Original.Invoke(null,new object[]{traffic,a,from,yaw,to,yaw,dynamic,(Func<Vector2,bool>)Land});bool actual=(bool)Sweep.Invoke(traffic,new object[]{a,from,yaw,to,yaw,dynamic});
                    Assert.That(actual,Is.EqualTo(expected),"Long curve changed at scene "+scene+", machine="+machine+", dense="+dense);if(actual)accepted++;else rejected++;
                }
                Assert.That(accepted,Is.GreaterThan(5));Assert.That(rejected,Is.GreaterThan(5));
            }
            finally{Object.DestroyImmediate(frame);}
        }
        [Test]
        public void AFreeTwoHundredMetreRoadSweepKeepsItsLandGridWithOneSpatialQuery()
        {
            var frame=new GameObject("Free long road");int landCalls=0;bool Land(Vector2 p){landCalls++;return true;}var traffic=new PresentationTraffic(frame.transform,_=>0,Land){ContinuousActorReservations=true};
            try
            {
                traffic.Begin();var from=new Vector2(32,64);var to=new Vector2(232,64);var a=Actor(traffic,26,new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f)),from,90,false,0);
                Assert.That((bool)Original.Invoke(null,new object[]{traffic,a,from,90f,to,90f,false,(Func<Vector2,bool>)Land}),Is.True);int originalLand=landCalls;landCalls=0;long before=Field<long>(traffic,"solidQuerySerial");
                Assert.That((bool)Sweep.Invoke(traffic,new object[]{a,from,90f,to,90f,false}),Is.True);Assert.That(landCalls,Is.EqualTo(originalLand),"Every original midpoint/end land check must remain");
                Assert.That(Field<long>(traffic,"solidQuerySerial")-before,Is.LessThanOrEqualTo(2),"A free200m straight should not repeat1112 spatial queries");
            }
            finally{Object.DestroyImmediate(frame);}
        }
    }
}
