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
 public sealed class RecordedWalkingCrowdTests
 {
  const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
  [Serializable] sealed class Data {public int frame;public long tick;public Actor[] actors;public Shape[] solids;public Meta[] motion;public Road[] roads;}
  [Serializable] sealed class Actor {public long Id;public bool Person,Standing,TrackWalking;public float Yaw,DesiredYaw,YieldTime,Waiting;public float[] position,goal,raw,planned,bodyCenter,bodyHalf;public Shape box;}
  [Serializable] sealed class Shape {public long Owner;public float x,z,hx,hz,Yaw,Bottom,Top;public bool Reservation;}
  [Serializable] sealed class Meta {public long Id;public bool pending,Detour,FullWalkRoute,GoalUnavailable;public float WalkClosest,WalkNoProgress,Blocked,Replan;}
  [Serializable] sealed class Road {public float ax,az,bx,bz;}
  Data recorded;GameState stateTemplate;GameConfig configTemplate;
  [OneTimeSetUp]
  public void LoadTheRecordedWorld()
  {
   recorded=JsonUtility.FromJson<Data>(File.ReadAllText(Path.Combine(Application.dataPath,"VectorLogistics/Tests/Fixtures/M2WalkingCrowd115.json")));
   Assert.That(recorded.frame,Is.EqualTo(41400));Assert.That(recorded.actors.Length,Is.EqualTo(361));Assert.That(recorded.solids.Length,Is.EqualTo(12629));
   var sim=TownLoadScenario.Create();while(sim.CurrentTick<recorded.tick)Assert.That(sim.Step().Advanced,Is.True);stateTemplate=sim.Capture().State;configTemplate=sim.Config;
  }
  [TestCase(1)][TestCase(2)][TestCase(4)]
  public void TheFocusedWorkerCanCompleteTheRecordedCrowd(int speed)
  {
   var frame=new GameObject("All300 live workers from Native115",typeof(WorldView));
   try
   {
    var data=recorded;var state=CanonicalStateWriter.Clone(stateTemplate);var config=CanonicalStateWriter.Clone(configTemplate);var stateHash=CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(state));var world=frame.GetComponent<WorldView>();typeof(WorldView).GetField("state",Flags).SetValue(world,state);typeof(WorldView).GetField("presentationConfig",Flags).SetValue(world,config);typeof(WorldView).GetField("renderedDeck",Flags).SetValue(world,FreightSurface.Deck(state));var bridges=state.Freight.Links.Where(b=>b.Bridge&&!state.Buildings.Any(s=>s.Id==b.Id&&s.Stage!=Stage.Ready)).ToArray();typeof(WorldView).GetField("renderedBridges",Flags).SetValue(world,bridges);
    var land=(Func<Vector2,bool>)Delegate.CreateDelegate(typeof(Func<Vector2,bool>),world,typeof(WorldView).GetMethod("Walkable",Flags));var hint=(Func<Vector2,Vector2,Vector2?>)Delegate.CreateDelegate(typeof(Func<Vector2,Vector2,Vector2?>),world,typeof(WorldView).GetMethod("WalkHint",Flags));var heights=(Func<Vector2,Vector2,Vector2>)Delegate.CreateDelegate(typeof(Func<Vector2,Vector2,Vector2>),world,typeof(WorldView).GetMethod("WalkHeightRange",Flags));var traffic=new PresentationTraffic(frame.transform,world.GroundHeight,land,pedestrianHint:hint,terrainHeightRange:heights){ContinuousActorReservations=true};
    var ids=data.actors.Where(a=>a.Person).Select(a=>a.Id).ToArray();var sources=data.actors.Where(a=>ids.Contains(a.Id)).OrderBy(a=>a.Id).ToArray();Assert.That(sources.Length,Is.EqualTo(300));
    var add=(Action<PresentationTraffic.Box,long,bool>)Delegate.CreateDelegate(typeof(Action<PresentationTraffic.Box,long,bool>),traffic,typeof(PresentationTraffic).GetMethod("SolidLocal",Flags));PresentationTraffic.Box Box(Shape b,float pad)=>new PresentationTraffic.Box{Owner=b.Owner,Center=new Vector2(b.x,b.z),Half=new Vector2(b.hx,b.hz)+Vector2.one*pad,Yaw=b.Yaw,Bottom=b.Bottom,Top=b.Top,Reservation=b.Reservation};
    var shapes=data.solids.Select(b=>Box(b,0)).Concat(data.actors.Where(b=>!ids.Contains(b.Id)).Select(b=>Box(b.box,.03f))).ToArray();traffic.Begin();foreach(var b in shapes)add(b,b.Owner,b.Reservation);foreach(var r in data.roads)traffic.Road(new Vector3(r.ax,0,r.az),new Vector3(r.bx,0,r.bz));
    Vector3 V(float[] p)=>new Vector3(p[0],p[1],p[2]);foreach(var s in sources){Assert.That(s.Person,Is.True);var root=new GameObject("Recorded worker "+s.Id,typeof(VisualGeometry));root.transform.SetParent(frame.transform,false);root.GetComponent<VisualGeometry>().Body=new Bounds(V(s.bodyCenter),V(s.bodyHalf)*2);root.transform.position=new Vector3(s.position[0],0,s.position[1]);traffic.Bind(s.Id,root,root.transform.position,Quaternion.Euler(0,s.Yaw,0),true,false,s.Standing,1.4f,coherentWalk:true,preserveSpawn:true,trackWalking:s.TrackWalking);}
    traffic.End(false);var actors=traffic.Agents.OrderBy(a=>a.Id).ToArray();void Set(PresentationTraffic.Agent a,string n,object v)=>typeof(PresentationTraffic.Agent).GetField(n,Flags).SetValue(a,v);
    foreach(var a in actors){var s=sources.Single(s=>s.Id==a.Id);var m=data.motion.Single(s=>s.Id==a.Id);a.Position=new Vector2(s.position[0],s.position[1]);a.Yaw=s.Yaw;a.DesiredYaw=s.DesiredYaw;a.Goal=new Vector2(s.goal[0],s.goal[1]);a.Raw=a.Anchor=new Vector2(s.raw[0],s.raw[1]);a.Planned=new Vector2(s.planned[0],s.planned[1]);a.Standing=s.Standing;a.Waiting=s.Waiting;a.YieldTime=s.YieldTime;a.GoalUnavailable=m.GoalUnavailable;a.Blocked=m.Blocked;a.Replan=0;a.Path.Clear();a.Search=null;Set(a,"FullWalkRoute",m.FullWalkRoute);Set(a,"WalkProgressGoal",a.Raw);Set(a,"WalkClosest",m.WalkClosest);Set(a,"WalkNoProgress",m.WalkNoProgress);typeof(PresentationTraffic).GetMethod("Apply",Flags).Invoke(traffic,new object[]{a});Assert.That(traffic.StaticFree(a),Is.True);}
    var focus=actors.Single(a=>a.Id==16);var target=focus.Goal;typeof(PresentationTraffic).GetMethod("Plan",Flags).Invoke(traffic,new object[]{focus,true});var probe=Path.Combine(Application.dataPath,"../out/M2/evidence/recorded-walking-crowd116-s"+speed+"-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ")+".json");
    Directory.CreateDirectory(Path.GetDirectoryName(probe));
    int loans=0,goalChanges=0,movedFrames=0,envelopeContacts=0;float lastYield=focus.YieldTime;var lastGoal=focus.Goal;float yieldSeconds=0;
    for(int step=0;step<18000;step++)
    {
     var before=actors.Select(a=>a.Position).ToArray();if(step==0){traffic.Tick(1f/60,true,speed);Assert.That(actors.Select(a=>a.Position),Is.EqualTo(before));}traffic.Tick(1f/60,false,speed);if(focus.YieldTime>lastYield+.1f)loans++;if((focus.Goal-lastGoal).sqrMagnitude>.04f)goalChanges++;if(focus.YieldTime>0)yieldSeconds+=1f/60;if(focus.Position!=before[Array.IndexOf(actors,focus)])movedFrames++;lastYield=focus.YieldTime;lastGoal=focus.Goal;
     var checks=new System.Collections.Generic.Dictionary<Vector2Int,System.Collections.Generic.List<int>>();
     for(int i=0;i<actors.Length;i++)
     {
      var a=actors[i];Assert.That(Vector2.Distance(a.Position,before[i]),Is.LessThan(1.4f*speed/60*2.2f+.001f));if(step==0||a.Position!=before[i])
      {
       bool free=traffic.StaticFree(a);
       if(!free)
       {
        envelopeContacts++;var actual=a.BodyAt(a.Position,a.Yaw,world.GroundHeight(a.Root.position));float depth=shapes.Where(b=>!b.Reservation).Max(b=>actual.Depth(b));
        if(depth>.02501f)File.WriteAllText(probe.Replace(".json","-physical-failure.json"),SystemJson.Write(new{step,a.Id,depth,before=new[]{before[i].x,before[i].y},actor=traffic.Describe(a),context=traffic.NavigationContext()}));
        Assert.That(depth,Is.LessThanOrEqualTo(.02501f),"Physical static depth id="+a.Id+" step="+step);
       }
      }Assert.That(a.Raw,Is.EqualTo(new Vector2(sources[i].raw[0],sources[i].raw[1])));Assert.That(a.CurrentBox.Half.x,Is.LessThan(1));Assert.That(a.CurrentBox.Half.y,Is.LessThan(1));var cell=new Vector2Int(Mathf.FloorToInt(a.Position.x/4),Mathf.FloorToInt(a.Position.y/4));
      for(int dx=-1;dx<=1;dx++)for(int dz=-1;dz<=1;dz++)if(checks.TryGetValue(cell+new Vector2Int(dx,dz),out var peers))foreach(int k in peers)if(step==0||a.Position!=before[i]||actors[k].Position!=before[k])Assert.That(a.CurrentBox.Overlaps(actors[k].CurrentBox,.08f),Is.False);
      if(!checks.TryGetValue(cell,out var bucket))checks[cell]=bucket=new System.Collections.Generic.List<int>();bucket.Add(i);
     }
     if(step%1800==0)File.WriteAllText(probe.Replace(".json","-"+step+".json"),SystemJson.Write(new{speed,step,loans,goalChanges,movedFrames,envelopeContacts,yieldSeconds,target=new[]{target.x,target.y},actors=actors.Select(a=>traffic.Describe(a)).ToArray()}));
     if(Vector2.Distance(focus.Position,focus.Goal)<.1f&&Vector2.Distance(focus.Position,focus.Raw)<=16.801f&&focus.Search==null&&focus.Path.Count==0&&focus.YieldTime<=0&&!focus.GoalUnavailable)break;
    }
    File.WriteAllText(probe,SystemJson.Write(new{speed,loans,goalChanges,movedFrames,envelopeContacts,yieldSeconds,scope="Cold restart:all300 captured live people and their goal reservations,61 frozen road/machine bodies. No Core sync or road pose queues. Focus must complete current legal assembly goal within original16.8m radius, Raw unchanged. Not full Native115.",target=new[]{target.x,target.y},actors=actors.Select(a=>traffic.Describe(a)).ToArray(),context=traffic.NavigationContext()}));Assert.That(Vector2.Distance(focus.Position,focus.Goal),Is.LessThan(.1f));Assert.That(Vector2.Distance(focus.Position,focus.Raw),Is.LessThanOrEqualTo(16.801f));Assert.That(focus.GoalUnavailable,Is.False);Assert.That(focus.Search,Is.Null);Assert.That(focus.Path,Is.Empty);Assert.That(focus.YieldTime,Is.Zero);Assert.That(state.Tick,Is.EqualTo(data.tick));Assert.That(CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(state)),Is.EqualTo(stateHash),"Presentation cannot mutate any captured Core state");
   }
   finally{Object.DestroyImmediate(frame);}
  }
 }
}
