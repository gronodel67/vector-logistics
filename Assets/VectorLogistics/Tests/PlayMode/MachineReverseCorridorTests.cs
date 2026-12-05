using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;
namespace VectorLogistics.Tests
{
 public sealed class MachineReverseCorridorTests
 {
  const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
  [TestCase(1,true)][TestCase(2,true)][TestCase(4,true)][TestCase(1,false)]
  public void AFreeMachineCanReverseOutOfALongNarrowDeadEnd(int speed,bool continuous)
  {
   var frame=new GameObject("Construction machine in a thirty metre reverse corridor");
   try
   {
    var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=continuous};traffic.Begin();
    traffic.Solid(new Bounds(new Vector3(44,4,57.5f),new Vector3(72,8,2)),900);
    traffic.Solid(new Bounds(new Vector3(44,4,62.5f),new Vector3(72,8,2)),901);
    traffic.Solid(new Bounds(new Vector3(80,4,60),new Vector3(2,8,7)),902);
    var root=new GameObject("Full construction body",typeof(VisualGeometry));root.transform.SetParent(frame.transform,false);
    root.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(.0015000105f,1.6244249f,.8375f),new Vector3(1.0485f,1.824425f,2.4875f)*2);
    traffic.Bind(26,root,new Vector3(40,0,60),Quaternion.Euler(0,90,0),false,true,true,4);traffic.End(true);var actor=traffic.Agents.Single();
    var goal=new Vector2(100,100);actor.Raw=actor.Goal=actor.Anchor=goal;actor.DesiredYaw=90;actor.Path.Clear();actor.Search=null;
    Assert.That(traffic.StaticFree(actor),Is.True);
    typeof(PresentationTraffic).GetMethod("Plan",Flags).Invoke(traffic,new object[]{actor,false});var search=actor.Search;int units=0;while(search.MoveNext())Assert.That(++units,Is.LessThan(200000));actor.Search=null;
    if(!continuous){Assert.That(actor.Path,Is.Empty,"Legacy machine routing retains its previous policy");return;}
    Assert.That(actor.Path,Is.Not.Empty,"A complete physical reverse to the distant corridor exit must remain available");
    bool reversed=false;var start=actor.Position;
    traffic.Tick(1f/60,true,speed);Assert.That(actor.Position,Is.EqualTo(start));
    for(int step=0;step<18000;step++)
    {
     var before=actor.Position;traffic.Tick(1f/60,false,speed);
     Assert.That(Vector2.Distance(actor.Position,before),Is.LessThanOrEqualTo(4*speed/60f*2.2f+.001f));Assert.That(traffic.StaticFree(actor),Is.True);
     reversed|=actor.Position.x<8;
     if(Vector2.Distance(actor.Position,goal)<.1f&&actor.Path.Count==0&&actor.Search==null)break;
    }
    Assert.That(reversed,Is.True,"The body must actually leave through the original corridor mouth");Assert.That(Vector2.Distance(actor.Position,goal),Is.LessThan(.1f));Assert.That(actor.Raw,Is.EqualTo(goal));
   }
   finally{Object.DestroyImmediate(frame);}
  }
 }
}
