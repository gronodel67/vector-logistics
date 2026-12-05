using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Tests
{
    public sealed class FreightSteelTests
    {
        private static FreightStop Stop(long building, OperationKind kind, Resource resource, bool own = false) =>
            new FreightStop { BuildingId = building, Operations = { new FreightOperation { Kind = kind, Resource = resource,
                Quantity = resource==Resource.Coal?4:8, Wait = kind==OperationKind.Load && resource==Resource.Steel?FreightWait.Full:FreightWait.Immediate, OwnOnly = own } } };

        private static long AddRoute(Simulation sim, TransportMode mode, params FreightStop[] stops)
        {
            var receipt = TestSessions.Send(sim, new GameCommand { Kind = CommandKind.Freight, Freight = new FreightCommand {
                Kind = FreightCommandKind.Route, Route = new FreightRoute { Mode = mode, Enabled = true, Stops = stops.ToList() } } });
            Assert.That(receipt.Status, Is.EqualTo(ReceiptStatus.Accepted), receipt.Reason.ToString());
            return receipt.CreatedIds.Single();
        }

        private static void Assign(Simulation sim, long carrier, long route)
        {
            var receipt = TestSessions.Send(sim, new GameCommand { Kind = CommandKind.Freight, EntityId = carrier,
                Freight = new FreightCommand { Kind = FreightCommandKind.Assign, RouteId = route } });
            Assert.That(receipt.Status, Is.EqualTo(ReceiptStatus.Accepted), receipt.Reason.ToString());
        }

        [Test]
        public void OwnSteelTraversesBothStationsAndPaysOnlyAtTheGate()
        {
            var demo = new FreightDemo();
            while (demo.Simulation.CurrentTick < FreightDemo.Horizon) demo.Step();
            var sim = demo.Simulation;
            while(sim.CurrentTick<10000)
            {
                var cargoState=sim.Capture().State;
                long campInventory=cargoState.Buildings.Single(x=>x.Kind==BuildingKind.Camp).InventoryId;
                if(!cargoState.Lots.Any(x=>x.Resource==Resource.Coal && x.InventoryId!=campInventory))break;
                sim.Step();
            }
            foreach(var oldRoute in sim.Capture().State.Freight.Routes)
            {
                int revision=oldRoute.Revision;
                oldRoute.Enabled=false;
                Assert.That(TestSessions.Send(sim,new GameCommand{Kind=CommandKind.Freight,ExpectedRevision=revision,
                    Freight=new FreightCommand{Kind=FreightCommandKind.Route,Route=oldRoute}}).Status,Is.EqualTo(ReceiptStatus.Accepted));
            }
            foreach (var command in ScenarioCommands.Setup().Where(x => x.Kind == CommandKind.PlaceBuilding && (x.Building == BuildingKind.Mine || x.Building == BuildingKind.Steelworks)))
                Assert.That(TestSessions.Send(sim, command).Status, Is.EqualTo(ReceiptStatus.Accepted));
            Assert.That(TestSessions.Send(sim, new GameCommand { Kind = CommandKind.PlaceRoadPolyline,
                Cells = Enumerable.Range(11, 21).Select(x => new CellPos(x, 16)).ToList() }).Status, Is.EqualTo(ReceiptStatus.Accepted));
            Assert.That(TestSessions.Send(sim, new GameCommand { Kind = CommandKind.OrderGoods, Goods = {
                new GoodsLine { Resource = Resource.Boards, Quantity = 70 }, new GoodsLine { Resource = Resource.Steel, Quantity = 50 },
                new GoodsLine { Resource = Resource.Coal, Quantity = 70 }
            } }).Status, Is.EqualTo(ReceiptStatus.Accepted));
            while (sim.Capture().State.Buildings.Any(x => x.Stage < Stage.Ready) && sim.CurrentTick < 14000) sim.Step();

            var state = sim.Capture().State;
            Assert.That(state.Buildings.All(x => x.Stage == Stage.Ready));
            long gate = state.Buildings.Single(x => x.Kind == BuildingKind.Gate).Id;
            long mine = state.Buildings.Single(x => x.Kind == BuildingKind.Mine).Id;
            long works = state.Buildings.Single(x => x.Kind == BuildingKind.Steelworks).Id;
            long a = state.Buildings.Single(x => x.Origin.Equals(FreightDemo.StationA) && x.Kind == BuildingKind.FreightStation).Id;
            long b = state.Buildings.Single(x => x.Origin.Equals(FreightDemo.StationB) && x.Kind == BuildingKind.FreightStation).Id;
            var roads = state.Freight.Carriers.Where(x => x.Class != FreightClass.Train).ToArray();
            var trains = state.Freight.Carriers.Where(x => x.Class == FreightClass.Train).ToArray();
            Assert.That(state.Lots.Where(x => trains.Any(t => t.InventoryId == x.InventoryId)).Sum(x => x.Quantity), Is.Zero);
            var production = AddRoute(sim, TransportMode.Road, Stop(gate, OperationKind.Load, Resource.Coal),
                Stop(works, OperationKind.Unload, Resource.Coal), Stop(mine, OperationKind.Load, Resource.IronOre), Stop(works, OperationKind.Unload, Resource.IronOre));
            var feeder = AddRoute(sim, TransportMode.Road, Stop(works, OperationKind.Load, Resource.Steel, true), Stop(a, OperationKind.Unload, Resource.Steel),
                Stop(gate,OperationKind.Load,Resource.Steel),Stop(a,OperationKind.Unload,Resource.Steel));
            var trainRoute = AddRoute(sim, TransportMode.Rail, Stop(a, OperationKind.Load, Resource.Steel), Stop(b, OperationKind.Unload, Resource.Steel));
            var returnRoute = AddRoute(sim, TransportMode.Rail, Stop(b, OperationKind.Load, Resource.Steel), Stop(a, OperationKind.Unload, Resource.Steel));
            var export = AddRoute(sim, TransportMode.Road, Stop(b, OperationKind.Load, Resource.Steel), Stop(gate, OperationKind.Unload, Resource.Steel));
            var purchase = TestSessions.Send(sim, new GameCommand { Kind = CommandKind.Freight,
                Freight = new FreightCommand { Kind = FreightCommandKind.Order, Class = FreightClass.Truck } });
            Assert.That(purchase.Status, Is.EqualTo(ReceiptStatus.Accepted));
            Assign(sim, roads.Single(x => x.Class == FreightClass.DumpTruck).Id, production);
            Assign(sim, roads.Single(x => x.Class == FreightClass.Truck).Id, feeder);
            Assign(sim, trains[0].Id, trainRoute);
            // The returning train also transports the same resource and uses the shared siding.
            Assign(sim, trains[1].Id, returnRoute);
            while (!sim.Capture().State.Freight.Carriers.Single(x => x.Id == purchase.CreatedIds[0]).Arrived) sim.Step();
            Assign(sim, purchase.CreatedIds[0], export);
            long before = sim.Capture().State.Delivered;
            bool importedReturned=false;
            while (sim.CurrentTick < 23000 && (sim.Capture().State.Delivered == before || !importedReturned))
            {
                long deliveredBeforeTick=sim.Capture().State.Delivered;
                var result=sim.Step();
                foreach(var transfer in result.Events.Where(x=>x.Transfer!=null).Select(x=>x.Transfer))
                {
                    if(transfer.Resource!=Resource.Steel || transfer.Origin!=Origin.MarketImported || transfer.ToInventory!=state.Buildings.Single(x=>x.Id==gate).InventoryId)continue;
                    importedReturned=true;
                    Assert.That(sim.Capture().State.Delivered,Is.EqualTo(deliveredBeforeTick));
                }
            }
            Assert.That(importedReturned,Is.True);
            state = sim.Capture().State;
            if(state.Delivered==before)
            {
                System.IO.Directory.CreateDirectory("out/M1/evidence");
                System.IO.File.WriteAllText("out/M1/evidence/steel-failed-"+System.Guid.NewGuid().ToString("N")+".json",
                    SystemJson.Write(new{state.Tick,state.Cash,state.Outcome,state.Buildings,state.Workers,state.Freight,state.Lots,state.Inventories,state.Production}));
            }
            Assert.That(state.Delivered, Is.GreaterThan(before));
            Assert.That(state.Handovers.All(x => state.Production.Any(p => p.Id == x.ProductionId && p.Completed)));
            Assert.That(state.Freight.Carriers.Single(x => x.Id == purchase.CreatedIds[0]).Deliveries, Is.Positive);
            Assert.That(state.Freight.Carriers.Where(x => x.Class == FreightClass.Train).Sum(x => x.Deliveries), Is.Positive);
            InvariantChecker.Validate(sim.Config, state, true);
            while(sim.Result==Outcome.Running && sim.CurrentTick<sim.Config.DeadlineTicks)sim.Step();
            state=sim.Capture().State;
            Assert.That(state.Outcome,Is.EqualTo(Outcome.Won),"The ordinary M1 budget and deadline must permit this command-only steel chain");
            InvariantChecker.Validate(sim.Config,state,true);
            System.IO.Directory.CreateDirectory("out/M1/evidence");
            System.IO.File.WriteAllText("out/M1/evidence/steel-win-"+System.Guid.NewGuid().ToString("N")+".json",SystemJson.Write(new{
                passed=true,state.Tick,state.Delivered,state.Cash,state.Advance,state.Seed,state.ConfigHash,
                hash=CanonicalStateWriter.Hex(sim.ComputeLogicalHash()),state.Handovers,
                scope="Command-only ordinary M1 preset, own steel through two stations; EditMode or auxiliary .NET test, not standalone FPS"}));
        }
    }
}
