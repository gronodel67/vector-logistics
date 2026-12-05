using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class SettledWalkerYieldTests
    {
        [UnityTest]
        public IEnumerator AVisuallyArrivedWalkerCanYieldBeforeTheNextCoreSnapshotAndReturn()
        {
            var world=new GameObject("Frozen walking snapshot");
            var traffic=new PresentationTraffic(world.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var roots=new[]{new GameObject("Approaching walker",typeof(VisualGeometry)),new GameObject("Arrived walker",typeof(VisualGeometry))};
            try
            {
                traffic.Begin();
                for(int i=0;i<2;i++)
                {
                    roots[i].transform.SetParent(world.transform,false);
                    roots[i].GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,.9f,0),new Vector3(1.04f,1.8f,.96f));
                    // Both Core motion paths are still active in this snapshot.
                    traffic.Bind(i+1,roots[i],new Vector3(i==0?20:24,0,20),Quaternion.Euler(0,90,0),true,false,false,1.4f,coherentWalk:true,trackWalking:true);
                }
                traffic.End(true);
                var walker=traffic.Agents.Single(a=>a.Id==1);var arrived=traffic.Agents.Single(a=>a.Id==2);
                walker.Raw=walker.Goal=walker.Anchor=new Vector2(28,20);walker.Waiting=2;
                var raw=arrived.Raw;
                Assert.That(arrived.Standing,Is.False,"Core is frozen during an active walking path");
                Assert.That((arrived.Position-arrived.Goal).sqrMagnitude,Is.LessThan(.01f));
                traffic.Tick(1f/60,false,1);
                Assert.That((arrived.Goal-raw).sqrMagnitude,Is.GreaterThan(2.25f),"A body already at its visual target must make room even before Core marks it standing");
                Assert.That(arrived.Raw,Is.EqualTo(raw));
                Assert.That(walker.CurrentBox.Overlaps(arrived.CurrentBox),Is.False);
                for(int step=0;step<1800;step++)
                {
                    var before=roots.Select(o=>o.transform.position).ToArray();
                    traffic.Tick(1f/60,false,1);
                    Assert.That(walker.CurrentBox.Overlaps(arrived.CurrentBox),Is.False);
                    for(int i=0;i<2;i++)Assert.That(Vector3.Distance(before[i],roots[i].transform.position),Is.LessThan(.08f));
                    if(step%60==0)yield return null;
                }
                Assert.That(Vector2.Distance(walker.Position,walker.Raw),Is.LessThan(.1f));
                Assert.That(Vector2.Distance(arrived.Position,raw),Is.LessThan(.1f));
                Assert.That(arrived.Raw,Is.EqualTo(raw));
                Assert.That(arrived.Standing,Is.False,"Presentation must preserve the Core standing flag");
            }
            finally{Object.Destroy(world);}
        }
    }
}
