using System;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;
namespace VectorLogistics.Tests
{
 public sealed class RecordedWalkingGroupTests
 {
  const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
  [Serializable] sealed class Data {public int frame;public long tick;public Actor[] actors;public Shape[] solids;public Meta[] motion;public Road[] roads;}
  [Serializable] sealed class Actor {public long Id;public bool Person,Standing,TrackWalking;public float Yaw,DesiredYaw,YieldTime,Waiting;public float[] position,goal,raw,planned,bodyCenter,bodyHalf;public Shape box;}
  [Serializable] sealed class Shape {public long Owner;public float x,z,hx,hz,Yaw,Bottom,Top;public bool Reservation;}
  [Serializable] sealed class Meta {public long Id;public bool pending,Detour,FullWalkRoute,GoalUnavailable;public float WalkClosest,WalkNoProgress,Blocked,Replan;}
  [Serializable] sealed class Road {public float ax,az,bx,bz;}
  [Test]
  public void TheRecordedWorkerAndItsThreePhysicalBlockersCanCompleteALocalColdRestart()
  {
   var frame=new GameObject("Four live workers from Native114",typeof(WorldView));
   try
   {
    var data=JsonUtility.FromJson<Data>(File.ReadAllText(Path.Combine(Application.dataPath,"VectorLogistics/Tests/Fixtures/M2WalkingGroup114.json")));Assert.That(data.frame,Is.EqualTo(41400));Assert.That(data.actors.Length,Is.EqualTo(361));Assert.That(data.solids.Length,Is.EqualTo(12910));
    var sim=TownLoadScenario.Create();while(sim.CurrentTick<data.tick)Assert.That(sim.Step().Advanced,Is.True);var state=sim.Capture().State;var world=frame.GetComponent<WorldView>();typeof(WorldView).GetField("state",Flags).SetValue(world,state);typeof(WorldView).GetField("presentationConfig",Flags).SetValue(world,sim.Config);typeof(WorldView).GetField("renderedDeck",Flags).SetValue(world,FreightSurface.Deck(state));var bridges=state.Freight.Links.Where(b=>b.Bridge&&!state.Buildings.Any(s=>s.Id==b.Id&&s.Stage!=Stage.Ready)).ToArray();typeof(WorldView).GetField("renderedBridges",Flags).SetValue(world,bridges);
    var land=(Func<Vector2,bool>)Delegate.CreateDelegate(typeof(Func<Vector2,bool>),world,typeof(WorldView).GetMethod("Walkable",Flags));var hint=(Func<Vector2,Vector2,Vector2?>)Delegate.CreateDelegate(typeof(Func<Vector2,Vector2,Vector2?>),world,typeof(WorldView).GetMethod("WalkHint",Flags));var heights=(Func<Vector2,Vector2,Vector2>)Delegate.CreateDelegate(typeof(Func<Vector2,Vector2,Vector2>),world,typeof(WorldView).GetMethod("WalkHeightRange",Flags));var traffic=new PresentationTraffic(frame.transform,world.GroundHeight,land,pedestrianHint:hint,terrainHeightRange:heights){ContinuousActorReservations=true};
    var ids=new long[]{10,12,16,1998};var sources=data.actors.Where(a=>ids.Contains(a.Id)).OrderBy(a=>a.Id).ToArray();Assert.That(sources.Length,Is.EqualTo(4));
    var add=(Action<PresentationTraffic.Box,long,bool>)Delegate.CreateDelegate(typeof(Action<PresentationTraffic.Box,long,bool>),traffic,typeof(PresentationTraffic).GetMethod("SolidLocal",Flags));PresentationTraffic.Box Box(Shape b,float pad)=>new PresentationTraffic.Box{Owner=b.Owner,Center=new Vector2(b.x,b.z),Half=new Vector2(b.hx,b.hz)+Vector2.one*pad,Yaw=b.Yaw,Bottom=b.Bottom,Top=b.Top,Reservation=b.Reservation};
    var shapes=data.solids.Select(b=>Box(b,0)).Concat(data.actors.Where(b=>!ids.Contains(b.Id)).Select(b=>Box(b.box,.03f))).ToArray();traffic.Begin();foreach(var b in shapes)add(b,b.Owner,b.Reservation);foreach(var r in data.roads)traffic.Road(new Vector3(r.ax,0,r.az),new Vector3(r.bx,0,r.bz));
    Vector3 V(float[] p)=>new Vector3(p[0],p[1],p[2]);foreach(var s in sources){Assert.That(s.Person,Is.True);var root=new GameObject("Recorded worker "+s.Id,typeof(VisualGeometry));root.transform.SetParent(frame.transform,false);root.GetComponent<VisualGeometry>().Body=new Bounds(V(s.bodyCenter),V(s.bodyHalf)*2);root.transform.position=new Vector3(s.position[0],0,s.position[1]);traffic.Bind(s.Id,root,root.transform.position,Quaternion.Euler(0,s.Yaw,0),true,false,s.Standing,1.4f,coherentWalk:true,preserveSpawn:true,trackWalking:s.TrackWalking);}
    traffic.End(false);var actors=traffic.Agents.OrderBy(a=>a.Id).ToArray();void Set(PresentationTraffic.Agent a,string n,object v)=>typeof(PresentationTraffic.Agent).GetField(n,Flags).SetValue(a,v);
    foreach(var a in actors){var s=sources.Single(s=>s.Id==a.Id);var m=data.motion.Single(s=>s.Id==a.Id);a.Position=new Vector2(s.position[0],s.position[1]);a.Yaw=s.Yaw;a.DesiredYaw=s.DesiredYaw;a.Goal=new Vector2(s.goal[0],s.goal[1]);a.Raw=a.Anchor=new Vector2(s.raw[0],s.raw[1]);a.Planned=new Vector2(s.planned[0],s.planned[1]);a.Standing=s.Standing;a.Waiting=s.Waiting;a.YieldTime=s.YieldTime;a.GoalUnavailable=m.GoalUnavailable;a.Blocked=m.Blocked;a.Replan=0;a.Path.Clear();a.Search=null;Set(a,"FullWalkRoute",m.FullWalkRoute);Set(a,"WalkProgressGoal",a.Raw);Set(a,"WalkClosest",m.WalkClosest);Set(a,"WalkNoProgress",m.WalkNoProgress);typeof(PresentationTraffic).GetMethod("Apply",Flags).Invoke(traffic,new object[]{a});Assert.That(traffic.StaticFree(a),Is.True);}
    var focus=actors.Single(a=>a.Id==16);var target=focus.Goal;typeof(PresentationTraffic).GetMethod("Plan",Flags).Invoke(traffic,new object[]{focus,true});var probe=Path.Combine(Application.dataPath,"../out/M2/evidence/walking-group114-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ")+".json");
    Directory.CreateDirectory(Path.GetDirectoryName(probe));
    for(int step=0;step<9000;step++)
    {
     var before=actors.Select(a=>a.Position).ToArray();if(step==0){traffic.Tick(1f/60,true,1);Assert.That(actors.Select(a=>a.Position),Is.EqualTo(before));}traffic.Tick(1f/60,false,1);
     for(int i=0;i<actors.Length;i++){Assert.That(Vector2.Distance(actors[i].Position,before[i]),Is.LessThan(1.4f/60*2.2f+.001f));Assert.That(traffic.StaticFree(actors[i]),Is.True);Assert.That(actors[i].Raw,Is.EqualTo(new Vector2(sources[i].raw[0],sources[i].raw[1])));for(int k=i+1;k<actors.Length;k++)Assert.That(actors[i].CurrentBox.Overlaps(actors[k].CurrentBox,.08f),Is.False);}
     if(step%1800==0)File.WriteAllText(probe.Replace(".json","-"+step+".json"),SystemJson.Write(new{step,target=new[]{target.x,target.y},actors=actors.Select(a=>traffic.Describe(a)).ToArray()}));
     if(Vector2.Distance(focus.Position,target)<.1f&&actors.All(a=>Vector2.Distance(a.Position,a.Goal)<.1f&&a.Search==null&&a.Path.Count==0&&a.YieldTime<=0))break;
    }
    File.WriteAllText(probe,SystemJson.Write(new{scope="Local cold restart:4 live workers,357 frozen physical peers. Frozen peers have no separate future goal reservations. Not the complete Native114 scene.",target=new[]{target.x,target.y},actors=actors.Select(a=>traffic.Describe(a)).ToArray(),context=traffic.NavigationContext()}));Assert.That(Vector2.Distance(focus.Position,target),Is.LessThan(.1f));foreach(var a in actors){Assert.That(Vector2.Distance(a.Position,a.Goal),Is.LessThan(.1f));Assert.That(a.Search,Is.Null);Assert.That(a.Path,Is.Empty);Assert.That(a.YieldTime,Is.Zero);}Assert.That(state.Tick,Is.EqualTo(data.tick));
   }
   finally{Object.DestroyImmediate(frame);}
  }
 }
}
