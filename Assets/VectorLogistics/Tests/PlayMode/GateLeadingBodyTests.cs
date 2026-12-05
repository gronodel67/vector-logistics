using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Core;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;
namespace VectorLogistics.Tests
{
 public sealed class GateLeadingBodyTests
 {
  const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
  static void Set(object value,string name,object data)=>value.GetType().GetField(name,BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance).SetValue(value,data);
  static bool Yielding(PresentationTraffic.Agent a)=>(bool)typeof(PresentationTraffic.Agent).GetField("RoadYield",Flags).GetValue(a);
  [TestCase(1,true)][TestCase(2,true)][TestCase(4,true)][TestCase(1,false)]
  public void TheGateRequestTargetsItsVerifiedLeaderAndLeavesTheOpposingLaneStill(int speed,bool town)
  {
   var frame=new GameObject("Gate requester, actual leader and unrelated finished body",typeof(WorldView));
   try
   {
    var world=frame.GetComponent<WorldView>();var state=new GameState{Cells=new Cell[128*128],Town=town?new TownState():null,Freight=new FreightNetwork()};
    state.Buildings.Add(new Building{Id=2,Kind=BuildingKind.Gate,Access=new CellPos(4,16),Stage=Stage.Ready});
    var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=town,AllowTerminalRoadYield=true};
    typeof(WorldView).GetField("state",Flags).SetValue(world,state);typeof(WorldView).GetField("traffic",Flags).SetValue(world,traffic);
    traffic.Begin();for(int x=0;x<52;x+=4)traffic.Road(new Vector3(x,0,64),new Vector3(x+4,0,64));
    var ids=new long[]{10,20,30};var starts=new[]{new Vector2(28,62.92f),new Vector2(13.6f,65.08f),new Vector2(20.8f,65.08f)};var headings=new[]{90f,270f,270f};var roots=new GameObject[3];
    for(int i=0;i<3;i++)
    {
     var root=roots[i]=new GameObject("Road body"+ids[i],typeof(VisualGeometry),typeof(EntityIdentity));root.transform.SetParent(frame.transform,false);root.transform.position=new Vector3(starts[i].x,0,starts[i].y);root.GetComponent<EntityIdentity>().Id=ids[i];
     root.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
     traffic.Bind(ids[i],root,root.transform.position,Quaternion.Euler(0,headings[i],0),false,false,true,8,pinnedRoute:true,preserveSpawn:true);
    }
    traffic.End(false);var actors=traffic.Agents.OrderBy(a=>a.Id).ToArray();var apply=typeof(PresentationTraffic).GetMethod("Apply",Flags);
    for(int i=0;i<3;i++){var a=actors[i];a.Position=starts[i];a.Yaw=headings[i];a.DesiredYaw=headings[i];a.Path.Clear();a.Search=null;apply.Invoke(traffic,new object[]{a});traffic.UpdatePinnedGoal(a.Id,new Vector3(starts[i].x,0,starts[i].y),Quaternion.Euler(0,headings[i],0),8,true,finalRoadStop:i<2,admissionHold:i==2);}
    var viewType=typeof(WorldView).GetNestedType("FreightModelView",BindingFlags.NonPublic);var poseType=viewType.GetNestedType("RoadPose",BindingFlags.Public);
    var view=Activator.CreateInstance(viewType);Set(view,"Root",roots[2]);Set(view,"Road",true);var pose=Activator.CreateInstance(poseType);Set(pose,"Arrival",true);Set(pose,"Facility",2L);
    var before=actors.Select(a=>a.Position).ToArray();bool held=(bool)typeof(WorldView).GetMethod("TownGateLeader",Flags).Invoke(world,new[]{view,pose});
    Assert.That(held,Is.EqualTo(town));Assert.That(actors.Select(a=>a.Position),Is.EqualTo(before));
    Assert.That(Yielding(actors[0]),Is.False,"The lower-ID opposing body was not the leader verified by the gate");Assert.That(Yielding(actors[1]),Is.EqualTo(town),"The actual leading body must receive the explicit approach request");
    if(!town)return;
    var target=new Vector2(8.8f,65.08f);bool arrived=false;
    for(int step=0;step<3600;step++)
    {
     traffic.UpdatePinnedGoal(30,new Vector3(target.x,0,target.y),Quaternion.Euler(0,270,0),8,arrived,finalRoadStop:arrived);before=actors.Select(a=>a.Position).ToArray();
     if(step==0){traffic.Tick(1f/60,true,speed);Assert.That(actors.Select(a=>a.Position),Is.EqualTo(before));}
     traffic.Tick(1f/60,false,speed);
     for(int i=0;i<3;i++){Assert.That(Vector2.Distance(actors[i].Position,before[i]),Is.LessThanOrEqualTo(8*speed/60f*2.2f+.001f));for(int j=i+1;j<3;j++)Assert.That(actors[i].CurrentBox.Overlaps(actors[j].CurrentBox,.08f),Is.False);}
     Assert.That(actors[0].Position,Is.EqualTo(starts[0]));Assert.That(Yielding(actors[0]),Is.False);
     arrived=Vector2.Distance(actors[2].Position,target)<.03f&&Mathf.Abs(Mathf.DeltaAngle(actors[2].Yaw,270))<.1f;
     if(arrived)traffic.ClearRoadEntries();
     if(arrived&&Vector2.Distance(actors[1].Position,starts[1])<.03f&&Mathf.Abs(Mathf.DeltaAngle(actors[1].Yaw,270))<.1f&&!Yielding(actors[1]))break;
    }
    Assert.That(arrived,Is.True);Assert.That(Vector2.Distance(actors[1].Position,starts[1]),Is.LessThan(.03f));Assert.That(Mathf.Abs(Mathf.DeltaAngle(actors[1].Yaw,270)),Is.LessThan(.1f));Assert.That(Yielding(actors[1]),Is.False);
    for(int i=0;i<3;i++)Assert.That(actors[i].Raw,Is.EqualTo(i==2?target:starts[i]));
   }
   finally{Object.DestroyImmediate(frame);}
  }
 }
}
