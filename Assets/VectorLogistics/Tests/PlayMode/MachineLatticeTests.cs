using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;

namespace VectorLogistics.Tests
{
    public sealed class MachineLatticeTests
    {
        [TestCase(true)]
        [TestCase(false)]
        public void ALongMachineRouteUsesAnOffsetOpeningAndKeepsAClosedBarrier(bool opening)
        {
            var frame=new GameObject("Machine lattice control");var root=new GameObject("Machine",typeof(VisualGeometry));root.transform.SetParent(frame.transform,false);
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var lower=new Bounds(new Vector3(44,4,-40.15f),new Vector3(6,8,119.7f));
            var upper=new Bounds(new Vector3(44,4,82.3f),new Vector3(6,8,120));
            var middle=new Bounds(new Vector3(44,4,21),new Vector3(6,8,2.6f));
            try
            {
                root.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(.0015000105f,1.6244249f,.8375f),new Vector3(1.0485f,1.824425f,2.4875f)*2);
                var start=new Vector3(12,0,20);var goal=new Vector2(80,20);root.transform.position=start;traffic.Begin();traffic.Solid(lower,100);traffic.Solid(upper,101);if(!opening)traffic.Solid(middle,102);
                traffic.Bind(26,root,start,Quaternion.Euler(0,90,0),false,true,false,4,preserveSpawn:true);traffic.End(false);
                var actor=traffic.Agents.Single();actor.Raw=actor.Anchor=actor.Goal=goal;actor.DesiredYaw=90;
                Assert.That(traffic.StaticFree(actor),Is.True);Assert.That(Vector2.Distance(actor.Position,new Vector2(12,20)),Is.LessThan(.001f));
                var flags=BindingFlags.Instance|BindingFlags.NonPublic;typeof(PresentationTraffic).GetMethod("Plan",flags).Invoke(traffic,new object[]{actor,false});var search=actor.Search;int units=0;
                while(search.MoveNext())Assert.That(++units,Is.LessThan(200000));actor.Search=null;
                if(!opening){Assert.That(actor.Path,Is.Empty,"The complete barrier cannot be bypassed inside the declared search window");Assert.That(actor.Position,Is.EqualTo(new Vector2(12,20)));return;}
                Assert.That(actor.Path,Is.Not.Empty,"The one-metre fallback must find the opening offset from the two-metre lattice");
                var beforePause=actor.Position;for(int i=0;i<60;i++)traffic.Tick(1f/60,true,4);Assert.That(actor.Position,Is.EqualTo(beforePause));
                for(int step=0;step<18000;step++)
                {
                    var before=actor.Position;traffic.Tick(1f/60,false,step<300?1:step<600?2:4);Assert.That(Vector2.Distance(before,actor.Position),Is.LessThan(.8f));
                    foreach(var bounds in new[]{lower,upper})
                    {
                        var box=new PresentationTraffic.Box{Center=new Vector2(bounds.center.x,bounds.center.z),Half=new Vector2(bounds.extents.x,bounds.extents.z),Bottom=bounds.min.y,Top=bounds.max.y};
                        Assert.That(actor.CurrentBox.Overlaps(box,.025f),Is.False);
                    }
                    if(Vector2.Distance(actor.Position,goal)<.1f&&actor.Path.Count==0)break;
                }
                Assert.That(Vector2.Distance(actor.Position,goal),Is.LessThan(.1f));Assert.That(actor.Raw,Is.EqualTo(goal));
            }
            finally{Object.DestroyImmediate(frame);}
        }
    }
}
