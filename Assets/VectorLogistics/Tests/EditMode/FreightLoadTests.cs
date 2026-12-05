using System;
using System.Linq;
using NUnit.Framework;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Tests
{
    public sealed class FreightLoadTests
    {
        [Test]
        public void WaitDetectorDistinguishesCyclesFromBlockedDeliveries()
        {
            var audit = new FreightDeadlockAudit();
            var state = new GameState { Freight = new FreightNetwork() };
            var a = new FreightCarrier { Id = 1, Arrived = true, BlockingId = 2, Reason = Reason.WaitingLane };
            var b = new FreightCarrier { Id = 2, Arrived = true, BlockingId = 1, Reason = Reason.WaitingLane };
            state.Freight.Carriers.Add(a); state.Freight.Carriers.Add(b);
            Assert.That(audit.Observe(state, _ => true), Is.Empty);
            state.Tick = 599;
            Assert.That(audit.Observe(state, _ => true), Is.Empty);
            state.Tick = 600;
            CollectionAssert.AreEqual(new long[] { 1, 2 }, audit.Observe(state, _ => true).Single());
            a.Reason = Reason.WaitingCargo;
            Assert.That(audit.Observe(state, _ => true), Is.Empty);
            a.Reason = Reason.WaitingLane;
            state.Tick = 1200;
            Assert.That(audit.Observe(state, c => c.Id == 1), Is.Empty);
            state.Tick = 1800;
            Assert.That(audit.Observe(state, _ => true), Is.Empty);
            state.Tick = 2399; a.Steps++;
            Assert.That(audit.Observe(state, _ => true), Is.Empty);
        }

        [Test]
        public void TenSeedsHaveAUsableBridgeAndFullLengthTrainBerths()
        {
            foreach(uint seed in ScenarioCommands.Seeds)
            {
                var sim=FreightLoadScenario.Create(seed);
                var state=sim.Capture().State;
                var graph=new FreightGraph(state);
                Assert.That(state.Buildings.Where(b=>b.Kind==BuildingKind.FreightStation).Any(b=>
                    FreightStationLayout.Footprint(b.Origin,b.Rotation).Contains(state.DepositAnchor)),Is.False,"seed "+seed+" ore access");
                Assert.That(state.Freight.Links.Count(x=>x.Bridge),Is.EqualTo(1),"seed "+seed);
                foreach(var train in state.Freight.Carriers.Where(x=>x.Class==FreightClass.Train))
                    Assert.That(graph.SafeBerth(train.Cell),Is.True,"seed "+seed+" train "+train.Id);
                foreach(var route in state.Freight.Routes)
                    Assert.That(sim.CheckFreightRoute(route),Is.EqualTo(Reason.None),"seed "+seed+" route "+route.Id);
                InvariantChecker.Validate(sim.Config,state,true);
            }
        }

        [Test]
        public void SixtyRoadVehiclesAndTenTrainsMakeDeliveriesForThirtyDays()
        {
            var sim = FreightLoadScenario.Create();
            var audit = new FreightDeadlockAudit();
            int waiting = 0, passes = 0;
            long start = sim.CurrentTick;
            while (sim.CurrentTick < start + FreightLoadScenario.Ticks)
            {
                var result = sim.Step();
                Assert.That(result.Advanced, Is.True);
                if (result.Tick % 5 != 0) continue;
                var state = sim.Capture().State;
                waiting += state.Freight.Carriers.Count(x => x.Reason == Reason.WaitingLane);
                passes += state.Freight.Carriers.Count(x => x.Class == FreightClass.Train && x.Cell.Equals(state.Freight.Sidings[0]));
                Assert.That(audit.Observe(state, x => FreightLoadScenario.CanDeliver(state, x)), Is.Empty);
                if (result.Tick % 600 == 0) InvariantChecker.Validate(sim.Config, state, true);
            }
            var end = sim.Capture().State;
            Assert.That(end.Freight.Carriers.Count(x => x.Class != FreightClass.Train), Is.EqualTo(60));
            Assert.That(end.Freight.Carriers.Count(x => x.Class == FreightClass.Train), Is.EqualTo(10));
            var stalled = end.Freight.Carriers.Where(x => x.Steps == 0 || x.Deliveries == 0)
                .Select(x => $"{x.Id}:{x.Class}:{x.Cell.X},{x.Cell.Y}:{x.Steps}/{x.Deliveries}:{x.Reason}:{x.BlockingId}").ToArray();
            Assert.That(stalled, Is.Empty, string.Join(" ", stalled));
            Assert.That(end.Freight.Links.Count(x=>x.Bridge),Is.EqualTo(1));
            Assert.That(end.Freight.Carriers.Sum(x=>x.BridgeCrossings),Is.Positive);
            Assert.That(waiting, Is.Positive);
            Assert.That(passes, Is.Positive);
            Console.WriteLine($"M1 load: ticks={FreightLoadScenario.Ticks}, deliveries={end.Freight.Carriers.Sum(x => x.Deliveries)}, " +
                $"minPerCarrier={end.Freight.Carriers.Min(x => x.Deliveries)}, waitingSamples={waiting}, sidingSamples={passes}, " +
                $"hash={CanonicalStateWriter.Hex(sim.ComputeLogicalHash())}");
        }
    }
}
