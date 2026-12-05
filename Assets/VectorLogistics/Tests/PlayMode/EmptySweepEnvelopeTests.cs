using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;

namespace VectorLogistics.Tests
{
    public sealed class EmptySweepEnvelopeTests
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
        [TestCase(false,false)][TestCase(false,true)][TestCase(true,false)][TestCase(true,true)]
        public void PaddedCurvesMatchTheOriginalWithActorsEntriesRailsHeightAndMovingSolids(bool machine,bool dense)
        {
            var frame=new GameObject("Original padded-curve comparison");var random=new System.Random(873821);int scene=0,accepted=0,rejected=0;
            float Next(float min,float max)=>min+(float)random.NextDouble()*(max-min);
            float Height(Vector3 p)=>Mathf.Sin(p.x*.31f)*.4f+Mathf.Cos(p.z*.23f)*.2f;
            bool Land(Vector2 p)=>scene%7!=0||p.x<64.1f||p.x>64.4f||p.y<63||p.y>67;
            var traffic=new PresentationTraffic(frame.transform,Height,Land){ContinuousActorReservations=dense};
            try
            {
                for(scene=0;scene<500;scene++)
                {
                    traffic.Begin();Field<Dictionary<long,PresentationTraffic.Agent>>(traffic,"agents").Clear();Field<List<PresentationTraffic.Agent>>(traffic,"ordered").Clear();Field<Dictionary<Vector2Int,List<PresentationTraffic.Agent>>>(traffic,"actorBins").Clear();Field<Dictionary<long,PresentationTraffic.Box>>(traffic,"roadEntries").Clear();
                    for(int i=0;i<6;i++)
                    {
                        var box=new PresentationTraffic.Box{Center=new Vector2(Next(55,73),Next(55,73)),Half=new Vector2(Next(.01f,2.5f),Next(.01f,2.5f)),Yaw=i%2==0?0:Next(-180,180),Bottom=Next(-1,4)};box.Top=box.Bottom+Next(.02f,5);
                        Solid.Invoke(traffic,new object[]{box,100L+i,i%3==0});
                    }
                    if(scene%3==0)traffic.MovingSolid(new Bounds(new Vector3(Next(60,68),Next(0,5),Next(60,68)),new Vector3(Next(.01f,3),Next(.01f,4),Next(.01f,3))),999);
                    if(scene%5==0)traffic.RailCorridor(new Vector3(Next(60,68),0,58),new Vector3(Next(60,68),0,70),scene%10==0);
                    if(scene%4==0)Field<Dictionary<long,PresentationTraffic.Box>>(traffic,"roadEntries")[10000]=new PresentationTraffic.Box{Center=new Vector2(Next(60,68),Next(60,68)),Half=new Vector2(Next(.1f,2),Next(.1f,2)),Yaw=Next(-180,180),Bottom=-100,Top=300};
                    var from=new Vector2(64,64);float fromYaw=Next(-180,180);var body=new Bounds(new Vector3(Next(-1,1),Next(.4f,2),Next(-1,1)),new Vector3(Next(.4f,3),Next(.5f,4),Next(.5f,5)));
                    var a=Actor(traffic,1,body,from,fromYaw,machine,Height(new Vector3(from.x,0,from.y)));
                    for(int i=0;i<3;i++){var at=new Vector2(Next(58,70),Next(58,70));Actor(traffic,2+i,new Bounds(new Vector3(0,1.1f,-.1f),new Vector3(1.98f,2.3f,3.5f)),at,Next(-180,180),false,Height(new Vector3(at.x,0,at.y)));}
                    var to=from+new Vector2(Next(-3,3),Next(-3,3));float toYaw=fromYaw+Next(-90,90);bool dynamic=scene%2==0;
                    bool original=Original(traffic,a,from,fromYaw,to,toYaw,dynamic,Land);bool current=(bool)Sweep.Invoke(traffic,new object[]{a,from,fromYaw,to,toYaw,dynamic});
                    Assert.That(current,Is.EqualTo(original),"Full original padded curve differs at scene "+scene+", machine="+machine+", dense="+dense);if(current)accepted++;else rejected++;
                }
                Assert.That(accepted,Is.GreaterThan(20));Assert.That(rejected,Is.GreaterThan(20));
            }
            finally{Object.DestroyImmediate(frame);}
        }
        [Test]
        public void AWhollyFreeMachineTurnRetainsTheOriginalResultWithoutThirtySpatialQueries()
        {
            var frame=new GameObject("Clear machine curve");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            try
            {
                traffic.Begin();traffic.Solid(new Bounds(new Vector3(100,2,100),new Vector3(1,4,1)),100);
                var from=new Vector2(32,32);var to=new Vector2(33,33);var a=Actor(traffic,26,new Bounds(new Vector3(.0015000105f,1.6244249f,.8375f),new Vector3(1.0485f,1.824425f,2.4875f)*2),from,0,true,0);
                Assert.That(Original(traffic,a,from,0,to,90,false,_=>true),Is.True);
                long before=Field<long>(traffic,"solidQuerySerial");Assert.That((bool)Sweep.Invoke(traffic,new object[]{a,from,0f,to,90f,false}),Is.True);long queries=Field<long>(traffic,"solidQuerySerial")-before;
                Assert.That(queries,Is.LessThanOrEqualTo(2),"A wholly clear padded curve should use one conservative spatial broad phase, while retaining all original land samples");
            }
            finally{Object.DestroyImmediate(frame);}
        }

