using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;

namespace VectorLogistics.Tests
{
    public sealed class MachinePedestrianYieldTests
    {
        private static IEnumerator BusyPlanner(){while(true)yield return null;}
        [Test]
        public void AConstructionMachineCanAskALogicallyArrivedWaitingWalkerToClearItsExit()
        {
            var frame=new GameObject("Machine at a crowded corridor exit");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var roots=new[]{new GameObject("Construction machine",typeof(VisualGeometry)),new GameObject("Logically arrived walker",typeof(VisualGeometry))};
            var walls=new[]{new Bounds(new Vector3(17.5f,4,12),new Vector3(1,8,24)),new Bounds(new Vector3(22.5f,4,12),new Vector3(1,8,24))};
            try
            {
                traffic.Begin();foreach(var wall in walls)traffic.Solid(wall,100);
                foreach(var root in roots)root.transform.SetParent(frame.transform,false);
                roots[0].GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(.0015000105f,1.6244249f,.8375f),new Vector3(1.0485f,1.824425f,2.4875f)*2);
                roots[1].GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.01f,.07f),new Vector3(.84f,2.02f,1.02f));
                roots[0].transform.position=new Vector3(20,0,20);roots[1].transform.position=new Vector3(20,0,24.3f);
                traffic.Bind(26,roots[0],roots[0].transform.position,Quaternion.identity,false,true,false,4,preserveSpawn:true);
                traffic.Bind(1,roots[1],new Vector3(20,0,50),Quaternion.identity,true,false,true,4,coherentWalk:true,trackWalking:false,preserveSpawn:true);traffic.End(false);
                var machine=traffic.Agents.Single(a=>a.Id==26);var walker=traffic.Agents.Single(a=>a.Id==1);
                Assert.That(Vector2.Distance(machine.Position,new Vector2(20,20)),Is.LessThan(.001f));Assert.That(Vector2.Distance(walker.Position,new Vector2(20,24.3f)),Is.LessThan(.001f));
                Assert.That(traffic.StaticFree(machine),Is.True);Assert.That(traffic.StaticFree(walker),Is.True);Assert.That(machine.CurrentBox.Overlaps(walker.CurrentBox,.08f),Is.False);
                machine.Raw=machine.Goal=machine.Anchor=new Vector2(20,35);machine.Planned=machine.Raw;machine.Search=BusyPlanner();machine.Replan=2;machine.Waiting=2;
                walker.Planned=walker.Raw;walker.Search=BusyPlanner();typeof(PresentationTraffic.Agent).GetField("SearchDestination",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(walker,walker.Goal);walker.Replan=2;walker.Waiting=2;
                for(int i=0;i<20&&walker.YieldTime<=0;i++)traffic.Tick(1f/60,false,1);
                if(walker.YieldTime<=0)Assert.That(Vector2.Distance(walker.Position,new Vector2(20,24.3f)),Is.LessThan(.001f),"The fake pending search must preserve a truly waiting blocker");
                Assert.That(walker.YieldTime,Is.GreaterThan(0),"A free construction machine also needs its actual waiting pedestrian blocker to yield");
                var raw=walker.Raw;Assert.That(walker.Standing,Is.True);var walking=typeof(PresentationTraffic.Agent).GetField("TrackWalking",BindingFlags.Instance|BindingFlags.NonPublic);Assert.That((bool)walking.GetValue(walker),Is.False);
                var paused=traffic.Agents.Select(a=>a.Position).ToArray();float yieldTime=walker.YieldTime;traffic.Tick(1f/60,true,4);Assert.That(traffic.Agents.Select(a=>a.Position).ToArray(),Is.EqualTo(paused));Assert.That(walker.YieldTime,Is.EqualTo(yieldTime));
                machine.Search=null;machine.Replan=0;walker.Replan=0;
                for(int step=0;step<3600;step++)
                {
                    var before=traffic.Agents.Select(a=>a.Position).ToArray();traffic.Tick(1f/60,false,1);var actors=traffic.Agents.ToArray();
                    for(int i=0;i<actors.Length;i++)
                    {
                        Assert.That(Vector2.Distance(before[i],actors[i].Position),Is.LessThan(.2f));
                        foreach(var bounds in walls){var box=new PresentationTraffic.Box{Center=new Vector2(bounds.center.x,bounds.center.z),Half=new Vector2(bounds.extents.x,bounds.extents.z),Bottom=bounds.min.y,Top=bounds.max.y};Assert.That(actors[i].CurrentBox.Overlaps(box,.025f),Is.False);}
                    }
                    Assert.That(machine.CurrentBox.Overlaps(walker.CurrentBox,.08f),Is.False);
                    if(Vector2.Distance(machine.Position,machine.Raw)<.1f&&Vector2.Distance(walker.Position,raw)<.1f&&walker.YieldTime<=0)break;
                }
                Assert.That(Vector2.Distance(machine.Position,new Vector2(20,35)),Is.LessThan(.1f));Assert.That(Vector2.Distance(walker.Position,raw),Is.LessThan(.1f));Assert.That(walker.Raw,Is.EqualTo(raw));Assert.That(walker.Standing,Is.True);Assert.That((bool)walking.GetValue(walker),Is.False);Assert.That(walker.YieldTime,Is.Zero);
            }
            finally{Object.DestroyImmediate(frame);}
        }
    }
}
