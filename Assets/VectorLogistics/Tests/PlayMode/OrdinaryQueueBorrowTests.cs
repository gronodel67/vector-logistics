using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;
namespace VectorLogistics.Tests
{
    public sealed class OrdinaryQueueBorrowTests
    {
        private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
        private static void Set(PresentationTraffic.Agent a,string n,object v)=>typeof(PresentationTraffic.Agent).GetField(n,Flags).SetValue(a,v);
        private static bool Flag(PresentationTraffic.Agent a,string n)=>(bool)typeof(PresentationTraffic.Agent).GetField(n,Flags).GetValue(a);
        private sealed class Scene:IDisposable
        {
            public readonly GameObject Frame=new GameObject("Tight reverse queue chain");
            public readonly PresentationTraffic Traffic;public readonly PresentationTraffic.Agent[] Actors;
            public readonly Vector2[] Returns;
            public Scene(bool dense,bool blocked=false,float borrowed=4f)
            {
                Traffic=new PresentationTraffic(Frame.transform,_=>0,_=>true){ContinuousActorReservations=dense};Traffic.Begin();Traffic.Road(new Vector3(0,0,64),new Vector3(100,0,64));
                var starts=new[]{new Vector2(0,65.08f),new Vector2(3.7f,65.08f),new Vector2(7.3f,65.08f),new Vector2(10.9f,65.08f)};
                for(int i=0;i<starts.Length;i++)
                {
                    var root=new GameObject("Actual body "+i,typeof(VisualGeometry));root.transform.SetParent(Frame.transform,false);
                    root.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
                    Traffic.Bind(i+1,root,new Vector3(starts[i].x,0,starts[i].y),Quaternion.Euler(0,i==0?0:270,0),false,false,false,8,pinnedRoute:true);
                }
                Traffic.End(true);Actors=Traffic.Agents.OrderBy(a=>a.Id).ToArray();Returns=starts.ToArray();Returns[1]=new Vector2(3.6f,65.08f);Returns[2]=new Vector2(0,65.08f);
                for(int i=0;i<Actors.Length;i++)
                {
                    var a=Actors[i];a.Position=starts[i];a.Yaw=i==0?0:270;a.CurrentBox=a.At(a.Position,a.Yaw,0);a.Root.SetPositionAndRotation(new Vector3(a.Position.x,0,a.Position.y),Quaternion.Euler(0,a.Yaw,0));typeof(PresentationTraffic).GetMethod("IndexAgent",Flags).Invoke(Traffic,new object[]{a});Assert.That(Vector2.Distance(a.Position,starts[i]),Is.LessThan(.001f));a.Raw=a.Anchor=a.Planned=Returns[i];a.Goal=a.Position;a.DesiredYaw=270;a.Standing=i!=0;Set(a,"TerminalStop",true);
                }
                Actors[0].Waiting=10;Actors[0].DesignatedBay=true;Set(Actors[2],"AdmissionHold",true);
                var loan=Actors[1];Set(loan,"RoadYield",true);Set(loan,"ShortRoadYield",true);Set(loan,"YieldSpot",loan.Position);Set(loan,"YieldSpotYaw",270f);Set(loan,"YieldOrigin",loan.Position-Vector2.right*.5f);Set(loan,"YieldReturn",Returns[1]);Set(loan,"YieldReturnYaw",270f);Set(loan,"YieldBlocker",Actors[0].Id);Set(loan,"YieldBlockerOrigin",Actors[0].Position);
                var ordinary=Actors[2];Set(ordinary,"RoadYield",true);Set(ordinary,"ShortRoadYield",false);Set(ordinary,"YieldSpot",ordinary.Position);Set(ordinary,"YieldSpotYaw",270f);Set(ordinary,"YieldOrigin",ordinary.Position-Vector2.right*borrowed);Set(ordinary,"YieldReturn",Returns[2]);Set(ordinary,"YieldReturnYaw",270f);Set(ordinary,"YieldBlocker",Actors[0].Id);Set(ordinary,"YieldBlockerOrigin",Actors[0].Position);
                if(blocked)typeof(PresentationTraffic).GetMethod("SolidLocal",Flags).Invoke(Traffic,new object[]{new PresentationTraffic.Box{Center=new Vector2(13.3f,65.08f),Half=new Vector2(.1f,.5f),Bottom=0,Top=4},999L,false});
                for(int i=0;i<Actors.Length;i++)for(int j=i+1;j<Actors.Length;j++)Assert.That(Actors[i].CurrentBox.Overlaps(Actors[j].CurrentBox,.08f),Is.False,"Initial bodies must be disjoint");
                var sweep=typeof(PresentationTraffic).GetMethod("Sweep",Flags);
                Assert.That(sweep.Invoke(Traffic,new object[]{Actors[0],Actors[0].Position,0f,Actors[0].Position,270f,false}),Is.EqualTo(true),"The stationary turn has no terrain/static obstruction");
                Assert.That(sweep.Invoke(Traffic,new object[]{Actors[0],Actors[0].Position,0f,Actors[0].Position,270f,true}),Is.EqualTo(false),"The first body really obstructs the full turn");
            }
            public void Backoff()=>typeof(PresentationTraffic).GetMethod("BackoffBlockedRoad",Flags).Invoke(Traffic,new object[]{1f});
            public void Dispose()=>Object.DestroyImmediate(Frame);
        }
        [TestCase(1)][TestCase(2)][TestCase(4)]
        public void AnOrdinaryRetreatCanLendItsRearGapThenCompleteOriginalPoses(int speed)
        {
            using(var s=new Scene(true))
            {
                var before=s.Actors.Select(a=>a.Position).ToArray();s.Backoff();
                Assert.That(s.Actors.Select(a=>a.Position).ToArray(),Is.EqualTo(before),"Planning never moves a body");
                Assert.That(Flag(s.Actors[2],"ShortRoadYield"),Is.True,"An ordinary settled retreat must not terminate a physically feasible chain");
                Assert.That((Vector2)typeof(PresentationTraffic.Agent).GetField("YieldReturn",Flags).GetValue(s.Actors[2]),Is.EqualTo(s.Returns[2]));
                Assert.That((float)typeof(PresentationTraffic.Agent).GetField("YieldReturnYaw",Flags).GetValue(s.Actors[2]),Is.EqualTo(270));
                Assert.That((long)typeof(PresentationTraffic.Agent).GetField("YieldBlocker",Flags).GetValue(s.Actors[2]),Is.EqualTo(s.Actors[1].Id),"The new loan belongs to its actual preceding body");
                var paused=s.Actors.Select(a=>a.Position).ToArray();s.Traffic.Tick(1f/60,true,speed);Assert.That(s.Actors.Select(a=>a.Position).ToArray(),Is.EqualTo(paused));
                bool headPoseReached=false,frontPoseReached=false;
                for(int frame=0;frame<1200;frame++)
                {
                    var positions=s.Actors.Select(a=>a.Position).ToArray();s.Traffic.Tick(1f/60,false,speed);
                    for(int i=0;i<s.Actors.Length;i++)
                    {
                        Assert.That(Vector2.Distance(positions[i],s.Actors[i].Position),Is.LessThanOrEqualTo(8*speed/60f*2.2f+.001f));
                        for(int j=i+1;j<s.Actors.Length;j++)Assert.That(s.Actors[i].CurrentBox.Overlaps(s.Actors[j].CurrentBox,.08f),Is.False);
                    }
                    if(!headPoseReached&&Vector2.Distance(s.Actors[0].Position,s.Returns[0])<.02f&&Mathf.Abs(Mathf.DeltaAngle(s.Actors[0].Yaw,270))<.1f)
                    {
                        headPoseReached=true;s.Returns[0]=new Vector2(0,75);
                        s.Traffic.UpdatePinnedGoal(s.Actors[0].Id,new Vector3(0,0,75),Quaternion.identity,8,false);
                    }
                    if(!frontPoseReached&&Vector2.Distance(s.Actors[1].Position,s.Returns[1])<.02f&&Mathf.Abs(Mathf.DeltaAngle(s.Actors[1].Yaw,270))<.1f&&!Flag(s.Actors[1],"RoadYield"))
                    {
                        frontPoseReached=true;s.Returns[1]=new Vector2(3.6f,75);
                        s.Traffic.UpdatePinnedGoal(s.Actors[1].Id,new Vector3(3.6f,0,75),Quaternion.identity,8,false);
                    }
                    if(headPoseReached&&frontPoseReached&&s.Actors.Select((a,i)=>Vector2.Distance(a.Position,s.Returns[i])<.02f&&Mathf.Abs(Mathf.DeltaAngle(a.Yaw,i<2?0:270))<.1f&&!Flag(a,"RoadYield")).All(x=>x))break;
                }
                Assert.That(headPoseReached&&frontPoseReached,Is.True,"Reach both original poses before advancing their next queued legs");
                for(int i=0;i<s.Actors.Length;i++)
                {
                    var a=s.Actors[i];Assert.That(Vector2.Distance(a.Position,s.Returns[i]),Is.LessThan(.02f),"Original Raw goal "+a.Id);Assert.That(Mathf.Abs(Mathf.DeltaAngle(a.Yaw,i<2?0:270)),Is.LessThan(.1f));Assert.That(a.Raw,Is.EqualTo(s.Returns[i]));Assert.That(Flag(a,"RoadYield"),Is.False);Assert.That(Flag(a,"ShortRoadYield"),Is.False);
                }
                Assert.That(Flag(s.Actors[2],"AdmissionHold"),Is.True);Assert.That(s.Actors[0].DesignatedBay,Is.True);
            }
        }
        [TestCase(false,false,4f)][TestCase(true,true,4f)][TestCase(true,false,8f)]
        public void LegacyStaticRearAndBoundedBorrowRemainUnchanged(bool dense,bool blocked,float borrowed)
        {
            using(var s=new Scene(dense,blocked,borrowed))
            {
                var positions=s.Actors.Select(a=>a.Position).ToArray();var goals=s.Actors.Select(a=>a.Goal).ToArray();var root=s.Actors[1];
                bool accepted=(bool)typeof(PresentationTraffic).GetMethod("TryQueueRetreat",Flags).Invoke(s.Traffic,new object[]{root,root.Position+Vector2.right*.5f});
                Assert.That(accepted,Is.False);
                Assert.That(s.Actors.Select(a=>a.Position).ToArray(),Is.EqualTo(positions));Assert.That(s.Actors.Select(a=>a.Goal).ToArray(),Is.EqualTo(goals));Assert.That(Flag(s.Actors[2],"ShortRoadYield"),Is.False);
            }
        }
        [Test]
        public void PromotingAnOrdinaryBorrowerCannotCreateAReciprocalPromise()
        {
            using(var s=new Scene(true))
            {
                var root=s.Actors[1];Set(root,"YieldBlocker",s.Actors[2].Id);Set(root,"YieldBlockerOrigin",s.Actors[2].Position);
                var positions=s.Actors.Select(a=>a.Position).ToArray();var goals=s.Actors.Select(a=>a.Goal).ToArray();
                bool accepted=(bool)typeof(PresentationTraffic).GetMethod("TryQueueRetreat",Flags).Invoke(s.Traffic,new object[]{root,root.Position+Vector2.right*.5f});
                Assert.That(accepted,Is.False);Assert.That(s.Actors.Select(a=>a.Position).ToArray(),Is.EqualTo(positions));Assert.That(s.Actors.Select(a=>a.Goal).ToArray(),Is.EqualTo(goals));Assert.That(Flag(s.Actors[2],"ShortRoadYield"),Is.False);
            }
        }
    }
}
