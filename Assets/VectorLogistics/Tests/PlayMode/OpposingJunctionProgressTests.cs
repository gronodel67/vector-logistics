using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;
namespace VectorLogistics.Tests
{
 public sealed class OpposingJunctionProgressTests
 {
  const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
  [TestCase(1)][TestCase(2)][TestCase(4)]
  public void ADisjointStraightLegFinishesBesideABlockedOpposingQueue(int speed)
  {
   var frame=new GameObject("Native106 junction positions179/232/176, isolated");
   try
   {
    var traffic=new PresentationTraffic(frame.transform,_=>2,_=>true){ContinuousActorReservations=true};
    traffic.Begin();for(int x=4;x<32;x+=4)traffic.Road(new Vector3(x,2,64),new Vector3(x+4,2,64));for(int z=52;z<76;z+=4)traffic.Road(new Vector3(16,2,z),new Vector3(16,2,z+4));
    var starts=new[]{new Vector2(21.1512318f,65.07999f),new Vector2(11.6952181f,62.9200134f),new Vector2(15.0301151f,65.07999f)};
    var goals=new[]{new Vector2(20.1599979f,65.07999f),new Vector2(11.9999943f,62.9200134f),starts[2]};var yaw=new[]{270f,89.99999f,75.00001f};
    for(int i=0;i<3;i++)
    {
     var root=new GameObject("Road body"+i,typeof(VisualGeometry));root.transform.SetParent(frame.transform,false);root.transform.position=new Vector3(starts[i].x,2,starts[i].y);
     root.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
     traffic.Bind(i+1,root,root.transform.position,Quaternion.Euler(0,yaw[i],0),false,false,i==2,8,pinnedRoute:true,preserveSpawn:true);
    }
    traffic.End(false);var actors=traffic.Agents.OrderBy(a=>a.Id).ToArray();var apply=typeof(PresentationTraffic).GetMethod("Apply",Flags);
    for(int i=0;i<3;i++){actors[i].Position=starts[i];actors[i].Yaw=yaw[i];actors[i].Path.Clear();actors[i].Search=null;apply.Invoke(traffic,new object[]{actors[i]});}
    for(int step=0;step<120;step++)
    {
     for(int i=0;i<3;i++)traffic.UpdatePinnedGoal(i+1,new Vector3(goals[i].x,2,goals[i].y),Quaternion.Euler(0,yaw[i],0),8,i==2,turnSoon:true,admissionHold:i==2);
     var previous=actors.Select(a=>a.Position).ToArray();
     if(step==0){traffic.Tick(1f/60,true,speed);Assert.That(actors.Select(a=>a.Position),Is.EqualTo(previous));}
     traffic.Tick(1f/60,false,speed);
     for(int i=0;i<3;i++)
     {
      Assert.That(Vector2.Distance(actors[i].Position,previous[i]),Is.LessThanOrEqualTo(8*speed/60f*2.2f+.001f));
      for(int j=i+1;j<3;j++)Assert.That(actors[i].CurrentBox.Overlaps(actors[j].CurrentBox,.025f),Is.False);
     }
    }
    Assert.That(Vector2.Distance(actors[0].Position,goals[0]),Is.LessThan(.03f),"The entire clear queued leg must finish before unrelated backoff");
    Assert.That(Mathf.Abs(Mathf.DeltaAngle(actors[0].Yaw,yaw[0])),Is.LessThan(.1f));
    Assert.That(actors[2].Position,Is.EqualTo(starts[2]),"The held physical obstacle must remain present");
    for(int i=0;i<3;i++)Assert.That(actors[i].Raw,Is.EqualTo(goals[i]));
   }
   finally{Object.DestroyImmediate(frame);}
  }
  [TestCase("straight",true)][TestCase("legacy",false)][TestCase("turn",false)]
  [TestCase("other-turn",false)][TestCase("head-on",false)][TestCase("converging",false)]
  public void AFutureTurnFlagOnlyLendsTwoCompletelyStraightDisjointLegs(string condition,bool expected)
  {
   var frame=new GameObject("Opposing junction controls");
   try
   {
    var traffic=new PresentationTraffic(frame.transform,_=>2,_=>true){ContinuousActorReservations=condition!="legacy"};
    var body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
    var a=new PresentationTraffic.Agent{Id=1,Body=body,Position=new Vector2(20,65.08f),Goal=new Vector2(16,65.08f),Yaw=270,DesiredYaw=condition=="turn"?180:270,PinnedRoute=true,Fresh=false};
    var b=new PresentationTraffic.Agent{Id=2,Body=body,Position=new Vector2(12,condition=="head-on"?65.08f:62.92f),Goal=new Vector2(16,condition=="converging"?64:62.92f),Yaw=90,DesiredYaw=condition=="other-turn"?180:90,PinnedRoute=true,Fresh=false};
    a.CurrentBox=a.At(a.Position,a.Yaw,2);b.CurrentBox=b.At(b.Position,b.Yaw,2);
    typeof(PresentationTraffic.Agent).GetField("TurnSoon",Flags).SetValue(a,true);typeof(PresentationTraffic.Agent).GetField("TurnSoon",Flags).SetValue(b,true);
    var method=typeof(PresentationTraffic).GetMethod("CompatibleLanes",BindingFlags.Static|Flags);
    Assert.That((bool)method.Invoke(method.IsStatic?null:traffic,new object[]{a,new Vector2(19.9f,65.08f),270f,b}),Is.EqualTo(expected));
   }
   finally{Object.DestroyImmediate(frame);}
  }
 }
}
