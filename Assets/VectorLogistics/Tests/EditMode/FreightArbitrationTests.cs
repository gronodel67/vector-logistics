using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Tests
{
    public sealed class FreightArbitrationTests
    {
        private static Simulation ScarceStation(out long lowId, out long highId)
        {
            var simulation = FreightLoadScenario.Create();
            var state = simulation.Capture().State;
            foreach (var route in state.Freight.Routes) route.Enabled = false;
            foreach (var carrier in state.Freight.Carriers) carrier.RequestedRouteId = 0;
            var train = state.Freight.Carriers.First(x => x.Class == FreightClass.Train);
            var truck = state.Freight.Carriers.First(x => x.Class == FreightClass.Truck);
            var station = state.Buildings.Single(x => x.Id == train.HomeStation);
            var gate = state.Buildings.Single(x => x.Kind == BuildingKind.Gate);
            var coal = state.Lots.Single(x => x.InventoryId == station.InventoryId && x.Resource == Resource.Coal);
            var reservation = new Reservation { Id = state.NextId++, OwnerId = gate.Id, LotId = coal.Id,
                DestinationInventoryId = gate.InventoryId, Resource = Resource.Coal, Quantity = coal.Quantity - 1 };
            state.Reservations.Add(reservation);
            StockTransactions.CommitTransfer(state, reservation, () => state.NextId++);
            truck.Cell = station.Access;
            truck.RoadBerth = station.Id;
            truck.RoadBay = 0;
            state.Inventories.Single(x => x.Id == truck.InventoryId).Location = truck.Cell;
            foreach (var carrier in new[] { truck, train })
            {
                var route = new FreightRoute { Id = state.NextId++, Revision = 1,
                    Mode = FreightRules.Mode(carrier.Class), Priority = carrier.Class == FreightClass.Train ? 9 : 0, Enabled = true,
                    Stops = new List<FreightStop> {
                        new FreightStop { BuildingId = station.Id, Operations = { new FreightOperation { Kind = OperationKind.Load,
                            Resource = Resource.Coal, Wait = carrier.Class == FreightClass.Train ? FreightWait.Full : FreightWait.Immediate, Quantity = 24 } } },
                        new FreightStop { BuildingId = station.Id, Operations = { new FreightOperation { Kind = OperationKind.Unload,
                            Resource = Resource.Coal, Quantity = 8 } } }
                    } };
                state.Freight.Routes.Add(route);
                carrier.RequestedRouteId = route.Id;
            }
            lowId = truck.Id; highId = train.Id;
            return Simulation.Restore(simulation.Config, new LogicalSnapshot { State = state });
        }

        [Test]
        public void PriorityAcrossRoadAndRailPreservesAgingAcrossEmptyVisits()
        {
            var sim = ScarceStation(out long lowId, out long highId);
            int firstLow = -1;
            long highBeforeLow = 0;
            for (int i = 0; i < 1000; i++)
            {
                if (i > 0 && i % 10 == 0) sim = Replenish(sim, highId);
                sim.Step();
                var state = sim.Capture().State;
                var low = state.Freight.Carriers.Single(x => x.Id == lowId);
                var high = state.Freight.Carriers.Single(x => x.Id == highId);
                if (firstLow < 0 && low.Deliveries > 0) { firstLow = i; highBeforeLow = state.Lots.Where(x => x.InventoryId == high.InventoryId).Sum(x => x.Quantity); }
                if (i % 100 == 0) InvariantChecker.Validate(sim.Config, state, true);
            }
            Assert.That(firstLow, Is.GreaterThanOrEqualTo(FreightRules.AgingTicks));
            Assert.That(firstLow, Is.LessThan(300));
            Assert.That(highBeforeLow, Is.Positive);
            Assert.That(sim.Capture().State.Freight.Carriers.Single(x => x.Id == lowId).Deliveries, Is.GreaterThan(1));
        }

        private static Simulation Replenish(Simulation sim, long carrierId)
        {
            var state = sim.Capture().State;
            var carrier = state.Freight.Carriers.Single(x => x.Id == carrierId);
            var station = state.Buildings.Single(x => x.Id == carrier.HomeStation);
            var gate = state.Buildings.Single(x => x.Kind == BuildingKind.Gate);
            var lot = state.Lots.FirstOrDefault(x => x.InventoryId == gate.InventoryId && x.Resource == Resource.Coal);
            if(lot==null)return sim;
            var reservation = new Reservation { Id = state.NextId++, OwnerId = station.Id, LotId = lot.Id,
                DestinationInventoryId = station.InventoryId, Resource = Resource.Coal, Quantity = 1 };
            state.Reservations.Add(reservation);
            StockTransactions.CommitTransfer(state, reservation, () => state.NextId++);
            return Simulation.Restore(sim.Config, new LogicalSnapshot { State = state });
        }

        [Test]
        public void PercentageOwnSteelTargetExcludesImportedCargoAlreadyAboard()
        {
            var sim=ScarceStation(out long lowId,out _);
            var state=sim.Capture().State;
            var carrier=state.Freight.Carriers.Single(x=>x.Id==lowId);
            var route=state.Freight.Routes.Single(x=>x.Id==carrier.RequestedRouteId);
            var operation=route.Stops[0].Operations[0];
            operation.Resource=Resource.Steel;operation.OwnOnly=true;operation.Wait=FreightWait.Percent;operation.Percent=50;operation.Quantity=7;
            var camp=state.Buildings.Single(x=>x.Kind==BuildingKind.Camp);
            var lot=state.Lots.Single(x=>x.InventoryId==camp.InventoryId && x.Resource==Resource.Steel);
            var reservation=new Reservation{Id=state.NextId++,OwnerId=carrier.Id,LotId=lot.Id,DestinationInventoryId=carrier.InventoryId,Resource=Resource.Steel,Quantity=5};
            state.Reservations.Add(reservation);
            StockTransactions.CommitTransfer(state,reservation,()=>state.NextId++);
            sim=Simulation.Restore(sim.Config,new LogicalSnapshot{State=state});
            sim.Step();
            var visiting=sim.Capture().State.Freight.Carriers.Single(x=>x.Id==lowId);
            Assert.That(visiting.Goal,Is.EqualTo(3));
            Assert.That(visiting.Reason,Is.EqualTo(Reason.WaitingCargo));
        }

        [TestCase(-1)]
        [TestCase(101)]
        public void InvalidPercentageRejectsBeforeRouteMutation(int percent)
        {
            var sim = ScarceStation(out long low, out _);
            var state = sim.Capture().State;
            var carrier = state.Freight.Carriers.Single(x => x.Id == low);
            var route = state.Freight.Routes.Single(x => x.Id == carrier.RequestedRouteId);
            int revision = route.Revision;
            route.Stops[0].Operations[0].Percent = percent;
            var receipt = TestSessions.Send(sim, new GameCommand { Kind = CommandKind.Freight, ExpectedRevision = revision,
                Freight = new FreightCommand { Kind = FreightCommandKind.Route, Route = route } });
            Assert.That(receipt.Status, Is.EqualTo(ReceiptStatus.Rejected));
            Assert.That(sim.Capture().State.Freight.Routes.Single(x => x.Id == route.Id).Revision, Is.EqualTo(revision));
        }

        [Test]
        public void ReservationSurvivesSafeRouteReplacement()
        {
            var sim = ScarceStation(out _, out long high);
            while (sim.Capture().State.Freight.Carriers.Single(x => x.Id == high).ReservationId == 0) sim.Step();
            var state = sim.Capture().State;
            var carrier = state.Freight.Carriers.Single(x => x.Id == high);
            var route = state.Freight.Routes.Single(x => x.Id == carrier.RequestedRouteId);
            route.Stops.Reverse();
            var receipt = TestSessions.Send(sim, new GameCommand { Kind = CommandKind.Freight, ExpectedRevision = route.Revision,
                Freight = new FreightCommand { Kind = FreightCommandKind.Route, Route = route } });
            Assert.That(receipt.Status, Is.EqualTo(ReceiptStatus.Accepted));
            for (int i = 0; i < 30; i++) sim.Step();
            InvariantChecker.Validate(sim.Config, sim.Capture().State, true);
            Assert.That(sim.Capture().State.Freight.Carriers.Single(x => x.Id == high).Revision, Is.EqualTo(route.Revision + 1));
        }
    }
}
