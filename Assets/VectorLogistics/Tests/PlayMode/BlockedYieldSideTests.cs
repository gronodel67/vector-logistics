using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class BlockedYieldSideTests
    {
        [Test]
        public void AnOffPathPersonKeepsItsGoalWhileARequesterIsBlockedByAMachine()
        {
            var world=new GameObject("Unrelated standing person");
            var traffic=new PresentationTraffic(world.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var starts=new[]{new Vector3(20,0,20),new Vector3(22,0,22),new Vector3(21.6f,0,20)};
            try
            {
                traffic.Begin();
                for(int i=0;i<3;i++)
                {
                    var root=new GameObject("Body "+(i+1),typeof(VisualGeometry));root.transform.SetParent(world.transform,false);
                    root.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,.9f,0),new Vector3(1.04f,1.8f,.96f));
                    traffic.Bind(i+1,root,starts[i],Quaternion.identity,i<2,i==2,i>0,1.4f,coherentWalk:i<2,compactQueue:i==1,trackWalking:i==0);
                }
                traffic.End(true);var requester=traffic.Agents.Single(a=>a.Id==1);var bystander=traffic.Agents.Single(a=>a.Id==2);
                Assert.That(Vector2.Distance(bystander.Position,new Vector2(22,22)),Is.LessThan(.01f));
                var goal=bystander.Goal;requester.Raw=requester.Goal=requester.Anchor=new Vector2(28,20);requester.Waiting=2;
                traffic.Tick(1f/60,false,1);
                Assert.That(bystander.Goal,Is.EqualTo(goal),"The person is clear of the swept walking corridor; moving them cannot clear the parked machine");
            }
            finally{Object.DestroyImmediate(world);}
        }

        [UnityTest]
        public IEnumerator PedestrianChoosesTheClearSideOfAParkedBodyAndBothPeopleReachTheirGoals()
        {
            var world=new GameObject("Courteous doorway");
            var traffic=new PresentationTraffic(world.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var roots=Enumerable.Range(1,3).Select(i=>new GameObject("Body "+i,typeof(VisualGeometry))).ToArray();
            var starts=new[]{new Vector3(20,0,20),new Vector3(20,0,24),new Vector3(18,0,24)};
            try
            {
                traffic.Begin();
                traffic.Solid(new Bounds(new Vector3(18,1,6.5f),new Vector3(2,2,33)),900);
                traffic.Solid(new Bounds(new Vector3(22,1,6.5f),new Vector3(2,2,33)),901);
                for(int i=0;i<3;i++)
                {
                    roots[i].transform.SetParent(world.transform,false);
                    roots[i].GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,.9f,0),new Vector3(1.04f,1.8f,.96f));
                    traffic.Bind(i+1,roots[i],starts[i],Quaternion.identity,i<2,i==2,i>0,1.4f,coherentWalk:i<2,trackWalking:i==0);
                }
                traffic.End(true);var people=traffic.Agents.ToArray();
                for(int i=0;i<3;i++)Assert.That(Vector3.Distance(roots[i].transform.position,starts[i]),Is.LessThan(.01f),"Exact initial placement");
                var requester=people.Single(a=>a.Id==1);var helper=people.Single(a=>a.Id==2);var parked=people.Single(a=>a.Id==3);
                requester.Raw=requester.Goal=requester.Anchor=new Vector2(20,28);requester.Waiting=2;
                var raw=helper.Raw;
                traffic.Tick(1f/60,false,1);
                Assert.That(helper.At(new Vector2(18,24),0,0).Overlaps(parked.CurrentBox,.08f),Is.True,"The original straight west approach crosses the parked body");
                var walls=new[]{new PresentationTraffic.Box{Center=new Vector2(18,6.5f),Half=new Vector2(1,16.5f),Bottom=0,Top=2},
                    new PresentationTraffic.Box{Center=new Vector2(22,6.5f),Half=new Vector2(1,16.5f),Bottom=0,Top=2}};
                for(int sample=0;sample<=400;sample++)
                {
                    var box=helper.At(Vector2.Lerp(new Vector2(20,24),helper.Goal,sample/400f),0,0);
                    Assert.That(box.Overlaps(parked.CurrentBox,.08f),Is.False,"Every selected approach keeps the parked body clear");
                    foreach(var wall in walls)Assert.That(box.Overlaps(wall,.05f),Is.False,"The selected approach keeps both walls clear");
                }
                Assert.That(helper.Raw,Is.EqualTo(raw));
                for(int step=0;step<2400;step++)
                {
                    var before=roots.Select(o=>o.transform.position).ToArray();
                    traffic.Tick(1f/60,false,1);
                    for(int i=0;i<people.Length;i++)
                    {
                        Assert.That(Vector3.Distance(before[i],roots[i].transform.position),Is.LessThan(.08f));
                        for(int j=i+1;j<people.Length;j++)Assert.That(people[i].CurrentBox.Overlaps(people[j].CurrentBox),Is.False);
                    }
                    if(step%60==0)yield return null;
                }
                Assert.That(Vector2.Distance(requester.Position,requester.Raw),Is.LessThan(.1f));
                Assert.That(Vector2.Distance(helper.Position,raw),Is.LessThan(.1f));
                Assert.That(parked.Position,Is.EqualTo(new Vector2(18,24)));
            }
            finally{Object.Destroy(world);}
        }
        [UnityTest]
        public IEnumerator APedestrianFindsAReachableYieldWhenTheNearestFreeEndpointIsBehindAWall()
        {
            var world=new GameObject("Reachable shoulder beside a wall");
            var traffic=new PresentationTraffic(world.transform,_=>0,p=>p.y>=19.5f){ContinuousActorReservations=true};
            var roots=new[]{new GameObject("Approaching person",typeof(VisualGeometry)),new GameObject("Yielding person",typeof(VisualGeometry))};
            var starts=new[]{new Vector3(18,0,20),new Vector3(24,0,20)};
            var wall=new PresentationTraffic.Box{Center=new Vector2(24,22),Half=new Vector2(2,.15f),Bottom=0,Top=2};
            try
            {
                traffic.Begin();traffic.Solid(new Bounds(new Vector3(24,1,22),new Vector3(4,2,.3f)),900);
                for(int i=0;i<2;i++)
                {
                    roots[i].transform.SetParent(world.transform,false);
                    roots[i].GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,.9f,0),new Vector3(.5f,1.8f,.5f));
                    traffic.Bind(i+1,roots[i],starts[i],Quaternion.identity,true,false,i==1,1.4f,coherentWalk:true,trackWalking:i==0);
                }
                traffic.End(true);var people=traffic.Agents.ToArray();var requester=people.Single(a=>a.Id==1);var helper=people.Single(a=>a.Id==2);
                for(int i=0;i<2;i++)Assert.That(Vector3.Distance(roots[i].transform.position,starts[i]),Is.LessThan(.001f));
                requester.Raw=requester.Goal=requester.Anchor=new Vector2(30,20);requester.Waiting=2;var raw=helper.Raw;
                traffic.Tick(1f/60,false,1);
                Assert.That(Vector2.Distance(helper.Goal,raw),Is.GreaterThan(1.5f),"An unreachable first endpoint must not prevent choosing another clear approach");
                Assert.That(helper.Raw,Is.EqualTo(raw));
                for(int step=0;step<3600;step++)
                {
                    var before=people.Select(a=>a.Position).ToArray();traffic.Tick(1f/60,false,1);
                    for(int i=0;i<2;i++)
                    {
                        Assert.That(Vector2.Distance(before[i],people[i].Position),Is.LessThan(.08f));
                        Assert.That(people[i].CurrentBox.Overlaps(wall,.05f),Is.False);
                    }
                    Assert.That(people[0].CurrentBox.Overlaps(people[1].CurrentBox,.08f),Is.False);
                    if(step%60==0)yield return null;
                    if(people.All(a=>Vector2.Distance(a.Position,a.Raw)<.1f&&a.YieldTime<=0))break;
                }
                Assert.That(Vector2.Distance(requester.Position,requester.Raw),Is.LessThan(.1f));
                Assert.That(Vector2.Distance(helper.Position,raw),Is.LessThan(.1f));Assert.That(helper.YieldTime,Is.Zero);
            }
            finally{Object.Destroy(world);}
        }
    }
}
