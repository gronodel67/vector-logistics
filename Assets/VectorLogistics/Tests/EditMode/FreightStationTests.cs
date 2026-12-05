using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Tests
{
    public sealed class FreightStationTests
    {
        [Test]
        public void FullStationTrainYieldsPlatformAndKeepsItsCargoAndVisit()
        {
            var sim = FreightLoadScenario.Create();
            var state = sim.Capture().State;
            foreach (var route in state.Freight.Routes) route.Enabled = false;
            foreach (var carrier in state.Freight.Carriers) carrier.RequestedRouteId = 0;
            var trains = state.Freight.Carriers.Where(x => x.Class == FreightClass.Train).Take(3).ToArray();
            var a = state.Buildings.Single(x => x.Id == trains[0].HomeStation);
            var b = state.Buildings.Single(x => x.Id == trains[1].HomeStation);
            var c = state.Buildings.Single(x => x.Id == trains[2].HomeStation);
            var gate = state.Buildings.Single(x => x.Kind == BuildingKind.Gate);
            Move(state, gate.InventoryId, a.InventoryId, 60);
            Move(state, b.InventoryId, a.InventoryId, 12);
            Move(state, c.InventoryId, trains[0].InventoryId, 8);
            var unload = Route(state, new FreightStop { BuildingId = a.Id, Operations = { Op(OperationKind.Unload) } },
                new FreightStop { BuildingId = b.Id, Operations = { Op(OperationKind.Load) } });
            var clear = Route(state, new FreightStop { BuildingId = a.Id, Operations = { Op(OperationKind.Load) } },
                new FreightStop { BuildingId = b.Id, Operations = { Op(OperationKind.Unload) } });
            trains[0].RequestedRouteId = unload.Id;
            trains[1].RequestedRouteId = clear.Id;
            sim = Simulation.Restore(sim.Config, new LogicalSnapshot { State = state });
            bool yielded = false, restored = false;
            for (int tick = 0; tick < 1800; tick++)
            {
                sim.Step();
                if (tick % 5 != 0) continue;
                var current = sim.Capture().State;
                var waiting = current.Freight.Carriers.Single(x => x.Id == trains[0].Id);
                yielded |= current.Freight.Sidings.Contains(waiting.Cell);
                if (!restored && yielded)
                {
                    var dto = new SnapshotDto { Config = sim.Config, State = current, LogicalHash = CanonicalStateWriter.Hex(sim.ComputeLogicalHash()) };
                    var loaded = SaveValidator.Validate(SaveValidator.Envelope(dto), sim.Config);
                    sim = Simulation.Restore(sim.Config, new LogicalSnapshot { State = loaded.State });
                    restored = true;
                }
                InvariantChecker.Validate(sim.Config, current, true);
            }
            var end = sim.Capture().State;
            Assert.That(yielded && restored, Is.True);
            Assert.That(end.Freight.Carriers.Single(x => x.Id == trains[0].Id).Deliveries, Is.Positive);
            Assert.That(end.Freight.Carriers.Single(x => x.Id == trains[1].Id).Deliveries, Is.Positive);
        }

        private static FreightOperation Op(OperationKind kind) => new FreightOperation {
            Kind = kind, Resource = Resource.Coal, Quantity = 8, Wait = FreightWait.Immediate };

        private static FreightRoute Route(GameState state, params FreightStop[] stops)
        {
            var route = new FreightRoute { Id = state.NextId++, Revision = 1, Enabled = true, Mode = TransportMode.Rail, Stops = stops.ToList() };
            state.Freight.Routes.Add(route);
            return route;
        }

        private static void Move(GameState state, long source, long destination, long quantity)
        {
            var lot = state.Lots.Single(x => x.InventoryId == source && x.Resource == Resource.Coal);
            var reservation = new Reservation { Id = state.NextId++, OwnerId = state.Inventories.Single(x => x.Id == destination).OwnerId,
                LotId = lot.Id, DestinationInventoryId = destination, Resource = Resource.Coal, Quantity = quantity };
            state.Reservations.Add(reservation);
            StockTransactions.CommitTransfer(state, reservation, () => state.NextId++);
        }
    }
}
