using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;
namespace VectorLogistics.Tests
{
 public sealed class PinnedEndpointPassageTests
 {
  private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
  private sealed class Scene:IDisposable
  {
   public readonly GameObject Frame=new GameObject("Small101 recorded final turn and worker");public readonly PresentationTraffic Traffic;public readonly PresentationTraffic.Agent Truck,Worker;
   public readonly Vector2 Target=new Vector2(52.4999924f,81.0799942f),WorkerRaw=new Vector2(55.9999924f,80.00001f);
   public Scene(string mode="blocked")
   {
    Traffic=new PresentationTraffic(Frame.transform,_=>2,_=>true){ContinuousActorReservations=mode!="legacy"};Traffic.Begin();Traffic.Road(new Vector3(0,0,80),new Vector3(100,0,80));
    if(mode=="static")Traffic.Solid(new Bounds(new Vector3(50.95f,3.2f,81.08f),new Vector3(.1f,2.4f,.1f)),700);
    var truck=new GameObject("Recorded truck24",typeof(VisualGeometry));truck.transform.SetParent(Frame.transform,false);truck.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
    var worker=new GameObject("Recorded worker1113",typeof(VisualGeometry));worker.transform.SetParent(Frame.transform,false);worker.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.01f,.07f),new Vector3(.84f,2.02f,1.02f));
    var start=new Vector2(52.4092865f,80.04714f);var person=new Vector2(52.6679077f,82.55681f);if(mode=="unrelated")person+=Vector2.right*4;
    Traffic.Bind(24,truck,new Vector3(start.x,2,start.y),Quaternion.Euler(0,5.01894045f,0),false,false,false,8,pinnedRoute:true);
    Traffic.Bind(1113,worker,new Vector3(person.x,2,person.y),Quaternion.Euler(0,15.3138771f,0),true,false,true,4,coherentWalk:true);Traffic.End(true);
    Truck=Traffic.Agents.Single(a=>a.Id==24);Worker=Traffic.Agents.Single(a=>a.Id==1113);
    void Pose(PresentationTraffic.Agent a,Vector2 p,float yaw){a.Position=p;a.Yaw=yaw;typeof(PresentationTraffic).GetMethod("Apply",Flags).Invoke(Traffic,new object[]{a});Assert.That(Traffic.StaticFree(a),Is.True,"Recorded starting pose remains legal");}
    Pose(Truck,start,5.01894045f);Pose(Worker,person,15.3138771f);Truck.Raw=Truck.Anchor=Truck.Planned=Truck.Goal=Target;Truck.DesiredYaw=270;Truck.Standing=false;Truck.Waiting=0;Truck.Path.Clear();Truck.Search=null;
    // The live101truck was already trying this verified backward leg while
    // its actual final footprint, rather than the reverse, was occupied.
    Truck.Path.Add(new PresentationTraffic.Waypoint{Position=new Vector2(52.1906f,77.5567f),Yaw=5.01894045f});Truck.Detour=true;
    Worker.Raw=Worker.Anchor=Worker.Planned=WorkerRaw;Worker.Goal=person;Worker.DesiredYaw=Worker.Yaw;Worker.Standing=true;Worker.YieldTime=Worker.Waiting=0;Worker.Path.Clear();Worker.Search=null;
    Assert.That(Truck.CurrentBox.Overlaps(Worker.CurrentBox,.08f),Is.False);if(mode=="blocked")Assert.That(Truck.At(Target,270,2).Overlaps(Worker.CurrentBox,.08f),Is.True);
   }
   public void Dispose()=>Object.DestroyImmediate(Frame);
  }
  [TestCase(1)][TestCase(2)][TestCase(4)]
  public void AFinalFootprintOccupantYieldsBeforeAnObsoleteReverseRepeats(int speed)
  {
   using(var s=new Scene())
   {
    var frozen=new[]{s.Truck.Position,s.Worker.Position};s.Traffic.Tick(1f/60,true,speed);Assert.That(new[]{s.Truck.Position,s.Worker.Position},Is.EqualTo(frozen));Assert.That(s.Worker.YieldTime,Is.Zero);
    s.Traffic.Tick(1f/60,false,speed);Assert.That(s.Worker.YieldTime,Is.GreaterThan(0),"Request the actual aligned endpoint occupant before repeating a reverse that cannot clear that person");
    for(int step=0;step<10800;step++)
    {
     var before=new[]{s.Truck.Position,s.Worker.Position};s.Traffic.Tick(1f/60,false,speed);Assert.That(Vector2.Distance(before[0],s.Truck.Position),Is.LessThanOrEqualTo(8*speed/60f*2.2f+.001f));Assert.That(Vector2.Distance(before[1],s.Worker.Position),Is.LessThanOrEqualTo(4*speed/60f*2.2f+.001f));Assert.That(s.Traffic.StaticFree(s.Truck)&&s.Traffic.StaticFree(s.Worker),Is.True);Assert.That(s.Truck.CurrentBox.Overlaps(s.Worker.CurrentBox,.08f),Is.False);
     if(Vector2.Distance(s.Truck.Position,s.Target)<.025f&&Mathf.Abs(Mathf.DeltaAngle(s.Truck.Yaw,270))<.1f&&s.Worker.YieldTime<=0&&s.Worker.Search==null&&s.Worker.Path.Count==0&&Vector2.Distance(s.Worker.Position,s.Worker.Goal)<.1f)break;
    }
    Assert.That(Vector2.Distance(s.Truck.Position,s.Target),Is.LessThan(.025f));Assert.That(Mathf.Abs(Mathf.DeltaAngle(s.Truck.Yaw,270)),Is.LessThan(.1f));Assert.That(s.Truck.Raw,Is.EqualTo(s.Target));Assert.That(s.Worker.Raw,Is.EqualTo(s.WorkerRaw));Assert.That(s.Worker.YieldTime,Is.Zero);Assert.That(Vector2.Distance(s.Worker.Position,s.Worker.Goal),Is.LessThan(.1f));Assert.That(s.Worker.GoalUnavailable,Is.False);
   }
  }
  [TestCase("legacy")][TestCase("unrelated")][TestCase("static")]
  public void AnUnrelatedOrInvalidEndpointKeepsTheExistingPassageRules(string mode)
  {using(var s=new Scene(mode)){s.Traffic.Tick(1f/60,false,1);Assert.That(s.Worker.YieldTime,Is.Zero);Assert.That(s.Worker.Raw,Is.EqualTo(s.WorkerRaw));}}
 }
}
