using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;
namespace VectorLogistics.Tests
{
 public sealed class MachineDistantWorksiteTests
 {
  const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
  [TestCase(1)][TestCase(2)][TestCase(4)]
  public void ATemporaryDistantWorkerDoesNotDiscardTheMachinesVerifiedApproach(int speed)
  {
   var frame=new GameObject("Distant occupied worksite and committed machine corner");
   try
   {
    var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};traffic.Begin();
    traffic.Solid(new Bounds(new Vector3(24,4,30),new Vector3(6,8,18)),900);
    var root=new GameObject("Full construction body",typeof(VisualGeometry));root.transform.SetParent(frame.transform,false);
    root.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(.0015000105f,1.6244249f,.8375f),new Vector3(1.0485f,1.824425f,2.4875f)*2);
    traffic.Bind(26,root,new Vector3(10,0,30),Quaternion.Euler(0,90,0),false,true,true,4,preserveSpawn:true);
    var person=new GameObject("Worker at the remote assembly marker",typeof(VisualGeometry));person.transform.SetParent(frame.transform,false);
    person.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1,0),new Vector3(.8f,2,.8f));
    traffic.Bind(100,person,new Vector3(80,0,30),Quaternion.identity,true,false,true,1);
    traffic.End(true);var machine=traffic.Agents.Single(a=>a.Id==26);var worker=traffic.Agents.Single(a=>a.Id==100);
    var raw=new Vector2(80,30);machine.Raw=machine.Anchor=machine.Goal=raw;machine.Planned=raw;machine.DesiredYaw=90;machine.Path.Clear();machine.Search=null;
    var sweep=typeof(PresentationTraffic).GetMethod("Sweep",Flags);var previous=machine.Position;
    var points=new[]{new Vector2(16,45),new Vector2(35,45),raw};
    foreach(var point in points){Assert.That((bool)sweep.Invoke(traffic,new object[]{machine,previous,90f,point,90f,false}),Is.True);machine.Path.Add(new PresentationTraffic.Waypoint{Position=point,Yaw=90});previous=point;}
    var corner=machine.Path[0].Position;var before=machine.Position;
    traffic.Tick(1f/60,true,speed);Assert.That(machine.Position,Is.EqualTo(before));
    traffic.Tick(1f/60,false,speed);
    Assert.That(machine.Path,Is.Not.Empty,"Remote endpoint occupancy must not erase a verified approach corner");Assert.That(machine.Path[0].Position,Is.EqualTo(corner));
    bool reachedCorner=false;
    for(int step=0;step<18000;step++)
    {
     before=machine.Position;traffic.Tick(1f/60,false,speed);Assert.That(Vector2.Distance(before,machine.Position),Is.LessThanOrEqualTo(4*speed/60f*2.2f+.001f));
     Assert.That(traffic.StaticFree(machine),Is.True);Assert.That(machine.CurrentBox.Overlaps(worker.CurrentBox,.08f),Is.False);
     reachedCorner|=Vector2.Distance(machine.Position,corner)<.05f;
     if(reachedCorner&&machine.Search==null&&machine.Path.Count==0&&Vector2.Distance(machine.Position,machine.Goal)<.1f)break;
    }
    Assert.That(reachedCorner,Is.True);Assert.That(Vector2.Distance(machine.Position,machine.Goal),Is.LessThan(.1f));Assert.That(Vector2.Distance(machine.Position,raw),Is.LessThanOrEqualTo(16.8f));Assert.That(machine.Raw,Is.EqualTo(raw));
    Assert.That(Vector2.Distance(worker.Position,worker.Raw),Is.LessThan(.1f));
   }
   finally{Object.DestroyImmediate(frame);}
  }
 }
}
