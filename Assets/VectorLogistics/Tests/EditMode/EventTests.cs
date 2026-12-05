using System;
using System.Linq;
using NUnit.Framework;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Tests
{
    public sealed class EventTests
    {
        [Test]
        public void CrisisPricesFollowTheTickAndLeavePressureIntact()
        {
            var config = PresetCatalog.Get(EventRules.ControlPreset);
            var sim = new Simulation(config, 31);
            Advance(sim, 599);
            var before = sim.Capture().State;
            long price = IndustryMarket.NextPrice(config, before, Resource.MachineParts);
            var order = new GameCommand { Kind = CommandKind.OrderGoods, Sequence = 1, TargetTick = 600,
                Industry = new IndustryCommand { Action = IndustryAction.OrderGoods },
                Goods = { new GoodsLine { Resource = Resource.Boards, Quantity = 3 } } };
            order.Industry.MaximumCost = IndustryMarket.QuoteOrder(config, before, order.Goods).Total;
            Assert.That(sim.Enqueue(order).Status, Is.EqualTo(ReceiptStatus.Queued));
            Assert.That(sim.Step().Commands.Single().Reason, Is.EqualTo(Reason.QuoteChanged));
            var active = sim.Capture().State;
            Assert.That(active.Events.Crisis.Phase, Is.EqualTo(RegionalEventPhase.Active));
            Assert.That(IndustryMarket.NextPrice(config, active, Resource.MachineParts), Is.EqualTo(price * 850 / 1000));
            Assert.That(IndustryMarket.ImportUnitPrice(config, active, Resource.Boards),
                Is.EqualTo((IndustryMarket.ImportUnitPrice(config, before, Resource.Boards) * 1100 + 999) / 1000));
            order.Sequence = 2;
            order.TargetTick = 601;
            order.Industry.MaximumCost = IndustryMarket.QuoteOrder(config, active, order.Goods).Total;
            Assert.That(sim.Enqueue(order).Status, Is.EqualTo(ReceiptStatus.Queued));
            Assert.That(sim.Step().Commands.Single().Status, Is.EqualTo(ReceiptStatus.Accepted));
            Assert.That(sim.Capture().State.Orders.Single().IndustryCost.Crisis.EventId, Is.EqualTo(active.Events.Crisis.Id));
            sim = RoundTrip(sim);
            Advance(sim, 2400);
            var end = sim.Capture().State;
            Assert.That(end.Events.Crisis.Phase, Is.EqualTo(RegionalEventPhase.Completed));
            Assert.That(IndustryMarket.NextPrice(config, end, Resource.MachineParts), Is.EqualTo(price));

            active.Industry.Pressure[(int)Resource.MachineParts].Value = 997;
            active.Industry.Pressure[(int)Resource.MachineParts].Tick = active.Tick;
            var quote = IndustryMarket.QuoteSale(config, active, Resource.MachineParts, 5);
            long floor = config.Industry.SaleFloor[(int)Resource.MachineParts] * 850 / 1000;
            Assert.That(quote.Amount, Is.EqualTo(quote.FirstPrice + 4 * floor));
            Assert.That(quote.PressureAfter, Is.EqualTo(config.Industry.PressureMax));
        }

        [Test]
        public void FireChargesTheDepositOnceAndClosesOnlyTemporaryGraphEdges()
        {
            var config = PresetCatalog.Get(EventRules.ControlPreset);
            var sim = new Simulation(config, 4);
            var initial = sim.Capture().State.Industry.Deposits.Single(d => d.Resource == Resource.Timber);
            Assert.That(initial.Revealed, Is.True);
            Advance(sim, 2399);
            var prepared = sim.Capture().State;
            var warning = prepared.Events.Fire;
            Assert.That(warning.Phase, Is.EqualTo(RegionalEventPhase.Warning));
            var edge = Enumerable.Range(-3, 7).Select(offset =>
                    (A: new CellPos(warning.Center.X - 4, warning.Center.Y + offset),
                        B: new CellPos(warning.Center.X - 3, warning.Center.Y + offset)))
                .First(link => PlacementValidator.Road(prepared, config, link.A, link.B) == Reason.None);
            long roadId = prepared.NextId++;
            prepared.Roads.Add(new RoadEdge { Id = roadId, A = edge.A, B = edge.B });
            sim = Simulation.Restore(config, new LogicalSnapshot { State = prepared });
            sim = RoundTrip(sim);
            sim.Step();
            var active = sim.Capture().State;
            var fire = active.Events.Fire;
            Assert.That(fire.ForestLost, Is.GreaterThan(0).And.LessThanOrEqualTo(config.Events.FireLossLimit));
            Assert.That(active.Industry.Deposits.Single(d => d.Id == fire.TargetId).Remaining,
                Is.EqualTo(initial.Initial - fire.ForestLost));
            Assert.That(EventRules.ClosedCell(active, fire.Center), Is.True);
            sim = RoundTrip(sim);
            Assert.That(PlacementValidator.Road(active, config, edge.A, edge.B), Is.EqualTo(Reason.EventFire));
            var graph = new FreightGraph(active);
            Assert.That(graph.Find(TransportMode.Road, edge.A, edge.B), Is.Null);
            Assert.That(graph.Find(TransportMode.Road, edge.A, edge.B, true), Has.Count.EqualTo(1));
            Assert.That(graph.Link(roadId), Is.Not.Null);
            Advance(sim, 3000);
            Assert.That(sim.Capture().State.Events.Fire.Phase, Is.EqualTo(RegionalEventPhase.Containment));
            Advance(sim, 3300);
            var restored = RoundTrip(sim).Capture().State;
            Assert.That(restored.Events.Fire.Phase, Is.EqualTo(RegionalEventPhase.Completed));
            Assert.That(EventRules.ClosedCell(restored, fire.Center), Is.False);
            Assert.That(restored.Events.Fire.ForestLost, Is.EqualTo(fire.ForestLost));
            Assert.That(new FreightGraph(restored).Find(TransportMode.Road, edge.A, edge.B), Has.Count.EqualTo(1));
        }

        [Test]
        public void LoadedNetworkRepairsWithPaidMaterialsAndPhysicalLabor()
        {
            var config = PresetCatalog.Get(EventRules.LoadPreset);
            config.Events.AccidentDay = 7;
            config.Events.AccidentChoices = 1;
            config.Events.AccidentLastDay = 10;
            config.Events.FireDay = 19;
            config.Events.FireLastDay = 27;
            var sim = IndustryLoadScenario.Create(config);
            Advance(sim, 4500);
            var state = sim.Capture().State;
            var accident = state.Events.Accident;
            Assert.That(accident?.Phase, Is.EqualTo(RegionalEventPhase.Active));
            long originalWork = state.Buildings.Single(b => b.Id == accident.TargetId).JobWork;
            var request = new RepairCommand { EventId = accident.Id, BuildingId = accident.TargetId,
                MaximumFee = config.Events.RepairFee };
            var repair = new GameCommand { Kind = CommandKind.Repair, Sequence = 100, TargetTick = sim.CurrentTick + 1, Repair = request };
            Assert.That(sim.Enqueue(repair).Status, Is.EqualTo(ReceiptStatus.Queued));
            Assert.That(sim.Step().Commands.Single().Status, Is.EqualTo(ReceiptStatus.Accepted));
            Assert.That(sim.Enqueue(repair).Status, Is.EqualTo(ReceiptStatus.Accepted));
            repair.Sequence = 101;
            repair.TargetTick++;
            Assert.That(sim.Enqueue(repair).Status, Is.EqualTo(ReceiptStatus.Queued));
            Assert.That(sim.Step().Commands.Single().Reason, Is.EqualTo(Reason.RepairUnavailable));
            Assert.That(sim.Capture().State.Buildings.Single(b => b.Id == accident.TargetId).JobWork, Is.EqualTo(originalWork));
            sim = RoundTrip(sim);
            var purchase = new GameCommand { Kind = CommandKind.OrderGoods, Sequence = 102, TargetTick = sim.CurrentTick + 1,
                Industry = new IndustryCommand { Action = IndustryAction.OrderGoods, MaximumCost = 1000000 },
                Goods = { new GoodsLine { Resource = Resource.Boards, Quantity = config.Events.RepairBoards },
                    new GoodsLine { Resource = Resource.Steel, Quantity = config.Events.RepairSteel } } };
            Assert.That(sim.Enqueue(purchase).Status, Is.EqualTo(ReceiptStatus.Queued));
            Assert.That(sim.Step().Commands.Single().Status, Is.EqualTo(ReceiptStatus.Accepted));
            RegionalEvent current = null;
            long horizon = sim.CurrentTick + 5500;
            while (sim.CurrentTick < horizon && current?.Phase != RegionalEventPhase.Completed)
            {
                sim.Step();
                if (sim.CurrentTick % 30 == 0) current = sim.Capture().State.Events.Accident;
            }
            state = RoundTrip(sim).Capture().State;
            Assert.That(state.Events.Accident.Phase, Is.EqualTo(RegionalEventPhase.Completed));
            Assert.That(state.Events.Accident.Repair.Labor, Is.EqualTo(config.Events.RepairLabor));
            Assert.That(state.Events.Accident.Repair.Materials.Sum(m => m.Quantity),
                Is.EqualTo(config.Events.RepairBoards + config.Events.RepairSteel));
            Assert.That(state.Ledger.Count(l => l.Kind == EventRules.RepairDebit), Is.EqualTo(1));
            Assert.That(state.Inventories.Any(i => i.Id == state.Events.Accident.Repair.InventoryId), Is.False);
        }

        [Test]
        public void StrikeStopsTheOriginalCrewUntilTwoConsecutiveRecoveryReviews()
        {
            var config = PresetCatalog.Get(EventRules.LoadPreset);
            var sim = IndustryLoadScenario.Create(config);
            Advance(sim, 4199);
            var first = sim.Capture().State;
            var assigned = first.Town.People.Where(p => p.WorkplaceId != 0)
                .GroupBy(p => p.WorkplaceId).First(g => g.Count() == 2 &&
                    first.Buildings.Any(b => b.Id == g.Key && IndustryRules.IsProduction(b.Kind)));
            long workplace = assigned.Key;
            var group = assigned.Select(p => p.WorkerId).OrderBy(id => id).ToArray();
            SetMood(37);
            sim.Step();
            Assert.That(sim.Capture().State.Events.StrikeRisks.Single(r => r.Id == workplace).Days, Is.EqualTo(1));
            Advance(sim, 4799);
            SetMood(37);
            sim.Step();
            var pending = RoundTrip(sim).Capture().State.Events.Strikes.Single();
            Assert.That(pending.Participants, Is.EqualTo(group));
            sim.Step();
            var stopping = sim.Capture().State;
            var facility = stopping.Buildings.Single(b => b.Id == workplace);
            Assert.That(EventRules.Blocker(stopping, config, facility), Is.EqualTo(Reason.EventStrike));
            long work = facility.JobWork;
            Advance(sim, 5399);
            SetMood(74);
            sim.Step();
            Assert.That(sim.Capture().State.Events.Strikes.Single().RecoveryDays, Is.EqualTo(1));
            Advance(sim, 5999);
            SetMood(74);
            Assert.That(sim.Capture().State.Buildings.Single(b => b.Id == workplace).JobWork, Is.EqualTo(work));
            sim.Step();
            sim = RoundTrip(sim);
            sim.Step();
            var resumed = sim.Capture().State;
            Assert.That(resumed.Events.Strikes.Single().Phase, Is.EqualTo(RegionalEventPhase.Completed));
            Assert.That(resumed.Workers.Where(w => group.Contains(w.Id) && w.Employed).Select(w => w.Id).OrderBy(id => id),
                Is.EqualTo(group));
            Assert.That(EventRules.Blocker(resumed, config, facility), Is.EqualTo(Reason.None));

            void SetMood(int mood)
            {
                var state = sim.Capture().State;
                foreach (var worker in state.Workers.Where(w => group.Contains(w.Id))) worker.Mood = mood;
                sim = Simulation.Restore(config, new LogicalSnapshot { State = state });
            }
        }

        private static void Advance(Simulation simulation, long tick)
        {
            while (simulation.CurrentTick < tick && simulation.Result == Outcome.Running) simulation.Step();
            Assert.That(simulation.CurrentTick, Is.EqualTo(tick));
        }

        private static Simulation RoundTrip(Simulation simulation)
        {
            var config = simulation.Config;
            var hash = CanonicalStateWriter.Hex(simulation.ComputeLogicalHash());
            var envelope = SaveValidator.Envelope(new SnapshotDto { Config = config, State = simulation.Capture().State, LogicalHash = hash });
            Assert.That(BitConverter.ToInt32(envelope, 8), Is.EqualTo(8));
            var restored = SaveValidator.Validate(envelope, config);
            Assert.That(restored.LogicalHash, Is.EqualTo(hash));
            return Simulation.Restore(config, new LogicalSnapshot { State = restored.State });
        }
    }
}
