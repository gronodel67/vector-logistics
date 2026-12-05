using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class BatchedCourtesyTests
    {
        private sealed class BusyPlanner:IEnumerator
        {public object Current=>null;public bool MoveNext()=>true;public void Reset(){}}
        private sealed class Fixture
        {
            public readonly GameObject Frame=new GameObject("Bounded pedestrian courtesy");
            public readonly PresentationTraffic Traffic;
            public PresentationTraffic.Agent Requester,Helper;
            public int LandQueries;
            public Fixture(bool corridor)
            {
                Traffic=new PresentationTraffic(Frame.transform,_=>0,_=>{LandQueries++;return true;}){ContinuousActorReservations=true};
                Traffic.Begin();
                if(corridor)foreach(float z in new[]{18.5f,21.5f})Traffic.Solid(new Bounds(new Vector3(22,2,z),new Vector3(26,4,.2f)),900);
                for(int i=0;i<2;i++)
                {
                    var root=new GameObject("Worker "+i,typeof(VisualGeometry));root.transform.SetParent(Frame.transform,false);
                    root.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.01f,.07f),new Vector3(.84f,2.02f,1.02f));
                    Traffic.Bind(i+1,root,new Vector3(i==0?20.44f:22,0,20),Quaternion.Euler(0,90,0),true,false,i==1,1.4f,coherentWalk:true,trackWalking:i==0);
                }
                Traffic.End(true);Requester=Traffic.Agents.First();Helper=Traffic.Agents.Last();
                Assert.That(Requester.CurrentBox.Overlaps(Helper.CurrentBox,.08f),Is.False,"The close queue starts with distinct physical envelopes");
                Assert.That(Traffic.StaticFree(Requester)&&Traffic.StaticFree(Helper),Is.True);
                Traffic.UpdatePinnedGoal(1,new Vector3(26,0,20),Quaternion.Euler(0,90,0),1.4f,false);
                Requester.Waiting=2;Requester.Search=new BusyPlanner();Requester.Replan=1;LandQueries=0;
            }
        }

        [Test]
        public void AnImpossibleCourtesyDoesNotRepeatItsWholeSearchInOneFrame()
        {
            var f=new Fixture(true);
            try
            {
                for(int step=0;step<4;step++)
                {
                    f.LandQueries=0;f.Requester.Replan=1;f.Traffic.Tick(1f/60,false,1);
                    Assert.That(f.LandQueries,Is.LessThan(512),"A blocked side search must share work across frames instead of scanning both complete rings synchronously");
                    Assert.That(f.Helper.YieldTime,Is.Zero,"A free endpoint beyond a corridor wall is not a reachable yield");
                    Assert.That(f.Requester.CurrentBox.Overlaps(f.Helper.CurrentBox,.08f),Is.False);
                }
                var positions=f.Traffic.Agents.Select(a=>a.Position).ToArray();f.LandQueries=0;f.Traffic.Tick(10,true,4);
                Assert.That(f.LandQueries,Is.Zero);Assert.That(f.Traffic.Agents.Select(a=>a.Position).ToArray(),Is.EqualTo(positions));
            }
            finally{Object.DestroyImmediate(f.Frame);}
        }

        [Test]
        public void ARemovedHelperCannotReceiveALateCourtesyGoal()
        {
            var f=new Fixture(true);
            try
            {
                f.Traffic.Tick(1f/60,false,1);Assert.That(f.Helper.YieldTime,Is.Zero);var oldGoal=f.Helper.Goal;
                var root=f.Requester.Root.gameObject;var raw=f.Requester.Raw;
                f.Traffic.Begin();f.Traffic.Bind(1,root,new Vector3(raw.x,0,raw.y),Quaternion.Euler(0,90,0),true,false,false,1.4f,coherentWalk:true,trackWalking:true);f.Traffic.End(false);
                Object.DestroyImmediate(f.Helper.Root.gameObject);
                f.Traffic.UpdatePinnedGoal(1,new Vector3(f.Requester.Position.x,0,f.Requester.Position.y),Quaternion.Euler(0,90,0),1.4f,false);
                for(int step=0;step<60;step++)f.Traffic.Tick(1f/60,false,1);
                Assert.That(f.Helper.YieldTime,Is.Zero);Assert.That(f.Helper.Goal,Is.EqualTo(oldGoal));Assert.That(f.Traffic.Agents.Count(),Is.EqualTo(1));
            }
            finally{Object.DestroyImmediate(f.Frame);}
        }

        [Test]
        public void AQueuedCourtesyReachesBothOriginalGoalsAndReturnsTheHelper()
        {
            var f=new Fixture(false);
            try
            {
                bool yielded=false;
                for(int step=0;step<2400;step++)
                {
                    var previous=f.Traffic.Agents.Select(a=>a.Position).ToArray();f.Traffic.Tick(1f/60,false,1);
                    yielded|=f.Helper.YieldTime>0;
                    for(int i=0;i<2;i++)Assert.That(Vector2.Distance(previous[i],f.Traffic.Agents.ElementAt(i).Position),Is.LessThan(.2f));
                    Assert.That(f.Requester.CurrentBox.Overlaps(f.Helper.CurrentBox,.08f),Is.False);
                    if(yielded&&f.Helper.YieldTime<=0&&f.Traffic.Agents.All(a=>Vector2.Distance(a.Position,a.Raw)<.1f))break;
                }
                Assert.That(yielded,Is.True);Assert.That(f.Helper.YieldTime,Is.Zero);
                Assert.That(f.Requester.Raw,Is.EqualTo(new Vector2(26,20)));Assert.That(f.Helper.Raw,Is.EqualTo(new Vector2(22,20)));
                foreach(var a in f.Traffic.Agents)Assert.That(Vector2.Distance(a.Position,a.Raw),Is.LessThan(.1f));
            }
            finally{Object.DestroyImmediate(f.Frame);}
        }
    }
}
