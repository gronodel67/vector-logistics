using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class WalkingQueueTests
    {
        [UnityTest]
        public IEnumerator AdjacentFrozenPathSamplesReleaseTheirPendingSearch()
        {
            var frame=new GameObject("Frozen adjacent walking samples");
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var roots=new[]{new GameObject("Worker 1485",typeof(VisualGeometry)),new GameObject("Worker 1501",typeof(VisualGeometry))};
            var positions=new[]{new Vector3(1.5868f,0,125.4108f),new Vector3(-.001f,0,125.6159f)};
            var targets=new[]{new Vector3(0,0,125.3658f),new Vector3(0,0,125.561f)};
            try
            {
                traffic.Begin();
                for(int i=0;i<2;i++)
                {
                    roots[i].transform.SetParent(frame.transform,false);roots[i].GetComponent<VisualGeometry>().Body=new Bounds(Vector3.up,new Vector3(1.0333f,2,1.0333f));
                    traffic.Bind(i==0?1485:1501,roots[i],positions[i],Quaternion.Euler(0,-91.62228f,0),true,false,false,4,coherentWalk:true,trackWalking:true);
                }
                traffic.End(true);
                for(int i=0;i<2;i++)traffic.UpdatePinnedGoal(i==0?1485:1501,targets[i],Quaternion.Euler(0,261.77972f,0),4,false);
                var actor=traffic.Agents.First();
                typeof(PresentationTraffic).GetMethod("Plan",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(traffic,new object[]{actor,true});
                for(int step=0;step<3600;step++)
                {
                    var before=roots.Select(r=>r.transform.position).ToArray();traffic.Tick(1f/60,false,1);var actors=traffic.Agents.ToArray();
                    for(int i=0;i<2;i++)Assert.That(Vector3.Distance(before[i],roots[i].transform.position),Is.LessThan(.3f));
                    Assert.That(actors[0].CurrentBox.Overlaps(actors[1].CurrentBox),Is.False);
                    if(step%60==0)yield return null;
                    if(step>120&&actors.All(a=>(a.Position-a.Goal).sqrMagnitude<.04f))break;
                }
                Assert.That(Vector2.Distance(actor.Position,actor.Goal),Is.LessThan(.2f),"A frozen path sample beside a completed neighbour needs a reachable waiting pose");
                Assert.That(actor.Raw,Is.EqualTo(new Vector2(0,125.3658f)));
                Assert.That(Vector2.Distance(actor.Position,actor.Raw),Is.LessThan(6));
            }
            finally{Object.Destroy(frame);}
        }
        [UnityTest]
        public IEnumerator OccupiedSampleInANarrowCorridorFormsAReachableWaitingPose()
        {
            var frame=new GameObject("Frozen adjacent walking samples");
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var roots=new[]{new GameObject("Worker 1485",typeof(VisualGeometry)),new GameObject("Worker 1501",typeof(VisualGeometry))};
            var positions=new[]{new Vector3(1.5868f,0,125.4108f),new Vector3(-.001f,0,125.6159f)};
            var targets=new[]{new Vector3(0,0,125.3658f),new Vector3(0,0,125.561f)};
            try
            {
                traffic.Begin();
                traffic.Solid(new Bounds(new Vector3(0,1,123.5f),new Vector3(40,2,2)),900);
                traffic.Solid(new Bounds(new Vector3(0,1,127.5f),new Vector3(40,2,2)),901);
                for(int i=0;i<2;i++)
                {
                    roots[i].transform.SetParent(frame.transform,false);roots[i].GetComponent<VisualGeometry>().Body=new Bounds(Vector3.up,new Vector3(1.0333f,2,1.0333f));
                    traffic.Bind(i==0?1485:1501,roots[i],positions[i],Quaternion.Euler(0,-91.62228f,0),true,false,false,4,coherentWalk:true,trackWalking:true);
                }
                traffic.End(true);
                for(int i=0;i<2;i++)traffic.UpdatePinnedGoal(i==0?1485:1501,targets[i],Quaternion.Euler(0,261.77972f,0),4,false);
                var actor=traffic.Agents.First();
                typeof(PresentationTraffic).GetMethod("Plan",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(traffic,new object[]{actor,true});
                for(int step=0;step<3600;step++)
                {
                    var before=roots.Select(r=>r.transform.position).ToArray();traffic.Tick(1f/60,false,1);var actors=traffic.Agents.ToArray();
                    for(int i=0;i<2;i++)Assert.That(Vector3.Distance(before[i],roots[i].transform.position),Is.LessThan(.3f));
                    Assert.That(actors[0].CurrentBox.Overlaps(actors[1].CurrentBox),Is.False);
                    if(step%60==0)yield return null;
                    if(step>120&&actors.All(a=>(a.Position-a.Goal).sqrMagnitude<.04f))break;
                }
                Assert.That(Vector2.Distance(actor.Position,actor.Goal),Is.LessThan(.2f),"A frozen path sample beside a completed neighbour needs a reachable waiting pose");
                Assert.That(actor.Raw,Is.EqualTo(new Vector2(0,125.3658f)));
                Assert.That(Vector2.Distance(actor.Position,actor.Raw),Is.LessThan(6));
            }
            finally{Object.Destroy(frame);}
        }
        [UnityTest]
        public IEnumerator CoincidentPathSamplesFormSeparatePhysicalWaitingPositions()
        {
            var frame=new GameObject("Occupied walking samples");
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var roots=Enumerable.Range(0,6).Select(i=>new GameObject("Walker "+i,typeof(VisualGeometry))).ToArray();
            var targets=Enumerable.Range(0,6).Select(i=>new Vector3(40,0,20+i*.2f)).ToArray();
            try
            {
                traffic.Begin();
                for(int i=0;i<roots.Length;i++)
                {
                    roots[i].transform.SetParent(frame.transform,false);roots[i].GetComponent<VisualGeometry>().Body=new Bounds(Vector3.up,new Vector3(1.0333f,2,1.0333f));
                    traffic.Bind(i+1,roots[i],i==0?targets[0]:new Vector3(20,0,20+i*3.5f),Quaternion.Euler(0,90,0),true,false,false,4,coherentWalk:true,trackWalking:true);
                }
                traffic.End(true);
                for(int i=0;i<roots.Length;i++)traffic.UpdatePinnedGoal(i+1,targets[i],Quaternion.Euler(0,90,0),4,false);
                for(int step=0;step<3600;step++)
                {
                    var before=roots.Select(r=>r.transform.position).ToArray();traffic.Tick(1f/60,false,1);var actors=traffic.Agents.ToArray();
                    for(int i=0;i<actors.Length;i++)
                    {
                        Assert.That(Vector3.Distance(before[i],roots[i].transform.position),Is.LessThan(.3f));
                        for(int k=i+1;k<actors.Length;k++)Assert.That(actors[i].CurrentBox.Overlaps(actors[k].CurrentBox),Is.False);
                    }
                    if(step%60==0)yield return null;
                    if(step>600&&actors.All(a=>(a.Position-a.Goal).sqrMagnitude<.04f&&!a.GoalUnavailable&&a.YieldTime<=0))break;
                }
                foreach(var a in traffic.Agents)
                {
                    Assert.That(Vector2.Distance(a.Position,a.Goal),Is.LessThan(.2f),"A stopped neighbour must not make a shared path sample unreachable");
                    Assert.That(a.GoalUnavailable,Is.False);Assert.That(Vector2.Distance(a.Position,a.Raw),Is.LessThan(6));
                    Assert.That(a.Raw,Is.EqualTo(new Vector2(targets[a.Id-1].x,targets[a.Id-1].z)));
                }
            }
            finally{Object.Destroy(frame);}
        }
    }
}
