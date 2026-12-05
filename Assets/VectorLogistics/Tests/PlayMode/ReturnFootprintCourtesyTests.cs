using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;
namespace VectorLogistics.Tests
{
    public sealed class ReturnFootprintCourtesyTests
    {
        private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
        private static void Set(PresentationTraffic.Agent a,string n,object v)=>typeof(PresentationTraffic.Agent).GetField(n,Flags).SetValue(a,v);
        private static bool Flag(PresentationTraffic.Agent a,string n)=>(bool)typeof(PresentationTraffic.Agent).GetField(n,Flags).GetValue(a);
        private sealed class Scene:IDisposable
        {
            public readonly GameObject Frame=new GameObject("Recorded return corner");
            public readonly PresentationTraffic Traffic;public readonly PresentationTraffic.Agent Truck,Worker;
            public readonly Vector2 Return=new Vector2(95.2000046f,62.92002f),WorkerRaw=new Vector2(95.99999f,64.00001f);
            public Scene(bool dense,bool blockedGoal=false,bool workerElsewhere=false)
            {
                Traffic=new PresentationTraffic(Frame.transform,_=>2,_=>true){ContinuousActorReservations=dense};Traffic.Begin();Traffic.Road(new Vector3(80,2,64),new Vector3(110,2,64));
                if(blockedGoal)Traffic.Solid(new Bounds(new Vector3(Return.x,3,Return.y),new Vector3(.3f,2,.3f)),600);
                var truck=new GameObject("Returning actual vehicle",typeof(VisualGeometry));truck.transform.SetParent(Frame.transform,false);truck.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
                var worker=new GameObject("Actual endpoint occupant",typeof(VisualGeometry));worker.transform.SetParent(Frame.transform,false);worker.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.01f,.07f),new Vector3(.84f,2.02f,1.02f));
                var start=new Vector2(90.772644f,58.92002f);var person=workerElsewhere?new Vector2(98.8f,60):new Vector2(97.23502f,61.5651245f);
                Traffic.Bind(1,truck,new Vector3(start.x,2,start.y),Quaternion.Euler(0,180,0),false,false,true,8,pinnedRoute:true);
                Traffic.Bind(2,worker,new Vector3(person.x,2,person.y),Quaternion.Euler(0,152.649323f,0),true,false,true,4,coherentWalk:true);Traffic.End(true);
                Truck=Traffic.Agents.Single(a=>a.Id==1);Worker=Traffic.Agents.Single(a=>a.Id==2);
                void Pose(PresentationTraffic.Agent a,Vector2 p,float yaw)
                {
                    a.Position=a.Goal=p;a.Yaw=a.DesiredYaw=yaw;a.Standing=true;a.CurrentBox=a.At(p,yaw,2);a.Root.SetPositionAndRotation(new Vector3(p.x,2,p.y),Quaternion.Euler(0,yaw,0));typeof(PresentationTraffic).GetMethod("IndexAgent",Flags).Invoke(Traffic,new object[]{a});
                }
                Pose(Truck,start,180);Pose(Worker,person,152.649323f);Truck.Raw=Truck.Anchor=Truck.Planned=Return;Worker.Raw=Worker.Anchor=Worker.Planned=WorkerRaw;
                Set(Truck,"RoadYield",true);Set(Truck,"YieldSpot",start);Set(Truck,"YieldSpotYaw",180f);Set(Truck,"YieldReturn",Return);Set(Truck,"YieldReturnYaw",89.99999f);Set(Truck,"YieldOrigin",Return);
                Assert.That(Truck.CurrentBox.Overlaps(Worker.CurrentBox,.08f),Is.False);
            }
            public bool ClearReturn(bool dynamic)=>(bool)typeof(PresentationTraffic).GetMethod("Clear",Flags).Invoke(Traffic,new object[]{Truck,Return,89.99999f,dynamic,false,Vector2.zero,false});
            public bool OldHeadingApproach()=>(bool)typeof(PresentationTraffic).GetMethod("Sweep",Flags).Invoke(Traffic,new object[]{Truck,Truck.Position,Truck.Yaw,Worker.Position,Truck.Yaw,false});
            public bool Request(){var goal=Truck.Goal;Truck.Goal=Return;Truck.Waiting=1;try{return(bool)typeof(PresentationTraffic).GetMethod("TryRequestPassage",Flags).Invoke(Traffic,new object[]{Truck,null});}finally{Truck.Goal=goal;}}
            public void Dispose()=>Object.DestroyImmediate(Frame);
        }
        [TestCase(1)][TestCase(2)][TestCase(4)]
        public void ARealFinalFootprintOccupantCanYieldOutsideTheOldApproachWidth(int speed)
        {
            using(var s=new Scene(true))
            {
                var direction=(s.Return-s.Truck.Position).normalized;var side=new Vector2(-direction.y,direction.x);
                Assert.That(Mathf.Abs(Vector2.Dot(s.Worker.Position-s.Truck.Position,side)),Is.GreaterThan(2.3f),"Recorded occupant lies outside the old centre-line filter");
                Assert.That(Vector2.Distance(s.Worker.Position,s.Truck.Position),Is.LessThan(8));
                Assert.That(s.ClearReturn(false),Is.True);Assert.That(s.ClearReturn(true),Is.False,"The final full body footprint is genuinely occupied");
                var paused=new[]{s.Truck.Position,s.Worker.Position};s.Traffic.Tick(1f/60,true,speed);Assert.That(new[]{s.Truck.Position,s.Worker.Position},Is.EqualTo(paused));
                Assert.That(s.Request(),Is.True,"Ask the actual endpoint occupant, using its complete swept sidestep");bool helped=false;
                for(int step=0;step<10800;step++)
                {
                    var before=new[]{s.Truck.Position,s.Worker.Position};s.Traffic.Tick(1f/60,false,speed);helped|=s.Worker.YieldTime>0;
                    Assert.That(Vector2.Distance(before[0],s.Truck.Position),Is.LessThanOrEqualTo(8*speed/60f*2.2f+.001f));Assert.That(Vector2.Distance(before[1],s.Worker.Position),Is.LessThanOrEqualTo(4*speed/60f*2.2f+.001f));
                    Assert.That(s.Truck.CurrentBox.Overlaps(s.Worker.CurrentBox,.08f),Is.False);
                    if(Vector2.Distance(s.Truck.Position,s.Return)<.025f&&Mathf.Abs(Mathf.DeltaAngle(s.Truck.Yaw,90))<.1f&&!Flag(s.Truck,"RoadYield")&&s.Worker.YieldTime<=0&&s.Worker.Search==null&&s.Worker.Path.Count==0&&Vector2.Distance(s.Worker.Position,s.Worker.Goal)<.1f)break;
                }
                Assert.That(Vector2.Distance(s.Truck.Position,s.Return),Is.LessThan(.025f));Assert.That(Mathf.Abs(Mathf.DeltaAngle(s.Truck.Yaw,90)),Is.LessThan(.1f));Assert.That(Flag(s.Truck,"RoadYield"),Is.False);Assert.That(helped,Is.True);
                Assert.That(s.Truck.Raw,Is.EqualTo(s.Return));Assert.That(s.Worker.Raw,Is.EqualTo(s.WorkerRaw));Assert.That(s.Worker.YieldTime,Is.Zero);Assert.That(s.Worker.GoalUnavailable,Is.False);Assert.That(Vector2.Distance(s.Worker.Position,s.Worker.Goal),Is.LessThan(.1f));Assert.That(Vector2.Distance(s.Worker.Position,s.WorkerRaw),Is.LessThanOrEqualTo(10));
            }
        }
        [Test]
        public void LegacyKeepsItsOriginalApproachEligibility()
        {
            using(var s=new Scene(false)){Assert.That(s.ClearReturn(false),Is.True);Assert.That(s.ClearReturn(true),Is.False);Assert.That(s.Request(),Is.False);Assert.That(s.Worker.YieldTime,Is.Zero);Assert.That(s.Worker.Raw,Is.EqualTo(s.WorkerRaw));}
        }
        [TestCase(true,false)][TestCase(false,true)]
        public void AnInvalidReturnOrANonOccupantDoesNotAcquireAPassage(bool blockedGoal,bool workerElsewhere)
        {
            using(var s=new Scene(true,blockedGoal,workerElsewhere))
            {
                Assert.That(s.ClearReturn(false),Is.EqualTo(!blockedGoal));var position=s.Worker.Position;var goal=s.Worker.Goal;Assert.That(s.Request(),Is.False);Assert.That(s.Worker.YieldTime,Is.Zero);Assert.That(s.Worker.Position,Is.EqualTo(position));Assert.That(s.Worker.Goal,Is.EqualTo(goal));Assert.That(s.Worker.Raw,Is.EqualTo(s.WorkerRaw));
            }
        }
    }
}
