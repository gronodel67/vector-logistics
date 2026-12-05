using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Tests
{
    public sealed class FreightNetworkTests
    {
        [Test]
        public void StationPreviewReservesAllFiveParkingBaysAndRejectsOverlapWithoutPayment()
        {
            var sim=new Simulation(PresetCatalog.Get("m1-network-v1"),FreightDemo.Seed);
            while(sim.CurrentTick<310)sim.Step();
            Assert.That(PlacementValidator.Building(sim.Capture().State,sim.Config,BuildingKind.FreightStation,
                new CellPos(26,20),0,new CellPos(26,19)),Is.EqualTo(Reason.InvalidPlacement),"Station parking must preserve the ore deposit");
            GameCommand Station(int x)=>new GameCommand{Kind=CommandKind.Freight,Origin=new CellPos(x,17),Access=new CellPos(x,16),
                Cells={new CellPos(x,18)},Freight=new FreightCommand{Kind=FreightCommandKind.Station}};
            var first=Station(3);
            Assert.That(sim.PreviewFreight(first,out _,out _,out _,out _),Is.EqualTo(Reason.None));
            var footprint=sim.PreviewFreightFootprint(first);
            Assert.That(footprint.Count,Is.EqualTo(9));
            Assert.That(footprint.Contains(new CellPos(4,15)),Is.True);
            first.Sequence=1;first.TargetTick=311;sim.Enqueue(first);sim.Step();
            var before=sim.Capture().State;
            Assert.That(PlacementValidator.Road(before,sim.Config,new CellPos(4,16),new CellPos(5,16)),Is.EqualTo(Reason.None));
            Assert.That(WalkerPathfinder.Find(before,sim.Config,new CellPos(8,16),new CellPos(4,16)),Is.Not.Null);
            CollectionAssert.AreEquivalent(footprint,PlacementValidator.Footprint(sim.Config,BuildingKind.FreightStation,
                before.Buildings.Last().Origin,before.Buildings.Last().Rotation));
            var second=Station(6);second.Sequence=2;second.TargetTick=312;
            Assert.That(sim.PreviewFreight(second,out _,out _,out _,out _),Is.EqualTo(Reason.InvalidPlacement));
            sim.Enqueue(second);sim.Step();
            var after=sim.Capture().State;
            Assert.That(after.Cash,Is.EqualTo(before.Cash));
            Assert.That(after.Buildings.Count,Is.EqualTo(before.Buildings.Count));
        }
        [TestCase(0, 0)]
        [TestCase(1, 1)]
        [TestCase(50, 4)]
        [TestCase(99, 7)]
        [TestCase(100, 7)]
        public void LoadPercentageRoundsTowardTarget(int percent, int expected)
        {
            var op = new FreightOperation { Quantity = 7, Wait = FreightWait.Percent, Percent = percent };
            Assert.That(FreightRules.LoadGoal(op, 0, 9, 0), Is.EqualTo(expected));
            Assert.That(FreightRules.LoadGoal(op, 3, 7, 0), Is.EqualTo(Math.Max(0, (10 * percent + 99) / 100 - 3)));
        }

        [Test]
        public void CommandDrivenMixedFreightRestoresDuringMovementAndTransfer()
        {
            var demo = new FreightDemo();
            Simulation continuation = null;
            bool movingRestored = false, servicingRestored = false, sidingUsed = false;
            var cells = new HashSet<CellPos>();
            for (int tick = 0; tick < FreightDemo.Horizon; tick++)
            {
                var result = demo.Step();
                if (continuation != null)
                {
                    foreach (var command in demo.Recording.Commands.Where(x => x.TargetTick == result.Tick))
                        continuation.Enqueue(command);
                    continuation.Step();
                }
                if (tick % 5 != 0) continue;
                var state = demo.Simulation.Capture().State;
                var trains = state.Freight.Carriers.Where(x => x.Class == FreightClass.Train && x.Arrived).ToArray();
                Assert.That(trains.Count(x => x.TraversedLink != 0), Is.LessThanOrEqualTo(1));
                sidingUsed |= trains.Any(x => x.Cell.Equals(FreightDemo.Siding));
                bool moving = !movingRestored && trains.Any(x => x.Progress > 0);
                bool servicing = !servicingRestored && state.Freight.Carriers.Any(x => x.ReservationId != 0);
                if (moving || servicing)
                {
                    if (continuation != null) CollectionAssert.AreEqual(demo.Simulation.ComputeLogicalHash(), continuation.ComputeLogicalHash());
                    continuation = RoundTrip(demo.Simulation);
                    movingRestored |= moving;
                    servicingRestored |= servicing;
                }
                foreach (var train in trains) cells.Add(train.Cell);
            }
            Assert.That(servicingRestored && movingRestored, Is.True);
            CollectionAssert.AreEqual(demo.Simulation.ComputeLogicalHash(), continuation.ComputeLogicalHash());
            var end = demo.Simulation.Capture().State;
            var camp = end.Buildings.Single(x => x.Kind == BuildingKind.Camp);
            var stock = end.Lots.Where(x => x.InventoryId == camp.InventoryId && x.Resource == Resource.Coal).ToArray();
            Assert.That(stock.Sum(x => x.Quantity), Is.GreaterThan(0));
            Assert.That(stock.All(x => x.Origin == Origin.MarketImported && x.ParentId > 0 &&
                end.Orders.Any(o => o.Id == x.SourceEventId && o.Kind == OrderKind.Goods)));
            Assert.That(end.Freight.Carriers.All(x => x.Steps > 0));
            Assert.That(cells.Count, Is.GreaterThan(8));
            Assert.That(sidingUsed, Is.True);
            InvariantChecker.Validate(demo.Simulation.Config, end, true);
        }

        [TestCase(TransportMode.Road)]
        [TestCase(TransportMode.Rail)]
        public void BridgeIsPublishedOnlyAfterPhysicalConstruction(TransportMode mode)
        {
            var config = PresetCatalog.Get("m1-network-v1");
            var sim = new Simulation(config, FreightDemo.Seed);
            while (sim.CurrentTick < 130) sim.Step();
            var state = sim.Capture().State;
            var command = FindBridge(sim, state, mode);
            Assert.That(command, Is.Not.Null);
            TestSessions.Send(sim, new GameCommand { Kind = CommandKind.OrderGoods, Goods = new List<GoodsLine> {
                new GoodsLine { Resource = Resource.Boards, Quantity = 40 }, new GoodsLine { Resource = Resource.Steel, Quantity = 40 }
            } });
            var receipt = TestSessions.Send(sim, command);
            Assert.That(receipt.Status, Is.EqualTo(ReceiptStatus.Accepted));
            long id = receipt.CreatedIds.Single();
            var accepted = sim.Enqueue(command);
            Assert.That(accepted.CreatedIds.Single(), Is.EqualTo(id));
            Assert.That(new FreightGraph(sim.Capture().State).Link(id), Is.Null);
            bool frame = false;
            for (int i = 0; i < 15000; i++)
            {
                sim.Step();
                if (i % 10 != 0) continue;
                state = sim.Capture().State;
                var site = state.Buildings.FirstOrDefault(x => x.Id == id);
                if (site?.Stage == Stage.Frame) frame = true;
                if (site == null) break;
            }
            Assert.That(frame, Is.True);
            var graph = new FreightGraph(state);
            Assert.That(graph.Link(id), Is.Not.Null);
            CollectionAssert.AreEqual(new[] { id }, graph.Find(mode, command.Cells[0], command.Cells[1]));
            Assert.That(WalkerPathfinder.Find(state,config,command.Cells[0],command.Cells[1]).Count,Is.EqualTo(CellPos.Distance(command.Cells[0],command.Cells[1])));
            var machinePath=WalkerPathfinder.Find(state,config,command.Cells[0],command.Cells[1],true);
            Assert.That(mode==TransportMode.Road?machinePath!=null && machinePath.Count==CellPos.Distance(command.Cells[0],command.Cells[1]):
                machinePath==null || machinePath.Count>CellPos.Distance(command.Cells[0],command.Cells[1]),Is.True);
            Assert.That(graph.Find(mode == TransportMode.Rail ? TransportMode.Road : TransportMode.Rail, command.Cells[0], command.Cells[1]), Is.Null);
            Assert.That(state.Resources[(int)Resource.Steel].ConstructionConsumed, Is.EqualTo(2 * CellPos.Distance(command.Cells[0], command.Cells[1])));
            RoundTrip(sim);
            if(mode==TransportMode.Road)DriveRoadBridge(sim,id);
        }

        private static void DriveRoadBridge(Simulation simulation,long bridgeId)
        {
            TestSessions.Send(simulation,new GameCommand{Kind=CommandKind.OrderGoods,Goods={new GoodsLine{Resource=Resource.Coal,Quantity=1}}});
            for(int i=0;i<180;i++)simulation.Step();
            var state=simulation.Capture().State;var bridge=state.Freight.Links.Single(x=>x.Id==bridgeId);
            Building Depot(CellPos access)
            {
                for(int rotation=0;rotation<4;rotation++)
                for(int x=access.X-3;x<=access.X+3;x++)for(int y=access.Y-3;y<=access.Y+3;y++)
                {
                    var origin=new CellPos(x,y);var cells=PlacementValidator.Footprint(simulation.Config,BuildingKind.Warehouse,origin,rotation);
                    if(cells.Contains(access) || !cells.Any(p=>CellPos.Distance(p,access)==1) || cells.Any(p=>!FixedMath.InBounds(p) ||
                        state.Cells[FixedMath.Index(p)].Surface==Surface.Water || state.Cells[FixedMath.Index(p)].Surface==Surface.Mountain ||
                        PlacementValidator.Occupied(state,simulation.Config,p) || FreightGraph.OnSegment(bridge.A,bridge.B,p)))continue;
                    var site=new Building{Id=state.NextId++,Kind=BuildingKind.Warehouse,Origin=origin,Access=access,Rotation=rotation,Stage=Stage.Ready,Work=simulation.Config.Definition(BuildingKind.Warehouse).Work};
                    var inventory=new Inventory{Id=state.NextId++,OwnerId=site.Id,Location=access,Capacity=256};site.InventoryId=inventory.Id;
                    state.Buildings.Add(site);state.Inventories.Add(inventory);return site;
                }
                throw new InvalidOperationException("Road bridge test has no dry depot site");
            }
            var a=Depot(bridge.A);var b=Depot(bridge.B);var carrier=state.Freight.Carriers.Single();
            var coal=state.Lots.First(x=>x.Resource==Resource.Coal);
            var transfer=new Reservation{Id=state.NextId++,OwnerId=carrier.Id,LotId=coal.Id,DestinationInventoryId=carrier.InventoryId,Resource=Resource.Coal,Quantity=1};
            state.Reservations.Add(transfer);StockTransactions.CommitTransfer(state,transfer,()=>state.NextId++);
            var route=new FreightRoute{Id=state.NextId++,Revision=1,Mode=TransportMode.Road,Enabled=true,
                Stops={new FreightStop{BuildingId=b.Id,Operations={new FreightOperation{Kind=OperationKind.Unload,Resource=Resource.Coal,Quantity=1}}},
                    new FreightStop{BuildingId=a.Id,Operations={new FreightOperation{Kind=OperationKind.Load,Resource=Resource.Coal,Quantity=1}}}}};
            state.Freight.Routes.Add(route);carrier.Cell=bridge.A;carrier.RoadBerth=0;carrier.RoadBay=-1;
            carrier.RouteId=carrier.RequestedRouteId=route.Id;carrier.Revision=1;
            state.Inventories.Single(x=>x.Id==carrier.InventoryId).Location=carrier.Cell;
            var sim=Simulation.Restore(simulation.Config,new LogicalSnapshot{State=state});
            for(int i=0;i<500 && !sim.Capture().State.Lots.Any(x=>x.InventoryId==b.InventoryId && x.Resource==Resource.Coal);i++)sim.Step();
            var end=sim.Capture().State;
            Assert.That(end.Lots.Where(x=>x.InventoryId==b.InventoryId && x.Resource==Resource.Coal).Sum(x=>x.Quantity),Is.EqualTo(1));
            Assert.That(end.Freight.Carriers.Single().BridgeCrossings,Is.Positive);
            InvariantChecker.Validate(sim.Config,end,true);
        }

        private static GameCommand FindBridge(Simulation sim, GameState state, TransportMode mode)
        {
            foreach (var a in Enumerable.Range(0, state.Cells.Length).Select(i => new CellPos(i % 128, i / 128))
                .Where(x => state.Cells[FixedMath.Index(x)].Surface != Surface.Water).OrderBy(x => CellPos.Distance(x, new CellPos(8, 16))))
            foreach (var offset in new[] { new CellPos(1, 0), new CellPos(-1, 0), new CellPos(0, 1), new CellPos(0, -1) })
            {
                if (!FixedMath.InBounds(new CellPos(a.X + offset.X, a.Y + offset.Y)) ||
                    state.Cells[FixedMath.Index(new CellPos(a.X + offset.X, a.Y + offset.Y))].Surface != Surface.Water) continue;
                for (int span = 2; span <= FreightRules.MaxBridgeSpan; span++)
                {
                    var b = new CellPos(a.X + span * offset.X, a.Y + span * offset.Y);
                    var command = new GameCommand { Kind = CommandKind.Freight,
                        Freight = new FreightCommand { Kind = FreightCommandKind.Bridge, Mode = mode }, Cells = new List<CellPos> { a, b } };
                    if (sim.PreviewFreight(command, out _, out _, out _, out _) == Reason.None) return command;
                }
            }
            return null;
        }

        private static Simulation RoundTrip(Simulation sim)
        {
            var dto = new SnapshotDto { Config = sim.Config, State = sim.Capture().State,
                LogicalHash = CanonicalStateWriter.Hex(sim.ComputeLogicalHash()) };
            var bytes = SaveValidator.Envelope(dto);
            Assert.That(bytes[8], Is.EqualTo(SaveValidator.FreightFormatVersion));
            var loaded = SaveValidator.Validate(bytes, null);
            return Simulation.Restore(loaded.Config, new LogicalSnapshot { State = loaded.State });
        }
    }
}
