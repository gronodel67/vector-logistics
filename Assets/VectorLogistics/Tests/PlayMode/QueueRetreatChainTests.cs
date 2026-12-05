using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;
namespace VectorLogistics.Tests
{
    public sealed class QueueRetreatChainTests
    {
        private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
        private static void Set(PresentationTraffic.Agent a,string n,object v)=>typeof(PresentationTraffic.Agent).GetField(n,Flags).SetValue(a,v);
        private static bool Flag(PresentationTraffic.Agent a,string n)=>(bool)typeof(PresentationTraffic.Agent).GetField(n,Flags).GetValue(a);
        private sealed class Scene:IDisposable
        {
            public readonly GameObject Frame=new GameObject("Tight reverse queue chain");
            public readonly PresentationTraffic Traffic;public readonly PresentationTraffic.Agent[] Actors;
            public readonly Vector2[] Returns;
            public Scene(bool dense,bool blocked=false)
            {
                Traffic=new PresentationTraffic(Frame.transform,_=>0,_=>true){ContinuousActorReservations=dense};Traffic.Begin();Traffic.Road(new Vector3(0,0,64),new Vector3(100,0,64));
                var starts=new[]{new Vector2(0,65.08f),new Vector2(3.7f,65.08f),new Vector2(7.3f,65.08f),new Vector2(10.9f,65.08f)};
                for(int i=0;i<starts.Length;i++)
                {
                    var root=new GameObject("Actual body "+i,typeof(VisualGeometry));root.transform.SetParent(Frame.transform,false);
                    root.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
                    Traffic.Bind(i+1,root,new Vector3(starts[i].x,0,starts[i].y),Quaternion.Euler(0,i==0?0:270,0),false,false,false,8,pinnedRoute:true);
                }
                Traffic.End(true);Actors=Traffic.Agents.OrderBy(a=>a.Id).ToArray();Returns=starts.ToArray();Returns[1]=new Vector2(3.6f,65.08f);
                for(int i=0;i<Actors.Length;i++)
                {
                    var a=Actors[i];a.Position=starts[i];a.Yaw=i==0?0:270;a.CurrentBox=a.At(a.Position,a.Yaw,0);a.Root.SetPositionAndRotation(new Vector3(a.Position.x,0,a.Position.y),Quaternion.Euler(0,a.Yaw,0));typeof(PresentationTraffic).GetMethod("IndexAgent",Flags).Invoke(Traffic,new object[]{a});Assert.That(Vector2.Distance(a.Position,starts[i]),Is.LessThan(.001f));a.Raw=a.Anchor=a.Planned=Returns[i];a.Goal=a.Position;a.DesiredYaw=270;a.Standing=i!=0;Set(a,"TerminalStop",true);
                }
                Actors[0].Waiting=10;Actors[0].DesignatedBay=true;Set(Actors[2],"AdmissionHold",true);
                var loan=Actors[1];Set(loan,"RoadYield",true);Set(loan,"ShortRoadYield",true);Set(loan,"YieldSpot",loan.Position);Set(loan,"YieldSpotYaw",270f);Set(loan,"YieldOrigin",loan.Position-Vector2.right*.5f);Set(loan,"YieldReturn",Returns[1]);Set(loan,"YieldReturnYaw",270f);Set(loan,"YieldBlocker",Actors[0].Id);Set(loan,"YieldBlockerOrigin",Actors[0].Position);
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
        public void ATightQueueLendsItsRearGapAndCompletesEveryOriginalPose(int speed)
        {
            using(var s=new Scene(true))
            {
                var paused=s.Actors.Select(a=>a.Position).ToArray();s.Traffic.Tick(1f/60,true,speed);Assert.That(s.Actors.Select(a=>a.Position).ToArray(),Is.EqualTo(paused));
                bool rearLoan=false,middleLoan=false;
                for(int step=0;step<10800;step++)
                {
                    var before=s.Actors.Select(a=>a.Position).ToArray();s.Traffic.Tick(1f/60,false,speed);middleLoan|=Flag(s.Actors[2],"ShortRoadYield");rearLoan|=Flag(s.Actors[3],"ShortRoadYield");
                    for(int i=0;i<s.Actors.Length;i++)
                    {
                        Assert.That(Vector2.Distance(before[i],s.Actors[i].Position),Is.LessThanOrEqualTo(8*speed/60f*2.2f+.001f));
                        for(int j=i+1;j<s.Actors.Length;j++)Assert.That(s.Actors[i].CurrentBox.Overlaps(s.Actors[j].CurrentBox,.08f),Is.False,"Actual bodies stay separate through every step");
                    }
                    if(s.Actors.Select((a,i)=>Vector2.Distance(a.Position,s.Returns[i])<.02f&&Mathf.Abs(Mathf.DeltaAngle(a.Yaw,270))<.1f&&!Flag(a,"RoadYield")).All(x=>x))break;
                }
                for(int i=0;i<s.Actors.Length;i++)
                {
                    var a=s.Actors[i];Assert.That(Vector2.Distance(a.Position,s.Returns[i]),Is.LessThan(.02f),"Original Raw goal "+a.Id);Assert.That(Mathf.Abs(Mathf.DeltaAngle(a.Yaw,270)),Is.LessThan(.1f),"Original final heading "+a.Id);Assert.That(a.Raw,Is.EqualTo(s.Returns[i]));Assert.That(Flag(a,"RoadYield"),Is.False);Assert.That(Flag(a,"ShortRoadYield"),Is.False);
                }
                Assert.That(Flag(s.Actors[2],"AdmissionHold"),Is.True,"The queue must retain its station admission state");Assert.That(s.Actors[0].DesignatedBay,Is.True);
                Assert.That(middleLoan&&rearLoan,Is.True,"Both following bodies must visibly lend and then return their own gaps");
            }
        }
        [TestCase(true,true,true)][TestCase(false,true,false)][TestCase(true,false,false)]
        public void ATemporaryStopDoesNotFinishAnActiveBorrowersPromise(bool dense,bool nested,bool retain)
        {
            using(var s=new Scene(dense))
            {
                var parent=s.Actors[1];var child=s.Actors[2];Set(parent,"ShortRoadYield",nested);child.Position+=Vector2.right*.5f;child.CurrentBox=child.At(child.Position,270,0);child.Goal=child.Position;
                typeof(PresentationTraffic).GetMethod("IndexAgent",Flags).Invoke(s.Traffic,new object[]{child});
                Set(child,"RoadYield",true);Set(child,"ShortRoadYield",true);Set(child,"YieldSpot",child.Position);Set(child,"YieldSpotYaw",270f);Set(child,"YieldOrigin",child.Position-Vector2.right*.5f);Set(child,"YieldReturn",s.Returns[2]);Set(child,"YieldReturnYaw",270f);Set(child,"YieldBlocker",parent.Id);Set(child,"YieldBlockerOrigin",parent.Position);
                // The rear remains clear while this local promise is inspected.
                s.Actors[3].Position+=Vector2.right;s.Actors[3].CurrentBox=s.Actors[3].At(s.Actors[3].Position,270,0);typeof(PresentationTraffic).GetMethod("IndexAgent",Flags).Invoke(s.Traffic,new object[]{s.Actors[3]});
                s.Actors[0].Moving=true;s.Traffic.Tick(1f/60,false,1);if(dense&&!nested)Assert.That(Flag(parent,"RoadYield"),Is.True,"The ordinary borrower remains at its temporary stop while traffic passes");Assert.That(Flag(child,"ShortRoadYield"),Is.EqualTo(retain));Assert.That(child.Raw,Is.EqualTo(s.Returns[2]));
            }
        }
        [Test]
        public void AReverseQueueCannotCreateACycleWithItsExistingBeneficiary()
        {
            using(var s=new Scene(true))
            {
                var root=s.Actors[1];var beneficiary=s.Actors[2];beneficiary.DesiredYaw=180;beneficiary.Waiting=2.1f;beneficiary.Search=new[]{1}.GetEnumerator();
                Set(root,"YieldBlocker",beneficiary.Id);Set(root,"YieldBlockerOrigin",beneficiary.Position);
                var goals=s.Actors.Select(a=>a.Goal).ToArray();var positions=s.Actors.Select(a=>a.Position).ToArray();s.Backoff();
                Assert.That(s.Actors.Select(a=>a.Goal).ToArray(),Is.EqualTo(goals));Assert.That(s.Actors.Select(a=>a.Position).ToArray(),Is.EqualTo(positions));
                Assert.That(Flag(beneficiary,"RoadYield"),Is.False,"The active beneficiary must not acquire a reciprocal promise");
            }
        }
        [TestCase(true,true)][TestCase(false,false)]
        public void ABlockedRearOrLegacyQueueDoesNotCommitTheChain(bool dense,bool blocked)
        {
            using(var s=new Scene(dense,blocked))
            {
                var goals=s.Actors.Select(a=>a.Goal).ToArray();var positions=s.Actors.Select(a=>a.Position).ToArray();s.Backoff();
                Assert.That(s.Actors.Select(a=>a.Goal).ToArray(),Is.EqualTo(goals));Assert.That(s.Actors.Select(a=>a.Position).ToArray(),Is.EqualTo(positions));Assert.That(Flag(s.Actors[2],"ShortRoadYield")||Flag(s.Actors[3],"ShortRoadYield"),Is.False);
            }
        }
    }
}
