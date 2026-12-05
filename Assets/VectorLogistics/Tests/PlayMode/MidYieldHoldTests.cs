using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;
namespace VectorLogistics.Tests
{
 public sealed class MidYieldHoldTests
 {
  const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
  static bool Flag(PresentationTraffic.Agent a,string name)=>(bool)typeof(PresentationTraffic.Agent).GetField(name,Flags).GetValue(a);
  [TestCase(1)][TestCase(2)][TestCase(4)]
  public void ANewAdmissionHoldFinishesItsActiveCourtesyAndReturnsToTheRequestedHoldPose(int speed)
  {
   var frame=new GameObject("Hold begins during courtesy steering");
   try
   {
    var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true,AllowTerminalRoadYield=true};traffic.Begin();for(int x=0;x<52;x+=4)traffic.Road(new Vector3(x,0,64),new Vector3(x+4,0,64));
    var starts=new[]{new Vector2(13.6f,65.08f),new Vector2(20.8f,65.08f)};
    for(int i=0;i<2;i++){var root=new GameObject("Body"+i,typeof(VisualGeometry));root.transform.SetParent(frame.transform,false);root.transform.position=new Vector3(starts[i].x,0,starts[i].y);root.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));traffic.Bind(i+1,root,root.transform.position,Quaternion.Euler(0,270,0),false,false,true,8,pinnedRoute:true,preserveSpawn:true);}
    traffic.End(false);var actors=traffic.Agents.OrderBy(a=>a.Id).ToArray();var helper=actors[0];var requester=actors[1];
    for(int i=0;i<2;i++){actors[i].Position=starts[i];actors[i].Yaw=actors[i].DesiredYaw=270;typeof(PresentationTraffic).GetMethod("Apply",Flags).Invoke(traffic,new object[]{actors[i]});traffic.UpdatePinnedGoal(i+1,new Vector3(starts[i].x,0,starts[i].y),Quaternion.Euler(0,270,0),8,true,finalRoadStop:i==0,admissionHold:i==1);}
    traffic.RequestTerminalRoadRoom(2,1);Assert.That(Flag(helper,"RoadYield"),Is.True);
    for(int n=0;n<30&&Mathf.Abs(Mathf.DeltaAngle(helper.Yaw,270))<12;n++){var before=actors.Select(a=>a.Position).ToArray();traffic.Tick(1f/60,false,speed);for(int i=0;i<2;i++)Assert.That(Vector2.Distance(before[i],actors[i].Position),Is.LessThanOrEqualTo(8*speed/60f*2.2f+.001f));Assert.That(helper.CurrentBox.Overlaps(requester.CurrentBox,.08f),Is.False);}
    Assert.That(Flag(helper,"RoadYield"),Is.True);Assert.That(Mathf.Abs(Mathf.DeltaAngle(helper.Yaw,270)),Is.GreaterThan(5));var heldAt=helper.Position;float heldYaw=helper.Yaw;var positions=actors.Select(a=>a.Position).ToArray();
    // This is the hold pose captured by AdvanceFreightRoadGoals when a new
    // lease belongs to another carrier while this body is already yielding.
    traffic.UpdatePinnedGoal(1,new Vector3(heldAt.x,0,heldAt.y),Quaternion.Euler(0,heldYaw,0),8,true,admissionHold:true);
    Assert.That(actors.Select(a=>a.Position),Is.EqualTo(positions));Assert.That(Flag(helper,"RoadYield"),Is.True,"A hold heading sampled during an active courtesy is not a new road manoeuvre that cancels its departure");
    var target=new Vector2(8.8f,65.08f);bool arrived=false;var afterHold=actors.Select(a=>a.Position).ToArray();traffic.Tick(1f/60,true,speed);Assert.That(actors.Select(a=>a.Position),Is.EqualTo(afterHold));
    for(int step=0;step<3600;step++)
    {
     traffic.UpdatePinnedGoal(1,new Vector3(heldAt.x,0,heldAt.y),Quaternion.Euler(0,heldYaw,0),8,true,admissionHold:true);traffic.UpdatePinnedGoal(2,new Vector3(target.x,0,target.y),Quaternion.Euler(0,270,0),8,arrived,finalRoadStop:arrived);var before=actors.Select(a=>a.Position).ToArray();traffic.Tick(1f/60,false,speed);
     for(int i=0;i<2;i++)Assert.That(Vector2.Distance(before[i],actors[i].Position),Is.LessThanOrEqualTo(8*speed/60f*2.2f+.001f));Assert.That(helper.CurrentBox.Overlaps(requester.CurrentBox,.08f),Is.False);Assert.That(helper.Raw,Is.EqualTo(heldAt));Assert.That(requester.Raw,Is.EqualTo(target));arrived=Vector2.Distance(requester.Position,target)<.03f&&Mathf.Abs(Mathf.DeltaAngle(requester.Yaw,270))<.1f;
     if(arrived&&Vector2.Distance(helper.Position,heldAt)<.03f&&Mathf.Abs(Mathf.DeltaAngle(helper.Yaw,heldYaw))<.1f&&!Flag(helper,"RoadYield"))break;
    }
    Assert.That(arrived,Is.True);Assert.That(Vector2.Distance(helper.Position,heldAt),Is.LessThan(.03f));Assert.That(Mathf.Abs(Mathf.DeltaAngle(helper.Yaw,heldYaw)),Is.LessThan(.1f));Assert.That(Flag(helper,"RoadYield"),Is.False);Assert.That(Flag(helper,"AdmissionHold"),Is.True);
   }
   finally{Object.DestroyImmediate(frame);}
  }
  [TestCase(false,false,true)][TestCase(true,false,false)][TestCase(true,true,true)]
  public void LegacyOrARealNewManoeuvreStillCancelsTheOldCourtesy(bool dense,bool manual,bool admission)
  {
   var frame=new GameObject("Courtesy cancellation control");var root=new GameObject("Body",typeof(VisualGeometry));root.transform.SetParent(frame.transform,false);
   try
   {
    root.GetComponent<VisualGeometry>().Body=new Bounds(Vector3.up,new Vector3(1.98f,2.3f,3.5f));var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=dense};traffic.Begin();traffic.Bind(1,root,new Vector3(20,0,20),Quaternion.Euler(0,270,0),false,false,true,8,pinnedRoute:true,preserveSpawn:true);traffic.End(false);var a=traffic.Agents.Single();
    void Set(string n,object v)=>typeof(PresentationTraffic.Agent).GetField(n,Flags).SetValue(a,v);Set("RoadYield",true);Set("ManualYieldReturn",manual);Set("YieldReturnYaw",270f);Set("YieldReturn",new Vector2(20,20));Set("YieldSpot",new Vector2(20,24));Set("YieldSpotYaw",270f);
    var before=a.Position;traffic.UpdatePinnedGoal(1,new Vector3(20,0,20),Quaternion.Euler(0,300,0),8,true,admissionHold:admission);Assert.That(Flag(a,"RoadYield"),Is.False);Assert.That(Flag(a,"ManualYieldReturn"),Is.False);Assert.That(a.Position,Is.EqualTo(before));Assert.That(a.Raw,Is.EqualTo(new Vector2(20,20)));Assert.That(Mathf.Abs(Mathf.DeltaAngle(a.DesiredYaw,300)),Is.LessThan(.01f));
   }
   finally{Object.DestroyImmediate(frame);}
  }
 }
}

