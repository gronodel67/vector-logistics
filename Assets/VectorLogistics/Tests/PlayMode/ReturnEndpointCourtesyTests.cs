using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;
namespace VectorLogistics.Tests
{
    public sealed class ReturnEndpointCourtesyTests
    {
        private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
        private static void Set(PresentationTraffic.Agent a,string n,object v)=>typeof(PresentationTraffic.Agent).GetField(n,Flags).SetValue(a,v);
        private static bool Flag(PresentationTraffic.Agent a,string n)=>(bool)typeof(PresentationTraffic.Agent).GetField(n,Flags).GetValue(a);
        private sealed class Scene:IDisposable
        {
            public readonly GameObject Frame=new GameObject("Recorded return corner");
            public readonly PresentationTraffic Traffic;public readonly PresentationTraffic.Agent Truck,Worker;
            public readonly Vector2 Return=new Vector2(71.2000046f,78.92002f),WorkerRaw=new Vector2(71.99999f,80.00001f);
            public readonly PresentationTraffic.Box Plot=new PresentationTraffic.Box{Center=new Vector2(76,72),Half=Vector2.one*5.85f,Bottom=2,Top=22,Owner=59,Reservation=true};
            public Scene(bool dense,bool blockedGoal=false,bool workerElsewhere=false)
            {
                Traffic=new PresentationTraffic(Frame.transform,_=>2,_=>true){ContinuousActorReservations=dense};Traffic.Begin();Traffic.Road(new Vector3(55,2,80),new Vector3(85,2,80));
                Traffic.Solid(new Bounds(new Vector3(76,12,72),new Vector3(11.7f,20,11.7f)),59,true);
                if(blockedGoal)Traffic.Solid(new Bounds(new Vector3(Return.x,3,Return.y),new Vector3(.3f,2,.3f)),600);
                var truck=new GameObject("Returning actual vehicle",typeof(VisualGeometry));truck.transform.SetParent(Frame.transform,false);truck.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
                var worker=new GameObject("Actual endpoint occupant",typeof(VisualGeometry));worker.transform.SetParent(Frame.transform,false);worker.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.01f,.07f),new Vector3(.84f,2.02f,1.02f));
                var start=new Vector2(62.25444f,74.92701f);var person=new Vector2(68.81241f,workerElsewhere?75.2651749f:77.2651749f);
                Traffic.Bind(1,truck,new Vector3(start.x,2,start.y),Quaternion.Euler(0,45,0),false,false,true,8,pinnedRoute:true);
                Traffic.Bind(2,worker,new Vector3(person.x,2,person.y),Quaternion.Euler(0,79.05811f,0),true,false,true,4,coherentWalk:true);Traffic.End(true);
                Truck=Traffic.Agents.Single(a=>a.Id==1);Worker=Traffic.Agents.Single(a=>a.Id==2);
                void Pose(PresentationTraffic.Agent a,Vector2 p,float yaw)
                {
                    a.Position=a.Goal=p;a.Yaw=a.DesiredYaw=yaw;a.Standing=true;a.CurrentBox=a.At(p,yaw,2);a.Root.SetPositionAndRotation(new Vector3(p.x,2,p.y),Quaternion.Euler(0,yaw,0));typeof(PresentationTraffic).GetMethod("IndexAgent",Flags).Invoke(Traffic,new object[]{a});
                }
                Pose(Truck,start,45);Pose(Worker,person,79.05811f);Truck.Raw=Truck.Anchor=Truck.Planned=Return;Worker.Raw=Worker.Anchor=Worker.Planned=WorkerRaw;
                Set(Truck,"RoadYield",true);Set(Truck,"YieldSpot",start);Set(Truck,"YieldSpotYaw",45f);Set(Truck,"YieldReturn",Return);Set(Truck,"YieldReturnYaw",89.99999f);Set(Truck,"YieldOrigin",new Vector2(66.24745f,78.92002f));
                Assert.That(Truck.CurrentBox.Overlaps(Worker.CurrentBox,.08f),Is.False);Assert.That(Truck.CurrentBox.Overlaps(Plot,.05f),Is.False);Assert.That(Worker.CurrentBox.Overlaps(Plot,.05f),Is.False);
            }
            public bool ClearReturn(bool dynamic)=>(bool)typeof(PresentationTraffic).GetMethod("Clear",Flags).Invoke(Traffic,new object[]{Truck,Return,89.99999f,dynamic,false,Vector2.zero,false});
            public bool OldHeadingApproach()=>(bool)typeof(PresentationTraffic).GetMethod("Sweep",Flags).Invoke(Traffic,new object[]{Truck,Truck.Position,Truck.Yaw,Worker.Position,Truck.Yaw,false});
            public bool Request(){Truck.Goal=Return;Truck.Waiting=1;return(bool)typeof(PresentationTraffic).GetMethod("TryRequestPassage",Flags).Invoke(Traffic,new object[]{Truck,null});}
            public void Dispose()=>Object.DestroyImmediate(Frame);
        }
        [TestCase(true,true)][TestCase(false,false)]
        public void ARealOccupantCanClearAValidReturnPoseBeyondABuildingCorner(bool dense,bool recover)
        {
            using(var s=new Scene(dense))
            {
                Assert.That(s.ClearReturn(false),Is.True,"The exact recorded final return heading is statically valid");Assert.That(s.ClearReturn(true),Is.False,"The person genuinely occupies the final vehicle footprint");Assert.That(s.OldHeadingApproach(),Is.False,"The old fixed-heading segment crosses the building corner");
                var paused=new[]{s.Truck.Position,s.Worker.Position};s.Traffic.Tick(1f/60,true,4);Assert.That(new[]{s.Truck.Position,s.Worker.Position},Is.EqualTo(paused));Assert.That(s.Worker.YieldTime,Is.Zero);
                if(!recover){s.Traffic.Tick(1f/60,false,1);Assert.That(s.Worker.YieldTime,Is.Zero);Assert.That(s.Worker.Position,Is.EqualTo(paused[1]));Assert.That(Flag(s.Truck,"RoadYield"),Is.True);return;}
                bool helped=false;
                for(int step=0;step<10800;step++)
                {
                    var before=new[]{s.Truck.Position,s.Worker.Position};s.Traffic.Tick(1f/60,false,1);helped|=s.Worker.YieldTime>0;
                    Assert.That(Vector2.Distance(before[0],s.Truck.Position),Is.LessThanOrEqualTo(8/60f*2.2f+.001f));Assert.That(Vector2.Distance(before[1],s.Worker.Position),Is.LessThanOrEqualTo(4/60f*2.2f+.001f));
                    Assert.That(s.Truck.CurrentBox.Overlaps(s.Worker.CurrentBox,.08f),Is.False);Assert.That(s.Truck.CurrentBox.Overlaps(s.Plot,.05f),Is.False);Assert.That(s.Worker.CurrentBox.Overlaps(s.Plot,.05f),Is.False);
                    if(Vector2.Distance(s.Truck.Position,s.Return)<.025f&&Mathf.Abs(Mathf.DeltaAngle(s.Truck.Yaw,90))<.1f&&!Flag(s.Truck,"RoadYield")&&s.Worker.YieldTime<=0&&s.Worker.Search==null&&s.Worker.Path.Count==0&&Vector2.Distance(s.Worker.Position,s.Worker.Goal)<.1f)break;
                }
                Assert.That(Vector2.Distance(s.Truck.Position,s.Return),Is.LessThan(.025f),"Original exact vehicle return goal");Assert.That(Mathf.Abs(Mathf.DeltaAngle(s.Truck.Yaw,90)),Is.LessThan(.1f));Assert.That(Flag(s.Truck,"RoadYield"),Is.False);Assert.That(helped,Is.True);
                Assert.That(s.Truck.Raw,Is.EqualTo(s.Return));Assert.That(s.Worker.Raw,Is.EqualTo(s.WorkerRaw));Assert.That(s.Worker.YieldTime,Is.Zero);Assert.That(s.Worker.GoalUnavailable,Is.False);Assert.That(Vector2.Distance(s.Worker.Position,s.Worker.Goal),Is.LessThan(.1f));Assert.That(Vector2.Distance(s.Worker.Position,s.WorkerRaw),Is.LessThanOrEqualTo(10));
            }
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
