using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;
namespace VectorLogistics.Tests
{
 public sealed class MachineTrafficRoomTests
 {
  private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
  private static void Set(PresentationTraffic.Agent a,string n,object v)=>typeof(PresentationTraffic.Agent).GetField(n,Flags).SetValue(a,v);
  private static bool Flag(PresentationTraffic.Agent a,string n)=>(bool)typeof(PresentationTraffic.Agent).GetField(n,Flags).GetValue(a);
  private sealed class Scene:IDisposable
  {
   public readonly GameObject Frame=new GameObject("Construction machine facing a stopped road queue");public readonly PresentationTraffic Traffic;public readonly PresentationTraffic.Agent Machine,Front,Rear;
   public readonly Vector2 MachineGoal=new Vector2(48,56),FrontGoal=new Vector2(115.640007f,62.9200249f),RearGoal=new Vector2(79.725f,62.92002f);
   public Scene(string mode="blocked")
   {
    Traffic=new PresentationTraffic(Frame.transform,_=>2,_=>true){ContinuousActorReservations=mode!="legacy",AllowTerminalRoadYield=true};Traffic.Begin();Traffic.Road(new Vector3(0,0,64),new Vector3(124,0,64));
    var add=(Action<PresentationTraffic.Box,long,bool>)Delegate.CreateDelegate(typeof(Action<PresentationTraffic.Box,long,bool>),Traffic,typeof(PresentationTraffic).GetMethod("SolidLocal",Flags));
    foreach(var b in new[]{new PresentationTraffic.Box{Owner=201,Center=new Vector2(32.584713f,56.4163933f),Half=new Vector2(.99f,1.75f),Yaw=-147.796432f,Bottom=2.23f,Top=4.3f},new PresentationTraffic.Box{Owner=176,Center=new Vector2(31.9574013f,65.07999f),Half=new Vector2(.99f,1.75f),Yaw=270,Bottom=2.23f,Top=4.3f},new PresentationTraffic.Box{Owner=232,Center=new Vector2(35.64474f,65.07999f),Half=new Vector2(.99f,1.75f),Yaw=-90,Bottom=2.23f,Top=4.3f}})add(b,b.Owner,false);
    var starts=new[]{new Vector2(33.080513f,60.8114853f),new Vector2(31.1093216f,62.9200134f),new Vector2(24.6013279f,62.9200134f)};if(mode=="unrelated")starts[0]=new Vector2(50,50);
    var ids=new long[]{26,325,331};var yaws=new[]{262.335236f,90,89.99999f};
    for(int i=0;i<3;i++)
    {var root=new GameObject("Recorded body "+ids[i],typeof(VisualGeometry));root.transform.SetParent(Frame.transform,false);root.GetComponent<VisualGeometry>().Body=i==0?new Bounds(new Vector3(.00150001049f,1.62442493f,.8375f),new Vector3(1.0485f,1.824425f,2.4875f)*2):new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));Traffic.Bind(ids[i],root,new Vector3(starts[i].x,2,starts[i].y),Quaternion.Euler(0,yaws[i],0),false,i==0,false,i==0?4:8,pinnedRoute:i!=0);}
    Traffic.End(true);Machine=Traffic.Agents.Single(a=>a.Id==26);Front=Traffic.Agents.Single(a=>a.Id==325);Rear=Traffic.Agents.Single(a=>a.Id==331);
    for(int i=0;i<3;i++){var a=i==0?Machine:i==1?Front:Rear;a.Position=starts[i];a.Yaw=yaws[i];a.Raw=a.Anchor=a.Planned=a.Goal=i==0?MachineGoal:i==1?FrontGoal:RearGoal;a.DesiredYaw=i==0?262.335236f:90;a.Waiting=i==0?616:i==1?553:0;a.Standing=false;typeof(PresentationTraffic).GetMethod("Apply",Flags).Invoke(Traffic,new object[]{a});Assert.That(Traffic.StaticFree(a),Is.True,"Actual starting body is legal");}
    Set(Rear,"RoadYield",true);Set(Rear,"ShortRoadYield",true);Set(Rear,"YieldOrigin",new Vector2(26.1013279f,62.9200134f));Set(Rear,"YieldReturn",RearGoal);Set(Rear,"YieldReturnYaw",89.99999f);Set(Rear,"YieldSpot",Rear.Position);Set(Rear,"YieldSpotYaw",Rear.Yaw);Set(Rear,"YieldBlocker",Front.Id);Set(Rear,"YieldBlockerOrigin",new Vector2(30.6773281f,62.9200134f));Rear.Goal=Rear.Position;Rear.DesiredYaw=Rear.Yaw;Rear.Standing=true;
    Machine.Moving=mode=="moving";
    var actors=new[]{Machine,Front,Rear};for(int i=0;i<actors.Length;i++)for(int k=i+1;k<actors.Length;k++)Assert.That(actors[i].CurrentBox.Overlaps(actors[k].CurrentBox,.08f),Is.False,"All recorded starting bodies are disjoint");
   }
   public void Backoff()=>typeof(PresentationTraffic).GetMethod("BackoffBlockedRoad",Flags).Invoke(Traffic,new object[]{1f});
   public void Dispose()=>Object.DestroyImmediate(Frame);
  }
  [TestCase(1)][TestCase(2)][TestCase(4)]
  public void AStoppedRoadBodyCanLendVerifiedRoomToAnActualBlockingMachine(int speed)
  {
   using(var s=new Scene())
   {
    var actors=new[]{s.Machine,s.Front,s.Rear};var start=actors.Select(a=>a.Position).ToArray();s.Backoff();Assert.That(actors.Select(a=>a.Position).ToArray(),Is.EqualTo(start));
    Assert.That(Flag(s.Front,"ShortRoadYield"),Is.True,"A waiting free machine must be eligible for the same verified short gap as a turning road vehicle");Assert.That((long)typeof(PresentationTraffic.Agent).GetField("YieldBlocker",Flags).GetValue(s.Front),Is.EqualTo(s.Machine.Id));
    var paused=actors.Select(a=>a.Position).ToArray();s.Traffic.Tick(1f/60,true,speed);Assert.That(actors.Select(a=>a.Position).ToArray(),Is.EqualTo(paused));
    for(int step=0;step<7200;step++)
    {
     var before=actors.Select(a=>a.Position).ToArray();s.Traffic.Tick(1f/60,false,speed);
     for(int i=0;i<actors.Length;i++){Assert.That(Vector2.Distance(before[i],actors[i].Position),Is.LessThanOrEqualTo((i==0?4:8)*speed/60f*2.2f+.001f));Assert.That(s.Traffic.StaticFree(actors[i]),Is.True);for(int k=i+1;k<actors.Length;k++)Assert.That(actors[i].CurrentBox.Overlaps(actors[k].CurrentBox,.08f),Is.False);}
     if(Vector2.Distance(s.Machine.Position,s.MachineGoal)<.1f&&Vector2.Distance(s.Front.Position,s.FrontGoal)<.02f&&Vector2.Distance(s.Rear.Position,s.RearGoal)<.02f&&!Flag(s.Front,"RoadYield")&&!Flag(s.Rear,"RoadYield"))break;
    }
    Assert.That(Vector2.Distance(s.Machine.Position,s.MachineGoal),Is.LessThan(.1f));Assert.That(Vector2.Distance(s.Front.Position,s.FrontGoal),Is.LessThan(.02f));Assert.That(Vector2.Distance(s.Rear.Position,s.RearGoal),Is.LessThan(.02f));Assert.That(s.Machine.Raw,Is.EqualTo(s.MachineGoal));Assert.That(s.Front.Raw,Is.EqualTo(s.FrontGoal));Assert.That(s.Rear.Raw,Is.EqualTo(s.RearGoal));Assert.That(Flag(s.Front,"RoadYield")||Flag(s.Rear,"RoadYield"),Is.False);
   }
  }
  [TestCase("legacy")][TestCase("moving")][TestCase("unrelated")]
  public void OtherMachinesDoNotAcquireThisGap(string mode)
  {using(var s=new Scene(mode)){s.Backoff();Assert.That(Flag(s.Front,"ShortRoadYield"),Is.False);}}
 }
}
