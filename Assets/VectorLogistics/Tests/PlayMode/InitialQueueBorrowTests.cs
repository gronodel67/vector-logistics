using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;
namespace VectorLogistics.Tests
{
 public sealed class InitialQueueBorrowTests
 {
  private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
  private static void Set(PresentationTraffic.Agent a,string name,object value)=>typeof(PresentationTraffic.Agent).GetField(name,Flags).SetValue(a,value);
  private static bool Flag(PresentationTraffic.Agent a,string name)=>(bool)typeof(PresentationTraffic.Agent).GetField(name,Flags).GetValue(a);
  private sealed class Scene:IDisposable
  {
   public readonly GameObject Frame=new GameObject("Recorded packed queue with no first reverse gap");public readonly PresentationTraffic Traffic;public readonly PresentationTraffic.Agent[] Actors;public readonly Vector2[] Returns;
   public Scene(bool dense=true,bool closed=false)
   {
    Traffic=new PresentationTraffic(Frame.transform,_=>0,_=>true){ContinuousActorReservations=dense};Traffic.Begin();Traffic.Road(new Vector3(0,0,64),new Vector3(160,0,64));
    // The rear has a clear straight half-metre but no shoulder; the current
    // body and every subsequent swept pose must keep both side walls clear.
    Traffic.Solid(new Bounds(new Vector3(138.5f,2,60.15f),new Vector3(63,4,.1f)),900);
    Traffic.Solid(new Bounds(new Vector3(138.5f,2,69.5f),new Vector3(63,4,.1f)),901);
    var starts=new[]{new Vector2(103.273895f,63.86042f),new Vector2(106.858925f,65.0799942f),new Vector2(110.499992f,65.0799942f),new Vector2(114.499992f,65.0799942f)};
    var ids=new long[]{245,272,307,300};var yaws=new[]{41.2475662f,270,270,270};Returns=new[]{new Vector2(105.07998f,65.92002f),new Vector2(92.01598f,65.0799942f),new Vector2(100.449f,65.0799942f),new Vector2(104.269005f,65.0799942f)};
    for(int i=0;i<starts.Length;i++)
    {var root=new GameObject("Recorded truck "+ids[i],typeof(VisualGeometry));root.transform.SetParent(Frame.transform,false);root.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));Traffic.Bind(ids[i],root,new Vector3(starts[i].x,0,starts[i].y),Quaternion.Euler(0,yaws[i],0),false,false,false,8,pinnedRoute:true);}
    Traffic.End(true);Actors=ids.Select(id=>Traffic.Agents.Single(a=>a.Id==id)).ToArray();
    for(int i=0;i<Actors.Length;i++)
    {var a=Actors[i];a.Position=starts[i];a.Yaw=yaws[i];a.Raw=a.Anchor=a.Planned=a.Goal=Returns[i];a.DesiredYaw=i==0?0:270;a.Waiting=i==2?487:482;a.Standing=false;Set(a,"BackoffTurn",i==2?0L:i==1?1L:2L);typeof(PresentationTraffic).GetMethod("Apply",Flags).Invoke(Traffic,new object[]{a});Assert.That(Traffic.StaticFree(a),Is.True);}
    Actors[0].DesignatedBay=true;
    var rear=Actors[3];Set(rear,"RoadYield",true);Set(rear,"ShortRoadYield",true);Set(rear,"YieldOrigin",new Vector2(107.999992f,65.0799942f));Set(rear,"YieldReturn",Returns[3]);Set(rear,"YieldReturnYaw",270f);Set(rear,"YieldSpot",rear.Position);Set(rear,"YieldSpotYaw",270f);Set(rear,"YieldBlocker",Actors[2].Id);Set(rear,"YieldBlockerOrigin",Actors[2].Position);rear.Goal=rear.Position;rear.DesiredYaw=270;rear.Standing=true;rear.Waiting=0;
    if(closed)Traffic.Solid(new Bounds(new Vector3(116.8f,2,65.08f),new Vector3(.1f,4,3)),902);
    for(int i=0;i<Actors.Length;i++)for(int k=i+1;k<Actors.Length;k++)Assert.That(Actors[i].CurrentBox.Overlaps(Actors[k].CurrentBox,.08f),Is.False,"Recorded starting bodies are disjoint");
   }
   public void Backoff()=>typeof(PresentationTraffic).GetMethod("BackoffBlockedRoad",Flags).Invoke(Traffic,new object[]{1f});
   public void Dispose()=>Object.DestroyImmediate(Frame);
  }
  [TestCase(1)][TestCase(2)][TestCase(4)]
  public void AQueueCanStartItsFirstBorrowedReverseThenCompleteEveryOriginalPose(int speed)
  {
   using(var s=new Scene())
   {
    var start=s.Actors.Select(a=>a.Position).ToArray();s.Backoff();Assert.That(s.Actors.Select(a=>a.Position).ToArray(),Is.EqualTo(start),"Planning never moves a physical body");
    Assert.That(Flag(s.Actors[2],"RoadYield")&&Flag(s.Actors[2],"ShortRoadYield"),Is.True,"The packed queue must be able to start a verified loan without an already free first retreat");
    bool leadFinished=false;
    for(int step=0;step<7200;step++)
    {
     var before=s.Actors.Select(a=>a.Position).ToArray();s.Traffic.Tick(1f/60,false,speed);
     for(int i=0;i<s.Actors.Length;i++)
     {var a=s.Actors[i];Assert.That(Vector2.Distance(before[i],a.Position),Is.LessThanOrEqualTo(8*speed/60f*2.2f+.001f));Assert.That(s.Traffic.StaticFree(a),Is.True);for(int k=i+1;k<s.Actors.Length;k++)Assert.That(a.CurrentBox.Overlaps(s.Actors[k].CurrentBox,.08f),Is.False);}
     if(!leadFinished&&Vector2.Distance(s.Actors[0].Position,s.Returns[0])<.02f&&Mathf.Abs(Mathf.DeltaAngle(s.Actors[0].Yaw,0))<.1f)
     {leadFinished=true;s.Returns[0]=new Vector2(105.07998f,85);s.Traffic.UpdatePinnedGoal(s.Actors[0].Id,new Vector3(s.Returns[0].x,0,s.Returns[0].y),Quaternion.identity,8,false);}
     if(leadFinished&&s.Actors.Select((a,i)=>Vector2.Distance(a.Position,s.Returns[i])<.02f&&!Flag(a,"RoadYield")).All(x=>x))break;
    }
    var probe=System.IO.Path.Combine(Application.dataPath,"../out/M2/evidence/initial-queue-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ")+"-speed-"+speed+".json");
    System.IO.File.WriteAllText(probe,VectorLogistics.Infrastructure.SystemJson.Write(new{speed,leadFinished,agents=s.Actors.Select(a=>s.Traffic.Describe(a)).ToArray(),context=s.Traffic.NavigationContext()}));Debug.Log("InitialQueueProbe: "+probe);
    Assert.That(leadFinished,Is.True);for(int i=0;i<s.Actors.Length;i++){Assert.That(Vector2.Distance(s.Actors[i].Position,s.Returns[i]),Is.LessThan(.02f),"Finish original target "+s.Actors[i].Id);Assert.That(s.Actors[i].Raw,Is.EqualTo(s.Returns[i]));Assert.That(Flag(s.Actors[i],"RoadYield"),Is.False);}
   }
  }
  [TestCase(false,false)][TestCase(true,true)]
  public void LegacyAndClosedRearDoNotStartAnUnverifiedLoan(bool dense,bool closed)
  {
   using(var s=new Scene(dense,closed))
   {var raw=s.Actors.Select(a=>a.Raw).ToArray();s.Backoff();Assert.That(Flag(s.Actors[2],"ShortRoadYield"),Is.False);Assert.That(s.Actors.Select(a=>a.Raw).ToArray(),Is.EqualTo(raw));}
  }
 }
}

