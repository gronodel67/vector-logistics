using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class BlockedWalkingSearchTests
    {
        private static IEnumerator BusyPlanner(){while(true)yield return null;}
        [UnityTest]
        public IEnumerator APendingWalkingSearchCannotHoldAnOccupiedGoalForever()
        {
            var frame=new GameObject("Occupied walking sample during a pending search");
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var car=new GameObject("Parked truck",typeof(VisualGeometry));var person=new GameObject("Walking person",typeof(VisualGeometry));
            car.transform.SetParent(frame.transform,false);person.transform.SetParent(frame.transform,false);
            car.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
            person.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,.9f,0),new Vector3(1.04f,1.8f,.96f));
            try
            {
                traffic.Begin();traffic.Bind(1,car,new Vector3(20,0,20),Quaternion.identity,false,false,true,0,designatedBay:true,pinnedRoute:true);
                traffic.Bind(2,person,new Vector3(18.1f,0,20),Quaternion.Euler(0,90,0),true,false,false,1.4f,coherentWalk:true,trackWalking:true);traffic.End(true);
                Assert.That(Vector3.Distance(person.transform.position,new Vector3(18.1f,0,20)),Is.LessThan(.001f));
                var actor=traffic.Agents.Single(a=>a.Id==2);var parked=traffic.Agents.Single(a=>a.Id==1);var originalParked=parked.Position;
                actor.Raw=actor.Goal=actor.Anchor=actor.Planned=new Vector2(20,20);actor.Search=BusyPlanner();actor.Detour=true;
                typeof(PresentationTraffic.Agent).GetField("SearchDestination",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(actor,actor.Raw);
                var raw=actor.Raw;
                for(int step=0;step<120;step++)
                {
                    var before=actor.Position;traffic.Tick(1f/60,false,1);Assert.That(Vector2.Distance(before,actor.Position),Is.LessThan(.1f));
                    Assert.That(actor.CurrentBox.Overlaps(parked.CurrentBox,.08f),Is.False);if(step%60==0)yield return null;
                }
                Assert.That(Vector2.Distance(actor.Goal,raw),Is.GreaterThan(.1f),"A blocked pending search must reach the existing free-waiting-position fallback");
                for(int step=0;step<1800;step++)
                {
                    var before=actor.Position;traffic.Tick(1f/60,false,1);Assert.That(Vector2.Distance(before,actor.Position),Is.LessThan(.1f));
                    Assert.That(actor.CurrentBox.Overlaps(parked.CurrentBox,.08f),Is.False);if(step%60==0)yield return null;
                    if(Vector2.Distance(actor.Position,actor.Goal)<.1f&&actor.Search==null)break;
                }
                Assert.That(Vector2.Distance(actor.Position,actor.Goal),Is.LessThan(.1f));Assert.That(Vector2.Distance(actor.Position,raw),Is.LessThan(6));
                Assert.That(actor.Raw,Is.EqualTo(raw));Assert.That(parked.Position,Is.EqualTo(originalParked));
            }
            finally{Object.Destroy(frame);}
        }
        [Test]
        public void AFreeDestinationKeepsItsUnfinishedDetourWhileTheMiddleIsBlocked()
        {
            var frame=new GameObject("Unfinished route to a free destination");
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            try
            {
                var car=new GameObject("Parked truck",typeof(VisualGeometry));var person=new GameObject("Walking person",typeof(VisualGeometry));
                car.transform.SetParent(frame.transform,false);person.transform.SetParent(frame.transform,false);
                car.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
                person.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,.9f,0),new Vector3(1.04f,1.8f,.96f));
                traffic.Begin();traffic.Bind(1,car,new Vector3(20,0,20),Quaternion.identity,false,false,true,0,designatedBay:true,pinnedRoute:true);
                traffic.Bind(2,person,new Vector3(18.1f,0,20),Quaternion.Euler(0,90,0),true,false,false,1.4f,coherentWalk:true,trackWalking:true);traffic.End(true);
                var actor=traffic.Agents.Single(a=>a.Id==2);var parked=traffic.Agents.Single(a=>a.Id==1);
                Assert.That(Vector2.Distance(actor.Position,new Vector2(18.1f,20)),Is.LessThan(.001f));
                actor.Raw=actor.Goal=actor.Anchor=actor.Planned=new Vector2(24,20);var planner=BusyPlanner();actor.Search=planner;actor.Detour=true;
                typeof(PresentationTraffic.Agent).GetField("SearchDestination",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(actor,actor.Raw);
                for(int step=0;step<240;step++){traffic.Tick(1f/60,false,1);Assert.That(actor.CurrentBox.Overlaps(parked.CurrentBox,.08f),Is.False);}
                Assert.That(actor.Search,Is.SameAs(planner),"A free destination must retain its in-flight obstacle detour");Assert.That(actor.Goal,Is.EqualTo(actor.Raw));
            }
            finally{Object.DestroyImmediate(frame);}
        }
    }
}
