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
    public sealed class FreightPresentationTests
    {
        [UnityTest]
        public IEnumerator FrozenBridgeReturnAtAGroveCornerReachesCamp()=>FrozenBridgeReturn("m1-network-v1");
        [UnityTest]
        public IEnumerator FrozenTownBridgeReturnAtAGroveCornerReachesCamp()=>FrozenBridgeReturn("m2-town-v1");
        private IEnumerator FrozenBridgeReturn(string preset)
        {
            {
                yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;
                var host=Object.FindFirstObjectByType<GameHost>();var sim=new Simulation(PresetCatalog.Get(preset),FreightDemo.Seed);
                while(sim.CurrentTick<130)sim.Step();
                sim.Enqueue(new GameCommand{Kind=CommandKind.OrderGoods,Sequence=1,TargetTick=131,Goods={new GoodsLine{Resource=Resource.Boards,Quantity=40},new GoodsLine{Resource=Resource.Steel,Quantity=40}}});
                sim.Enqueue(new GameCommand{Kind=CommandKind.Freight,Sequence=2,TargetTick=132,Cells={new CellPos(65,16),new CellPos(70,16)},Freight=new FreightCommand{Kind=FreightCommandKind.Bridge,Mode=TransportMode.Rail}});
                long bridgeId=0,ready=0;
                while(sim.CurrentTick<10000){Assert.That(sim.Step().Advanced,Is.True);var current=sim.Capture().State;if(bridgeId==0)bridgeId=current.Freight.Links.FirstOrDefault(l=>l.Bridge)?.Id??0;if(bridgeId!=0&&ready==0&&current.Buildings.All(b=>b.Id!=bridgeId))ready=sim.CurrentTick;if(ready>0&&sim.CurrentTick>=ready+850)break;}
                Assert.That(ready,Is.Positive);host.InstallSimulation(sim);host.SetSpeed(0);host.World.ManualPresentation=true;
                var snapshot=sim.Capture().State;var home=snapshot.Buildings.Single(b=>b.Kind==BuildingKind.Camp).Access;bool town=snapshot.Town!=null;
                var positions=town?new[]{new Vector2(202.3403f,45.3478f)}:new[]{new Vector2(187.0664f,51.3393f),new Vector2(185.5178f,51.1365f)};
                var ids=town?new long[]{8}:new long[]{8,14};
                for(int i=0;i<ids.Length;i++)snapshot.Workers.Single(w=>w.Id==ids[i]).Motion.Cell=new CellPos(Mathf.RoundToInt(positions[i].x/4),Mathf.RoundToInt(positions[i].y/4));
                snapshot.Tick--;host.World.Present(snapshot,true);
                foreach(long id in ids)snapshot.Workers.Single(w=>w.Id==id).Motion.Cell=home;
                snapshot.Tick++;host.World.Present(snapshot);
                var actors=ids.Select(id=>host.World.Traffic.Agents.Single(a=>a.Id==id)).ToArray();
                Assert.That(actors.All(a=>Vector2.Distance(a.Raw,new Vector2(home.X*4,home.Y*4))<.1f),Is.True,"Frozen fixture must request the actual camp");
                for(int i=0;i<actors.Length;i++){actors[i].Position=positions[i];actors[i].Yaw=town?-173.808365f:i==0?-137.832123f:145.597336f;actors[i].CurrentBox=actors[i].At(positions[i],actors[i].Yaw,host.World.GroundHeight(actors[i].Root.position));}
                // Manual fixture poses must update both transforms and bins,
                // just as a real movement step does, including legacy M1.
                foreach(var actor in actors)typeof(PresentationTraffic).GetMethod("Apply",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(host.World.Traffic,new object[]{actor});
                for(int frame=0;frame<3600&&actors.Any(a=>Vector2.Distance(a.Position,a.Goal)>.4f);frame++){host.World.Paused=false;host.World.StepPresentation(1f/60);if(frame%60==0)yield return null;}
                string evidence="out/M2/evidence/frozen-grove-"+preset+"-"+System.DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ");System.IO.Directory.CreateDirectory(evidence);
                System.IO.File.WriteAllText(System.IO.Path.Combine(evidence,"result.json"),SystemJson.Write(new{preset,actors=actors.Select(a=>host.World.Traffic.Describe(a)).ToArray()}));
                System.IO.File.WriteAllText(System.IO.Path.Combine(evidence,"navigation-geometry.json"),SystemJson.Write(new{solids=host.World.Traffic.NavigationGeometry(),cells=snapshot.Cells}));
                var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
                var line=typeof(PresentationTraffic).GetMethod("PedestrianLine",flags);var sweep=typeof(PresentationTraffic).GetMethod("Sweep",flags);
                var searchGoal=typeof(PresentationTraffic.Agent).GetField("SearchGoal",flags);
                System.IO.File.WriteAllText(System.IO.Path.Combine(evidence,"edge-diagnostics.json"),SystemJson.Write(actors.Select(a=>new{a.Id,body=a.Body.ToString("F7"),a.EnvelopeExit,edges=new[]{a.Position+Vector2.left*.5f,a.Position+Vector2.right*.5f,a.Position+Vector2.up*.5f,a.Position+Vector2.down*.5f,a.Position+new Vector2(-.5f,-.5f),a.Position+new Vector2(-.5f,.5f),(Vector2)searchGoal.GetValue(a),a.Goal}.Select(p=>new{to=p.ToString("F7"),line=(bool)line.Invoke(host.World.Traffic,new object[]{a,a.Position,p,false}),sweep=(bool)sweep.Invoke(host.World.Traffic,new object[]{a,a.Position,a.Yaw,p,a.Yaw,false})}).ToArray()}).ToArray()));
                Assert.That(actors.Where(a=>Vector2.Distance(a.Position,a.Goal)>.4f).Select(a=>a.Id).ToArray(),Is.Empty,preset);
            }
        }
        [UnityTest]
        public IEnumerator RailBridgeWorkersDeliverAndWalkBackToTheirCamp()=>BridgeWorkersDeliverAndWalkBack("m1-network-v1");
        [UnityTest]
        public IEnumerator TownRailBridgeWorkersDeliverAndWalkBackToTheirCamp()=>BridgeWorkersDeliverAndWalkBack("m2-town-v1");
        private IEnumerator BridgeWorkersDeliverAndWalkBack(string preset)
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=Object.FindFirstObjectByType<GameHost>();
            var sim=new Simulation(PresetCatalog.Get(preset),FreightDemo.Seed);
            while(sim.CurrentTick<130)sim.Step();
            var state=sim.Capture().State;
            var camp=state.Buildings.Single(b=>b.Kind==BuildingKind.Camp);
            var bridge=(from a in Enumerable.Range(0,state.Cells.Length).Select(i=>new CellPos(i%128,i/128))
                        where state.Cells[FixedMath.Index(a)].Surface!=Surface.Water
                        orderby CellPos.Distance(a,camp.Access)
                        from d in new[]{new CellPos(1,0),new CellPos(-1,0),new CellPos(0,1),new CellPos(0,-1)}
                        let first=new CellPos(a.X+d.X,a.Y+d.Y)
                        where FixedMath.InBounds(first)&&state.Cells[FixedMath.Index(first)].Surface==Surface.Water
                        from span in Enumerable.Range(2,FreightRules.MaxBridgeSpan-1)
                        let cmd=new GameCommand{Kind=CommandKind.Freight,Cells={a,new CellPos(a.X+span*d.X,a.Y+span*d.Y)},
                            Freight=new FreightCommand{Kind=FreightCommandKind.Bridge,Mode=TransportMode.Rail}}
                        where sim.PreviewFreight(cmd,out _,out _,out _,out _)==Reason.None
                        select cmd).First();
            host.InstallSimulation(sim);host.SetSpeed(0);host.World.ManualPresentation=true;
            var orders=new GameCommand{Kind=CommandKind.OrderGoods,Sequence=1,TargetTick=131,
                Goods={new GoodsLine{Resource=Resource.Boards,Quantity=40},new GoodsLine{Resource=Resource.Steel,Quantity=40}}};
            Assert.That(sim.Enqueue(orders).Status,Is.EqualTo(ReceiptStatus.Queued));
            bridge.Sequence=2;bridge.TargetTick=132;
            Assert.That(sim.Enqueue(bridge).Status,Is.EqualTo(ReceiptStatus.Queued));
            long bridgeId=0,ready=0;var sawCarrier=new System.Collections.Generic.HashSet<long>();
            var enteredCamp=new System.Collections.Generic.HashSet<long>();
            var activeCarriers=new System.Collections.Generic.Dictionary<long,Transform>();
            var home=host.World.Position(camp.Access);
            bool visiblyCarried=false;
            for(int step=0;step<12000;step++)
            {
                var result=sim.Step();
                foreach(var receipt in result.Commands)Assert.That(receipt.Status,Is.EqualTo(ReceiptStatus.Accepted),receipt.Reason.ToString());
                if(!result.Advanced)break;
                host.RefreshState();host.World.Paused=false;
                foreach(var carrier in activeCarriers)
                    if(carrier.Value!=null&&!carrier.Value.gameObject.activeSelf&&
                        (carrier.Value.position-home).sqrMagnitude<=3.5f*3.5f)
                        enteredCamp.Add(carrier.Key);
                activeCarriers.Clear();
                if(bridgeId==0)bridgeId=host.State.Freight.Links.FirstOrDefault(l=>l.Bridge)?.Id??0;
                if(bridgeId!=0 && ready==0 && host.State.Buildings.All(b=>b.Id!=bridgeId))ready=sim.CurrentTick;
                foreach(var w in host.State.Workers.Where(w=>w.TargetId==bridgeId&&w.Task==WorkerTask.Deliver&&
                    host.State.Lots.Any(l=>l.InventoryId==w.InventoryId)))sawCarrier.Add(w.Id);
                host.World.StepPresentation(.1f);
                foreach(var actor in host.World.Traffic.Agents)
                    if(sawCarrier.Contains(actor.Id))
                        activeCarriers.Add(actor.Id,actor.Root);
                visiblyCarried|=host.World.Traffic.Agents.Any(a=>sawCarrier.Contains(a.Id)&&a.Moving&&
                    host.State.Workers.Any(w=>w.Id==a.Id&&w.TargetId==bridgeId&&w.Task==WorkerTask.Deliver));
                if(ready!=0 && sim.CurrentTick>=ready+850)break;
                if(step%30==0)yield return null;
            }
            var unfinished=host.State.Buildings.FirstOrDefault(b=>b.Id==bridgeId);
            Assert.That(ready,Is.Positive,$"Bridge {bridge.Cells[0]}вЂ“{bridge.Cells[1]} at tick {sim.CurrentTick}, ID {bridgeId}, stage {unfinished?.Stage}, work {unfinished?.Work}, blocked {(unfinished==null?Reason.None:Simulation.Blocker(host.State,unfinished,sim.Config))}");
            Assert.That(sawCarrier.Count,Is.Positive,"No physical delivery to the bridge");
            Assert.That(visiblyCarried,Is.True,"Workers must also walk during the visible delivery");
            var returned=host.State.Workers.Where(w=>sawCarrier.Contains(w.Id)).ToArray();
            Assert.That(returned.All(w=>w.Motion.Cell.Equals(camp.Access)&&w.Motion.Path.Count==0),Is.True,"Logical return to camp");
            var actors=host.World.Traffic.Agents.Where(a=>returned.Any(w=>w.Id==a.Id)).ToArray();
            var missing=returned.Where(worker=>!enteredCamp.Contains(worker.Id)&&actors.All(actor=>actor.Id!=worker.Id))
                .Select(worker=>worker.Id).ToArray();
            Assert.That(missing,Is.Empty,"Every carrier stays visible until reaching the camp or enters at its entrance");
            // Core is already home. Drain presentation navigation at bounded virtual
            // 60 Hz; its shared wall-time search budget can lag under test load.
            int drain=0;
            for(;drain<3600&&actors.Any(a=>Vector2.Distance(a.Position,a.Goal)>.4f);drain++)
            {host.World.Paused=false;host.World.StepPresentation(1f/60);if(drain%60==0)yield return null;}
            string evidence="out/M2/evidence/bridge-return-"+System.DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ");System.IO.Directory.CreateDirectory(evidence);
            System.IO.File.WriteAllText(System.IO.Path.Combine(evidence,"result.json"),SystemJson.Write(new{preset,ready,tick=sim.CurrentTick,drainSeconds=drain/60.0,workers=returned.Select(w=>w.Id).ToArray(),enteredCamp=enteredCamp.OrderBy(id=>id).ToArray(),gaps=actors.Select(a=>new{a.Id,distance=Vector2.Distance(a.Position,a.Goal)}).ToArray(),actors=actors.Select(a=>host.World.Traffic.Describe(a)).ToArray(),scope="Frozen Core after return; bounded additional presentation settling, not FPS qualification"}));
            var stalled=actors.Where(a=>Vector2.Distance(a.Position,a.Goal)>.4f||Vector3.Distance(a.Root.position,home)>12)
                .Select(a=>$"{a.Id}: {a.Position} -> {a.Goal}, raw {a.Raw}, search {a.SearchNodes}, blocked {a.Blocked}").ToArray();
            Assert.That(stalled,Is.Empty,$"Bridge ({bridge.Cells[0].X},{bridge.Cells[0].Y})вЂ“({bridge.Cells[1].X},{bridge.Cells[1].Y}), ready at {ready}: {string.Join("; ",stalled)}");
        }

        [UnityTest]
        public IEnumerator OpposingFreightQueuesClearBothJunctionsWithoutSharingBodySpace()
        {
            var frame=new GameObject("Counterflow junctions");
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true);
            var origin=new Vector3(40,0,40);
            var vehicles=Enumerable.Range(0,12).Select(i=>new GameObject("Freight "+i)).ToArray();
            foreach(var vehicle in vehicles)
                vehicle.AddComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
            Vector3 Position(int i,bool start)
            {
                float rank=i%6*4;
                return origin+(i<6?new Vector3((start?-6:48)-rank,0,-1.08f):new Vector3((start?26:-28)+rank,0,1.08f));
            }
            void Bind(bool start)
            {
                traffic.Begin();
                traffic.Road(origin+Vector3.left*32,origin);traffic.Road(origin,origin+Vector3.right*20);traffic.Road(origin+Vector3.right*20,origin+Vector3.right*52);
                foreach(var x in new[]{0,20})foreach(var z in new[]{-16,16})traffic.Road(origin+new Vector3(x,0,0),origin+new Vector3(x,0,z));
                for(int i=0;i<vehicles.Length;i++)traffic.Bind(i+1,vehicles[i],Position(i,start),Quaternion.Euler(0,i<6?90:270,0),false,false,false,8,false,true);
                traffic.End(start);
            }
            Bind(true);
            for(int frameNumber=0;frameNumber<1800;frameNumber++)
            {
                if(frameNumber%6==0)Bind(false);
                traffic.Tick(1f/60,false,1);
                var agents=traffic.Agents.ToArray();
                for(int a=0;a<agents.Length;a++)for(int b=a+1;b<agents.Length;b++)
                    Assert.That(agents[a].CurrentBox.Overlaps(agents[b].CurrentBox),Is.False);
            }
            var unfinished=Enumerable.Range(0,vehicles.Length).Where(i=>Vector3.Distance(vehicles[i].transform.position,Position(i,false))>=.2f)
                .Select(i=>$"Truck {i+1}: {vehicles[i].transform.position} -> {Position(i,false)}").ToArray();
            foreach(var vehicle in vehicles)Object.Destroy(vehicle);
            Object.Destroy(frame);
            Assert.That(unfinished,Is.Empty,string.Join("; ",unfinished));
            yield return null;
        }
        [UnityTest]
        public IEnumerator FreightStraightensAwayFromAClosePostWithoutInflatingItsRotationIntoADeadlock()
        {
            var frame=new GameObject("Freight post test");var truck=new GameObject("Freight body");
            truck.AddComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true);
            traffic.Begin();traffic.Solid(new Bounds(new Vector3(0,.8f,-1.825f),new Vector3(.28f,1.6f,.3f)),2);
            traffic.Bind(1,truck,Vector3.zero,Quaternion.Euler(0,116,0),false,false,false,8,false,true);traffic.End(true);
            for(int i=0;i<180;i++)
            {
                traffic.UpdatePinnedGoal(1,Vector3.zero,Quaternion.Euler(0,90,0),8);traffic.Tick(1f/60,false,1);
                Assert.That(traffic.StaticFree(traffic.Agents.Single()),Is.True);
            }
            Assert.That(Quaternion.Angle(truck.transform.rotation,Quaternion.Euler(0,90,0)),Is.LessThan(1));
            Object.Destroy(frame);Object.Destroy(truck);yield return null;
        }
        [UnityTest]
        public IEnumerator FreightLoadBodyReservationsRemainDisjointThroughDepartureAndTurns()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;
            var host=Object.FindFirstObjectByType<GameHost>();host.HarnessMode=true;
            var simulation=FreightLoadScenario.Create();host.InstallSimulation(simulation);host.SetSpeed(1);host.World.ManualPresentation=true;host.World.Paused=false;
            for(int frame=0;frame<2400;frame++)
            {
                if(frame<1200&&frame%6==0){simulation.Step();host.RefreshState();}
                host.World.StepPresentation(1f/60);
                var actors=host.World.Traffic.Agents.Where(a=>a.PinnedRoute).ToArray();
                for(int a=0;a<actors.Length;a++)for(int b=a+1;b<actors.Length;b++)
                    Assert.That(actors[a].CurrentBox.Overlaps(actors[b].CurrentBox),Is.False,"frame "+frame+" A "+
                        actors[a].Id+" "+actors[a].Position+" yaw "+actors[a].Yaw+" B "+actors[b].Id+" "+actors[b].Position+" yaw "+actors[b].Yaw);
                if(frame%60==0)yield return null;
            }
            host.SetSpeed(0);
        }
        [UnityTest]
        public IEnumerator FreightLoadParkingKeepsStockPropsOutsideEveryInitialVehiclePose()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;
            var host=Object.FindFirstObjectByType<GameHost>();host.HarnessMode=true;
            host.InstallSimulation(FreightLoadScenario.Create());host.SetSpeed(0);host.World.ManualPresentation=true;
            foreach(var pose in host.World.FreightPoseGaps())
            {
                if(pose.Root>=.15f)
                {
                    var agent=host.World.Traffic.Agents.SingleOrDefault(a=>a.Id==pose.Id);
                    Assert.Fail("Carrier "+pose.Id+" gap "+pose.Root+" blockers "+(agent==null?"rail":SystemJson.Write(host.World.Traffic.Blockers(agent,true))));
                }
            }
            foreach(var agent in host.World.Traffic.Agents.Where(a=>a.PinnedRoute))
                Assert.That(host.World.Traffic.StaticFree(agent),Is.True,"Carrier "+agent.Id);
            foreach(var road in host.State.Roads)
            foreach(bool reverse in new[]{false,true})
            foreach(float progress in new[]{0f,.5f,1f})
            {
                var start=host.World.Position(reverse?road.B:road.A);var end=host.World.Position(reverse?road.A:road.B);
                var direction=(end-start).normalized;
                var point=host.World.transform.InverseTransformPoint(Vector3.Lerp(start,end,progress)+Vector3.Cross(Vector3.up,direction)*1.08f);
                var local=host.World.transform.InverseTransformDirection(direction);
                var probe=new PresentationTraffic.Agent{Id=-777,Position=new Vector2(point.x,point.z),Yaw=Mathf.Atan2(local.x,local.z)*Mathf.Rad2Deg,
                    Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f))};
                Assert.That(host.World.Traffic.StaticFree(probe),Is.True,"Road "+road.A.X+","+road.A.Y+" -> "+road.B.X+","+road.B.Y+
                    " pose "+probe.Position+" blockers "+SystemJson.Write(host.World.Traffic.Blockers(probe)));
            }
            yield return null;
        }
        [UnityTest]
        public IEnumerator FreightCrossingHoldsTheApproachUntilTheWholeLeadingBodyClears()
        {
            var frame=new GameObject("Freight junction test");var east=new GameObject("Eastbound");var north=new GameObject("Northbound");
            foreach(var obj in new[]{east,north})obj.AddComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true);
            void Bind(bool initial)
            {
                traffic.Begin();
                foreach(var point in new[]{Vector3.left*16,Vector3.right*16,Vector3.forward*16,Vector3.back*16})traffic.Road(Vector3.zero,point);
                traffic.Bind(1,east,new Vector3(initial?-12:12,0,-1.08f),Quaternion.Euler(0,90,0),false,false,false,8,false,true);
                traffic.Bind(2,north,new Vector3(1.08f,0,initial?-12:12),Quaternion.identity,false,false,false,8,false,true);traffic.End(initial);
            }
            Bind(true);
            for(int i=0;i<1200;i++)
            {
                if(i%6==0)Bind(false);traffic.Tick(1f/60,false,1);var agents=traffic.Agents.ToArray();
                Assert.That(agents[0].CurrentBox.Overlaps(agents[1].CurrentBox),Is.False);
            }
            Assert.That(Vector3.Distance(east.transform.position,new Vector3(12,0,-1.08f)),Is.LessThan(.2f));
            Assert.That(Vector3.Distance(north.transform.position,new Vector3(1.08f,0,12)),Is.LessThan(.2f));
            Object.Destroy(frame);Object.Destroy(east);Object.Destroy(north);yield return null;
        }
        [UnityTest]
        public IEnumerator FreightQueueReachesFourMetreSlotsWithoutBodyCompression()
        {
            var frame=new GameObject("Freight queue test");var front=new GameObject("Front freight");var rear=new GameObject("Rear freight");
            foreach(var obj in new[]{front,rear})obj.AddComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true);
            traffic.Begin();traffic.Bind(1,front,Vector3.zero,Quaternion.identity,false,false,false,8,false,true);
            traffic.Bind(2,rear,Vector3.back*6,Quaternion.identity,false,false,false,8,false,true);traffic.End(true);
            for(int i=0;i<1200;i++)
            {
                if(i%6==0){traffic.Begin();traffic.Bind(1,front,Vector3.forward*12,Quaternion.identity,false,false,false,8,false,true);
                    traffic.Bind(2,rear,Vector3.forward*8,Quaternion.identity,false,false,false,8,false,true);traffic.End(false);}
                traffic.Tick(1f/60,false,1);var agents=traffic.Agents.ToArray();
                Assert.That(agents[0].CurrentBox.Overlaps(agents[1].CurrentBox),Is.False);
            }
            Assert.That(Vector3.Distance(front.transform.position,Vector3.forward*12),Is.LessThan(.2f));
            Assert.That(Vector3.Distance(rear.transform.position,Vector3.forward*8),Is.LessThan(.2f));
            Object.Destroy(frame);Object.Destroy(front);Object.Destroy(rear);yield return null;
        }
        [UnityTest]
        public IEnumerator RailCorridorKeepsVehiclesOutsideAndAllowsWorkersToCross()
        {
            var frame=new GameObject("Rail corridor test");
            var truck=new GameObject("Freight truck");truck.AddComponent<VisualGeometry>().Body=new Bounds(Vector3.up, new Vector3(1.98f,2,3.5f));
            var person=new GameObject("Worker");person.AddComponent<VisualGeometry>().Body=new Bounds(Vector3.up,new Vector3(.84f,2,1.02f));
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true);
            void Bind(bool start)
            {
                traffic.Begin();traffic.RailCorridor(new Vector3(-8,0,0),new Vector3(8,0,0),false);
                traffic.Bind(1,truck,new Vector3(0,0,start?-6:6),Quaternion.identity,false,false,false,8);
                traffic.Bind(2,person,new Vector3(4,0,start?-6:6),Quaternion.identity,true,false,false,4);
                traffic.End(start);
            }
            Bind(true);
            var rail=new PresentationTraffic.Box{Center=Vector2.zero,Half=new Vector2(8,1.2f),Bottom=-100,Top=300};
            for(int i=0;i<1800;i++)
            {
                if(i%6==0)Bind(false);
                traffic.Tick(1f/60,false,1);
                Assert.That(traffic.Agents.Single(x=>x.Id==1).CurrentBox.Overlaps(rail),Is.False);
            }
            Assert.That(Vector3.Distance(truck.transform.position,new Vector3(0,0,6)),Is.LessThan(.2f));
            Assert.That(Vector3.Distance(person.transform.position,new Vector3(4,0,6)),Is.LessThan(.2f));
            Object.Destroy(frame);Object.Destroy(truck);Object.Destroy(person);yield return null;
        }
        [UnityTest]
        public IEnumerator DesignatedFreightBayClearsAnIdlePedestrianAndReachesItsExactGoal()
        {
            var frame=new GameObject("Freight bay test");
            GameObject Actor(string name,Vector3 size)
            {
                var obj=new GameObject(name);
                obj.AddComponent<VisualGeometry>().Body=new Bounds(Vector3.up*size.y/2,size);
                return obj;
            }
            var person=Actor("Worker",new Vector3(.84f,2,1.02f));
            var truck=Actor("Freight truck",new Vector3(1.98f,2.3f,3.5f));
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true);
            var goal=new Vector3(0,0,8);
            traffic.Begin();traffic.Bind(1,person,goal,Quaternion.identity,true,false,true,4);traffic.End(true);
            traffic.Begin();traffic.Bind(2,truck,Vector3.zero,Quaternion.identity,false,false,false,8);traffic.Bind(1,person,goal,Quaternion.identity,true,false,true,4);traffic.End(true);
            for(int i=0;i<1200;i++)
            {
                if(i%6==0)
                {
                    traffic.Begin();traffic.Bind(2,truck,goal,Quaternion.identity,false,false,false,8,true);
                    traffic.Bind(1,person,goal,Quaternion.identity,true,false,true,4);traffic.End(false);
                }
                traffic.Tick(1f/60,false,1);
                var agents=traffic.Agents.ToArray();
                Assert.That(agents[0].CurrentBox.Overlaps(agents[1].CurrentBox),Is.False);
            }
            Assert.That(Vector3.Distance(truck.transform.position,goal),Is.LessThan(.2f));
            Object.Destroy(frame);Object.Destroy(person);Object.Destroy(truck);
            yield return null;
        }
        [UnityTest]
        public IEnumerator NetworkEntryAndRouteEditorUseTheNormalUi()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host = Object.FindFirstObjectByType<GameHost>();
            host.HarnessMode = true;
            UnityEngine.UI.Button Button(string key)=>host.Ui.CurrentPanel.GetComponentsInChildren<UnityEngine.UI.Button>()
                .Single(button=>button.GetComponentInChildren<TMPro.TMP_Text>()?.text==host.L.Text(key));
            foreach (string language in new[] { "ru", "en" })
            {
                host.NewM0DiagnosticGame(42);
                host.SetLanguage(language);
                host.Ui.Show("menu");
                yield return null;
                Button("menu.new").onClick.Invoke();
                yield return null;
                Assert.That(host.Ui.Page, Is.EqualTo("new"));
                var difficulty=language=="ru"?IndustryDifficulty.Normal:IndustryDifficulty.Hard;
                host.Ui.CurrentPanel.GetComponentsInChildren<UnityEngine.UI.Button>()
                    .Single(button=>button.name=="difficulty."+difficulty).onClick.Invoke();
                host.Ui.CurrentPanel.GetComponentInChildren<TMPro.TMP_InputField>().text=FreightDemo.Seed.ToString();
                var offer=EventRules.NewGame(difficulty,FreightDemo.Seed);
                var config=offer.Config;
                var labels=host.Ui.CurrentPanel.GetComponentsInChildren<TMPro.TMP_Text>();
                Assert.That(labels.Any(label=>label.text==host.L.Text("resource."+offer.Product)),Is.True);
                var terms=new (string Key,object Value)[]{
                    ("new.advance",host.L.Money(config.Advance)),("new.charge",host.L.Money(config.StarterCharge)),
                    ("new.profit",host.L.Money(config.TargetProfit)),("new.delivery",offer.Quantity),
                    ("new.population",config.Town.TargetResidents),("new.deadline",config.DeadlineTicks/config.DayTicks)
                };
                foreach(var term in terms)
                    Assert.That(labels.Any(label=>label.text==host.L.Text(term.Key,term.Value)),Is.True,term.Key);
                Button("new.start").onClick.Invoke();
                Assert.That(host.Ui.Page,Is.EqualTo("replaceContract"));
                Button("new.start").onClick.Invoke();
                host.SetSpeed(0);
                Assert.That(host.State.Seed, Is.EqualTo(FreightDemo.Seed));
                Assert.That(host.State.RulesVersion, Is.EqualTo(EventRules.Version));
                Assert.That(host.State.Freight, Is.Not.Null);
                Assert.That(host.Config.PresetId, Is.EqualTo(config.PresetId));
                Assert.That(host.State.Industry.Product, Is.EqualTo(offer.Product));
                Assert.That(host.State.Industry.DeliveryTarget, Is.EqualTo(offer.Quantity));
                host.Ui.Show("build");
                Assert.That(Button("building.FreightStation").IsInteractable(),Is.True);
            }
            var demo = new FreightDemo();
            while (demo.Simulation.CurrentTick < 2300) demo.Step();
            host.InstallSimulation(demo.Simulation);
            host.SetSpeed(0);
            foreach (string language in new[] { "ru", "en" })
            {
                host.SetLanguage(language);
                host.Ui.Show("route");
                yield return null;
                var buttons = host.Ui.CurrentPanel.GetComponentsInChildren<UnityEngine.UI.Button>();
                var routeButton = buttons.First(x => x.GetComponentInChildren<TMPro.TMP_Text>(true)?.text == "A feeder");
                routeButton.onClick.Invoke();
                yield return null;
                Assert.That(host.Ui.Page, Is.EqualTo("freightEdit"));
                Assert.That(host.Ui.CurrentPanel.GetComponentsInChildren<UnityEngine.UI.ScrollRect>().Any(x => x.verticalScrollbar != null));
                Assert.That(host.Ui.CurrentPanel.GetComponentsInChildren<TMPro.TMP_InputField>().Length, Is.GreaterThan(2));
                host.Selection = host.State.Freight.Carriers.First(x => x.Class == FreightClass.Train).Id;
                host.Ui.Show("inspector");
                yield return null;
                Assert.That(host.Ui.CurrentPanel.GetComponentsInChildren<TMPro.TMP_Dropdown>().Length, Is.EqualTo(1));
            }
        }

        [UnityTest]
        public IEnumerator FreightMaterialsAndPausedPosesRemainValid()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host = Object.FindFirstObjectByType<GameHost>();
            host.HarnessMode = true;
            var demo = new FreightDemo();
            while (demo.Simulation.CurrentTick < 2300) demo.Step();
            host.InstallSimulation(demo.Simulation);
            host.SetSpeed(0);
            host.World.Paused = true;
            yield return null;
            var roots = host.World.GetComponentsInChildren<EntityIdentity>().Where(x =>
                host.State.Freight.Carriers.Any(c => c.Arrived && c.Id == x.Id)).ToArray();
            Assert.That(roots.Length, Is.EqualTo(4));
            foreach (var root in roots)
            {
                var renderer = root.GetComponentInChildren<MeshRenderer>();
                Assert.That(renderer.sharedMaterial.shader, Is.EqualTo(host.Content.WorldShader));
                Assert.That(renderer.sharedMaterial.GetTexture("_BaseMap"), Is.Not.Null);
            }
            foreach(var root in roots.Where(x=>host.State.Freight.Carriers.Any(c=>c.Id==x.Id && c.Class!=FreightClass.Train)))
            {
                var body=root.GetComponent<VisualGeometry>().Body;body.Expand(.015f);
                var bed=root.GetComponentsInChildren<Transform>().Single(x=>x.name=="Hinged bed");
                foreach(float tilt in new[]{0f,-29f})
                {
                    bed.localRotation=Quaternion.Euler(tilt,0,0);
                    foreach(var mesh in root.GetComponentsInChildren<MeshFilter>())
                    foreach(int x in new[]{-1,1})foreach(int y in new[]{-1,1})foreach(int z in new[]{-1,1})
                    {
                        // Empty vehicles retain a disabled cargo placeholder mesh.
                        if(mesh.name=="Physical cargo" && !mesh.GetComponent<Renderer>().enabled)continue;
                        var bounds=mesh.sharedMesh.bounds;
                        var corner=bounds.center+Vector3.Scale(bounds.extents,new Vector3(x,y,z));
                        Assert.That(body.Contains(root.transform.InverseTransformPoint(mesh.transform.TransformPoint(corner))),Is.True,mesh.name+" tilt "+tilt);
                    }
                }
                bed.localRotation=Quaternion.identity;
            }
            var transforms = roots.SelectMany(x => x.GetComponentsInChildren<Transform>()).ToArray();
            var before = transforms.Select(x => x.position).ToArray();
            for (int frame = 0; frame < 20; frame++) { host.World.StepPresentation(1f / 60); yield return null; }
            for (int i = 0; i < transforms.Length; i++) Assert.That(Vector3.Distance(before[i], transforms[i].position), Is.LessThan(.001f));
        }
    }
}
