using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VectorLogistics.Runtime;
using UnityEngine.SceneManagement;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
using System.Linq;
namespace VectorLogistics.Tests
{
    public sealed class PresentationTrafficTests
    {
        [UnityTest]public IEnumerator RoadConstructionUsesFlatRoadMesh()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;
            var host=Object.FindFirstObjectByType<GameHost>();var driver=new ScenarioDriver(PresetCatalog.Get("m0-endurance-v2"),20261101,"nominal");while(driver.Simulation.CurrentTick<200)driver.Step();host.InstallSimulation(driver.Simulation);host.SetSpeed(0);yield return null;
            var roadIds=host.State.Buildings.Where(b=>b.Kind==BuildingKind.Road).Select(b=>b.Id).ToArray();Assert.That(roadIds.Length,Is.GreaterThan(0));
            var sites=host.World.GetComponentsInChildren<EntityIdentity>().Where(e=>roadIds.Contains(e.Id)&&e.name=="Entity "+e.Id).ToArray();Assert.That(sites.Length,Is.EqualTo(roadIds.Length));
            foreach(var root in sites){var geometry=root.GetComponent<VisualGeometry>();Assert.That(geometry.ModelName,Is.EqualTo("Road"));Assert.That(geometry.Body.max.y,Is.LessThan(.22f));}
        }
        static GameObject Actor(string name,Vector3 size){var obj=new GameObject(name);var geometry=obj.AddComponent<VisualGeometry>();geometry.ModelName=name;geometry.Body=new Bounds(new Vector3(0,size.y/2,0),size);return obj;}
        [UnityTest]public IEnumerator NewFrameAllowsBodyClearPedestrianToRetreatBeforeTurning()
        {
            var frame=new GameObject("Frame retreat");var person=Actor("Worker",new Vector3(.84f,2.02f,1.02f));var body=person.GetComponent<VisualGeometry>().Body;body.center+=Vector3.forward*.07f;person.GetComponent<VisualGeometry>().Body=body;
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true);var start=new Vector3(0,0,-.495f);var wall=new Bounds(new Vector3(0,1,2.1f),new Vector3(8,2,4));var post=new Bounds(new Vector3(-.5f,1,.145f),new Vector3(.2f,2,.18f));var goal=new Vector3(-4,0,-4);
            traffic.Begin();traffic.Bind(1,person,start,Quaternion.identity,true,false,true,4);traffic.End(true);
            traffic.Begin();traffic.Solid(wall,9);traffic.Solid(post,9);traffic.Bind(1,person,goal,Quaternion.Euler(0,180,0),true,false,true,4);traffic.End(false);
            Assert.That(person.transform.position,Is.EqualTo(start));Assert.That(traffic.Agents.Single().EnvelopeExit,Is.True);
            var actor=new GameObject("Retreat actor sensor").AddComponent<BoxCollider>();actor.center=body.center;actor.size=body.size;actor.transform.position=Vector3.one*-10000;
            var obstacle=new GameObject("Retreat wall sensor").AddComponent<BoxCollider>();obstacle.size=wall.size;obstacle.transform.position=Vector3.one*-10020;yield return new WaitForFixedUpdate();Physics.SyncTransforms();
            var previous=person.transform.position;
            for(int i=0;i<180;i++)
            {
                bool retreat=traffic.Agents.Single().EnvelopeExit;traffic.Tick(.02f,false,1);
                Assert.That(Vector3.Distance(previous,person.transform.position),Is.LessThan(.19f));
                if(retreat&&traffic.Agents.Single().EnvelopeExit)Assert.That(Quaternion.Angle(person.transform.rotation,Quaternion.identity),Is.LessThan(.01f));
                Assert.That(Physics.ComputePenetration(actor,person.transform.position,person.transform.rotation,obstacle,wall.center,Quaternion.identity,out _,out float depth)&&depth>.001f,Is.False);
                obstacle.size=post.size;Assert.That(Physics.ComputePenetration(actor,person.transform.position,person.transform.rotation,obstacle,post.center,Quaternion.identity,out _,out depth)&&depth>.025f,Is.False);obstacle.size=wall.size;
                previous=person.transform.position;
            }
            Assert.That(Vector3.Distance(person.transform.position,goal),Is.LessThan(.1f));
            Object.Destroy(frame);Object.Destroy(person);Object.Destroy(actor.gameObject);Object.Destroy(obstacle.gameObject);yield return null;
        }
        [UnityTest]public IEnumerator NewlyReservedPlotAllowsContinuousExitButStillBlocksEntryAndRealWalls()
        {
            var frame=new GameObject("New plot frame");var person=Actor("Worker",new Vector3(.84f,2.02f,1.02f));var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true);
            var plot=new Bounds(new Vector3(0,5,0),new Vector3(8,10,8));var start=new Vector3(0,0,-3.8f);
            traffic.Begin();traffic.Bind(1,person,start,Quaternion.identity,true,false,true,4);traffic.End(true);
            traffic.Begin();traffic.Solid(plot,9,true);traffic.Bind(1,person,new Vector3(0,0,-7),Quaternion.identity,true,false,true,4);traffic.End(false);
            Assert.That(person.transform.position,Is.EqualTo(start),"placing a reservation must not teleport the actor");
            var sweep=typeof(PresentationTraffic).GetMethod("Sweep",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);var agent=traffic.Agents.Single();
            Assert.That((bool)sweep.Invoke(traffic,new object[]{agent,new Vector2(0,-3.8f),0f,new Vector2(0,7),0f,false}),Is.False,"cannot exit through the far side of the plot");
            var previous=person.transform.position;
            for(int i=0;i<120;i++){traffic.Tick(.02f,false,1);Assert.That(Vector3.Distance(previous,person.transform.position),Is.LessThan(.19f));Assert.That(person.transform.position.z,Is.LessThanOrEqualTo(previous.z+.0001f));previous=person.transform.position;}
            Assert.That(Vector3.Distance(person.transform.position,new Vector3(0,0,-7)),Is.LessThan(.1f));
            Assert.That((bool)sweep.Invoke(traffic,new object[]{agent,new Vector2(0,-7),0f,new Vector2(0,0),0f,false}),Is.False,"outside actor cannot enter reservation");
            agent.Position=new Vector2(0,-3.8f);traffic.Begin();traffic.Solid(plot,9,true);traffic.Solid(new Bounds(new Vector3(0,1,-3.95f),new Vector3(4,2,.05f)),9);traffic.Bind(1,person,new Vector3(0,0,-7),Quaternion.identity,true,false,true,4);traffic.End(false);
            Assert.That((bool)sweep.Invoke(traffic,new object[]{agent,new Vector2(0,-3.8f),0f,new Vector2(0,-7),0f,false}),Is.False,"actual geometry has no exit exception");
            Object.Destroy(frame);Object.Destroy(person);yield return null;
        }
        [UnityTest]public IEnumerator StandingWorkerYieldsIntoSideBayToClearNarrowPassage()
        {
            var frame=new GameObject("Passage frame");var traffic=new PresentationTraffic(frame.transform,_=>0,p=>Mathf.Abs(p.x)<=1.2f&&Mathf.Abs(p.y)<=10||p.x>=0&&p.x<=5&&Mathf.Abs(p.y)<=1.2f);var walker=Actor("Worker",new Vector3(.84f,1.94f,1.02f));var waiting=Actor("Worker",new Vector3(.84f,1.94f,1.02f));
            traffic.Begin();traffic.Bind(1,walker,new Vector3(0,0,-8),Quaternion.identity,true,false,false,4);traffic.Bind(2,waiting,Vector3.zero,Quaternion.identity,true,false,true,4);traffic.End(true);
            traffic.Begin();traffic.Bind(1,walker,new Vector3(0,0,8),Quaternion.identity,true,false,false,4);traffic.Bind(2,waiting,Vector3.zero,Quaternion.identity,true,false,true,4);traffic.End(false);
            var a=new GameObject("Passage sensor A").AddComponent<BoxCollider>();var b=new GameObject("Passage sensor B").AddComponent<BoxCollider>();a.center=b.center=new Vector3(0,.98f,.07f);a.size=b.size=new Vector3(.84f,1.94f,1.02f);a.transform.position=Vector3.one*-10000;b.transform.position=Vector3.one*-10020;yield return new WaitForFixedUpdate();Physics.SyncTransforms();Assert.That(Physics.ComputePenetration(a,Vector3.zero,Quaternion.identity,b,Vector3.right*.25f,Quaternion.identity,out _,out float control)&&control>.5f,Is.True);
            for(int step=0;step<2400;step++){if(step%6==0){traffic.Begin();traffic.Bind(1,walker,new Vector3(0,0,8),Quaternion.identity,true,false,false,4);traffic.Bind(2,waiting,Vector3.zero,Quaternion.identity,true,false,true,4);traffic.End(false);}traffic.Tick(1/60f,false,step<1200?1:4);Assert.That(Physics.ComputePenetration(a,walker.transform.position,walker.transform.rotation,b,waiting.transform.position,waiting.transform.rotation,out _,out float depth)&&depth>.01f,Is.False);}
            Assert.That(Vector3.Distance(walker.transform.position,new Vector3(0,0,8)),Is.LessThan(.2f));Assert.That(Mathf.Abs(waiting.transform.position.x),Is.GreaterThan(2.5f));Object.Destroy(frame);Object.Destroy(walker);Object.Destroy(waiting);Object.Destroy(a.gameObject);Object.Destroy(b.gameObject);yield return null;
        }
        [UnityTest]public IEnumerator VehicleSweepRejectsObstacleBetweenAngularSamples()
        {
            var frame=new GameObject("Continuous turn frame");var truck=Actor("Truck",new Vector3(1.6756f,2.025f,3.32f));var body=new Bounds(new Vector3(0,1.0325f,.04f),new Vector3(1.6756f,2.025f,3.32f));truck.GetComponent<VisualGeometry>().Body=body;var start=new Vector3(20,0,20);var mid=Quaternion.Euler(0,4.5f,0);var corner=body.center+new Vector3(body.extents.x*.995f,0,body.extents.z*.995f);var obstacle=new Bounds(start+mid*corner,new Vector3(.02f,.4f,.02f));var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true);
            traffic.Begin();traffic.Solid(obstacle,9);traffic.Bind(1,truck,start,Quaternion.identity,false,false,false,4);traffic.End(true);Assert.That(Vector3.Distance(truck.transform.position,start),Is.LessThan(.01f));
            var a=new GameObject("Turn sensor A").AddComponent<BoxCollider>();var b=new GameObject("Turn sensor B").AddComponent<BoxCollider>();a.center=body.center;a.size=body.size;b.size=obstacle.size;a.transform.position=Vector3.one*-10000;b.transform.position=Vector3.one*-10020;yield return new WaitForFixedUpdate();Physics.SyncTransforms();
            Assert.That(Physics.ComputePenetration(a,start,Quaternion.identity,b,obstacle.center,Quaternion.identity,out _,out _),Is.False);Assert.That(Physics.ComputePenetration(a,start,Quaternion.Euler(0,9,0),b,obstacle.center,Quaternion.identity,out _,out _),Is.False);Assert.That(Physics.ComputePenetration(a,start,mid,b,obstacle.center,Quaternion.identity,out _,out float depth)&&depth>.001f,Is.True);
            var sweep=typeof(PresentationTraffic).GetMethod("Sweep",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);Assert.That((bool)sweep.Invoke(traffic,new object[]{traffic.Agents.Single(),new Vector2(20,20),0f,new Vector2(20,20),9f,false}),Is.False);
            Object.Destroy(frame);Object.Destroy(truck);Object.Destroy(a.gameObject);Object.Destroy(b.gameObject);yield return null;
        }
        [UnityTest]public IEnumerator AngledParallelTrucksCanEscapeBeforeQuantizingSteering()
        {
            var frame=new GameObject("Angled queue frame");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true);var cars=new GameObject[3];var starts=new[]{new Vector3(67.3961f,0,59.5265f),new Vector3(68.9238f,0,58.3083f),new Vector3(65.16f,0,56.69f)};var angles=new[]{-119.294174f,-117.464249f,-59.7098351f};var goals=new[]{new Vector3(34.4f,0,62.9f),new Vector3(25.6f,0,65.1f),starts[2]};var body=new Bounds(new Vector3(0,1.0325f,.04f),new Vector3(1.6756f,2.025f,3.32f));
            traffic.Begin();for(int i=0;i<3;i++){cars[i]=Actor("Truck",body.size);cars[i].GetComponent<VisualGeometry>().Body=body;traffic.Bind(i+1,cars[i],starts[i],Quaternion.Euler(0,angles[i],0),false,false,false,4);}traffic.End(true);
            // Restore the physically clear tight state from the native trace. Spawn
            // reservations deliberately request more room than a moving body needs.
            for(int i=0;i<3;i++){var restored=traffic.Agents.Single(v=>v.Id==i+1);restored.Position=new Vector2(starts[i].x,starts[i].z);restored.Yaw=angles[i];}
            traffic.Begin();for(int i=0;i<3;i++)traffic.Bind(i+1,cars[i],goals[i],Quaternion.Euler(0,i<2?270:angles[i],0),false,false,false,4);traffic.End(false);
            for(int i=0;i<3;i++)Assert.That(Vector3.Distance(cars[i].transform.position,starts[i]),Is.LessThan(.01f));
            var a=new GameObject("Angled sensor A").AddComponent<BoxCollider>();var b=new GameObject("Angled sensor B").AddComponent<BoxCollider>();a.center=b.center=body.center;a.size=b.size=body.size;a.transform.position=Vector3.one*-10000;b.transform.position=Vector3.one*-10020;yield return new WaitForFixedUpdate();Physics.SyncTransforms();
            Assert.That(Physics.ComputePenetration(a,Vector3.zero,Quaternion.identity,b,Vector3.right*.25f,Quaternion.identity,out _,out float control)&&control>.5f,Is.True);
            for(int step=0;step<2400;step++){traffic.Tick(1/60f,false,1);for(int i=0;i<3;i++)for(int j=i+1;j<3;j++)Assert.That(Physics.ComputePenetration(a,cars[i].transform.position,cars[i].transform.rotation,b,cars[j].transform.position,cars[j].transform.rotation,out _,out float depth)&&depth>.01f,Is.False);}
            for(int i=0;i<3;i++){Assert.That(Vector3.Distance(cars[i].transform.position,goals[i]),Is.LessThan(1.5f),"Truck "+i);Object.Destroy(cars[i]);}Object.Destroy(frame);Object.Destroy(a.gameObject);Object.Destroy(b.gameObject);yield return null;
        }
        [UnityTest]public IEnumerator BlockedLongPedestrianEdgeDoesNotResampleUnrelatedTerrain()
        {
            int heights=0;var frame=new GameObject("Long blocked edge frame");var person=Actor("Worker",new Vector3(.84f,1.94f,1.02f));var traffic=new PresentationTraffic(frame.transform,_=>{heights++;return 0;},_=>true);var wall=new Bounds(new Vector3(50,2,0),new Vector3(2,4,10));var goal=new Vector3(100,0,0);
            traffic.Begin();traffic.Solid(wall,9);traffic.Bind(1,person,Vector3.zero,Quaternion.identity,true,false,false,4);traffic.End(true);
            traffic.Begin();traffic.Solid(wall,9);traffic.Bind(1,person,goal,Quaternion.identity,true,false,false,4);traffic.End(false);
            heights=0;traffic.Describe(traffic.Agents.Single());Assert.That(heights,Is.LessThan(32),"Blocked visibility edges must not consume the shared search budget on distant terrain");
            for(int step=0;step<2400;step++)traffic.Tick(1/60f,false,1);
            Assert.That(Vector3.Distance(person.transform.position,goal),Is.LessThan(.2f));Object.Destroy(frame);Object.Destroy(person);yield return null;
        }
        [UnityTest]public IEnumerator PedestrianCanDetourBeyondNeighbouringBuildingPlots()
        {
            var frame=new GameObject("Wide compound frame");var person=Actor("Worker",new Vector3(.84f,1.94f,1.02f));var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true);var wall=new Bounds(new Vector3(40,2,70),new Vector3(40,4,16));var goal=new Vector3(40,0,82);
            traffic.Begin();traffic.Solid(wall,9);traffic.Bind(1,person,new Vector3(40,0,58),Quaternion.identity,true,false,false,4);traffic.End(true);
            traffic.Begin();traffic.Solid(wall,9);traffic.Bind(1,person,goal,Quaternion.identity,true,false,false,4);traffic.End(false);
            for(int step=0;step<2400;step++)traffic.Tick(1/60f,false,1);
            Assert.That(Vector3.Distance(person.transform.position,goal),Is.LessThan(.2f));Object.Destroy(frame);Object.Destroy(person);yield return null;
        }
        [UnityTest]public IEnumerator ArrivedWorkerKeepsClearPoseInsteadOfReservingAnotherWaitingPlace()
        {
            var frame=new GameObject("Arrived worker frame");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true);var first=Actor("Worker",new Vector3(.84f,1.94f,1.02f));var second=Actor("Worker",new Vector3(.84f,1.94f,1.02f));
            traffic.Begin();traffic.Bind(1,first,Vector3.zero,Quaternion.identity,true,false,true,4);traffic.Bind(2,second,new Vector3(3.2f,0,0),Quaternion.identity,true,false,true,4);traffic.End(true);
            // Restore a valid arrived pose with a16cm envelope gap to the neighbour.
            var restored=traffic.Agents.Single(a=>a.Id==2);restored.Position=new Vector2(1.7f,0);restored.Anchor=new Vector2(1.7f,0);
            traffic.Begin();traffic.Bind(1,first,Vector3.zero,Quaternion.identity,true,false,true,4);traffic.Bind(2,second,new Vector3(1.7f,0,0),Quaternion.identity,true,false,true,4);traffic.End(false);
            Assert.That(Vector2.Distance(restored.Goal,restored.Position),Is.LessThan(.01f));Assert.That(restored.Search,Is.Null);var before=second.transform.position;for(int i=0;i<120;i++)traffic.Tick(1/60f,false,1);Assert.That(second.transform.position,Is.EqualTo(before));
            Object.Destroy(frame);Object.Destroy(first);Object.Destroy(second);yield return null;
        }
        [UnityTest]public IEnumerator PedestrianCornerShortcutDoesNotMissThinIntersection()
        {
            var frame=new GameObject("Corner shortcut frame");var person=Actor("Worker",new Vector3(.84f,1.94f,1.02f));var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true);var wall=new Bounds(new Vector3(38,1,80),new Vector3(1.4614f,2,1.4614f));var goal=new Vector3(41.2f,0,80);
            traffic.Begin();traffic.Solid(wall,9);traffic.Bind(1,person,new Vector3(39.38f,0,81.57f),Quaternion.identity,true,false,false,4);traffic.End(true);
            traffic.Begin();traffic.Solid(wall,9);traffic.Bind(1,person,goal,Quaternion.identity,true,false,false,4);traffic.End(false);
            for(int step=0;step<600;step++)traffic.Tick(1/60f,false,1);
            Assert.That(Vector3.Distance(person.transform.position,goal),Is.LessThan(.2f));Object.Destroy(frame);Object.Destroy(person);yield return null;
        }
        [UnityTest]public IEnumerator TruckQueueCanOvertakeStoppedLeaderWithoutCompression()
        {
            var frame=new GameObject("Truck queue frame");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true);var cars=new GameObject[3];var goals=new[]{new Vector3(20,0,0),new Vector3(40,0,0),new Vector3(60,0,0)};
            traffic.Begin();for(int i=0;i<3;i++){cars[i]=Actor("Truck",new Vector3(1.675f,2,3.32f));traffic.Bind(i+1,cars[i],new Vector3(20-i*7,0,0),Quaternion.Euler(0,90,0),false,false,false,4);}traffic.End(true);
            traffic.Begin();for(int i=0;i<3;i++)traffic.Bind(i+1,cars[i],goals[i],Quaternion.Euler(0,90,0),false,false,false,4);traffic.End(false);
            var a=new GameObject("Queue A").AddComponent<BoxCollider>();var b=new GameObject("Queue B").AddComponent<BoxCollider>();a.center=b.center=new Vector3(0,1,0);a.size=b.size=new Vector3(1.675f,2,3.32f);a.transform.position=Vector3.one*-10000;b.transform.position=Vector3.one*-10020;yield return new WaitForFixedUpdate();Physics.SyncTransforms();
            Assert.That(Physics.ComputePenetration(a,Vector3.zero,Quaternion.identity,b,Vector3.right*.25f,Quaternion.identity,out _,out float control)&&control>.5f,Is.True);
            for(int step=0;step<2400;step++){traffic.Tick(1/60f,false,1);for(int i=0;i<3;i++)for(int j=i+1;j<3;j++)Assert.That(Physics.ComputePenetration(a,cars[i].transform.position,cars[i].transform.rotation,b,cars[j].transform.position,cars[j].transform.rotation,out _,out float depth)&&depth>.01f,Is.False);}
            for(int i=0;i<3;i++){Assert.That(Vector3.Distance(cars[i].transform.position,goals[i]),Is.LessThan(1.5f),"Truck "+i);Object.Destroy(cars[i]);}Object.Destroy(frame);Object.Destroy(a.gameObject);Object.Destroy(b.gameObject);yield return null;
        }
        [UnityTest]public IEnumerator TwentyPedestriansFinishDetourAroundLongBuilding()
        {
            var frame=new GameObject("Pedestrian group frame");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true);var people=new GameObject[20];var goals=new Vector3[20];var wall=new Bounds(new Vector3(40,2,70),new Vector3(16,4,16));
            traffic.Begin();traffic.Solid(wall,99);
            for(int i=0;i<20;i++){people[i]=Actor("Worker",new Vector3(.84f,1.94f,1.02f));goals[i]=new Vector3(38+i%5*3.2f,0,80+i/5*3.2f);traffic.Bind(i+1,people[i],new Vector3(32+i%5*1.7f,0,58-i/5*1.7f),Quaternion.identity,true,false,false,4);}traffic.End(true);
            traffic.Begin();traffic.Solid(wall,99);for(int i=0;i<20;i++)traffic.Bind(i+1,people[i],goals[i],Quaternion.identity,true,false,false,4);traffic.End(false);
            var a=new GameObject("Group sensor A").AddComponent<BoxCollider>();var b=new GameObject("Group sensor B").AddComponent<BoxCollider>();a.center=b.center=new Vector3(0,.98f,.07f);a.size=b.size=new Vector3(.84f,1.94f,1.02f);a.transform.position=Vector3.one*-10000;b.transform.position=Vector3.one*-10020;yield return new WaitForFixedUpdate();Physics.SyncTransforms();
            Assert.That(Physics.ComputePenetration(a,Vector3.zero,Quaternion.identity,b,Vector3.right*.25f,Quaternion.identity,out _,out float control)&&control>.5f,Is.True);
            for(int step=0;step<2400;step++)
            {
                if(step%6==0){traffic.Begin();traffic.Solid(wall,99);for(int i=0;i<20;i++)traffic.Bind(i+1,people[i],goals[i],Quaternion.identity,true,false,false,4);traffic.End(false);}
                traffic.Tick(1/60f,false,1);
                if(step%5!=0)continue;
                for(int i=0;i<20;i++)
                {
                    for(int j=i+1;j<20;j++)Assert.That(Physics.ComputePenetration(a,people[i].transform.position,people[i].transform.rotation,b,people[j].transform.position,people[j].transform.rotation,out _,out float depth)&&depth>.01f,Is.False);
                    b.center=Vector3.zero;b.size=wall.size;Assert.That(Physics.ComputePenetration(a,people[i].transform.position,people[i].transform.rotation,b,wall.center,Quaternion.identity,out _,out float wallDepth)&&wallDepth>.01f,Is.False);b.center=a.center;b.size=a.size;
                }
            }
            TestContext.WriteLine("Plans "+traffic.Plans+" failed "+traffic.PlanFailures+"\n"+string.Join("\n",traffic.Agents.Select(p=>p.Id+" position "+p.Position+" raw "+p.Raw+" goal "+p.Goal+" path "+p.Path.Count+" pending "+(p.Search!=null)+" nodes "+p.SearchNodes+" blocked "+p.Blocked+" yaw "+p.Yaw+" waypoints "+string.Join("; ",p.Path))));
            for(int i=0;i<20;i++){Assert.That(Vector3.Distance(people[i].transform.position,goals[i]),Is.LessThan(1.5f),"Worker "+i);Object.Destroy(people[i]);}Object.Destroy(frame);Object.Destroy(a.gameObject);Object.Destroy(b.gameObject);yield return null;
        }
        [UnityTest]public IEnumerator TruckStraightensBesideStoppedQueueAndReachesGoal()
        {
            var frame=new GameObject("Queue test frame");var car=Actor("Truck",new Vector3(1.6756f,2.025f,3.32f));var neighbor=Actor("Truck",new Vector3(1.6756f,2.025f,3.32f));
            var body=new Bounds(new Vector3(0,1.0325f,.04f),new Vector3(1.6756f,2.025f,3.32f));car.GetComponent<VisualGeometry>().Body=neighbor.GetComponent<VisualGeometry>().Body=body;
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true);var wall=new Bounds(new Vector3(32,2,71),new Vector3(18,4,9.2f));
            var start=new Vector3(36.27f,0,63.83f);var parked=new Vector3(33.58f,0,64.03f);var goal=new Vector3(25.6f,0,65.1f);
            traffic.Begin();traffic.Solid(wall,9);traffic.Bind(1,car,start,Quaternion.Euler(0,186.5917f,0),false,false,false,4);traffic.Bind(2,neighbor,parked,Quaternion.Euler(0,270,0),false,false,false,4);traffic.End(true);
            Assert.That(Vector3.Distance(car.transform.position,start),Is.LessThan(.01f));Assert.That(Vector3.Distance(neighbor.transform.position,parked),Is.LessThan(.01f));
            traffic.Begin();traffic.Solid(wall,9);traffic.Bind(1,car,goal,Quaternion.Euler(0,270,0),false,false,false,4);traffic.Bind(2,neighbor,parked,Quaternion.Euler(0,270,0),false,false,false,4);traffic.End(false);
            var a=car.AddComponent<BoxCollider>();a.center=body.center;a.size=body.size;var b=neighbor.AddComponent<BoxCollider>();b.center=body.center;b.size=body.size;var sensor=new GameObject("Queue wall sensor").AddComponent<BoxCollider>();sensor.size=wall.size;
            a.transform.position=start;b.transform.position=parked;sensor.transform.position=wall.center;yield return new WaitForFixedUpdate();Physics.SyncTransforms();
            Assert.That(Physics.ComputePenetration(a,Vector3.zero,Quaternion.identity,b,Vector3.right*.25f,Quaternion.identity,out _,out float control)&&control>.5f,Is.True);
            for(int i=0;i<2400;i++)
            {
                traffic.Tick(1/60f,false,1);
                Assert.That(Physics.ComputePenetration(a,car.transform.position,car.transform.rotation,b,neighbor.transform.position,neighbor.transform.rotation,out _,out float depth)&&depth>.01f,Is.False);
                Assert.That(Physics.ComputePenetration(a,car.transform.position,car.transform.rotation,sensor,wall.center,Quaternion.identity,out _,out depth)&&depth>.01f,Is.False);
            }
            Assert.That(Vector3.Distance(car.transform.position,goal),Is.LessThan(1));Object.Destroy(frame);Object.Destroy(car);Object.Destroy(neighbor);Object.Destroy(sensor.gameObject);yield return null;
        }
        [UnityTest]public IEnumerator TruckReachesFractionalLaneGoalBesideBuilding()
        {
            var frame=new GameObject("Lane endpoint frame");var car=Actor("Truck",new Vector3(1.675f,2,3.32f));var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true);var wall=new Bounds(new Vector3(5,1,5.55f),new Vector3(20,2,4));
            traffic.Begin();traffic.Solid(wall,9);traffic.Bind(1,car,Vector3.zero,Quaternion.Euler(0,80,0),false,false,false,4);traffic.End(true);
            traffic.Begin();traffic.Solid(wall,9);traffic.Bind(1,car,new Vector3(9.36f,0,2.55f),Quaternion.Euler(0,270,0),false,false,false,4);traffic.End(false);
            var a=car.AddComponent<BoxCollider>();a.center=new Vector3(0,1,0);a.size=new Vector3(1.675f,2,3.32f);a.enabled=false;var sensor=new GameObject("Lane wall sensor").AddComponent<BoxCollider>();sensor.size=wall.size;sensor.enabled=false;
            for(int i=0;i<2400;i++){traffic.Tick(1/60f,false,1);Assert.That(Physics.ComputePenetration(a,car.transform.position,car.transform.rotation,sensor,wall.center,Quaternion.identity,out _,out float depth)&&depth>.01f,Is.False);}
            Assert.That(Vector3.Distance(car.transform.position,new Vector3(9.36f,0,2.55f)),Is.LessThan(1));Object.Destroy(frame);Object.Destroy(car);Object.Destroy(sensor.gameObject);yield return null;
        }
        [UnityTest]public IEnumerator TruckReversesOutOfBoxedParkingBay()
        {
            var frame=new GameObject("Reverse test frame");var car=Actor("Truck",new Vector3(1.675f,2,3.32f));var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true);
            var walls=new[]{new Bounds(new Vector3(-2.2f,1,0),new Vector3(1.675f,2,3.32f)),new Bounds(new Vector3(2.2f,1,0),new Vector3(1.675f,2,3.32f)),new Bounds(new Vector3(0,1,2.7f),new Vector3(8,2,1))};
            traffic.Begin();foreach(var wall in walls)traffic.Solid(wall,9);traffic.Bind(1,car,Vector3.zero,Quaternion.identity,false,false,true,4);traffic.End(true);
            traffic.Begin();foreach(var wall in walls)traffic.Solid(wall,9);traffic.Bind(1,car,new Vector3(9,0,-5),Quaternion.Euler(0,90,0),false,false,false,4);traffic.End(false);
            var a=car.AddComponent<BoxCollider>();a.center=new Vector3(0,1,0);a.size=new Vector3(1.675f,2,3.32f);a.enabled=false;var sensor=new GameObject("Reverse wall sensor").AddComponent<BoxCollider>();sensor.enabled=false;
            for(int i=0;i<2400;i++){traffic.Tick(1/60f,false,1);foreach(var wall in walls){sensor.size=wall.size;Assert.That(Physics.ComputePenetration(a,car.transform.position,car.transform.rotation,sensor,wall.center,Quaternion.identity,out _,out float depth)&&depth>.01f,Is.False);}}
            Assert.That(Vector3.Distance(car.transform.position,new Vector3(9,0,-5)),Is.LessThan(1));Object.Destroy(frame);Object.Destroy(car);Object.Destroy(sensor.gameObject);yield return null;
        }
        [UnityTest]public IEnumerator TruckCanLeaveNarrowParkingBayBesideAnotherTruck()
        {
            var frame=new GameObject("Parking test frame");var car=Actor("Truck",new Vector3(1.675f,2,3.32f));var neighbor=Actor("Truck",new Vector3(1.675f,2,3.32f));var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true);
            traffic.Begin();traffic.Bind(1,car,Vector3.zero,Quaternion.identity,false,false,true,4);traffic.Bind(2,neighbor,new Vector3(2.2f,0,0),Quaternion.identity,false,false,true,4);traffic.End(true);
            traffic.Begin();traffic.Bind(1,car,new Vector3(15,0,5),Quaternion.Euler(0,90,0),false,false,false,4);traffic.Bind(2,neighbor,new Vector3(2.2f,0,0),Quaternion.identity,false,false,true,4);traffic.End(false);
            var a=car.AddComponent<BoxCollider>();a.center=new Vector3(0,1,0);a.size=new Vector3(1.675f,2,3.32f);a.enabled=false;var b=neighbor.AddComponent<BoxCollider>();b.center=a.center;b.size=a.size;b.enabled=false;
            for(int i=0;i<2400;i++){traffic.Tick(1/60f,false,1);Assert.That(Physics.ComputePenetration(a,car.transform.position,car.transform.rotation,b,neighbor.transform.position,neighbor.transform.rotation,out _,out float depth)&&depth>.01f,Is.False);}
            Assert.That(Vector3.Distance(car.transform.position,new Vector3(15,0,5)),Is.LessThan(1));Object.Destroy(frame);Object.Destroy(car);Object.Destroy(neighbor);yield return null;
        }
        [UnityTest]public IEnumerator BodyRoutesAroundBuildingWithoutPenetration()
        {
            var frame=new GameObject("Traffic test frame");var actor=Actor("Truck",new Vector3(1.6f,2,3.3f));var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true);var obstacle=new Bounds(new Vector3(4,2,4),new Vector3(4,4,4));
            traffic.Begin();traffic.Solid(obstacle,9);traffic.Bind(1,actor,Vector3.zero,Quaternion.identity,false,false,false,5);traffic.End(true);
            traffic.Begin();traffic.Solid(obstacle,9);traffic.Bind(1,actor,new Vector3(9,0,9),Quaternion.identity,false,false,false,5);traffic.End(false);
            var sensor=actor.AddComponent<BoxCollider>();sensor.center=new Vector3(0,1,0);sensor.size=new Vector3(1.6f,2,3.3f);sensor.enabled=false;var wall=new GameObject("Wall sensor").AddComponent<BoxCollider>();wall.size=obstacle.size;wall.enabled=false;
            for(int i=0;i<1800;i++){traffic.Tick(1/60f,false,1);Assert.That(Physics.ComputePenetration(sensor,actor.transform.position,actor.transform.rotation,wall,obstacle.center,Quaternion.identity,out _,out float depth)&&depth>.01f,Is.False);}
            Assert.That(Vector3.Distance(actor.transform.position,new Vector3(9,0,9)),Is.LessThan(1));
            Object.Destroy(frame);Object.Destroy(actor);Object.Destroy(wall.gameObject);yield return null;
        }
        [UnityTest]public IEnumerator PedestrianAndVehicleCrossingRemainSeparatedAndPauseHolds()
        {
            var frame=new GameObject("Crossing test frame");var car=Actor("Truck",new Vector3(1.6f,2,3.3f));var person=Actor("Worker",new Vector3(.84f,1.94f,1.02f));var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true);
            traffic.Begin();traffic.Bind(1,car,new Vector3(-6,0,0),Quaternion.Euler(0,90,0),false,false,false,4);traffic.Bind(2,person,new Vector3(0,0,-5),Quaternion.identity,true,false,false,3);traffic.End(true);
            traffic.Begin();traffic.Bind(1,car,new Vector3(6,0,0),Quaternion.Euler(0,90,0),false,false,false,4);traffic.Bind(2,person,new Vector3(0,0,5),Quaternion.identity,true,false,false,3);traffic.End(false);
            var a=car.AddComponent<BoxCollider>();a.center=car.GetComponent<VisualGeometry>().Body.center;a.size=car.GetComponent<VisualGeometry>().Body.size;a.enabled=false;var b=person.AddComponent<BoxCollider>();b.center=new Vector3(0,.98f,.07f);b.size=new Vector3(.84f,1.94f,1.02f);b.enabled=false;
            for(int i=0;i<1800;i++){traffic.Tick(1/60f,false,i<600?1:i<1200?2:4);Assert.That(Physics.ComputePenetration(a,car.transform.position,car.transform.rotation,b,person.transform.position,person.transform.rotation,out _,out float depth)&&depth>.01f,Is.False);}
            Assert.That(Vector3.Distance(car.transform.position,new Vector3(6,0,0)),Is.LessThan(1));Assert.That(Vector3.Distance(person.transform.position,new Vector3(0,0,5)),Is.LessThan(1));
            var before=car.transform.position;traffic.Tick(.05f,true,4);Assert.That(car.transform.position,Is.EqualTo(before));Object.Destroy(frame);Object.Destroy(car);Object.Destroy(person);yield return null;
        }
    }
}
