using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;
namespace VectorLogistics.Tests
{
 public sealed class HeldEndpointRoomTests
 {
  private const BindingFlags Flags=BindingFlags.NonPublic|BindingFlags.Instance;
  private static void Set(PresentationTraffic.Agent a,string name,object value)=>typeof(PresentationTraffic.Agent).GetField(name,Flags).SetValue(a,value);
  private static bool Flag(PresentationTraffic.Agent a,string name)=>(bool)typeof(PresentationTraffic.Agent).GetField(name,Flags).GetValue(a);
  private sealed class Scene:IDisposable
  {
   public readonly GameObject Frame=new GameObject("Recorded99 gate endpoint and off-lane held truck");public readonly PresentationTraffic Traffic;public readonly PresentationTraffic.Agent Requester,Held;public readonly Vector2 HeldReturn=new Vector2(21.5363712f,62.3987732f);public readonly float HeldYaw=289.777832f;
   public Scene(string mode="blocked")
   {
    Traffic=new PresentationTraffic(Frame.transform,_=>0,_=>true){ContinuousActorReservations=mode!="legacy",AllowTerminalRoadYield=true};Traffic.Begin();Traffic.Road(new Vector3(0,0,64),new Vector3(124,0,64));
    var starts=new[]{new Vector2(17.8646755f,62.98181f),new Vector2(21.53638f,62.398777f)};if(mode=="unrelated")starts[0]+=Vector2.left*2;var yaws=new[]{138.159668f,-70.22218f};var ids=new long[]{331,155};
    for(int i=0;i<2;i++)
    {var root=new GameObject("Recorded truck "+ids[i],typeof(VisualGeometry));root.transform.SetParent(Frame.transform,false);root.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));Traffic.Bind(ids[i],root,new Vector3(starts[i].x,0,starts[i].y),Quaternion.Euler(0,yaws[i],0),false,false,i==1,8,pinnedRoute:true);}
    Traffic.End(true);Requester=Traffic.Agents.Single(a=>a.Id==331);Held=Traffic.Agents.Single(a=>a.Id==155);
    for(int i=0;i<2;i++){var a=i==0?Requester:Held;a.Position=starts[i];a.Yaw=yaws[i];typeof(PresentationTraffic).GetMethod("Apply",Flags).Invoke(Traffic,new object[]{a});}
    Requester.Raw=Requester.Goal=Requester.Anchor=Requester.Planned=mode=="unrelated"?new Vector2(10,58):new Vector2(17.9200077f,62.9200134f);Requester.DesiredYaw=90;Requester.Waiting=2;Requester.Standing=false;Requester.Path.Clear();Requester.Search=null;
    Held.Raw=Held.Goal=Held.Anchor=HeldReturn;Held.DesiredYaw=HeldYaw;Held.Standing=true;Held.Path.Clear();Held.Search=null;Set(Held,"AdmissionHold",mode!="not-held");
    Assert.That(Requester.CurrentBox.Overlaps(Held.CurrentBox,.08f),Is.False,"The exact recorded starting bodies are disjoint");
    if(mode=="blocked")Assert.That(Requester.At(Requester.Goal,90,0).Overlaps(Held.CurrentBox,.08f),Is.True,"The held body blocks the actual aligned endpoint");
   }
   public void Request()=>typeof(PresentationTraffic).GetMethod("RequestRoadYield",Flags).Invoke(Traffic,new object[]{Requester,8f});
   public void Dispose()=>Object.DestroyImmediate(Frame);
  }
  [TestCase(1)][TestCase(2)][TestCase(4)]
  public void AnActualHeldEndpointBlockerOffTheCanonicalLaneClearsThenRestoresItsPose(int speed)
  {
   using(var s=new Scene())
   {
    var positions=new[]{s.Requester.Position,s.Held.Position};s.Request();Assert.That(new[]{s.Requester.Position,s.Held.Position},Is.EqualTo(positions),"Planning does not move physical bodies");
    Assert.That(Flag(s.Held,"RoadYield"),Is.True,"The actual blocked endpoint must request room even1.601mfromroadaxis");Assert.That((Vector2)typeof(PresentationTraffic.Agent).GetField("YieldReturn",Flags).GetValue(s.Held),Is.EqualTo(s.HeldReturn));
    bool reached=false;var target=s.Requester.Raw;
    for(int step=0;step<2400;step++)
    {
     var before=new[]{s.Requester.Position,s.Held.Position};s.Traffic.UpdatePinnedGoal(s.Held.Id,new Vector3(s.HeldReturn.x,0,s.HeldReturn.y),Quaternion.Euler(0,s.HeldYaw,0),8,true,admissionHold:true);s.Traffic.Tick(1f/60,false,speed);
     var actors=new[]{s.Requester,s.Held};for(int i=0;i<2;i++){Assert.That(Vector2.Distance(before[i],actors[i].Position),Is.LessThanOrEqualTo(8*speed/60f*2.2f+.001f));Assert.That(s.Traffic.StaticFree(actors[i]),Is.True);}Assert.That(s.Requester.CurrentBox.Overlaps(s.Held.CurrentBox,.08f),Is.False);
     if(!reached&&Vector2.Distance(s.Requester.Position,target)<.02f&&Mathf.Abs(Mathf.DeltaAngle(s.Requester.Yaw,90))<.1f)
     {reached=true;target=new Vector2(36,62.9200134f);s.Traffic.UpdatePinnedGoal(s.Requester.Id,new Vector3(target.x,0,target.y),Quaternion.Euler(0,90,0),8,false);}
     if(reached&&Vector2.Distance(s.Requester.Position,target)<.02f&&Vector2.Distance(s.Held.Position,s.HeldReturn)<.02f&&Mathf.Abs(Mathf.DeltaAngle(s.Held.Yaw,s.HeldYaw))<.1f&&!Flag(s.Held,"RoadYield"))break;
    }
    Assert.That(reached,Is.True,"Finish the recorded endpoint before advancing its next road leg");Assert.That(Vector2.Distance(s.Requester.Position,target),Is.LessThan(.02f));Assert.That(Vector2.Distance(s.Held.Position,s.HeldReturn),Is.LessThan(.02f));Assert.That(Mathf.Abs(Mathf.DeltaAngle(s.Held.Yaw,s.HeldYaw)),Is.LessThan(.1f));Assert.That(s.Held.Raw,Is.EqualTo(s.HeldReturn));Assert.That(Flag(s.Held,"RoadYield"),Is.False);
   }
  }
  [TestCase("not-held")][TestCase("unrelated")][TestCase("legacy")]
  public void UnrelatedAndLegacyBodiesKeepTheirExistingEligibility(string mode)
  {using(var s=new Scene(mode)){s.Request();Assert.That(Flag(s.Held,"RoadYield"),Is.False);Assert.That(s.Held.Raw,Is.EqualTo(s.HeldReturn));}}
 }
}
