using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;
namespace VectorLogistics.Tests
{
 public sealed class TerminalYieldRelevanceTests
 {
  const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
  static bool Yielding(PresentationTraffic.Agent a)=>(bool)typeof(PresentationTraffic.Agent).GetField("RoadYield",Flags).GetValue(a);
  [TestCase(false,true,1)][TestCase(false,true,2)][TestCase(false,true,4)]
  [TestCase(true,true,1)][TestCase(true,true,2)][TestCase(true,true,4)]
  [TestCase(false,false,1)]
  public void ACompletedBodyOnlyLendsRoomWhenItsBodyActuallyBlocksTheCurrentLeg(bool blocking,bool continuous,int speed)
  {
   var frame=new GameObject("Parallel finished lane and a waiting requester");
   try
   {
    var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=continuous,AllowTerminalRoadYield=true};traffic.Begin();
    for(int x=4;x<52;x+=4)traffic.Road(new Vector3(x,0,20),new Vector3(x+4,0,20));
    var starts=new[]{new Vector2(20,18.92f),new Vector2(blocking?23.8f:24,blocking?18.92f:21.08f)};
    for(int i=0;i<2;i++)
    {
     var root=new GameObject("Road body"+i,typeof(VisualGeometry));root.transform.SetParent(frame.transform,false);root.transform.position=new Vector3(starts[i].x,0,starts[i].y);
     root.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
     traffic.Bind(i+1,root,root.transform.position,Quaternion.Euler(0,90,0),false,false,i==1,8,pinnedRoute:true,preserveSpawn:true);
    }
    traffic.End(false);var a=traffic.Agents.Single(a=>a.Id==1);var b=traffic.Agents.Single(a=>a.Id==2);var apply=typeof(PresentationTraffic).GetMethod("Apply",Flags);
    for(int i=0;i<2;i++){var actor=i==0?a:b;actor.Position=starts[i];actor.Yaw=90;actor.DesiredYaw=90;actor.Path.Clear();actor.Search=null;apply.Invoke(traffic,new object[]{actor});}
    var target=new Vector2(40,18.92f);traffic.UpdatePinnedGoal(1,new Vector3(target.x,0,target.y),Quaternion.Euler(0,90,0),8,false);
    traffic.UpdatePinnedGoal(2,new Vector3(starts[1].x,0,starts[1].y),Quaternion.Euler(0,90,0),8,true,finalRoadStop:true);a.Waiting=2;
    Assert.That(a.CurrentBox.Overlaps(b.CurrentBox,.08f),Is.False);
    typeof(PresentationTraffic).GetMethod("RequestRoadYield",Flags).Invoke(traffic,new object[]{a,8f});
    Assert.That(Yielding(b),Is.EqualTo(blocking||!continuous),"M2 must not move a finished body from a disjoint lane; legacy policy remains unchanged");
    if(!continuous)return;
    var p=a.Position;var q=b.Position;traffic.Tick(1f/60,true,speed);Assert.That(a.Position,Is.EqualTo(p));Assert.That(b.Position,Is.EqualTo(q));
    for(int step=0;step<3600;step++)
    {
     p=a.Position;q=b.Position;traffic.Tick(1f/60,false,speed);
     Assert.That(Vector2.Distance(a.Position,p),Is.LessThanOrEqualTo(8*speed/60f*2.2f+.001f));Assert.That(Vector2.Distance(b.Position,q),Is.LessThanOrEqualTo(8*speed/60f*2.2f+.001f));
     Assert.That(a.CurrentBox.Overlaps(b.CurrentBox,.08f),Is.False);
     if(!blocking){Assert.That(b.Position,Is.EqualTo(starts[1]));Assert.That(Yielding(b),Is.False);}
     if(Vector2.Distance(a.Position,target)<.03f){a.Standing=true;typeof(PresentationTraffic.Agent).GetField("TerminalStop",Flags).SetValue(a,true);}
     if(Vector2.Distance(a.Position,target)<.03f&&Vector2.Distance(b.Position,starts[1])<.03f&&Mathf.Abs(Mathf.DeltaAngle(a.Yaw,90))<.1f&&Mathf.Abs(Mathf.DeltaAngle(b.Yaw,90))<.1f&&!Yielding(b))break;
    }
    Assert.That(Vector2.Distance(a.Position,target),Is.LessThan(.03f));Assert.That(Vector2.Distance(b.Position,starts[1]),Is.LessThan(.03f));
    Assert.That(Mathf.Abs(Mathf.DeltaAngle(a.Yaw,90)),Is.LessThan(.1f));Assert.That(Mathf.Abs(Mathf.DeltaAngle(b.Yaw,90)),Is.LessThan(.1f));Assert.That(Yielding(b),Is.False);
    Assert.That(a.Raw,Is.EqualTo(target));Assert.That(b.Raw,Is.EqualTo(starts[1]));
   }
   finally{Object.DestroyImmediate(frame);}
  }
  [TestCase(1)][TestCase(2)][TestCase(4)]
  public void AnExplicitFutureGateApproachCanClearTheRoadWhileItsRequesterIsHeld(int speed)
  {
   var frame=new GameObject("Held arrival and the completed leading gate body");
   try
   {
    var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true,AllowTerminalRoadYield=true};traffic.Begin();
    for(int x=0;x<48;x+=4)traffic.Road(new Vector3(x,0,64),new Vector3(x+4,0,64));
    var starts=new[]{new Vector2(20.8f,65.08f),new Vector2(13.6f,65.08f)};
    for(int i=0;i<2;i++)
    {
     var root=new GameObject("Gate body"+i,typeof(VisualGeometry));root.transform.SetParent(frame.transform,false);root.transform.position=new Vector3(starts[i].x,0,starts[i].y);
     root.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
     traffic.Bind(i+1,root,root.transform.position,Quaternion.Euler(0,270,0),false,false,true,8,pinnedRoute:true,preserveSpawn:true);
    }
    traffic.End(false);var a=traffic.Agents.Single(x=>x.Id==1);var b=traffic.Agents.Single(x=>x.Id==2);
    traffic.UpdatePinnedGoal(1,new Vector3(starts[0].x,0,starts[0].y),Quaternion.Euler(0,270,0),8,true,admissionHold:true);
    traffic.UpdatePinnedGoal(2,new Vector3(starts[1].x,0,starts[1].y),Quaternion.Euler(0,270,0),8,true,finalRoadStop:true);
    var positions=new[]{a.Position,b.Position};
    traffic.ReserveRoadEntry(1,new Vector3(16,0,64),true,includeYard:true);traffic.RequestTerminalRoadRoom(1);
    Assert.That(new[]{a.Position,b.Position},Is.EqualTo(positions),"The explicit request only plans room; no body may move immediately");
    Assert.That(Yielding(b),Is.True,"A held arrival has a zero-distance temporary goal; the yard's explicit future approach still needs room");
    var target=new Vector2(8.8f,65.08f);bool arrived=false;
    for(int step=0;step<3600;step++)
    {
     traffic.UpdatePinnedGoal(1,new Vector3(target.x,0,target.y),Quaternion.Euler(0,270,0),8,arrived,finalRoadStop:arrived);
     var beforeA=a.Position;var beforeB=b.Position;
     if(step==0){traffic.Tick(1f/60,true,speed);Assert.That(a.Position,Is.EqualTo(beforeA));Assert.That(b.Position,Is.EqualTo(beforeB));}
     traffic.Tick(1f/60,false,speed);
     Assert.That(Vector2.Distance(a.Position,beforeA),Is.LessThanOrEqualTo(8*speed/60f*2.2f+.001f));Assert.That(Vector2.Distance(b.Position,beforeB),Is.LessThanOrEqualTo(8*speed/60f*2.2f+.001f));Assert.That(a.CurrentBox.Overlaps(b.CurrentBox,.08f),Is.False);
     arrived=Vector2.Distance(a.Position,target)<.03f&&Mathf.Abs(Mathf.DeltaAngle(a.Yaw,270))<.1f;
     if(arrived)traffic.ClearRoadEntries();
     if(arrived&&Vector2.Distance(b.Position,starts[1])<.03f&&Mathf.Abs(Mathf.DeltaAngle(b.Yaw,270))<.1f&&!Yielding(b))break;
    }
    Assert.That(arrived,Is.True);Assert.That(Vector2.Distance(b.Position,starts[1]),Is.LessThan(.03f));Assert.That(Mathf.Abs(Mathf.DeltaAngle(b.Yaw,270)),Is.LessThan(.1f));Assert.That(Yielding(b),Is.False);
    Assert.That(a.Raw,Is.EqualTo(target));Assert.That(b.Raw,Is.EqualTo(starts[1]));
    a.Waiting=2;typeof(PresentationTraffic).GetMethod("RequestRoadYield",Flags).Invoke(traffic,new object[]{a,48f});
    Assert.That(Yielding(b),Is.False,"The explicit approach scope must not leak into a later ordinary request");
   }
   finally{Object.DestroyImmediate(frame);}
  }

 }
}
