using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class TrainCourtesyTests
    {
        [UnityTest]
        public IEnumerator AWorkerYieldsToTheTrainAndReturnsAfterItPasses()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;
            var host=Object.FindFirstObjectByType<GameHost>();host.InstallSimulation(TownLoadScenario.Create());host.SetSpeed(0);
            var world=host.World;world.ManualPresentation=true;world.Paused=false;world.SimulationSpeed=1;
            var flags=BindingFlags.Instance|BindingFlags.NonPublic;var trafficField=typeof(WorldView).GetField("traffic",flags);var previousTraffic=world.Traffic;
            var models=(IDictionary)typeof(WorldView).GetField("freightObjects",flags).GetValue(world);
            object selected=null;
            foreach(DictionaryEntry entry in models)
            {
                var type=entry.Value.GetType();if(type.GetField("Wheels").GetValue(entry.Value)==null||(bool)type.GetField("Road").GetValue(entry.Value))continue;
                var path=type.GetField("RailPath").GetValue(entry.Value);path.GetType().GetMethod("Clear").Invoke(path,null);
                if(selected==null)selected=entry.Value;
            }
            Assert.That(selected,Is.Not.Null,"The real load fixture must supply a train");
            var modelType=selected.GetType();var cab=((GameObject)modelType.GetField("Root").GetValue(selected)).transform;
            var wagon=(Transform)modelType.GetField("Wagon").GetValue(selected);
            var person=new GameObject("Frozen-core crossing",typeof(VisualGeometry));person.transform.SetParent(world.transform,false);
            person.GetComponent<VisualGeometry>().Body=new Bounds(Vector3.up,new Vector3(1,2,1));
            var traffic=new PresentationTraffic(world.transform,_=>0,_=>true){ContinuousActorReservations=true};trafficField.SetValue(world,traffic);
            try
            {
                cab.SetPositionAndRotation(world.transform.TransformPoint(new Vector3(220,0,280)),world.transform.rotation*Quaternion.Euler(0,90,0));
                wagon.SetPositionAndRotation(world.transform.TransformPoint(new Vector3(216,0,280)),cab.rotation);
                traffic.Begin();
                typeof(WorldView).GetMethod("FreightSolids",flags).Invoke(world,new object[]{false});
                traffic.Bind(999999,person,world.transform.TransformPoint(new Vector3(240,0,280)),world.transform.rotation*Quaternion.Euler(0,90,0),true,false,true,4,coherentWalk:true,trackWalking:true);traffic.End(true);
                traffic.UpdatePinnedGoal(999999,world.transform.TransformPoint(new Vector3(240,0,280)),world.transform.rotation*Quaternion.Euler(0,90,0),4,true);
                var destination=world.transform.TransformPoint(new Vector3(260,0,280));var wagonDestination=world.transform.TransformPoint(new Vector3(256,0,280));
                var poseType=modelType.GetNestedType("RailPose",BindingFlags.Public|BindingFlags.NonPublic);var pose=System.Activator.CreateInstance(poseType);
                poseType.GetField("Tick").SetValue(pose,host.State.Tick);poseType.GetField("Cab").SetValue(pose,destination);poseType.GetField("Wagon").SetValue(pose,wagonDestination);
                poseType.GetField("CabHeading").SetValue(pose,cab.rotation);poseType.GetField("WagonHeading").SetValue(pose,wagon.rotation);poseType.GetField("End").SetValue(pose,true);
                modelType.GetField("Target").SetValue(selected,destination);modelType.GetField("WagonTarget").SetValue(selected,wagonDestination);
                var queued=modelType.GetField("RailPath").GetValue(selected);queued.GetType().GetMethod("Enqueue").Invoke(queued,new[]{pose});
                typeof(WorldView).GetField("activeVisualTrain",flags).SetValue(world,0L);
                var actor=traffic.Agents.Single();long tick=host.State.Tick;
                for(int step=0;step<3600;step++)
                {
                    var before=actor.Position;world.Paused=false;world.SimulationSpeed=1;world.StepPresentation(1f/60);
                    Assert.That(Vector2.Distance(before,actor.Position),Is.LessThan(.3f));
                    var localCab=world.transform.InverseTransformPoint(cab.position);var localWagon=world.transform.InverseTransformPoint(wagon.position);
                    var cabBox=new PresentationTraffic.Box{Center=new Vector2(localCab.x,localCab.z),Half=new Vector2(.85f,1.56f),Yaw=90,Bottom=0,Top=2.1f};
                    var wagonBox=new PresentationTraffic.Box{Center=new Vector2(localWagon.x,localWagon.z),Half=new Vector2(.88f,1),Yaw=90,Bottom=0,Top=1.3f};
                    Assert.That(actor.CurrentBox.Overlaps(cabBox),Is.False,"A walker must not enter the physical cab after Core snapshots stop");
                    Assert.That(actor.CurrentBox.Overlaps(wagonBox),Is.False,"The wagon remains an obstacle as well");
                    if(step%60==0)yield return null;
                    if(Vector3.Distance(cab.position,destination)<.1f&&Vector3.Distance(wagon.position,wagonDestination)<.1f&&(actor.Position-actor.Raw).sqrMagnitude<.04f)break;
                }
                Assert.That(Vector3.Distance(cab.position,destination),Is.LessThan(.1f),"A settled worker must not hold the admitted train forever");
                Assert.That(Vector3.Distance(wagon.position,wagonDestination),Is.LessThan(.1f));
                Assert.That(Vector2.Distance(actor.Position,actor.Raw),Is.LessThan(.2f));Assert.That(actor.Raw,Is.EqualTo(new Vector2(240,280)));Assert.That(host.State.Tick,Is.EqualTo(tick));
            }
            finally{trafficField.SetValue(world,previousTraffic);world.Paused=true;Object.Destroy(person);}
        }
    }
}
