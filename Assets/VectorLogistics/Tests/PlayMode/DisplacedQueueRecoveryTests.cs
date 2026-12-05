using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;

namespace VectorLogistics.Tests
{
    public sealed class DisplacedQueueRecoveryTests
    {
        private static IEnumerator BusyPlanner(){while(true)yield return null;}
        [TestCase(true,true,true)]
        [TestCase(false,true,false)]
        [TestCase(true,false,false)]
        public void APreviouslyDisplacedQueueKeepsItsRecoveryOutsideTheOriginalRoadRadius(bool prior,bool dense,bool recover)
        {
            var frame=new GameObject("Queue 5.08m from its road");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=dense};
            var roots=new[]{new GameObject("Displaced queue",typeof(VisualGeometry)),new GameObject("Occupied destination",typeof(VisualGeometry))};
            try
            {
                traffic.Begin();traffic.Road(new Vector3(0,0,64),new Vector3(100,0,64));
                var starts=new[]{new Vector3(56,0,69.0799942f),new Vector3(52.35998f,0,65.0799942f)};
                for(int i=0;i<2;i++)
                {roots[i].transform.SetParent(frame.transform,false);roots[i].GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));traffic.Bind(i==0?201:200,roots[i],starts[i],Quaternion.Euler(0,i==0?0:90,0),false,false,i==1,8,designatedBay:i==1,pinnedRoute:true);}
                traffic.End(true);var queue=traffic.Agents.Single(a=>a.Id==201);var blocker=traffic.Agents.Single(a=>a.Id==200);
                for(int i=0;i<2;i++)Assert.That(Vector3.Distance(roots[i].transform.position,starts[i]),Is.LessThan(.001f),"The recovery fixture must preserve its exact starting bodies");
                Assert.That(queue.CurrentBox.Overlaps(blocker.CurrentBox,.08f),Is.False);
                traffic.UpdatePinnedGoal(201,starts[1],Quaternion.Euler(0,270,0),8,false);queue.Planned=queue.Raw;queue.Detour=true;queue.Search=BusyPlanner();queue.Waiting=9;
                var field=typeof(PresentationTraffic.Agent).GetField("BackoffPlans",BindingFlags.Instance|BindingFlags.NonPublic);field.SetValue(queue,prior?1:0);
                traffic.Tick(1f/60,false,1);
                if(!recover){Assert.That(queue.Path,Is.Empty);Assert.That(queue.Search,Is.Not.Null);return;}
                Assert.That(queue.Path,Is.Not.Empty,"A verified previous recovery must remain eligible after leaving the original5m road radius");
                Assert.That(queue.Search,Is.Null);Assert.That((int)field.GetValue(queue),Is.GreaterThan(1));Assert.That(Vector2.Distance(queue.Position,new Vector2(starts[0].x,starts[0].z)),Is.LessThan(.4f));
                var queuedGoal=queue.Raw;traffic.UpdatePinnedGoal(200,new Vector3(48,0,60),Quaternion.Euler(0,90,0),8,false);
                for(int step=0;step<7200;step++)
                {
                    var before=new[]{queue.Position,blocker.Position};traffic.Tick(1f/60,false,1);
                    Assert.That(Vector2.Distance(before[0],queue.Position),Is.LessThan(.4f));Assert.That(Vector2.Distance(before[1],blocker.Position),Is.LessThan(.4f));Assert.That(queue.CurrentBox.Overlaps(blocker.CurrentBox,.08f),Is.False);
                    if(Vector2.Distance(queue.Position,queuedGoal)<.1f&&Vector2.Distance(blocker.Position,blocker.Raw)<.1f&&Mathf.Abs(Mathf.DeltaAngle(queue.Yaw,270))<.1f)break;
                }
                Assert.That(Vector2.Distance(queue.Position,queuedGoal),Is.LessThan(.1f));Assert.That(Mathf.Abs(Mathf.DeltaAngle(queue.Yaw,270)),Is.LessThan(.1f));Assert.That(Vector2.Distance(blocker.Position,blocker.Raw),Is.LessThan(.1f));Assert.That(queue.Raw,Is.EqualTo(queuedGoal));
            }
            finally{Object.DestroyImmediate(frame);}
        }
    }
}
