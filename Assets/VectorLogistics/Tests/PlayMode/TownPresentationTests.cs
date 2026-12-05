using System.Collections;

using System.Linq;

using NUnit.Framework;

using UnityEngine;

using UnityEngine.SceneManagement;

using UnityEngine.TestTools;

using VectorLogistics.Core;

using VectorLogistics.Infrastructure;

using VectorLogistics.Runtime;


namespace VectorLogistics.Tests

{

    public sealed class TownPresentationTests

    {

        [UnityTest]

        public IEnumerator NearWalkingGoalBehindALongBarrierUsesAWiderWindowAndFinishes()

        {

            var frame=new GameObject("Nearby goal beyond a long barrier");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};

            try

            {

                var person=new GameObject("Walker",typeof(VisualGeometry));person.transform.SetParent(frame.transform,false);person.GetComponent<VisualGeometry>().Body=new Bounds(Vector3.up,new Vector3(1.0333f,2,1.0333f));

                var barrier=new Bounds(new Vector3(64,1,66),new Vector3(80,2,1));var destination=new Vector3(64,0,68);

                traffic.Begin();traffic.Solid(barrier,91);traffic.Bind(1,person,new Vector3(64,0,64),Quaternion.identity,true,false,false,4,coherentWalk:true,trackWalking:true);traffic.End(true);traffic.UpdatePinnedGoal(1,destination,Quaternion.identity,4);

                for(int step=0;step<4800;step++)

                {

                    var before=person.transform.position;traffic.Tick(1f/60,false,1);var actor=traffic.Agents.Single();

                    Assert.That(Vector3.Distance(before,person.transform.position),Is.LessThan(.3f));Assert.That(traffic.StaticFree(actor),Is.True);if(step%60==0)yield return null;

                }

                Assert.That(Vector3.Distance(person.transform.position,destination),Is.LessThan(.2f),SystemJson.Write(traffic.Agents.Select(a=>traffic.Describe(a)).ToArray()));

            }finally{Object.Destroy(frame);}

        }

        [UnityTest]