        [Test]
        public void ExpandedMapRoadAndMovingSolidQueriesMatchUnindexedChecks()
        {
            var frame=new GameObject("Road and moving solid index comparison");
            var unindexed=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var indexed=new PresentationTraffic(frame.transform,_=>0,_=>true,mapSize:256){ContinuousActorReservations=true};
            var random=new System.Random(20261125);
            float Next(float min,float max)=>min+(float)random.NextDouble()*(max-min);
            try
            {
                for(int scene=0;scene<200;scene++)
                {
                    unindexed.Begin();indexed.Begin();
                    for(int i=0;i<4;i++)
                    {
                        var from=new Vector3(Next(51,77),0,Next(51,77));
                        var to=from+new Vector3(Next(-8,8),0,Next(-8,8));
                        var moving=new Bounds(new Vector3(Next(51,77),1,Next(51,77)),new Vector3(Next(.2f,3),2,Next(.2f,5)));
                        unindexed.Road(from,to);indexed.Road(from,to);
                        unindexed.MovingSolid(moving,100+i);indexed.MovingSolid(moving,100+i);
                    }
                    var vehicle=new PresentationTraffic.Agent{Id=1,Body=new Bounds(Vector3.up,new Vector3(1.98f,2,3.5f))};
                    for(int sample=0;sample<20;sample++)
                    {
                        vehicle.Position=new Vector2(Next(49,79),Next(49,79));vehicle.Yaw=Next(-180,180);
                        foreach(bool roadSpace in new[]{false,true})
                        {
                            var pose=new object[]{vehicle,vehicle.Position,vehicle.Yaw,false,roadSpace,Vector2.zero,false};
                            Assert.That(Clear.Invoke(indexed,pose),Is.EqualTo(Clear.Invoke(unindexed,pose)),
                                "Scene "+scene+", sample "+sample+", road clearance "+roadSpace);
                        }
                    }
                }
            }
            finally{Object.DestroyImmediate(frame);}
        }

        [Test]
        public void DepartureCanIdentifyTheParkedCabBetweenTwoClearPoses()
        {
            var frame=new GameObject("Full yard reversing leg");
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true,mapSize:256)
                {ContinuousActorReservations=true,AllowTerminalRoadYield=true};
            try
            {
                var body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
                var departure=Actor(traffic,44,body,new Vector2(9.5f,36),180,false,0);
                var parked=Actor(traffic,56,body,new Vector2(9.5f,40),180,false,0);
                departure.PinnedRoute=parked.PinnedRoute=true;
                parked.DesignatedBay=true;
                departure.Goal=departure.Raw=new Vector2(9.5f,43.8f);departure.Waiting=8;
                traffic.UpdatePinnedGoal(56,new Vector3(9.5f,0,40),Quaternion.Euler(0,180,0),1,true,finalRoadStop:true);
                Assert.That(departure.CurrentBox.Overlaps(parked.CurrentBox,.1f),Is.False);
                Assert.That(departure.At(departure.Goal,180,0).Overlaps(parked.CurrentBox,.1f),Is.False);
                Assert.That(traffic.DepartureBlockedByParkedTruck(44,56),Is.True);
                departure.Goal=new Vector2(9.5f,30);
                Assert.That(traffic.DepartureBlockedByParkedTruck(44,56),Is.False);
            }
            finally{Object.DestroyImmediate(frame);}
        }
    }
}
