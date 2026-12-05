using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;
namespace VectorLogistics.Tests
{
 public sealed class MachineRouteHintTests
 {
  private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
  private sealed class Scene:IDisposable
  {
   public readonly GameObject Frame=new GameObject("Machine following a dry route around a long wall");public readonly PresentationTraffic Traffic;public readonly PresentationTraffic.Agent Machine;public readonly Vector2 Target=new Vector2(80,20);public int HintCalls;public readonly PresentationTraffic.Box Wall;
   public Scene(string mode="open")
   {
    var bounds=new Bounds(new Vector3(44,4,mode=="invalid"?260:44),new Vector3(6,8,mode=="invalid"?560:128));Wall=new PresentationTraffic.Box{Owner=900,Center=new Vector2(bounds.center.x,bounds.center.z),Half=new Vector2(bounds.extents.x,bounds.extents.z),Bottom=0,Top=8};
    Vector2? Hint(Vector2 from,Vector2 target)
    {
     HintCalls++;if(mode=="invalid")return new Vector2(44,20);
     // A read-only cell-level route may leave the direct search band. It is
     // deliberately no proof of body clearance; every corner still sweeps.
     var corner=from.x<50&&from.y<115.6f?new Vector2(12,116):from.x<79.6f?new Vector2(80,116):target;
     return Vector2.MoveTowards(from,corner,12);
    }
    Traffic=new PresentationTraffic(Frame.transform,_=>0,_=>true,_=>true,Hint){ContinuousActorReservations=mode!="legacy"};Traffic.Begin();Traffic.Solid(bounds,900);
    var root=new GameObject("Full construction body",typeof(VisualGeometry));root.transform.SetParent(Frame.transform,false);root.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(.0015000105f,1.6244249f,.8375f),new Vector3(1.0485f,1.824425f,2.4875f)*2);
    var start=new Vector3(mode=="invalid"?32:12,0,20);root.transform.position=start;Traffic.Bind(26,root,start,Quaternion.Euler(0,90,0),false,true,false,4,preserveSpawn:true);Traffic.End(false);Machine=Traffic.Agents.Single();Machine.Position=new Vector2(start.x,start.z);Machine.Yaw=90;typeof(PresentationTraffic).GetMethod("Apply",Flags).Invoke(Traffic,new object[]{Machine});Machine.Raw=Machine.Anchor=Machine.Goal=Target;Machine.DesiredYaw=90;Machine.Path.Clear();Machine.Search=null;Assert.That(Traffic.StaticFree(Machine),Is.True);
   }
   public void Plan(){typeof(PresentationTraffic).GetMethod("Plan",Flags).Invoke(Traffic,new object[]{Machine,false});var search=Machine.Search;int units=0;while(search.MoveNext())Assert.That(++units,Is.LessThan(200000));Machine.Search=null;}
   public void Dispose()=>Object.DestroyImmediate(Frame);
  }
  [TestCase(1)][TestCase(2)][TestCase(4)]
  public void AFreeMachineUsesVerifiedShortLegsAroundAnObstacleOutsideItsDirectBand(int speed)
  {
   using(var s=new Scene())
   {
    s.Plan();Assert.That(s.Machine.Path,Is.Not.Empty,"A dry route beyond the direct48msearchband needs executable full-body corners");Assert.That(s.Machine.Raw,Is.EqualTo(s.Target));Assert.That(s.Machine.Goal,Is.EqualTo(s.Target),"A route hint is not a replacement destination");
    var pause=s.Machine.Position;s.Traffic.Tick(1f/60,true,speed);Assert.That(s.Machine.Position,Is.EqualTo(pause));
    for(int step=0;step<36000;step++)
    {
     var before=s.Machine.Position;s.Traffic.Tick(1f/60,false,speed);Assert.That(Vector2.Distance(before,s.Machine.Position),Is.LessThanOrEqualTo(4*speed/60f*2.2f+.001f));Assert.That(s.Traffic.StaticFree(s.Machine),Is.True);Assert.That(s.Machine.CurrentBox.Overlaps(s.Wall,.025f),Is.False);
     if(Vector2.Distance(s.Machine.Position,s.Target)<.1f&&s.Machine.Path.Count==0)break;
    }
    Assert.That(Vector2.Distance(s.Machine.Position,s.Target),Is.LessThan(.1f));Assert.That(s.Machine.Raw,Is.EqualTo(s.Target));Assert.That(s.HintCalls,Is.GreaterThan(0));
   }
  }
  [TestCase("legacy")][TestCase("invalid")]
  public void LegacyAndAnInvalidHintDoNotCreateAPassageThroughAClosedRoute(string mode)
  {using(var s=new Scene(mode)){var before=s.Machine.Position;s.Plan();Assert.That(s.Machine.Path,Is.Empty);Assert.That(s.Machine.Position,Is.EqualTo(before));Assert.That(s.Machine.Raw,Is.EqualTo(s.Target));if(mode=="legacy")Assert.That(s.HintCalls,Is.Zero);}}
 }
}
