using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;
namespace VectorLogistics.Tests
{
 public sealed class YieldedEntryAdmissionTests
 {
  const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
  static void Set(PresentationTraffic.Agent a,string name,object value)=>typeof(PresentationTraffic.Agent).GetField(name,Flags).SetValue(a,value);
  [TestCase("settled",true,1)][TestCase("settled",true,2)][TestCase("settled",true,4)][TestCase("legacy",false,1)][TestCase("moving",false,1)]
  [TestCase("unfinished",false,1)][TestCase("turning",false,1)][TestCase("manual",false,1)]
  [TestCase("short-other",false,1)][TestCase("not-yielding",false,1)]
  public void ASettledOrdinaryYieldCanLendOnlyItsUnusedEntryReserve(string mode,bool expected,int speed)
  {
   var frame=new GameObject("Recorded81 approach with a settled shoulder body");
   try
   {
    var traffic=new PresentationTraffic(frame.transform,_=>2,_=>true){ContinuousActorReservations=mode!="legacy"};traffic.Begin();
    var starts=new[]{new Vector2(93.03814f,52.9150124f),new Vector2(80.4348145f,51.48544f)};var yaws=new[]{270f,36.8916931f};
    for(int i=0;i<2;i++)
    {
     var root=new GameObject("Road body"+i,typeof(VisualGeometry));root.transform.SetParent(frame.transform,false);root.transform.position=new Vector3(starts[i].x,2,starts[i].y);
     root.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
     traffic.Bind(i+1,root,root.transform.position,Quaternion.Euler(0,yaws[i],0),false,false,i==1,8,pinnedRoute:true,preserveSpawn:true);
    }
    traffic.End(false);var mover=traffic.Agents.Single(a=>a.Id==1);var yielding=traffic.Agents.Single(a=>a.Id==2);
    var apply=typeof(PresentationTraffic).GetMethod("Apply",Flags);
    for(int i=0;i<2;i++){var a=i==0?mover:yielding;a.Position=starts[i];a.Yaw=yaws[i];a.Path.Clear();a.Search=null;apply.Invoke(traffic,new object[]{a});}
    var target=new Vector2(86,52.9150124f);traffic.UpdatePinnedGoal(1,new Vector3(target.x,2,target.y),Quaternion.Euler(0,270,0),8,false);
    var original=new Vector2(85.07998f,62.9083328f);yielding.Raw=original;yielding.Goal=yielding.Position;yielding.DesiredYaw=yielding.Yaw;
    Set(yielding,"RoadYield",mode!="not-yielding");Set(yielding,"ShortRoadYield",mode=="short-other");Set(yielding,"ManualYieldReturn",mode=="manual");
    Set(yielding,"YieldOrigin",new Vector2(84.81949f,58.2511368f));Set(yielding,"YieldReturn",original);Set(yielding,"YieldReturnYaw",90f);Set(yielding,"YieldSpot",yielding.Position+(mode=="unfinished"?Vector2.up:Vector2.zero));Set(yielding,"YieldSpotYaw",yielding.Yaw+(mode=="turning"?10:0));Set(yielding,"YieldBlocker",999L);yielding.Moving=mode=="moving";
    Assert.That(traffic.ReserveRoadEntry(1,new Vector3(84,2,52),roadAxis:Vector3.forward),Is.EqualTo(expected));
    Assert.That(yielding.Position,Is.EqualTo(starts[1]));Assert.That(yielding.Raw,Is.EqualTo(original));
    if(!expected)return;
    var sweep=typeof(PresentationTraffic).GetMethod("Sweep",Flags);
    Assert.That((bool)sweep.Invoke(traffic,new object[]{mover,mover.Position,mover.Yaw,yielding.Position,yielding.Yaw,true}),Is.False,"Lending a virtual entry never permits driving through the actual body");
    // The admitted body is the actual approaching movement that keeps the
    // ordinary shoulder stop in place. Every motion retains physical sweeps.
    mover.Moving=true;
    var at=mover.Position;traffic.Tick(1f/60,true,speed);Assert.That(mover.Position,Is.EqualTo(at));
    for(int step=0;step<1800;step++)
    {
     var p=mover.Position;var q=yielding.Position;traffic.Tick(1f/60,false,speed);
     Assert.That(Vector2.Distance(p,mover.Position),Is.LessThanOrEqualTo(8*speed/60f*2.2f+.001f));Assert.That(Vector2.Distance(q,yielding.Position),Is.LessThanOrEqualTo(8*speed/60f*2.2f+.001f));
     Assert.That(mover.CurrentBox.Overlaps(yielding.CurrentBox,.08f),Is.False);
     if(Vector2.Distance(mover.Position,target)<.03f){mover.Standing=true;Set(mover,"TerminalStop",true);traffic.ClearRoadEntries();}
     if(Vector2.Distance(mover.Position,target)<.03f&&Mathf.Abs(Mathf.DeltaAngle(mover.Yaw,270))<.1f&&Vector2.Distance(yielding.Position,original)<.03f&&Mathf.Abs(Mathf.DeltaAngle(yielding.Yaw,90))<.1f&&!(bool)typeof(PresentationTraffic.Agent).GetField("RoadYield",Flags).GetValue(yielding))break;
    }
    Assert.That(Vector2.Distance(mover.Position,target),Is.LessThan(.03f));Assert.That(Vector2.Distance(yielding.Position,original),Is.LessThan(.03f));Assert.That(yielding.Raw,Is.EqualTo(original));Assert.That(mover.Raw,Is.EqualTo(target));Assert.That(Mathf.Abs(Mathf.DeltaAngle(mover.Yaw,270)),Is.LessThan(.1f));Assert.That(Mathf.Abs(Mathf.DeltaAngle(yielding.Yaw,90)),Is.LessThan(.1f));
   }
   finally{Object.DestroyImmediate(frame);}
  }
 }
}
