using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Tests
{
    public sealed class FreightPersistenceTests
    {
        [Test]
        public void TwentyInjectedWriteFailuresPreserveTheLastGoodCopy()
        {
            var sim = new Simulation(PresetCatalog.Get("m1-network-v1"), FreightDemo.Seed);
            while (sim.CurrentTick < 130) sim.Step();
            var root = Path.Combine(Path.GetTempPath(), "vl-m1", Guid.NewGuid().ToString("N"));
            var store = new SaveStore(root, sim.Config);
            for (int fault = 1; fault <= 20; fault++)
            {
                Assert.That(store.SaveAsync("slot", sim.Capture()).Result.Success);
                Assert.That(store.SaveAsync("slot", sim.Capture()).Result.Success);
                var old = sim.ComputeLogicalHash();
                sim.Step();
                var newer = sim.ComputeLogicalHash();
                int point = fault == 19 ? 1 : fault;
                var failed = store.SaveAsync("slot", sim.Capture(), new HostMetadata(), checkpoint =>
                {
                    if (checkpoint != point) return;
                    if (fault == 19) throw new UnauthorizedAccessException("Injected denied write");
                    throw new IOException("Injected write failure " + fault);
                }).Result;
                Assert.That(failed.Success, Is.False, "fault " + fault);
                var loaded = store.ValidateLoadAsync("slot", null).Result;
                var backup = store.ValidateLoadAsync("slot", null, true).Result;
                Assert.That(loaded.Success && backup.Success, Is.True, "fault " + fault);
                var actual = loaded.Candidate.ComputeLogicalHash();
                Assert.That(actual.SequenceEqual(old) || actual.SequenceEqual(newer), Is.True);
            }
        }

        [TestCase("route")]
        [TestCase("inventory")]
        [TestCase("link")]
        [TestCase("reservation")]
        public void InconsistentFreightReferencesFailBeforeInstallation(string field)
        {
            var sim = FreightLoadScenario.Create();
            while (!sim.Capture().State.Freight.Carriers.Any(x => x.ReservationId != 0) ||
                !sim.Capture().State.Freight.Carriers.Any(x => x.TraversedLink != 0)) sim.Step();
            var state = sim.Capture().State;
            var carrier = state.Freight.Carriers.First(x => x.TraversedLink != 0);
            switch (field)
            {
                case "route": carrier.RequestedRouteId = 99999999; break;
                case "inventory": carrier.InventoryId = 99999999; break;
                case "link": carrier.TraversedLink = 99999999; break;
                case "reservation": state.Freight.Carriers.First(x => x.ReservationId != 0).ReservationId = 99999999; break;
            }
            var dto = new SnapshotDto { Config = sim.Config, State = state, LogicalHash = CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(state)) };
            var bytes = SaveValidator.Envelope(dto);
            Assert.That(() => SaveValidator.Validate(bytes, sim.Config), Throws.Exception);
            InvariantChecker.Validate(sim.Config, sim.Capture().State, true);
        }
    }
}
