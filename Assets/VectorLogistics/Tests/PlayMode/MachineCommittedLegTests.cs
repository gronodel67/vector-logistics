using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;

namespace VectorLogistics.Tests
{
    public sealed class MachineCommittedLegTests
    {
        [Test]
        public void AConstructionMachineKeepsItsVerifiedCornerWhenTheLogicalTargetAdvances()
        {
            var frame=new GameObject("Machine with an advancing logical target");var root=new GameObject("Machine",typeof(VisualGeometry));root.transform.SetParent(frame.transform,false);
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var wall=new Bounds(new Vector3(24,4,30),new Vector3(6,8,18));
            try
            {
                root.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(.0015000105f,1.6244249f,.8375f),new Vector3(1.0485f,1.824425f,2.4875f)*2);
                var start=new Vector3(10,0,30);root.transform.position=start;traffic.Begin();traffic.Solid(wall,100);
                traffic.Bind(26,root,start,Quaternion.Euler(0,90,0),false,true,false,4,preserveSpawn:true);traffic.End(false);var actor=traffic.Agents.Single();actor.Raw=actor.Goal=actor.Anchor=new Vector2(48,30);actor.DesiredYaw=90;
                // A known detour with every continuous body sweep verified first.
                var waypoints=new[]{new Vector2(16,45),new Vector2(35,45),new Vector2(48,30)};
                var previous=actor.Position;var sweep=typeof(PresentationTraffic).GetMethod("Sweep",BindingFlags.Instance|BindingFlags.NonPublic);
                foreach(var point in waypoints)
                {Assert.That((bool)sweep.Invoke(traffic,new object[]{actor,previous,90f,point,90f,false}),Is.True,"Validate the committed full-body detour before advancing Core");actor.Path.Add(new PresentationTraffic.Waypoint{Position=point,Yaw=90});previous=point;}
                actor.Planned=actor.Raw;var corner=actor.Path[0];
                actor.Raw=actor.Goal=actor.Anchor=new Vector2(80,30);traffic.Tick(1f/60,false,1);
                Assert.That(actor.Search,Is.Null,"A later Core sample must not replace an already verified unfinished machine corner with another search");
                Assert.That(actor.Path,Is.Not.Empty);Assert.That(actor.Path[0].Position,Is.EqualTo(corner.Position));
                var box=new PresentationTraffic.Box{Center=new Vector2(wall.center.x,wall.center.z),Half=new Vector2(wall.extents.x,wall.extents.z),Bottom=wall.min.y,Top=wall.max.y};
                for(int step=0;step<18000;step++)
                {
                    var before=actor.Position;traffic.Tick(1f/60,false,1);Assert.That(Vector2.Distance(before,actor.Position),Is.LessThan(.2f));Assert.That(actor.CurrentBox.Overlaps(box,.025f),Is.False);
                    if(Vector2.Distance(actor.Position,actor.Raw)<.1f&&actor.Path.Count==0)break;
                }
                Assert.That(Vector2.Distance(actor.Position,new Vector2(80,30)),Is.LessThan(.1f));Assert.That(actor.Raw,Is.EqualTo(new Vector2(80,30)));
            }
            finally{Object.DestroyImmediate(frame);}
        }
    }
}