        public IEnumerator TightOpposingTurnsUseTheirShortRearGapsAndBothFinish()
        {

            var frame=new GameObject("Restored turn gaps");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true,AllowTerminalRoadYield=true};
            try
            {

                var ids=new long[]{155,322,158,325};var positions=new[]{new Vector3(17.08f,0,64.064f),new Vector3(14.92f,0,63.7074f),new Vector3(17.08f,0,57.652f),new Vector3(14.92f,0,70.1476f)};
                var yaws=new[]{339f,162f,0f,180f};var goals=new[]{new Vector3(14.08f,0,65.08f),new Vector3(17.92f,0,62.92f),positions[2],positions[3]};var endYaws=new[]{270f,90f,0f,180f};
                var roots=ids.Select(id=>new GameObject("Road body "+id,typeof(VisualGeometry))).ToArray();
                traffic.Begin();traffic.Road(new Vector3(16,0,40),new Vector3(16,0,64));traffic.Road(new Vector3(16,0,64),new Vector3(16,0,88));traffic.Road(new Vector3(0,0,64),new Vector3(16,0,64));traffic.Road(new Vector3(16,0,64),new Vector3(32,0,64));
                traffic.Solid(new Bounds(new Vector3(10,1.5f,64),new Vector3(3,3,40)),900);traffic.Solid(new Bounds(new Vector3(22,1.5f,64),new Vector3(3,3,40)),901);
                for(int i=0;i<ids.Length;i++){roots[i].transform.SetParent(frame.transform,false);roots[i].GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));traffic.Bind(ids[i],roots[i],positions[i],Quaternion.Euler(0,yaws[i],0),false,false,i>=2,8,pinnedRoute:true);}
                traffic.End(true);
                for(int step=0;step<7200;step++)
                {

                    var before=roots.Select(o=>o.transform.position).ToArray();
                    for(int i=0;i<ids.Length;i++)traffic.UpdatePinnedGoal(ids[i],goals[i],Quaternion.Euler(0,endYaws[i],0),8,i>=2||Vector3.Distance(roots[i].transform.position,goals[i])<.02f,finalRoadStop:i<2&&Vector3.Distance(roots[i].transform.position,goals[i])<.02f);
                    traffic.Tick(1f/60,false,1);var actors=traffic.Agents.ToArray();
                    for(int i=0;i<actors.Length;i++){Assert.That(Vector3.Distance(before[i],roots[i].transform.position),Is.LessThan(.4f));for(int j=i+1;j<actors.Length;j++)Assert.That(actors[i].CurrentBox.Overlaps(actors[j].CurrentBox),Is.False,"Body intersection");}
                    if(step%60==0)yield return null;
                }

                string diagnostic=SystemJson.Write(traffic.Agents.Select(a=>traffic.Describe(a)).ToArray());
                for(int i=0;i<ids.Length;i++){Assert.That(Vector3.Distance(roots[i].transform.position,goals[i]),Is.LessThan(.1f),diagnostic);Assert.That(Quaternion.Angle(roots[i].transform.rotation,Quaternion.Euler(0,endYaws[i],0)),Is.LessThan(.5f),diagnostic);}
                Assert.That(traffic.HasRoadYield,Is.False,diagnostic);
            }finally{Object.Destroy(frame);}
        }

        [UnityTest]

        public IEnumerator UnrelatedAdmissionHoldKeepsItsPoseWhenAnotherRouteRequestsRoom()
        {

            var frame=new GameObject("Unrelated held lane");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true,AllowTerminalRoadYield=true};
            try
            {

                var first=new GameObject("Westbound",typeof(VisualGeometry));var held=new GameObject("Unrelated eastbound",typeof(VisualGeometry));
                foreach(var obj in new[]{first,held}){obj.transform.SetParent(frame.transform,false);obj.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));}
                var from=new Vector3(12,0,65.08f);var parking=new Vector3(18,0,65.08f);
                traffic.Begin();traffic.Road(new Vector3(0,0,64),new Vector3(32,0,64));traffic.Bind(24,first,from,Quaternion.Euler(0,270,0),false,false,false,8,pinnedRoute:true);traffic.Bind(163,held,parking,Quaternion.Euler(0,90,0),false,false,true,8,pinnedRoute:true);traffic.End(true);
                traffic.UpdatePinnedGoal(24,new Vector3(3,0,65.08f),Quaternion.Euler(0,270,0),8,false);
                traffic.UpdatePinnedGoal(163,parking,Quaternion.Euler(0,90,0),8,true,admissionHold:true);
                traffic.RequestTerminalRoadRoom(24);
                Assert.That(traffic.HasRoadYield,Is.False,"A body behind the requester does not obstruct its step or goal");
                Assert.That(Vector3.Distance(held.transform.position,parking),Is.LessThan(.001f));
                Assert.That(traffic.Agents.Single(a=>a.Id==163).Goal,Is.EqualTo(new Vector2(parking.x,parking.z)));
                yield return null;
            }finally{Object.Destroy(frame);}
        }

        [UnityTest]

        public IEnumerator AdmissionHoldCanYieldAcrossSnapshotsThenResumeTheOriginalQueuedGoal()
        {

            var frame=new GameObject("Yieldable admission hold");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true,AllowTerminalRoadYield=true};
            var lead=new GameObject("Turning road vehicle",typeof(VisualGeometry));var held=new GameObject("Held arrival",typeof(VisualGeometry));
            foreach(var obj in new[]{lead,held}){obj.transform.SetParent(frame.transform,false);obj.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));}
            var turn=new Vector3(12,0,64.9f);var hold=new Vector3(15.6f,0,64.9f);var destination=new Vector3(24,0,64.9f);var exit=new Vector3(12,0,76);
            void Roads(){traffic.Road(new Vector3(0,0,64),new Vector3(16,0,64));traffic.Road(new Vector3(16,0,64),new Vector3(32,0,64));traffic.Road(new Vector3(16,0,40),new Vector3(16,0,64));}
            traffic.Begin();Roads();traffic.Bind(24,lead,turn,Quaternion.Euler(0,90,0),false,false,false,8,pinnedRoute:true);traffic.Bind(163,held,hold,Quaternion.Euler(0,90,0),false,false,true,8,pinnedRoute:true);traffic.End(true);
            bool admitted=false,movedWhileHeld=false;
            for(int step=0;step<3600;step++)
            {
                if(!admitted&&Vector3.Distance(held.transform.position,hold)>.3f)movedWhileHeld=true;
                if(movedWhileHeld&&Quaternion.Angle(lead.transform.rotation,Quaternion.Euler(0,0,0))<.5f)admitted=true;
                bool leadDone=admitted&&Vector3.Distance(lead.transform.position,exit)<.02f;
                bool heldDone=admitted&&Vector3.Distance(held.transform.position,destination)<.02f&&Quaternion.Angle(held.transform.rotation,Quaternion.Euler(0,90,0))<.5f;
                if(step%6==0)
                {
                    traffic.Begin();Roads();traffic.Bind(24,lead,admitted?exit:turn,Quaternion.Euler(0,0,0),false,false,leadDone,8,pinnedRoute:true);
                    traffic.Bind(163,held,admitted?destination:hold,Quaternion.Euler(0,90,0),false,false,!admitted||heldDone,8,pinnedRoute:true);traffic.End(false);
                }
                traffic.UpdatePinnedGoal(24,admitted?exit:turn,Quaternion.Euler(0,0,0),8,leadDone,finalRoadStop:leadDone);
                traffic.UpdatePinnedGoal(163,admitted?destination:hold,Quaternion.Euler(0,90,0),8,!admitted||heldDone,finalRoadStop:heldDone,admissionHold:!admitted);
                var before=new[]{lead.transform.position,held.transform.position};traffic.Tick(1f/60,false,1);var actors=traffic.Agents.ToArray();
                Assert.That(actors[0].CurrentBox.Overlaps(actors[1].CurrentBox),Is.False);Assert.That(Vector3.Distance(before[0],lead.transform.position),Is.LessThan(.4f));Assert.That(Vector3.Distance(before[1],held.transform.position),Is.LessThan(.4f));if(step%60==0)yield return null;
            }
            string diagnostic=SystemJson.Write(traffic.Agents.Select(a=>traffic.Describe(a)).ToArray());Assert.That(movedWhileHeld&&admitted,Is.True,diagnostic);
            Assert.That(Vector3.Distance(lead.transform.position,exit),Is.LessThan(.1f),diagnostic);Assert.That(Vector3.Distance(held.transform.position,destination),Is.LessThan(.1f),diagnostic);Assert.That(traffic.HasRoadYield,Is.False,diagnostic);Object.Destroy(frame);
        }

        [UnityTest]

        public IEnumerator AngledAdmissionHoldYieldsAfterTheTurningNeighbourBacksOff()=>YieldableAngledAdmissionScenario(true);
        [UnityTest]
        public IEnumerator LiveAdmissionHoldCanYieldWhileTheTownIsStillRunning()=>YieldableAngledAdmissionScenario(false);
        private IEnumerator YieldableAngledAdmissionScenario(bool terminalYield)
        {

            var frame=new GameObject("Yieldable admission hold");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true,AllowTerminalRoadYield=terminalYield};
            var lead=new GameObject("Turning road vehicle",typeof(VisualGeometry));var held=new GameObject("Held arrival",typeof(VisualGeometry));
            foreach(var obj in new[]{lead,held}){obj.transform.SetParent(frame.transform,false);obj.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));}
            var turn=new Vector3(13.6f,0,65.08f);var hold=new Vector3(15.9104f,0,63.08f);var destination=new Vector3(10,0,56);var exit=new Vector3(3,0,65.08f);
            void Roads(){traffic.Road(new Vector3(0,0,64),new Vector3(16,0,64));traffic.Road(new Vector3(16,0,64),new Vector3(32,0,64));traffic.Road(new Vector3(16,0,40),new Vector3(16,0,64));}
            traffic.Begin();Roads();traffic.Bind(24,lead,turn,Quaternion.Euler(0,267.3047f,0),false,false,false,8,pinnedRoute:true);traffic.Bind(163,held,hold,Quaternion.Euler(0,225,0),false,false,true,8,pinnedRoute:true);traffic.End(true);
            try
            {
            bool admitted=false,movedWhileHeld=false;
            for(int step=0;step<3600;step++)
            {
                if(!admitted&&Vector3.Distance(held.transform.position,hold)>.3f)movedWhileHeld=true;
                if(movedWhileHeld&&Quaternion.Angle(lead.transform.rotation,Quaternion.Euler(0,270,0))<.5f)admitted=true;
                bool leadDone=admitted&&Vector3.Distance(lead.transform.position,exit)<.02f;
                bool heldDone=admitted&&Vector3.Distance(held.transform.position,destination)<.02f&&Quaternion.Angle(held.transform.rotation,Quaternion.Euler(0,180,0))<.5f;
                if(step%6==0)
                {
                    traffic.Begin();Roads();traffic.Bind(24,lead,admitted?exit:turn,Quaternion.Euler(0,270,0),false,false,leadDone,8,pinnedRoute:true);
                    traffic.Bind(163,held,admitted?destination:hold,Quaternion.Euler(0,admitted?180:225,0),false,false,!admitted||heldDone,8,pinnedRoute:true);traffic.End(false);
                }
                traffic.UpdatePinnedGoal(24,admitted?exit:turn,Quaternion.Euler(0,270,0),8,leadDone,finalRoadStop:leadDone);
                traffic.UpdatePinnedGoal(163,admitted?destination:hold,Quaternion.Euler(0,admitted?180:225,0),8,!admitted||heldDone,finalRoadStop:heldDone,admissionHold:!admitted);
                var before=new[]{lead.transform.position,held.transform.position};traffic.Tick(1f/60,false,1);var actors=traffic.Agents.ToArray();
                Assert.That(actors[0].CurrentBox.Overlaps(actors[1].CurrentBox),Is.False);Assert.That(Vector3.Distance(before[0],lead.transform.position),Is.LessThan(.4f));Assert.That(Vector3.Distance(before[1],held.transform.position),Is.LessThan(.4f));if(step%60==0)yield return null;
            }
            string diagnostic=SystemJson.Write(traffic.Agents.Select(a=>traffic.Describe(a)).ToArray());Assert.That(movedWhileHeld&&admitted,Is.True,diagnostic);
            Assert.That(Vector3.Distance(lead.transform.position,exit),Is.LessThan(.1f),diagnostic);Assert.That(Vector3.Distance(held.transform.position,destination),Is.LessThan(.1f),diagnostic);Assert.That(traffic.HasRoadYield,Is.False,diagnostic);Assert.That(Quaternion.Angle(lead.transform.rotation,Quaternion.Euler(0,270,0)),Is.LessThan(.5f),diagnostic);Assert.That(Quaternion.Angle(held.transform.rotation,Quaternion.Euler(0,180,0)),Is.LessThan(.5f),diagnostic);
            }finally{Object.Destroy(frame);}
        }

        [UnityTest]

        public IEnumerator EnteredTownArrivalFinishesBeforeTheOlderRoadQueueCanTakeItsYard()
        {

            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;
            var host=Object.FindFirstObjectByType<GameHost>();host.HarnessMode=true;var demo=new TownDemo();
            while(demo.Simulation.Result==Outcome.Running){for(int i=0;i<200&&demo.Simulation.Result==Outcome.Running;i++)demo.Step();yield return null;}
            host.InstallSimulation(demo.Simulation);host.SetSpeed(0);host.World.ManualPresentation=true;host.World.Traffic.AllowTerminalRoadYield=true;
            var hash=host.Simulation.ComputeLogicalHash();var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            var views=(IDictionary)typeof(WorldView).GetField("freightObjects",flags).GetValue(host.World);
            var leases=(IDictionary)typeof(WorldView).GetField("stationViewLeases",flags).GetValue(host.World);
            var parking=(IDictionary)typeof(WorldView).GetField("freightParking",flags).GetValue(host.World);
            var gate=host.State.Buildings.Single(b=>b.Kind==BuildingKind.Gate);var plan=parking[gate.Id];
            object Get(object target,string name)=>target.GetType().GetField(name).GetValue(target);
            void Put(object target,string name,object value)=>target.GetType().GetField(name).SetValue(target,value);
            var outward=(Vector3)Get(plan,"Outward");var side=(Vector3)Get(plan,"Side");float row=(float)Get(plan,"Row");var access=host.World.Position(gate.Access);
            var ids=host.State.Freight.Carriers.Where(c=>c.Arrived&&c.Class!=FreightClass.Train).Select(c=>c.Id).Take(2).ToArray();Assert.That(ids.Length,Is.EqualTo(2));
            foreach(DictionaryEntry entry in views){Put(entry.Value,"PhysicalFacility",0L);Put(entry.Value,"Road",false);}
            host.World.Traffic.Begin();host.World.Traffic.End(true);
            var finalPoses=new object[2];
            for(int i=0;i<2;i++)
            {

                var view=views[ids[i]];var root=(GameObject)Get(view,"Root");root.transform.position=i==0?access+outward*4:access+side*20-outward*1.08f;
                root.transform.rotation=Quaternion.LookRotation(i==0?outward:-side);
                Put(view,"Road",true);Put(view,"PhysicalFacility",0L);Put(view,"PhysicalBay",-1);Put(view,"YieldFromBay",-1);Put(view,"YieldToBay",-1);Put(view,"ReleasedDeparture",0L);
                Put(view,"WaitingFacility",gate.Id);Put(view,"WaitOrder",i==0?10L:1L);
                var queue=Get(view,"RoadPath");queue.GetType().GetMethod("Clear").Invoke(queue,null);var pose=System.Activator.CreateInstance(queue.GetType().GetGenericArguments()[0],true);
                Put(pose,"Position",access+side*(5+i*2.25f)+outward*row);Put(pose,"Heading",Quaternion.LookRotation(outward));Put(pose,"Bay",true);Put(pose,"Facility",gate.Id);Put(pose,"Arrival",true);Put(pose,"BaySlot",i);
                queue.GetType().GetMethod("Enqueue").Invoke(queue,new[]{pose});
                finalPoses[i]=pose;
            }

            var insideQueue=Get(views[ids[0]],"RoadPath");var enqueue=insideQueue.GetType().GetMethod("Enqueue");var clear=insideQueue.GetType().GetMethod("Clear");
            var roadSample=System.Activator.CreateInstance(insideQueue.GetType().GetGenericArguments()[0],true);
            Put(roadSample,"Position",access);Put(roadSample,"Heading",Quaternion.LookRotation(-outward));Put(roadSample,"Linear",true);Put(roadSample,"Facility",gate.Id);Put(roadSample,"Arrival",true);
            clear.Invoke(insideQueue,null);enqueue.Invoke(insideQueue,new[]{roadSample});enqueue.Invoke(insideQueue,new[]{finalPoses[0]});
            Assert.That((bool)typeof(WorldView).GetMethod("EnteredStationArrival",flags).Invoke(host.World,new[]{views[ids[0]],(object)gate.Id}),Is.False,"A future arrival on a public road has not entered its yard");
            clear.Invoke(insideQueue,null);enqueue.Invoke(insideQueue,new[]{finalPoses[0]});
            Assert.That((bool)typeof(WorldView).GetMethod("EnteredStationArrival",flags).Invoke(host.World,new[]{views[ids[0]],(object)gate.Id}),Is.True);
            var lease=System.Activator.CreateInstance(leases.GetType().GetGenericArguments()[1],true);Put(lease,"Carrier",ids[1]);Put(lease,"Arrival",true);leases[gate.Id]=lease;
            var schedule=typeof(WorldView).GetMethod("ScheduleStationManoeuvres",flags);schedule.Invoke(host.World,null);
            Assert.That(leases.Contains(gate.Id),Is.True);Assert.That((long)Get(leases[gate.Id],"Carrier"),Is.EqualTo(ids[0]));Assert.That((bool)Get(leases[gate.Id],"Committed"),Is.True);
            Put(views[ids[1]],"WaitOrder",0L);schedule.Invoke(host.World,null);Assert.That((long)Get(leases[gate.Id],"Carrier"),Is.EqualTo(ids[0]));
            foreach(long id in ids)Assert.That((int)Get(views[id],"RoadPath").GetType().GetProperty("Count").GetValue(Get(views[id],"RoadPath")),Is.EqualTo(1));
            Assert.That(host.Simulation.ComputeLogicalHash(),Is.EqualTo(hash));
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;
        }

        [UnityTest]

        public IEnumerator TerminalUnalignedStopYieldsForTheGateAndReturnsToItsExactHeading()
        {

            var frame=new GameObject("Unfinished terminal heading");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true,AllowTerminalRoadYield=true};
            var stopped=new GameObject("Terminal vehicle",typeof(VisualGeometry));var arriving=new GameObject("Held arrival",typeof(VisualGeometry));
            foreach(var obj in new[]{stopped,arriving}){obj.transform.SetParent(frame.transform,false);obj.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));}
            var terminal=new Vector3(13.6f,0,65.08f);var hold=new Vector3(15.9104f,0,63.08f);var berth=new Vector3(10,0,56);var entry=new Vector3(16,0,64);
            traffic.Begin();traffic.Road(new Vector3(0,0,64),entry);traffic.Road(entry,new Vector3(32,0,64));traffic.Road(new Vector3(16,0,40),entry);
            traffic.Bind(24,stopped,terminal,Quaternion.Euler(0,267.3047f,0),false,false,true,8,pinnedRoute:true);
            traffic.Bind(163,arriving,hold,Quaternion.Euler(0,225,0),false,false,true,8,pinnedRoute:true);traffic.End(true);
            traffic.UpdatePinnedGoal(24,terminal,Quaternion.Euler(0,270,0),8,true,finalRoadStop:true);
            traffic.UpdatePinnedGoal(163,hold,Quaternion.Euler(0,225,0),8,true);
            bool admitted=false,arrived=false;
            for(int step=0;step<3600;step++)
            {

                if(!admitted){admitted=traffic.ReserveRoadEntry(163,entry,includeYard:true);if(!admitted)traffic.RequestTerminalRoadRoom(163);}
                arrived=admitted&&Vector3.Distance(arriving.transform.position,berth)<.02f&&Quaternion.Angle(arriving.transform.rotation,Quaternion.Euler(0,180,0))<.5f;
                if(arrived)traffic.ClearRoadEntries();
                traffic.UpdatePinnedGoal(24,terminal,Quaternion.Euler(0,270,0),8,true,finalRoadStop:true);
                traffic.UpdatePinnedGoal(163,admitted?berth:hold,Quaternion.Euler(0,admitted?180:225,0),8,!admitted||arrived,finalRoadStop:arrived);
                var before=new[]{stopped.transform.position,arriving.transform.position};traffic.Tick(1f/60,false,1);var actors=traffic.Agents.ToArray();
                Assert.That(actors[0].CurrentBox.Overlaps(actors[1].CurrentBox),Is.False);Assert.That(Vector3.Distance(before[0],stopped.transform.position),Is.LessThan(.4f));Assert.That(Vector3.Distance(before[1],arriving.transform.position),Is.LessThan(.4f));if(step%60==0)yield return null;
            }

            string diagnostic=SystemJson.Write(traffic.Agents.Select(a=>traffic.Describe(a)).ToArray());Assert.That(admitted&&arrived,Is.True,diagnostic);
            Assert.That(Vector3.Distance(stopped.transform.position,terminal),Is.LessThan(.1f),diagnostic);Assert.That(Quaternion.Angle(stopped.transform.rotation,Quaternion.Euler(0,270,0)),Is.LessThan(.5f),diagnostic);Assert.That(traffic.HasRoadYield,Is.False,diagnostic);Object.Destroy(frame);
        }

        [UnityTest]

        public IEnumerator WideTerrainBypassEscapesAChokedCorridorAndReachesTheOriginalGoal()
        {

            var frame=new GameObject("Wide bypass");var person=new GameObject("Walker",typeof(VisualGeometry));person.transform.SetParent(frame.transform,false);
            person.GetComponent<VisualGeometry>().Body=new Bounds(Vector3.up,new Vector3(1.0333f,2,1.0333f));
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true,pedestrianHint:(from,to)=>new Vector2(64,220)){ContinuousActorReservations=true};
            var obstacles=new[]{new Bounds(new Vector3(56,10,212),new Vector3(11.7f,20,11.7f)),new Bounds(new Vector3(72,10,212),new Vector3(11.7f,20,11.7f)),new Bounds(new Vector3(64.2f,1,215.1f),new Vector3(1.7f,2,1.8f))};
            traffic.Begin();for(int i=0;i<obstacles.Length;i++)traffic.Solid(obstacles[i],100+i);
            traffic.Bind(1,person,new Vector3(63,0,212.8584f),Quaternion.identity,true,false,false,4,coherentWalk:true,trackWalking:true);traffic.End(true);
            traffic.Begin();for(int i=0;i<obstacles.Length;i++)traffic.Solid(obstacles[i],100+i);
            traffic.Bind(1,person,new Vector3(64,0,245),Quaternion.identity,true,false,false,4,coherentWalk:true,trackWalking:true);traffic.End(false);
            for(int step=0;step<4800;step++)
            {

                var actor=traffic.Agents.Single();var before=actor.Position;traffic.Tick(1f/60,false,1);Assert.That(Vector2.Distance(before,actor.Position),Is.LessThan(.3f));
                foreach(var box in obstacles)Assert.That(actor.CurrentBox.Overlaps(new PresentationTraffic.Box{Center=new Vector2(box.center.x,box.center.z),Half=new Vector2(box.extents.x,box.extents.z),Bottom=box.min.y,Top=box.max.y}),Is.False);
                if(step%60==0)yield return null;
            }

            Assert.That(Vector3.Distance(person.transform.position,new Vector3(64,0,245)),Is.LessThan(.2f),SystemJson.Write(traffic.Agents.Select(a=>traffic.Describe(a)).ToArray()));Object.Destroy(frame);
        }

        [UnityTest]

        public IEnumerator WideTerrainSearchIncludesObstacleAboveTheEndpointHeight()
        {
            var frame=new GameObject("Raised ground obstacle");var person=new GameObject("Walker",typeof(VisualGeometry));person.transform.SetParent(frame.transform,false);
            person.GetComponent<VisualGeometry>().Body=new Bounds(Vector3.up,new Vector3(.5f,2,.5f));
            float Ground(Vector3 p)=>1.2f*Mathf.Max(0,1-Mathf.Abs(p.x-40)/4.5f);
            var traffic=new PresentationTraffic(frame.transform,Ground,_=>true,terrainHeightRange:(min,max)=>new Vector2(0,1.2f)){ContinuousActorReservations=true};
            var obstacle=new Bounds(new Vector3(40,3.3f,32),Vector3.one);traffic.Begin();traffic.Solid(obstacle,100);
            traffic.Bind(1,person,new Vector3(35.5f,0,32),Quaternion.identity,true,false,false,4,coherentWalk:true,trackWalking:true);traffic.End(true);
            traffic.Begin();traffic.Solid(obstacle,100);traffic.Bind(1,person,new Vector3(44.5f,0,32),Quaternion.identity,true,false,false,4,coherentWalk:true,trackWalking:true);traffic.End(false);
            for(int step=0;step<1800;step++)
            {
                var actor=traffic.Agents.Single();var before=actor.Position;traffic.Tick(1f/60,false,1);Assert.That(Vector2.Distance(before,actor.Position),Is.LessThan(.3f));
                Assert.That(actor.CurrentBox.Overlaps(new PresentationTraffic.Box{Center=new Vector2(40,32),Half=Vector2.one*.5f,Bottom=2.8f,Top=3.8f}),Is.False);if(step%60==0)yield return null;
            }
            Assert.That(Vector3.Distance(person.transform.position,new Vector3(44.5f,0,32)),Is.LessThan(.2f),SystemJson.Write(traffic.Agents.Select(a=>traffic.Describe(a)).ToArray()));Object.Destroy(frame);
        }
        [UnityTest]
        public IEnumerator DenseWalkingObstaclesKeepTheNarrowEntranceReachable()
        {
            var frame=new GameObject("Dense walking obstacles");var person=new GameObject("Walker",typeof(VisualGeometry));person.transform.SetParent(frame.transform,false);
            person.GetComponent<VisualGeometry>().Body=new Bounds(Vector3.up,new Vector3(.5f,2,.5f));
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};var boxes=new System.Collections.Generic.List<Bounds>();
            for(int x=4;x<=16;x+=2)for(int z=24;z<=40;z+=2)boxes.Add(new Bounds(new Vector3(x,1.5f,z),new Vector3(.3f,3,.3f)));
            boxes.Add(new Bounds(new Vector3(18,1.5f,27.08f),new Vector3(.3f,3,10.16f)));
            boxes.Add(new Bounds(new Vector3(18,1.5f,38.56f),new Vector3(.3f,3,10.88f)));
            traffic.Begin();foreach(var box in boxes)traffic.Solid(box,100);traffic.Bind(1,person,new Vector3(0,0,32),Quaternion.identity,true,false,false,4,coherentWalk:true,trackWalking:true);traffic.End(true);
            for(int step=0;step<4800;step++)
            {
                if(step==0){traffic.Begin();foreach(var box in boxes)traffic.Solid(box,100);traffic.Bind(1,person,new Vector3(20,0,32.64f),Quaternion.identity,true,false,false,4,coherentWalk:true,trackWalking:true);traffic.End(false);}
                var actor=traffic.Agents.Single();var before=actor.Position;traffic.Tick(1f/60,false,1);Assert.That(Vector2.Distance(before,actor.Position),Is.LessThan(.3f));
                foreach(var box in boxes)Assert.That(actor.CurrentBox.Overlaps(new PresentationTraffic.Box{Center=new Vector2(box.center.x,box.center.z),Half=new Vector2(box.extents.x,box.extents.z),Bottom=box.min.y,Top=box.max.y}),Is.False);
                if(step%60==0)yield return null;
            }
            Assert.That(Vector3.Distance(person.transform.position,new Vector3(20,0,32.64f)),Is.LessThan(.2f),SystemJson.Write(traffic.Agents.Select(a=>traffic.Describe(a)).ToArray()));Object.Destroy(frame);
        }
        [UnityTest]
        public IEnumerator TightRestoredQueueReversesWithinItsGapAndReleasesTheLeadingTurn()
        {return RunTightRestoredQueue(false);}
        [UnityTest]
        public IEnumerator TightRestoredQueueCanChangeRouteAndStillYieldAgain()
        {return RunTightRestoredQueue(true);}
        private IEnumerator RunTightRestoredQueue(bool redirect)
        {
            var frame=new GameObject("Tight restored turn");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var trucks=new[]{new GameObject("Turning lead",typeof(VisualGeometry)),new GameObject("Following truck",typeof(VisualGeometry)),new GameObject("Held rear",typeof(VisualGeometry))};
            foreach(var truck in trucks){truck.transform.SetParent(frame.transform,false);truck.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));}
            var lead=new Vector3(44.6875f,0,64.8261f);traffic.Begin();
            traffic.Road(new Vector3(20,0,64),new Vector3(44,0,64));traffic.Road(new Vector3(44,0,64),new Vector3(68,0,64));traffic.Road(new Vector3(44,0,40),new Vector3(44,0,64));
            traffic.Solid(new Bounds(new Vector3(58.5f,1.5f,63.8f),new Vector3(23,3,.2f)),100);traffic.Solid(new Bounds(new Vector3(58.5f,1.5f,66.35f),new Vector3(23,3,.2f)),101);
            traffic.Bind(1,trucks[0],lead,Quaternion.Euler(0,-27,0),false,false,false,8,designatedBay:true,pinnedRoute:true);
            traffic.Bind(2,trucks[1],new Vector3(48,0,65.08f),Quaternion.Euler(0,270,0),false,false,false,8,pinnedRoute:true);
            traffic.Bind(3,trucks[2],new Vector3(53.1801f,0,65.08f),Quaternion.Euler(0,270,0),false,false,true,8,designatedBay:true,pinnedRoute:true);traffic.End(true);
            bool turned=false,redirected=false;var end=new Vector3(36,0,65.08f);var followingEnd=new Vector3(40.16f,0,65.08f);
            for(int step=0;step<3000;step++)
            {
                if(Quaternion.Angle(trucks[0].transform.rotation,Quaternion.Euler(0,270,0))<.5f)turned=true;
                traffic.UpdatePinnedGoal(1,turned?end:lead,Quaternion.Euler(0,270,0),8,turned,finalRoadStop:turned,turnSoon:!turned);
                traffic.UpdatePinnedGoal(2,followingEnd,Quaternion.Euler(0,270,0),8,false);
                if(redirect&&!redirected&&trucks[1].transform.position.x>48.1f)
                {
                    traffic.UpdatePinnedGoal(2,followingEnd,Quaternion.Euler(0,90,0),8,false);
                    traffic.UpdatePinnedGoal(2,followingEnd,Quaternion.Euler(0,270,0),8,false);redirected=true;
                }
                traffic.UpdatePinnedGoal(3,new Vector3(53.1801f,0,65.08f),Quaternion.Euler(0,270,0),8,true,finalRoadStop:true);
                var before=trucks.Select(t=>t.transform.position).ToArray();traffic.Tick(1f/60,false,1);var actors=traffic.Agents.ToArray();
                for(int i=0;i<actors.Length;i++){Assert.That(Vector3.Distance(before[i],trucks[i].transform.position),Is.LessThan(.4f));for(int j=i+1;j<actors.Length;j++)Assert.That(actors[i].CurrentBox.Overlaps(actors[j].CurrentBox),Is.False);}
                if(step%60==0)yield return null;
            }
            string diagnostic=SystemJson.Write(traffic.Agents.Select(a=>traffic.Describe(a)).ToArray());Assert.That(turned,Is.True,diagnostic);if(redirect)Assert.That(redirected,Is.True,diagnostic);
            Assert.That(Vector3.Distance(trucks[0].transform.position,end),Is.LessThan(.1f),diagnostic);Assert.That(Vector3.Distance(trucks[1].transform.position,followingEnd),Is.LessThan(.1f),diagnostic);Assert.That(traffic.HasRoadYield,Is.False,diagnostic);Object.Destroy(frame);
        }
        [UnityTest]
        public IEnumerator TwoLinkRoadBendAdmitsOpposingWholeTurnsAndBothTrucksFinish()
        {
            var frame=new GameObject("Two-link road bend");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var trucks=new[]{new GameObject("Eastbound",typeof(VisualGeometry)),new GameObject("Southbound",typeof(VisualGeometry))};
            foreach(var truck in trucks){truck.transform.SetParent(frame.transform,false);truck.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));}
            var center=new Vector3(32,0,32);var corners=new[]{center+new Vector3(1.08f,0,-1.08f),center+new Vector3(-1.08f,0,1.08f)};
            var exits=new[]{center+new Vector3(1.08f,0,3),center+new Vector3(-3,0,1.08f)};
            var ends=new[]{center+new Vector3(1.08f,0,20),center+new Vector3(-20,0,1.08f)};var stages=new int[2];
            traffic.Begin();traffic.Road(center+Vector3.left*24,center);traffic.Road(center,center+Vector3.forward*24);
            traffic.Bind(1,trucks[0],center+new Vector3(-20,0,-1.08f),Quaternion.Euler(0,90,0),false,false,false,8,pinnedRoute:true);
            traffic.Bind(2,trucks[1],center+new Vector3(-1.08f,0,20),Quaternion.Euler(0,180,0),false,false,false,8,pinnedRoute:true);traffic.End(true);
            for(int step=0;step<2400;step++)
            {
                for(int i=0;i<2;i++)
                {
                    var target=stages[i]==0?corners[i]:stages[i]==1?exits[i]:ends[i];
                    float heading=stages[i]==0?(i==0?90:180):(i==0?0:270);
                    if(stages[i]<2&&Vector3.Distance(trucks[i].transform.position,target)<.02f&&Quaternion.Angle(trucks[i].transform.rotation,Quaternion.Euler(0,heading,0))<1)stages[i]++;
                    target=stages[i]==0?corners[i]:stages[i]==1?exits[i]:ends[i];heading=stages[i]==0?(i==0?90:180):(i==0?0:270);
                    traffic.UpdatePinnedGoal(i+1,target,Quaternion.Euler(0,heading,0),8,stages[i]==2,finalRoadStop:stages[i]==2,turnSoon:stages[i]<2);
                }
                var before=trucks.Select(t=>t.transform.position).ToArray();traffic.Tick(1f/60,false,1);var actors=traffic.Agents.ToArray();
                Assert.That(actors[0].CurrentBox.Overlaps(actors[1].CurrentBox),Is.False);
                for(int i=0;i<2;i++)Assert.That(Vector3.Distance(before[i],trucks[i].transform.position),Is.LessThan(.4f));if(step%60==0)yield return null;
            }
            string diagnostic=SystemJson.Write(traffic.Agents.Select(a=>traffic.Describe(a)).ToArray());
            for(int i=0;i<2;i++)Assert.That(Vector3.Distance(trucks[i].transform.position,ends[i]),Is.LessThan(.1f),diagnostic);Object.Destroy(frame);
        }
        [UnityTest]
        public IEnumerator DistantOpposingWalkerYieldsAndReturnsWithoutAnotherLogicalSnapshot()
        {
            var frame=new GameObject("Distant walking courtesy");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var objects=new[]{new GameObject("First",typeof(VisualGeometry)),new GameObject("Second",typeof(VisualGeometry))};foreach(var obj in objects){obj.transform.SetParent(frame.transform,false);obj.GetComponent<VisualGeometry>().Body=new Bounds(Vector3.up,new Vector3(.84f,2,1.02f));}
            var ends=new[]{new Vector3(64,0,100),new Vector3(64,0,24)};
            traffic.Begin();for(int i=0;i<2;i++)traffic.Bind(i+1,objects[i],new Vector3(64,0,60+i*4),Quaternion.identity,true,false,false,4,coherentWalk:true,trackWalking:true);traffic.End(true);
            for(int i=0;i<2;i++){traffic.UpdatePinnedGoal(i+1,ends[i],Quaternion.identity,4);traffic.Agents.Single(a=>a.Id==i+1).Waiting=2;}
            typeof(PresentationTraffic).GetMethod("RequestPassage",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).Invoke(traffic,new object[]{traffic.Agents.First()});
            Assert.That(traffic.Agents.Last().YieldTime,Is.GreaterThan(0));
            for(int step=0;step<2400;step++)
            {
                traffic.Tick(1f/60,false,1);var actors=traffic.Agents.ToArray();Assert.That(actors[0].CurrentBox.Overlaps(actors[1].CurrentBox),Is.False);if(step%60==0)yield return null;
            }
            for(int i=0;i<2;i++)Assert.That(Vector3.Distance(objects[i].transform.position,ends[i]),Is.LessThan(.2f));Object.Destroy(frame);
        }
        [UnityTest]
        public IEnumerator StationReverseApproachKeepsItsRearOutsideTheRailTurningEnvelope()
        {
            var frame=new GameObject("Station rail approach");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var truck=new GameObject("Truck",typeof(VisualGeometry));truck.transform.SetParent(frame.transform,false);truck.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
            traffic.Begin();traffic.RailCorridor(new Vector3(40,0,88),new Vector3(40,0,88),true);traffic.Bind(1,truck,new Vector3(39,0,80.4f),Quaternion.Euler(0,180,0),false,false,false,8,pinnedRoute:true);traffic.End(true);
            var finish=new Vector3(39,0,83.9f);traffic.UpdatePinnedGoal(1,finish,Quaternion.Euler(0,180,0),8);
            for(int i=0;i<600;i++){traffic.Tick(1f/60,false,1);Assert.That(traffic.StaticFree(traffic.Agents.Single()),Is.True);if(i%60==0)yield return null;}
            Assert.That(Vector3.Distance(truck.transform.position,finish),Is.LessThan(.15f));Object.Destroy(frame);
        }

        [UnityTest]
        public IEnumerator ServiceProfessionHasAnOriginalSatchelInsideTheExistingBodyAndTwoLods()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;
            var host=Object.FindFirstObjectByType<GameHost>();host.HarnessMode=true;host.InstallSimulation(TownLoadScenario.Create());host.SetSpeed(0);host.World.ManualPresentation=true;
            foreach(Profession profession in System.Enum.GetValues(typeof(Profession)))
            {
                var worker=host.State.Workers.First(w=>w.Profession==profession);var root=host.World.GetComponentsInChildren<EntityIdentity>().Single(e=>e.Id==worker.Id&&e.GetComponent<VisualGeometry>()!=null);
                var bags=root.GetComponentsInChildren<MeshFilter>().Where(m=>m.name.EndsWith("ServiceSatchel")).ToArray();
                if(profession!=Profession.Service){Assert.That(bags,Is.Empty);continue;}
                Assert.That(bags.Length,Is.EqualTo(2));
                foreach(var bag in bags)
                {
                    Assert.That(bag.sharedMesh.triangles.Length/3,Is.EqualTo(bag.name.StartsWith("LOD1_")?24:36));Assert.That(bag.GetComponent<Renderer>().sharedMaterial.shader,Is.EqualTo(host.Content.WorldShader));
                    var bounds=bag.sharedMesh.bounds;var body=root.GetComponent<VisualGeometry>().Body;
                    for(int x=-1;x<=1;x+=2)for(int y=-1;y<=1;y+=2)for(int z=-1;z<=1;z+=2){var corner=bounds.center+Vector3.Scale(bounds.extents,new Vector3(x,y,z));Assert.That(body.Contains(root.transform.InverseTransformPoint(bag.transform.TransformPoint(corner))),Is.True);}
                }
            }
        }

        [UnityTest]
        public IEnumerator NeighbouringTrucksExecuteTheClearGradualCurveInsteadOfTurningInPlace()
        {
            var frame=new GameObject("Recorded yielding corner");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var objects=new[]{new GameObject("First",typeof(VisualGeometry)),new GameObject("Second",typeof(VisualGeometry))};foreach(var obj in objects){obj.transform.SetParent(frame.transform,false);obj.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));}
            var starts=new[]{new Vector3(47.936f,0,81.08f),new Vector3(49.08f,0,78.336f)};var ends=new[]{new Vector3(51.936f,0,87.08f),new Vector3(53.08f,0,72.336f)};var angles=new[]{213.690063f,326.309937f};
            traffic.Begin();for(int i=0;i<2;i++)traffic.Bind(i+1,objects[i],starts[i],Quaternion.Euler(0,i==0?270:0,0),false,false,false,8,pinnedRoute:true);traffic.End(true);
            for(int i=0;i<2;i++)traffic.UpdatePinnedGoal(i+1,ends[i],Quaternion.Euler(0,angles[i],0),8);
            for(int step=0;step<2400;step++)
            {
                traffic.Tick(1f/60,false,1);var actors=traffic.Agents.ToArray();Assert.That(actors[0].CurrentBox.Overlaps(actors[1].CurrentBox),Is.False,"step="+step);if(step%60==0)yield return null;
            }
            for(int i=0;i<2;i++){Assert.That(Vector3.Distance(objects[i].transform.position,ends[i]),Is.LessThan(.2f));Assert.That(Quaternion.Angle(objects[i].transform.rotation,Quaternion.Euler(0,angles[i],0)),Is.LessThan(1));}Object.Destroy(frame);
        }

        [UnityTest]
        public IEnumerator UnavailableWalkingGoalStaysPendingAndRetriesAfterTheObstacleIsRemoved()
        {
            var frame=new GameObject("Unavailable walking goal");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var person=new GameObject("Walker",typeof(VisualGeometry));person.transform.SetParent(frame.transform,false);person.GetComponent<VisualGeometry>().Body=new Bounds(Vector3.up,new Vector3(.84f,2,1.02f));
            traffic.Begin();traffic.Bind(1,person,Vector3.zero,Quaternion.identity,true,false,false,4,coherentWalk:true,trackWalking:true);traffic.End(true);
            traffic.Begin();traffic.Solid(new Bounds(new Vector3(64,1,64),new Vector3(80,2,80)),91);traffic.Bind(1,person,new Vector3(64,0,64),Quaternion.identity,true,false,false,4,coherentWalk:true,trackWalking:true);traffic.End(false);
            for(int i=0;i<30;i++)traffic.Tick(1f/60,false,1);
            Assert.That(traffic.Agents.Single().GoalUnavailable,Is.True);Assert.That(person.transform.position,Is.EqualTo(Vector3.zero));
            traffic.Begin();traffic.Bind(1,person,new Vector3(64,0,64),Quaternion.identity,true,false,false,4,coherentWalk:true,trackWalking:true);traffic.End(false);
            for(int i=0;i<3600;i++){traffic.Tick(1f/60,false,1);if(i%60==0)yield return null;}
            Assert.That(traffic.Agents.Single().GoalUnavailable,Is.False);Assert.That(Vector3.Distance(person.transform.position,new Vector3(64,0,64)),Is.LessThan(.2f));Object.Destroy(frame);
        }

        [UnityTest]
        public IEnumerator ShortWalkingSearchExpandsAroundALongWallAndReachesTheGoal()
        {
            var frame=new GameObject("Long walking obstacle");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var person=new GameObject("Walker",typeof(VisualGeometry));person.transform.SetParent(frame.transform,false);person.GetComponent<VisualGeometry>().Body=new Bounds(Vector3.up,new Vector3(.84f,2,1.02f));
            traffic.Begin();traffic.Solid(new Bounds(new Vector3(6,1,0),new Vector3(2,2,20)),91);traffic.Bind(1,person,Vector3.zero,Quaternion.identity,true,false,false,4,coherentWalk:true,trackWalking:true);traffic.End(true);
            traffic.UpdatePinnedGoal(1,new Vector3(12,0,0),Quaternion.identity,4);
            for(int i=0;i<3600;i++){traffic.Tick(1f/60,false,1);Assert.That(traffic.StaticFree(traffic.Agents.Single()),Is.True);if(i%60==0)yield return null;}
            Assert.That(Vector3.Distance(person.transform.position,new Vector3(12,0,0)),Is.LessThan(.2f));Object.Destroy(frame);
        }

        [UnityTest]
        public IEnumerator StandingWorkerKeepsItsYieldAcrossLogicalSnapshotsAndBothWalkersFinish()
        {
            var frame=new GameObject("Yield through snapshots");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var objects=new[]{new GameObject("Walker",typeof(VisualGeometry)),new GameObject("Waiting",typeof(VisualGeometry))};foreach(var obj in objects){obj.transform.SetParent(frame.transform,false);obj.GetComponent<VisualGeometry>().Body=new Bounds(Vector3.up,new Vector3(.84f,2,1.02f));}
            traffic.Begin();traffic.Bind(1,objects[0],Vector3.zero,Quaternion.identity,true,false,false,4,coherentWalk:true,trackWalking:true);traffic.Bind(2,objects[1],new Vector3(0,0,4),Quaternion.identity,true,false,true,4,coherentWalk:true);traffic.End(true);
            for(int i=0;i<1200;i++)
            {
                if(i%6==0){traffic.Begin();traffic.Bind(1,objects[0],new Vector3(0,0,8),Quaternion.identity,true,false,false,4,coherentWalk:true,trackWalking:true);traffic.Bind(2,objects[1],new Vector3(0,0,4),Quaternion.identity,true,false,true,4,coherentWalk:true);traffic.End(false);}
                traffic.Tick(1f/60,false,1);var a=traffic.Agents.First();var b=traffic.Agents.Last();Assert.That(a.CurrentBox.Overlaps(b.CurrentBox),Is.False);if(i%60==0)yield return null;
            }
            Assert.That(Vector3.Distance(objects[0].transform.position,new Vector3(0,0,8)),Is.LessThan(.2f));Object.Destroy(frame);
        }

        [UnityTest]
        public IEnumerator EveryStationBayHasRoomForTheCompleteRoadBody()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;
            var host=Object.FindFirstObjectByType<GameHost>();host.HarnessMode=true;host.InstallSimulation(TownLoadScenario.Create());host.SetSpeed(0);host.World.ManualPresentation=true;
            var traffic=host.World.Traffic;var actor=traffic.Agents.First(a=>host.State.Freight.Carriers.Any(c=>c.Id==a.Id&&c.Class!=FreightClass.Train));
            var saved=actor.Position;float savedYaw=actor.Yaw;var savedBox=actor.CurrentBox;var plan=TownLoadParking.Create(host.State,host.Simulation.Config);
            foreach(var station in host.State.Buildings.Where(b=>b.Kind==BuildingKind.FreightStation&&b.Stage==Stage.Ready))
            for(int slot=0;slot<FreightRules.RoadBays;slot++)
            {
                var pose=plan.Layouts[station.Id];actor.Position=new Vector2(station.Access.X*4+pose.Side.X*(5+slot*2.25f)+pose.Outward.X*pose.RowMillimeters*.001f,station.Access.Y*4+pose.Side.Y*(5+slot*2.25f)+pose.Outward.Y*pose.RowMillimeters*.001f);
                actor.Yaw=Mathf.Atan2(pose.Outward.X,pose.Outward.Y)*Mathf.Rad2Deg;
                var world=host.World.transform.TransformPoint(new Vector3(actor.Position.x,0,actor.Position.y));actor.CurrentBox=actor.At(actor.Position,actor.Yaw,host.World.GroundHeight(world));
                Assert.That(traffic.StaticFree(actor),Is.True,"station="+station.Id+" bay="+slot+" hits="+SystemJson.Write(traffic.Blockers(actor)));
            }
            actor.Position=saved;actor.Yaw=savedYaw;actor.CurrentBox=savedBox;
        }
        [UnityTest]
        public IEnumerator RoadBodyFinishesCornerAndAlignsBeyondTheNeighbouringBuilding()
        {
            var frame=new GameObject("Building corner turn");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var truck=new GameObject("Truck",typeof(VisualGeometry));truck.transform.SetParent(frame.transform,false);truck.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
            traffic.Begin();traffic.Road(new Vector3(80,0,120),new Vector3(100,0,120));traffic.Road(new Vector3(100,0,120),new Vector3(100,0,140));
            traffic.Solid(new Bounds(new Vector3(104,1,114),new Vector3(11.7f,2,7.7f)),563);
            traffic.Bind(1,truck,new Vector3(101.08f,0,118.92f),Quaternion.Euler(0,90,0),false,false,false,8,pinnedRoute:true);traffic.End(true);
            var aligned=new Vector3(101.08f,0,121.92f);
            for(int i=0;i<2400;i++)
            {
                traffic.UpdatePinnedGoal(1,aligned,Quaternion.identity,8);traffic.Tick(1f/60,false,1);
                Assert.That(traffic.StaticFree(traffic.Agents.Single()),Is.True,"frame="+i);if(i%60==0)yield return null;
            }
            Assert.That(Vector3.Distance(truck.transform.position,aligned),Is.LessThan(.15f));Assert.That(Quaternion.Angle(truck.transform.rotation,Quaternion.identity),Is.LessThan(1));Object.Destroy(frame);
        }

        [UnityTest]
        public IEnumerator WalkingLaneRemainsReachableWhenBothShouldersAreBlocked()
        {
            var frame=new GameObject("Narrow walking road");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var person=new GameObject("Walker",typeof(VisualGeometry));person.transform.SetParent(frame.transform,false);person.GetComponent<VisualGeometry>().Body=new Bounds(Vector3.up,new Vector3(.5f,2,.5f));
            traffic.Begin();traffic.Road(new Vector3(0,0,32),new Vector3(24,0,32));
            foreach(float side in new[]{27.5f,36.5f})traffic.Solid(new Bounds(new Vector3(12,1,side),new Vector3(24,2,4.7f)),91);
            traffic.Bind(1,person,new Vector3(0,0,32),Quaternion.identity,true,false,false,4,coherentWalk:true,trackWalking:true);traffic.End(true);
            for(int i=0;i<900;i++)
            {
                traffic.Begin();traffic.Road(new Vector3(0,0,32),new Vector3(24,0,32));foreach(float side in new[]{27.5f,36.5f})traffic.Solid(new Bounds(new Vector3(12,1,side),new Vector3(24,2,4.7f)),91);
                traffic.Bind(1,person,new Vector3(20,0,32),Quaternion.identity,true,false,false,4,coherentWalk:true,trackWalking:true);traffic.End(false);traffic.Tick(1f/60,false,1);
                Assert.That(traffic.StaticFree(traffic.Agents.Single()),Is.True);if(i%60==0)yield return null;
            }
            Assert.That(Vector3.Distance(person.transform.position,new Vector3(20,0,32)),Is.LessThan(.2f));Object.Destroy(frame);
        }
        [UnityTest]
        public IEnumerator WalkingGuideAvoidsABuildingEvenWhenTheTerrainIsDry()
        {
            var frame=new GameObject("Dry walking guide");int hints=0;
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true,pedestrianHint:(from,to)=>{hints++;return new Vector2(12,8);}){ContinuousActorReservations=true};
            var person=new GameObject("Walker",typeof(VisualGeometry));person.transform.SetParent(frame.transform,false);person.GetComponent<VisualGeometry>().Body=new Bounds(Vector3.up,new Vector3(.5f,2,.5f));
            traffic.Begin();traffic.Solid(new Bounds(new Vector3(6,1,0),new Vector3(2,2,6)),91);traffic.Bind(1,person,Vector3.zero,Quaternion.identity,true,false,false,4,coherentWalk:true,trackWalking:true);traffic.End(true);
            traffic.UpdatePinnedGoal(1,new Vector3(12,0,0),Quaternion.identity,4);
            for(int i=0;i<1200;i++){traffic.Tick(1f/60,false,1);Assert.That(traffic.StaticFree(traffic.Agents.Single()),Is.True);if(i%60==0)yield return null;}
            Assert.That(hints,Is.GreaterThan(0));Assert.That(Vector3.Distance(person.transform.position,new Vector3(12,0,0)),Is.LessThan(.2f));Object.Destroy(frame);
        }
        [UnityTest]
        public IEnumerator OpposingTurnsAlreadyInsideTheJunctionFinishBothRoutesWithoutIntersections()
        {
            var frame=new GameObject("Shared opposing corner");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};var center=new Vector3(32,0,32);
            var objects=new[]{new GameObject("First",typeof(VisualGeometry)),new GameObject("Second",typeof(VisualGeometry))};
            foreach(var obj in objects){obj.transform.SetParent(frame.transform,false);obj.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));}
            var corners=new[]{center+new Vector3(1.08f,0,1.08f),center+new Vector3(-1.08f,0,-1.08f)};var ends=new[]{center+new Vector3(-12,0,1.08f),center+new Vector3(12,0,-1.08f)};var done=new bool[2];
            traffic.Begin();traffic.Road(center+Vector3.left*20,center);traffic.Road(center+Vector3.right*20,center);traffic.Road(center+Vector3.back*20,center);traffic.Road(center+Vector3.forward*20,center);
            // The two intermediate angles reproduce the recorded dense queue,
            // rather than the initially aligned pair that can already turn.
            for(int i=0;i<2;i++)traffic.Bind(i+1,objects[i],corners[i],Quaternion.Euler(0,i==0?-6.93750525f:130.851563f,0),false,false,false,8,pinnedRoute:true);traffic.End(true);
            for(int step=0;step<2400;step++)
            {
                for(int i=0;i<2;i++){float heading=i==0?270:90;if(Vector3.Distance(objects[i].transform.position,corners[i])<.02f&&Quaternion.Angle(objects[i].transform.rotation,Quaternion.Euler(0,heading,0))<1)done[i]=true;traffic.UpdatePinnedGoal(i+1,done[i]?ends[i]:corners[i],Quaternion.Euler(0,heading,0),8,done[i],finalRoadStop:done[i],turnSoon:!done[i]);}
                var before=objects.Select(o=>o.transform.position).ToArray();traffic.Tick(1f/60,false,1);
                var actors=traffic.Agents.ToArray();Assert.That(actors[0].CurrentBox.Overlaps(actors[1].CurrentBox),Is.False);for(int i=0;i<2;i++)Assert.That(Vector3.Distance(before[i],objects[i].transform.position),Is.LessThan(.4f));if(step%60==0)yield return null;
            }
            string diagnostic=SystemJson.Write(traffic.Agents.Select(a=>traffic.Describe(a)).ToArray());
            for(int i=0;i<2;i++)Assert.That(Vector3.Distance(objects[i].transform.position,ends[i]),Is.LessThan(.1f),diagnostic);Assert.That(traffic.HasRoadYield,Is.False,diagnostic);Object.Destroy(frame);
        }
        [UnityTest]
        public IEnumerator DistantWorkerFinishesCargoTransfersWithoutFullGaitAnimation()
        {
            var root=new GameObject("Distant worker");var cargo=GameObject.CreatePrimitive(PrimitiveType.Cube);cargo.name="Cargo";cargo.transform.SetParent(root.transform,false);
            var rig=new WorldObjectAnimation(root,"Worker",1);var mesh=cargo.GetComponent<MeshFilter>().sharedMesh;
            rig.Cargo.SetTarget(null,0,true);rig.Cargo.SetTarget(mesh,10);rig.StepCoarse(1,false);
            Assert.That(rig.Cargo.Visible,Is.True);Assert.That(rig.Cargo.InTransition,Is.False);
            rig.Cargo.SetTarget(null,0);rig.StepCoarse(1,false);Assert.That(rig.Cargo.Visible,Is.False);Object.Destroy(root);yield return null;
        }
        [UnityTest]
        public IEnumerator OpposingLeftTurnsReserveTheirIntentBeforeSharingAJunction()
        {
            var frame=new GameObject("Opposing left turns");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var objects=new[]{new GameObject("Northbound",typeof(VisualGeometry)),new GameObject("Southbound",typeof(VisualGeometry))};
            foreach(var obj in objects){obj.transform.SetParent(frame.transform,false);obj.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));}
            var center=new Vector3(32,0,32);var corners=new[]{center+new Vector3(1.08f,0,1.08f),center+new Vector3(-1.08f,0,-1.08f)};var ends=new[]{center+new Vector3(-12,0,1.08f),center+new Vector3(12,0,-1.08f)};var stages=new int[2];
            traffic.Begin();traffic.Road(center+Vector3.left*20,center);traffic.Road(center+Vector3.right*20,center);traffic.Road(center+Vector3.back*20,center);traffic.Road(center+Vector3.forward*20,center);
            traffic.Bind(1,objects[0],center+new Vector3(1.08f,0,-10),Quaternion.identity,false,false,false,8,pinnedRoute:true);traffic.Bind(2,objects[1],center+new Vector3(-1.08f,0,10),Quaternion.Euler(0,180,0),false,false,false,8,pinnedRoute:true);traffic.End(true);
            for(int step=0;step<1800;step++)
            {
                for(int i=0;i<2;i++)
                {
                    float turn=i==0?270:90;
                    if(stages[i]==0&&Vector3.Distance(objects[i].transform.position,corners[i])<.02f)stages[i]=1;
                    if(stages[i]==1&&Quaternion.Angle(objects[i].transform.rotation,Quaternion.Euler(0,turn,0))<1)stages[i]=2;
                    traffic.UpdatePinnedGoal(i+1,stages[i]==2?ends[i]:corners[i],Quaternion.Euler(0,stages[i]==0?i*180:turn,0),8,stages[i]==2,finalRoadStop:stages[i]==2,turnSoon:stages[i]<2);
                }
                traffic.Tick(1f/60,false,1);var actors=traffic.Agents.ToArray();Assert.That(actors[0].CurrentBox.Overlaps(actors[1].CurrentBox),Is.False);if(step%60==0)yield return null;
            }
            string diagnostic=SystemJson.Write(traffic.Agents.Select(a=>traffic.Describe(a)).ToArray());
            for(int i=0;i<2;i++)Assert.That(Vector3.Distance(objects[i].transform.position,ends[i]),Is.LessThan(.1f),diagnostic);Object.Destroy(frame);
        }
        [UnityTest]
        public IEnumerator TerminalParkingYieldWaitsForItsYardBeforeReturning()
        {
            var frame=new GameObject("Terminal parking");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true,AllowTerminalRoadYield=true};
            var truck=new GameObject("Parked truck",typeof(VisualGeometry));truck.transform.SetParent(frame.transform,false);truck.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
            var home=new Vector3(20,0,20);var other=home+Vector3.right*4.5f;var heading=Quaternion.Euler(0,180,0);
            traffic.Begin();traffic.Bind(1,truck,home,heading,false,false,true,8,designatedBay:true,pinnedRoute:true);traffic.End(true);
            traffic.UpdatePinnedGoal(1,home,heading,8,true,finalRoadStop:true);Assert.That(traffic.TryTerminalParkingYield(1,other),Is.True);
            for(int i=0;i<900;i++){traffic.UpdatePinnedGoal(1,home,heading,8,true,finalRoadStop:true);traffic.Tick(1f/60,false,1);if(i%60==0)yield return null;}
            Assert.That(Vector3.Distance(truck.transform.position,other),Is.LessThan(.05f));Assert.That(traffic.HasRoadYield,Is.True);
            traffic.ReturnTerminalParkingYield(1);
            for(int i=0;i<900;i++){traffic.UpdatePinnedGoal(1,home,heading,8,true,finalRoadStop:true);traffic.Tick(1f/60,false,1);if(i%60==0)yield return null;}
            Assert.That(Vector3.Distance(truck.transform.position,home),Is.LessThan(.05f));Assert.That(traffic.HasRoadYield,Is.False);Object.Destroy(frame);
        }
        [UnityTest]
        public IEnumerator CrossingWalkersReserveTheirWholeFrameInsteadOfOnlyTheirEndPositions()
        {
            var frame=new GameObject("Crossing walkers");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var objects=new[]{new GameObject("First",typeof(VisualGeometry)),new GameObject("Second",typeof(VisualGeometry))};
            foreach(var obj in objects){obj.transform.SetParent(frame.transform,false);obj.GetComponent<VisualGeometry>().Body=new Bounds(Vector3.up,new Vector3(.5f,2,.5f));}
            var start=new[]{new Vector2(-1.5f,-1.5f),new Vector2(-1.5f,1.5f)};var goal=new[]{new Vector2(1.5f,1.5f),new Vector2(1.5f,-1.5f)};
            traffic.Begin();for(int i=0;i<2;i++)traffic.Bind(i+1,objects[i],new Vector3(start[i].x,0,start[i].y),Quaternion.identity,true,false,false,100);traffic.End(true);
            for(int step=0;step<10;step++)
            {
                var actors=traffic.Agents.ToArray();var before=actors.Select(a=>a.Position).ToArray();
                for(int i=0;i<2;i++)traffic.UpdatePinnedGoal(i+1,new Vector3(goal[i].x,0,goal[i].y),Quaternion.identity,100);
                traffic.Tick(.05f,false,1);
                for(int sample=0;sample<=100;sample++){float t=sample/100f;var a=actors[0].At(Vector2.Lerp(before[0],actors[0].Position,t),0,0);var b=actors[1].At(Vector2.Lerp(before[1],actors[1].Position,t),0,0);Assert.That(a.Overlaps(b),Is.False,"step="+step+" sample="+sample);}
            }
            for(int i=0;i<2;i++)Assert.That(Vector2.Distance(traffic.Agents.Single(a=>a.Id==i+1).Position,goal[i]),Is.LessThan(.1f));Object.Destroy(frame);yield return null;
        }
        [UnityTest]
        public IEnumerator TerminalTruckPullsAsideAndReturnsToItsExactFinalPose()
        {
            var frame=new GameObject("Terminal turn");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true,AllowTerminalRoadYield=true};
            var turning=new GameObject("Turning",typeof(VisualGeometry));var stopped=new GameObject("Final lane stop",typeof(VisualGeometry));
            foreach(var obj in new[]{turning,stopped}){obj.transform.SetParent(frame.transform,false);obj.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));}
            traffic.Begin();traffic.Road(new Vector3(24,0,64),new Vector3(64,0,64));traffic.Road(new Vector3(48,0,64),new Vector3(48,0,80));
            traffic.Solid(new Bounds(new Vector3(42,10,70),new Vector3(7.7f,20,7.7f)),35,true);
            var returnPose=new Vector3(47.048f,0,62.92f);var corner=new Vector3(46.92f,0,65.08f);var end=new Vector3(32,0,65.08f);
            traffic.Bind(24,turning,new Vector3(46.92f,0,65.6402f),Quaternion.Euler(0,180,0),false,false,false,8,pinnedRoute:true);
            traffic.Bind(163,stopped,returnPose,Quaternion.Euler(0,90,0),false,false,true,8,pinnedRoute:true);traffic.End(true);Assert.That(Vector3.Distance(stopped.transform.position,returnPose),Is.LessThan(.01f));bool passedCorner=false,yielded=false;
            for(int i=0;i<3600;i++)
            {
                if(Vector3.Distance(turning.transform.position,corner)<.05f&&Quaternion.Angle(turning.transform.rotation,Quaternion.Euler(0,270,0))<1)passedCorner=true;
                traffic.UpdatePinnedGoal(24,passedCorner?end:corner,Quaternion.Euler(0,270,0),8,passedCorner,finalRoadStop:passedCorner);
                traffic.UpdatePinnedGoal(163,returnPose,Quaternion.Euler(0,90,0),8,true,finalRoadStop:true);if(i==0)traffic.RequestTerminalRoadRoom(24);traffic.Tick(1f/60,false,1);yielded|=Vector3.Distance(stopped.transform.position,returnPose)>3.5f;
                var actors=traffic.Agents.ToArray();Assert.That(actors[0].CurrentBox.Overlaps(actors[1].CurrentBox),Is.False);if(i%60==0)yield return null;
            }
            string diagnostic=SystemJson.Write(traffic.Agents.Select(a=>traffic.Describe(a)).ToArray());Assert.That(yielded,Is.True,"yielded: "+diagnostic);Assert.That(passedCorner,Is.True,"corner: "+diagnostic);Assert.That(Vector3.Distance(turning.transform.position,end),Is.LessThan(.2f),diagnostic);Assert.That(Vector3.Distance(stopped.transform.position,returnPose),Is.LessThan(.05f),diagnostic);Assert.That(traffic.HasRoadYield,Is.False,diagnostic);Object.Destroy(frame);
        }
        [UnityTest]
        public IEnumerator SettledTruckCanBePassedWithoutReservingTheEntireJunction()
        {
            var frame=new GameObject("Stopped junction body");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var parked=new GameObject("Stopped truck",typeof(VisualGeometry));var moving=new GameObject("Passing truck",typeof(VisualGeometry));
            foreach(var obj in new[]{parked,moving}){obj.transform.SetParent(frame.transform,false);obj.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));}
            traffic.Begin();traffic.Road(Vector3.left*16,Vector3.zero);traffic.Road(Vector3.zero,Vector3.right*16);traffic.Road(Vector3.back*16,Vector3.zero);traffic.Road(Vector3.zero,Vector3.forward*16);
            traffic.Bind(1,parked,new Vector3(0,0,-1.08f),Quaternion.Euler(0,90,0),false,false,true,8,false,true);
            traffic.Bind(2,moving,new Vector3(-8,0,-1.08f),Quaternion.Euler(0,90,0),false,false,false,8,false,true);traffic.End(true);
            for(int i=0;i<2400;i++){traffic.UpdatePinnedGoal(2,new Vector3(8,0,-1.08f),Quaternion.Euler(0,90,0),8);traffic.Tick(1f/60,false,1);var a=traffic.Agents.ToArray();Assert.That(a[0].CurrentBox.Overlaps(a[1].CurrentBox),Is.False);if(i%60==0)yield return null;}
            Assert.That(Vector3.Distance(moving.transform.position,new Vector3(8,0,-1.08f)),Is.LessThan(.2f));Object.Destroy(frame);
        }
        [UnityTest]
        public IEnumerator StationaryOpposingLaneLeavesTheDisjointLaneOpen()
        {
            var frame=new GameObject("Stationary opposing lane");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var parked=new GameObject("Aligned stopped body",typeof(VisualGeometry));var moving=new GameObject("Opposing body",typeof(VisualGeometry));
            foreach(var obj in new[]{parked,moving}){obj.transform.SetParent(frame.transform,false);obj.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));}
            traffic.Begin();traffic.Road(Vector3.left*16,Vector3.zero);traffic.Road(Vector3.zero,Vector3.right*16);traffic.Road(Vector3.back*16,Vector3.zero);traffic.Road(Vector3.zero,Vector3.forward*16);
            traffic.Bind(1,parked,new Vector3(0,0,-1.08f),Quaternion.Euler(0,90,0),false,false,true,8,false,true);
            traffic.Bind(2,moving,new Vector3(8,0,1.08f),Quaternion.Euler(0,270,0),false,false,false,8,false,true);traffic.End(true);
            for(int i=0;i<600;i++){traffic.UpdatePinnedGoal(2,new Vector3(-8,0,1.08f),Quaternion.Euler(0,270,0),8);traffic.Tick(1f/60,false,1);var a=traffic.Agents.ToArray();Assert.That(a[0].CurrentBox.Overlaps(a[1].CurrentBox),Is.False);if(i%60==0)yield return null;}
            Assert.That(Vector3.Distance(moving.transform.position,new Vector3(-8,0,1.08f)),Is.LessThan(.2f));Object.Destroy(frame);
        }
        [UnityTest]
        public IEnumerator TownAccessOverlayShowsEntrancesAndKeepsTheLogicalState()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;
            var host=Object.FindFirstObjectByType<GameHost>();host.HarnessMode=true;host.InstallSimulation(TownLoadScenario.Create());host.SetSpeed(0);
            var home=host.State.Buildings.First(b=>b.Kind==BuildingKind.Residence&&b.Stage==Stage.Ready);var hash=host.Simulation.ComputeLogicalHash();
            foreach(string language in new[]{"ru","en"}){host.World.SetTownLinks(false,0);host.SetLanguage(language);host.Selection=home.Id;host.Ui.Show("inspector");yield return null;
                host.Ui.CurrentPanel.GetComponentsInChildren<UnityEngine.UI.Button>().Single(button=>button.GetComponentInChildren<TMPro.TMP_Text>()?.text==host.L.Text("town.linksOff")).onClick.Invoke();yield return null;
                Assert.That(host.World.GetComponentsInChildren<LineRenderer>().Count(line=>line.name.StartsWith("Housing entry ")),Is.GreaterThanOrEqualTo(42));
                Assert.That(host.Ui.CurrentPanel.GetComponentsInChildren<TMPro.TMP_Text>().Any(t=>t.text==host.L.Text("town.linksOn")),Is.True,language+" enabled="+host.World.TownLinksEnabled+" labels="+string.Join(" | ",host.Ui.CurrentPanel.GetComponentsInChildren<TMPro.TMP_Text>().Select(t=>t.text)));
            }
            host.World.SetTownLinks(false,0);yield return null;Assert.That(host.Simulation.ComputeLogicalHash(),Is.EqualTo(hash));
        }
        [UnityTest]
        public IEnumerator WalkingTargetCanBeOccupiedWhileEveryExecutedBodyStepRemainsClear()
        {
            var frame=new GameObject("Walking queue");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true);
            var waiting=new GameObject("Waiting worker",typeof(VisualGeometry));var walking=new GameObject("Walking worker",typeof(VisualGeometry));
            foreach(var obj in new[]{waiting,walking}){obj.transform.SetParent(frame.transform,false);obj.GetComponent<VisualGeometry>().Body=new Bounds(Vector3.up,new Vector3(.5f,2,.5f));}
            traffic.Begin();traffic.Bind(1,waiting,Vector3.right*20,Quaternion.identity,true,false,true,4);traffic.Bind(2,walking,Vector3.zero,Quaternion.identity,true,false,false,4,coherentWalk:true,trackWalking:true);traffic.End(true);
            for(int i=0;i<360;i++)
            {
                traffic.Begin();traffic.Bind(1,waiting,Vector3.right*20,Quaternion.identity,true,false,true,4);traffic.Bind(2,walking,Vector3.right*20,Quaternion.identity,true,false,false,4,coherentWalk:true,trackWalking:true);traffic.End(false);
                var moving=traffic.Agents.Single(a=>a.Id==2);if(i==0)Assert.That(moving.Goal,Is.EqualTo(new Vector2(20,0)));
                var from=moving.Position;traffic.Tick(1f/60,false,1);Assert.That(Vector2.Distance(from,moving.Position),Is.LessThan(.2f));
                var other=traffic.Agents.Single(a=>a.Id==1);Assert.That(moving.CurrentBox.Overlaps(other.CurrentBox),Is.False);if(i%30==0)yield return null;
            }
            Assert.That(walking.transform.position.x,Is.GreaterThan(12));Object.Destroy(frame);
        }
        [UnityTest]
        public IEnumerator TerminalTownDrainsItsVisibleGoalsWithoutAdvancingCoreAndHonoursPause()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;
            var host=Object.FindFirstObjectByType<GameHost>();host.HarnessMode=true;var demo=new TownDemo();
            while(demo.Simulation.CurrentTick<11000){for(int i=0;i<100&&demo.Simulation.CurrentTick<11000;i++)demo.Step();yield return null;}
            host.InstallSimulation(demo.Simulation);host.World.ManualPresentation=true;host.SetSpeed(1);
            while(demo.Simulation.Result==Outcome.Running)
            {host.Observe(demo.Step());host.RefreshState();if(demo.Simulation.CurrentTick%100==0)yield return null;}
            var hash=host.Simulation.ComputeLogicalHash();Assert.That(host.World.HasPendingTownPresentation,Is.True);yield return null;
            Assert.That(host.World.Paused,Is.False);host.SetSpeed(0);yield return null;
            var actors=host.World.Traffic.Agents.ToArray();var positions=actors.Select(a=>a.Position).ToArray();host.World.StepPresentationFrame(10);
            Assert.That(host.World.Paused,Is.True);for(int i=0;i<actors.Length;i++)Assert.That(actors[i].Position,Is.EqualTo(positions[i]));
            Assert.That(host.World.HasPendingTownPresentation,Is.True);host.SetSpeed(1);yield return null;
            for(int i=0;i<3600&&host.World.HasPendingTownPresentation;i++){host.World.StepPresentation(.1f);if(i%10==0)yield return null;}
            string evidence="out/M2/evidence/terminal-"+System.DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ");System.IO.Directory.CreateDirectory(evidence);
            System.IO.File.WriteAllText(System.IO.Path.Combine(evidence,"result.json"),SystemJson.Write(new{passed=!host.World.HasPendingTownPresentation,pending=host.World.TownPendingPresentationGoals(),gaps=host.World.FreightPoseGaps(),buses=host.World.TownBusQueueDiagnostics(),passengerTransitions=host.World.TownPassengerTransitionDiagnostics(),actors=host.World.Traffic.Agents.Select(a=>host.World.Traffic.Describe(a)).ToArray(),hash=CanonicalStateWriter.Hex(host.Simulation.ComputeLogicalHash())}));
            System.IO.File.WriteAllText(System.IO.Path.Combine(evidence,"navigation-context.json"),SystemJson.Write(host.World.Traffic.NavigationContext()));
            System.IO.File.WriteAllText(System.IO.Path.Combine(evidence,"navigation-geometry.json"),SystemJson.Write(host.World.Traffic.NavigationGeometry()));
            Assert.That(host.World.HasPendingTownPresentation,Is.False);yield return null;Assert.That(host.World.Paused,Is.True);
            Assert.That(host.Simulation.ComputeLogicalHash(),Is.EqualTo(hash));
        }
        [UnityTest]
        public IEnumerator CrisisPassengersBoardBeforeTheBusTurnsAndEveryVisibleDepartureFinishes()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;
            var host=Object.FindFirstObjectByType<GameHost>();host.HarnessMode=true;var crisis=new TownCrisis();
            while(crisis.Simulation.CurrentTick<24000){for(int i=0;i<200&&crisis.Simulation.CurrentTick<24000;i++)crisis.Step();yield return null;}
            host.InstallSimulation(crisis.Simulation);host.World.ManualPresentation=true;host.SetSpeed(1);
            int people=host.World.Traffic.Agents.Count(a=>a.Person&&a.Id>0);
            while(crisis.Simulation.CurrentTick<TownCrisis.Horizon){host.Observe(crisis.Step());host.RefreshState();if(crisis.Simulation.CurrentTick%200==0)yield return null;}
            string hash=CanonicalStateWriter.Hex(host.Simulation.ComputeLogicalHash());host.World.Traffic.AllowTerminalRoadYield=true;
            for(int i=0;i<12000&&host.World.HasPendingTownPresentation;i++){host.World.StepPresentation(1f/60);if(i%60==0)yield return null;}
            string evidence="out/M2/evidence/crisis-boarding-"+System.DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ");System.IO.Directory.CreateDirectory(evidence);
            System.IO.File.WriteAllText(System.IO.Path.Combine(evidence,"result.json"),SystemJson.Write(new{passed=!host.World.HasPendingTownPresentation,people,pending=host.World.TownPendingPresentationGoals(),gaps=host.World.FreightPoseGaps(),buses=host.World.TownBusQueueDiagnostics(),transitions=host.World.TownPassengerTransitionDiagnostics(),actors=host.World.Traffic.Agents.Select(a=>host.World.Traffic.Describe(a)).ToArray()}));
            Assert.That(host.World.HasPendingTownPresentation,Is.False,evidence);Assert.That(host.State.Town.Departed.Count,Is.EqualTo(20));
            var transitions=host.World.TownPassengerTransitionDiagnostics();
            Assert.That(transitions.Count(t=>(string)t.GetType().GetProperty("kind").GetValue(t)=="board"&&(long)t.GetType().GetProperty("person").GetValue(t)>0),Is.EqualTo(people));
            Assert.That(CanonicalStateWriter.Hex(host.Simulation.ComputeLogicalHash()),Is.EqualTo(hash));
        }
        [UnityTest]
        public IEnumerator GroupArrivalReachesTheEntranceThroughABodySafeWaitingGap()
        {
            var frame=new GameObject("Housing queue");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true);traffic.Begin();
            for(int x=-2;x<=2;x++)for(int z=-2;z<=2;z++)
            {
                long id=(x+2)*5+z+3;var person=new GameObject("Waiting person",typeof(VisualGeometry));person.transform.SetParent(frame.transform,false);
                person.GetComponent<VisualGeometry>().Body=new Bounds(Vector3.up,new Vector3(.5f,2,.5f));
                traffic.Bind(id,person,new Vector3(x*2.8f,0,z*2.8f),Quaternion.identity,true,false,true,4);
            }
            var arriving=new GameObject("Arriving resident",typeof(VisualGeometry));arriving.transform.SetParent(frame.transform,false);arriving.transform.position=new Vector3(0,0,-10);
            arriving.GetComponent<VisualGeometry>().Body=new Bounds(Vector3.up,new Vector3(.5f,2,.5f));
            traffic.Bind(100,arriving,Vector3.zero,Quaternion.identity,true,false,false,4,preserveSpawn:true,compactQueue:true);traffic.End(false);
            var arrival=traffic.Agents.Single(a=>a.Id==100);Assert.That(arrival.Goal.magnitude,Is.LessThan(2));
            for(int i=0;i<1200;i++)
            {
                traffic.Tick(1f/60,false,1);Assert.That(traffic.Agents.Where(a=>a.Id!=100).Any(a=>a.CurrentBox.Overlaps(arrival.CurrentBox)),Is.False);
                if(i%60==0)yield return null;
            }
            Assert.That(Vector2.Distance(arrival.Position,arrival.Goal),Is.LessThan(.2f));Assert.That(arrival.Position.magnitude,Is.LessThan(2));Object.Destroy(frame);
        }
        [UnityTest]
        public IEnumerator GateDepartureWaitsForTheBusAndProtectsItsRoadEntry()
        {
            var frame=new GameObject("Gate entry");var truck=new GameObject("Parked truck",typeof(VisualGeometry));var bus=new GameObject("Bus",typeof(VisualGeometry));
            foreach(var obj in new[]{truck,bus}){obj.transform.SetParent(frame.transform,false);obj.GetComponent<VisualGeometry>().Body=new Bounds(Vector3.up,new Vector3(1.8f,2,3.5f));}
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true);traffic.Begin();traffic.Road(new Vector3(0,0,64),new Vector3(32,0,64));
            traffic.Bind(1,truck,new Vector3(-4,0,58),Quaternion.identity,false,false,true,8,false,true);
            traffic.Bind(2,bus,new Vector3(0,0,62.9f),Quaternion.Euler(0,90,0),false,false,false,8,false,true);traffic.End(true);
            Assert.That(traffic.ReserveRoadEntry(1,new Vector3(0,0,64)),Is.False);
            traffic.UpdatePinnedGoal(2,new Vector3(12,0,62.9f),Quaternion.Euler(0,90,0),8);
            for(int i=0;i<180;i++)traffic.Tick(1f/60,false,1);
            Assert.That(traffic.ReserveRoadEntry(1,new Vector3(0,0,64)),Is.True);
            traffic.UpdatePinnedGoal(2,new Vector3(-8,0,65.1f),Quaternion.Euler(0,270,0),8);
            for(int i=0;i<300;i++)traffic.Tick(1f/60,false,1);
            Assert.That(bus.transform.position.x,Is.GreaterThan(6));
            traffic.ClearRoadEntries();
            for(int i=0;i<600;i++){traffic.Tick(1f/60,false,1);if(i%60==0)yield return null;}
            Assert.That(Vector3.Distance(bus.transform.position,new Vector3(-8,0,65.1f)),Is.LessThan(.2f));Object.Destroy(frame);
        }
        [UnityTest]
        public IEnumerator NewPassengerWalksFromItsVisibleSpawnInsteadOfSnappingToTheGoal()
        {
            var frame=new GameObject("Passenger spawn");var person=new GameObject("Passenger",typeof(VisualGeometry));person.transform.SetParent(frame.transform,false);
            person.GetComponent<VisualGeometry>().Body=new Bounds(Vector3.up,new Vector3(.5f,2,.5f));var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true);
            traffic.Begin();traffic.Bind(1,person,Vector3.right*20,Quaternion.identity,true,false,true,4,coherentWalk:true,preserveSpawn:true);traffic.End(false);
            Assert.That(person.transform.position.x,Is.LessThan(.1f));
            for(int i=0;i<60;i++)traffic.Tick(1f/60,false,1);
            Assert.That(person.transform.position.x,Is.GreaterThan(1).And.LessThan(19));
            for(int i=0;i<360;i++){if(i%6==0){traffic.Begin();traffic.Bind(1,person,Vector3.right*20,Quaternion.identity,true,false,true,4,coherentWalk:true);traffic.End(false);}traffic.Tick(1f/60,false,1);}
            Assert.That(person.transform.position.x,Is.EqualTo(20).Within(.2f));Object.Destroy(frame);yield return null;
        }
        [UnityTest]
        public IEnumerator FollowingTruckLeavesRoomForTheWholeLeadingTurn()
        {
            var frame=new GameObject("Turn queue");var lead=new GameObject("Lead",typeof(VisualGeometry));var rear=new GameObject("Rear",typeof(VisualGeometry));
            foreach(var obj in new[]{lead,rear}){obj.transform.SetParent(frame.transform,false);obj.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));}
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true);traffic.Begin();traffic.Road(Vector3.zero,Vector3.left*24);traffic.Road(Vector3.zero,Vector3.right*24);traffic.Road(Vector3.zero,Vector3.forward*24);
            traffic.Bind(1,lead,new Vector3(-8,0,-1.08f),Quaternion.Euler(0,90,0),false,false,false,8,false,true);traffic.Bind(2,rear,new Vector3(-12,0,-1.08f),Quaternion.Euler(0,90,0),false,false,false,8,false,true);traffic.End(true);
            var corner=new Vector3(1.08f,0,-1.08f);int stage=0,hold=0;
            for(int i=0;i<1800;i++)
            {
                if(stage==0&&Vector3.Distance(lead.transform.position,corner)<.05f&&++hold>60)stage=1;
                if(stage==1&&Quaternion.Angle(lead.transform.rotation,Quaternion.identity)<1)stage=2;
                traffic.UpdatePinnedGoal(1,stage<2?corner:new Vector3(1.08f,0,12),stage==0?Quaternion.Euler(0,90,0):Quaternion.identity,8);
                traffic.UpdatePinnedGoal(2,new Vector3(16,0,-1.08f),Quaternion.Euler(0,90,0),8);traffic.Tick(1f/60,false,1);
                var actors=traffic.Agents.ToArray();Assert.That(actors[0].CurrentBox.Overlaps(actors[1].CurrentBox),Is.False);
                if(i%60==0)yield return null;
            }
            Assert.That(stage,Is.EqualTo(2));Assert.That(Vector3.Distance(lead.transform.position,new Vector3(1.08f,0,12)),Is.LessThan(.2f));Assert.That(Vector3.Distance(rear.transform.position,new Vector3(16,0,-1.08f)),Is.LessThan(.2f));Object.Destroy(frame);
        }
        [UnityTest]
        public IEnumerator RestoredBusKeepsItsSavedReturnPose()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;
            var host=Object.FindFirstObjectByType<GameHost>();host.HarnessMode=true;var demo=new TownDemo();Vehicle bus=null;
            for(int i=0;i<14000&&bus==null;i++)
            {
                demo.Step();var state=demo.Simulation.Capture().State;
                bus=state.Vehicles.FirstOrDefault(v=>v.Kind==VehicleKind.Bus&&v.OrderId!=0&&v.Motion.Cell.X==4&&v.Motion.Path.Count>0&&state.Town.Passengers.Any(g=>g.Id==v.OrderId&&(g.Stage==PassengerStage.Walking||g.Stage==PassengerStage.Completed)));
                if(i%100==0)yield return null;
            }
            Assert.That(bus,Is.Not.Null);host.InstallSimulation(demo.Simulation);host.SetSpeed(0);host.World.ManualPresentation=true;
            var root=host.World.GetComponentsInChildren<EntityIdentity>().Single(e=>e.Id==bus.Id&&e.GetComponent<VisualGeometry>()?.ModelName=="RecruitmentBus");
            float expected=bus.Motion.Cell.X*4+(bus.Motion.Path[0].X-bus.Motion.Cell.X)*bus.Motion.Progress/1000f;
            Assert.That(host.World.transform.InverseTransformPoint(root.transform.position).x,Is.EqualTo(expected).Within(.05f));
        }
        [UnityTest]
        public IEnumerator TownModelsKeepTheirAtlasLodsAndPausedPoses()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=Object.FindFirstObjectByType<GameHost>();host.HarnessMode=true;
            host.InstallSimulation(TownLoadScenario.Create());host.SetSpeed(0);host.World.ManualPresentation=true;
            yield return null;
            var roots=host.World.GetComponentsInChildren<EntityIdentity>().Where(x=>host.State.Buildings.Any(b=>b.Id==x.Id&&TownRules.IsBuilding(b.Kind)&&x.GetComponent<VisualGeometry>()?.ModelName==b.Kind.ToString())).ToArray();
            Assert.That(roots.Select(x=>host.State.Buildings.Single(b=>b.Id==x.Id).Kind).Distinct().Count(),Is.EqualTo(4));
            foreach(var root in roots)
            {
                var lods=root.GetComponent<LODGroup>().GetLODs();Assert.That(lods.Length,Is.EqualTo(2));
                var meshes=lods.SelectMany(l=>l.renderers).Select(r=>r.GetComponent<MeshFilter>()).ToArray();Assert.That(meshes.Length,Is.EqualTo(2));
                Assert.That(meshes[1].sharedMesh.triangles.Length,Is.LessThanOrEqualTo(meshes[0].sharedMesh.triangles.Length));
                if(host.State.Buildings.Single(b=>b.Id==root.Id).Stage==Stage.Ready)Assert.That(meshes[1].sharedMesh.triangles.Length,Is.LessThan(meshes[0].sharedMesh.triangles.Length));
                foreach(var renderer in lods.SelectMany(l=>l.renderers))
                {Assert.That(renderer.sharedMaterial.shader,Is.EqualTo(host.Content.WorldShader));Assert.That(renderer.sharedMaterial.GetTexture("_BaseMap"),Is.Not.Null);}
                Assert.That(root.GetComponent<VisualGeometry>().Solids,Is.Not.Empty);
            }
            var heightRange=typeof(WorldView).GetMethod("WalkHeightRange",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            var rectangles=new System.Collections.Generic.List<(Vector2,Vector2)>{(Vector2.zero,new Vector2(32,32)),(new Vector2(48,196),new Vector2(88,236))};
            foreach(var bridge in host.State.Freight.Links.Where(link=>link.Bridge))
            {var a=new Vector2(bridge.A.X*4,bridge.A.Y*4);var b=new Vector2(bridge.B.X*4,bridge.B.Y*4);rectangles.Add((Vector2.Min(a,b)-Vector2.one*4,Vector2.Max(a,b)+Vector2.one*4));}
            foreach(var rectangle in rectangles)
            {
                var bounds=(Vector2)heightRange.Invoke(host.World,new object[]{rectangle.Item1,rectangle.Item2});
                for(float z=rectangle.Item1.y;z<=rectangle.Item2.y;z+=1.3f)for(float x=rectangle.Item1.x;x<=rectangle.Item2.x;x+=1.3f)
                {float height=host.World.GroundHeight(host.World.transform.TransformPoint(new Vector3(x,0,z)));Assert.That(height,Is.InRange(bounds.x-.0001f,bounds.y+.0001f));}
            }
            var agents=host.World.Traffic.Agents.ToArray();var poses=agents.Select(a=>a.Root.position).ToArray();var hash=host.Simulation.ComputeLogicalHash();
            for(int frame=0;frame<30;frame++){host.World.StepPresentation(1f/60);yield return null;}
            for(int i=0;i<agents.Length;i++)Assert.That(Vector3.Distance(agents[i].Root.position,poses[i]),Is.LessThan(.001f));
            Assert.That(host.Simulation.ComputeLogicalHash(),Is.EqualTo(hash));
            for(int i=0;i<20;i++)host.Simulation.Step();host.RefreshState();host.World.Paused=false;
            var before=host.World.Traffic.Agents.ToDictionary(a=>a.Id,a=>a.Position);long substeps=host.World.PresentationSubsteps;
            host.World.StepPresentationFrame(20);
            Assert.That(host.World.PresentationSubsteps-substeps,Is.LessThanOrEqualTo(6));
            foreach(var actor in host.World.Traffic.Agents)if(before.TryGetValue(actor.Id,out var from))Assert.That(Vector2.Distance(from,actor.Position),Is.LessThan(2));
        }

        [UnityTest]
        public IEnumerator TownUiPagesThreeHundredWorkersAndBlocksOverLimitRecruitmentInBothLanguages()

        {

            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;

            var host=Object.FindFirstObjectByType<GameHost>();host.HarnessMode=true;host.InstallSimulation(TownLoadScenario.Create());host.SetSpeed(0);

            foreach(string language in new[]{"ru","en"})

            {

                host.SetLanguage(language);host.Ui.Show("hire");yield return null;

                var field=typeof(GameUi).GetField("townWorkerPage",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);field.SetValue(host.Ui,0);

                typeof(GameUi).GetMethod("RefreshTown",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(host.Ui,null);

                var hire=host.Ui.CurrentPanel.GetComponentsInChildren<UnityEngine.UI.Button>().Single(b=>b.GetComponentInChildren<TMPro.TMP_Text>()?.text==host.L.Text("hire.recruit"));

                Assert.That(hire.interactable,Is.False);

                Assert.That(host.Ui.CurrentPanel.GetComponentsInChildren<TMPro.TMP_Text>().Count(t=>t.text==host.L.Text("town.settle")),Is.EqualTo(12));

                var scroll=host.Ui.CurrentPanel.GetComponentInChildren<UnityEngine.UI.ScrollRect>();

                Assert.That(scroll.verticalScrollbar,Is.Not.Null);Assert.That(scroll.viewport.GetComponent<UnityEngine.UI.RectMask2D>(),Is.Not.Null);

                var first=host.Ui.CurrentPanel.GetComponentsInChildren<TMPro.TMP_Text>().Select(t=>t.text).ToArray();

                field.SetValue(host.Ui,24);

                typeof(GameUi).GetMethod("RefreshTown",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(host.Ui,null);

                var last=host.Ui.CurrentPanel.GetComponentsInChildren<TMPro.TMP_Text>().Select(t=>t.text).ToArray();Assert.That(last,Is.Not.EqualTo(first));

                host.Selection=host.State.Buildings.First(b=>b.Kind==BuildingKind.Clinic).Id;host.Ui.Show("inspector");yield return null;

                Assert.That(host.Ui.CurrentPanel.GetComponentsInChildren<TMPro.TMP_Dropdown>().Length,Is.EqualTo(2));

            }

        }

    }

}

