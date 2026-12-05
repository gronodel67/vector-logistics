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

 public sealed class MachineCrowdRouteTests

 {

  [Serializable] private sealed class Recorded {public int frame,solidCount;public bool workPoseChanges;public long tick;public Actor actor;public Shape[] solids,actors;}

  [Serializable] private sealed class Actor {public long Id;public float[] position,goal,raw,bodyCenter,bodyHalf;public float Yaw,DesiredYaw;public bool Standing;}

  [Serializable] private sealed class Shape {public long Owner;public float x,z,hx,hz,Yaw,Bottom,Top;public bool Reservation;}

  [TestCase("M2MachineCrowdRoute.json",41400)]

  [TestCase("M2MachineCrowdRoute97.json",19200)]

  [TestCase("M2MachineCrowdRoute103.json",40800)]

  [TestCase("M2MachineCrowdRoute105.json",40800)]

  [TestCase("M2MachineCrowdRoute108.json",40800)]

  public void DynamicMachineSearchEscapesTheRecordedCrowdAndKeepsEveryPhysicalBody(string fixture,int recordedFrame)

  {

   var frame=new GameObject("Recorded machine96 crowd",typeof(WorldView));var root=new GameObject("Construction machine",typeof(VisualGeometry));root.transform.SetParent(frame.transform,false);

   try

   {

    var data=JsonUtility.FromJson<Recorded>(File.ReadAllText(Path.Combine(Application.dataPath,"VectorLogistics/Tests/Fixtures/"+fixture)));

    Assert.That(data.frame,Is.EqualTo(recordedFrame));if(data.solidCount>0)Assert.That(data.solids.Length,Is.EqualTo(data.solidCount));else Assert.That(data.solids.Length,Is.GreaterThan(13000));Assert.That(data.actors.Length,Is.EqualTo(360));

    var sim=TownLoadScenario.Create();long recordedTick=data.tick==0?310:data.tick;while(sim.CurrentTick<recordedTick)Assert.That(sim.Step().Advanced,Is.True);var state=sim.Capture().State;var world=frame.GetComponent<WorldView>();var flags=BindingFlags.Instance|BindingFlags.NonPublic;

    typeof(WorldView).GetField("state",flags).SetValue(world,state);typeof(WorldView).GetField("presentationConfig",flags).SetValue(world,sim.Config);typeof(WorldView).GetField("renderedDeck",flags).SetValue(world,FreightSurface.Deck(state));

    var bridges=state.Freight.Links.Where(b=>b.Bridge&&!state.Buildings.Any(s=>s.Id==b.Id&&s.Stage!=Stage.Ready)).ToArray();typeof(WorldView).GetField("renderedBridges",flags).SetValue(world,bridges);

    var land=(Func<Vector2,bool>)Delegate.CreateDelegate(typeof(Func<Vector2,bool>),world,typeof(WorldView).GetMethod("Walkable",flags));

    var routeHint=(Func<Vector2,Vector2,Vector2?>)Delegate.CreateDelegate(typeof(Func<Vector2,Vector2,Vector2?>),world,typeof(WorldView).GetMethod("WalkHint",flags));
    var traffic=new PresentationTraffic(frame.transform,world.GroundHeight,land,p=>land(p)&&!bridges.Any(b=>b.Mode==TransportMode.Rail&&FreightSurface.Interior(b,new CellPos(Mathf.RoundToInt(p.x/4),Mathf.RoundToInt(p.y/4)))),routeHint){ContinuousActorReservations=true};

    var add=(Action<PresentationTraffic.Box,long,bool>)Delegate.CreateDelegate(typeof(Action<PresentationTraffic.Box,long,bool>),traffic,typeof(PresentationTraffic).GetMethod("SolidLocal",flags));

    PresentationTraffic.Box Box(Shape b,float padding)=>new PresentationTraffic.Box{Owner=b.Owner,Center=new Vector2(b.x,b.z),Half=new Vector2(b.hx,b.hz)+Vector2.one*padding,Yaw=b.Yaw,Bottom=b.Bottom,Top=b.Top,Reservation=b.Reservation};
    // Frozen actors are queried as static solids with margin .05. Their
    // extra .03 in both local directions conservatively retains the live
    // dynamic .08 separation on every SAT axis; original solids stay exact.
    var shapes=data.solids.Select(b=>Box(b,0)).Concat(data.actors.Select(b=>Box(b,.03f))).ToArray();traffic.Begin();foreach(var box in shapes)add(box,box.Owner,box.Reservation);

    Vector3 V(float[] p)=>new Vector3(p[0],p[1],p[2]);var source=data.actor;root.GetComponent<VisualGeometry>().Body=new Bounds(V(source.bodyCenter),V(source.bodyHalf)*2);

    var start=new Vector3(source.position[0],0,source.position[1]);root.transform.position=start;

    traffic.Bind(source.Id,root,start,Quaternion.Euler(0,source.Yaw,0),false,true,false,4,preserveSpawn:true);traffic.End(false);var actor=traffic.Agents.Single();

    actor.Position=new Vector2(source.position[0],source.position[1]);actor.Yaw=source.Yaw;typeof(PresentationTraffic).GetMethod("Apply",flags).Invoke(traffic,new object[]{actor});actor.Goal=new Vector2(source.goal[0],source.goal[1]);actor.Raw=actor.Anchor=new Vector2(source.raw[0],source.raw[1]);actor.DesiredYaw=source.DesiredYaw;actor.Standing=source.Standing;actor.Path.Clear();actor.Search=null;

    Assert.That(traffic.StaticFree(actor),Is.True,"Exact recorded start must be legal against terrain and all frozen bodies");
    // Core may be stopped while another body arrives at this worksite.
    // Advance the same presentation tick that must revalidate its free pose.
    traffic.Tick(1f/60,false,1);actor.Path.Clear();actor.Search=null;
    var clear=typeof(PresentationTraffic).GetMethod("Clear",flags);
    Assert.That((bool)clear.Invoke(traffic,new object[]{actor,actor.Goal,actor.DesiredYaw,true,true,Vector2.zero,false}),Is.True,"A stopped free machine must refresh an occupied worksite goal while keeping its Raw marker");

    var probe=Path.Combine(Application.dataPath,"../out/M2/evidence/machine-route-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ")+".json");
    File.WriteAllText(probe,SystemJson.Write(new{recordedFrame,position=new[]{actor.Position.x,actor.Position.y},goal=new[]{actor.Goal.x,actor.Goal.y},raw=new[]{actor.Raw.x,actor.Raw.y},actor.Yaw,actor.DesiredYaw,actor.Standing,fixture}));Debug.Log("MachineRouteProbe: "+probe);
    typeof(PresentationTraffic).GetMethod("Plan",flags).Invoke(traffic,new object[]{actor,true});var search=actor.Search;int units=0;while(search.MoveNext())Assert.That(++units,Is.LessThan(200000));actor.Search=null;

    Assert.That(actor.Path,Is.Not.Empty,"The dynamic search must find an executable route rather than repeat the exhausted local window; nodes="+actor.SearchNodes);

    var target=actor.Goal;for(int step=0;step<36000;step++)

    {

     var before=actor.Position;traffic.Tick(1f/60,false,step<1200?1:step<2400?2:4);Assert.That(Vector2.Distance(before,actor.Position),Is.LessThan(.8f));Assert.That(traffic.StaticFree(actor),Is.True,"Retain all recorded bodies at every executed pose");

     if(data.workPoseChanges)
     {
      if((actor.Position-actor.Goal).sqrMagnitude<.01f&&actor.Path.Count==0&&actor.Search==null&&(actor.Position-actor.Raw).sqrMagnitude<=16.8f*16.8f+.01f)break;
     }
     else if((actor.Position-target).sqrMagnitude<.01f&&actor.Path.Count==0)break;

    }

    File.WriteAllText(probe.Replace(".json","-final.json"),SystemJson.Write(new{target=new[]{target.x,target.y},actor=traffic.Describe(actor),context=traffic.NavigationContext()}));
    if(data.workPoseChanges)
    {
     Assert.That(Vector2.Distance(actor.Position,actor.Goal),Is.LessThan(.1f));Assert.That(actor.Search,Is.Null);Assert.That(actor.Path,Is.Empty);Assert.That(Vector2.Distance(actor.Position,actor.Raw),Is.LessThanOrEqualTo(16.8f+.001f));
    }
    else Assert.That(Vector2.Distance(actor.Position,target),Is.LessThan(.1f));Assert.That(actor.Raw,Is.EqualTo(new Vector2(source.raw[0],source.raw[1])));Assert.That(state.Tick,Is.EqualTo(recordedTick));

   }

   finally{Object.DestroyImmediate(frame);}

  }

 }

}

