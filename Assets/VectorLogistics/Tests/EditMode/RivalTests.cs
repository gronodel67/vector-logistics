using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Tests
{
    public sealed class RivalTests
    {
        [Test]
        public void CommandsAndWorldStayEqualAcrossDifferentSlices()
        {
            var config = EventRules.Config(IndustryDifficulty.Normal);
            var player = new Simulation(config, 31);
            var control = new Simulation(config, 31);
            var a = RivalSession.Start(config, 31);
            var b = RivalSession.Start(config, 31);
            string initial = Hash(player);
            Assert.That(a.Capture().WorldHash, Is.EqualTo(initial));
            Assert.That(b.Capture().WorldHash, Is.EqualTo(initial));
            var slice = new RivalReplayTrace { InitialHash = initial };
            var bulk = new RivalReplayTrace { InitialHash = initial };
            for (int i = 0; i < 480; i++)
            {
                player.Step();
                control.Step();
                a.Advance(player.CurrentTick, 1, 0, slice.Observe);
            }
            b.Advance(480, 480, double.PositiveInfinity, bulk.Observe);
            Assert.That(slice.Decisions.Count, Is.GreaterThan(0));
            Assert.That(StrictJson.Encode(slice), Is.EqualTo(StrictJson.Encode(bulk)));
            Assert.That(Hash(player), Is.EqualTo(Hash(control)));
            Assert.That(Hash(player), Is.Not.EqualTo(a.Capture().WorldHash));
            slice.FinalHash = a.Capture().WorldHash;
            Assert.That(RivalReplayStore.Play(config, 31, slice).Tick, Is.EqualTo(480));
        }

        [Test]
        public void HiddenResourcesAreOutsideObservationUntilSurveyCompletes()
        {
            var config = EventRules.Config(IndustryDifficulty.Normal);
            var sim = new Simulation(config, 31);
            var initial = sim.ObserveRival();
            Assert.That(initial.Deposits.Count, Is.EqualTo(1));
            Assert.That(initial.Surveyable.Count, Is.EqualTo(3));
            var sector = initial.Surveyable[0];
            var snapshot = sim.Capture();
            var hidden = snapshot.State.Industry.Deposits.First(d => d.SectorId == sector);
            Assert.That(initial.Deposits.Any(d => d.Id == hidden.Id), Is.False);
            initial.Deposits[0].Remaining = -1;
            Assert.That(sim.ObserveRival().Deposits[0].Remaining, Is.GreaterThan(0));

            while (sim.CurrentTick < 150) sim.Step();
            var order = new GameCommand { Kind = CommandKind.Industry, Sequence = 1, TargetTick = 151,
                Industry = new IndustryCommand { Action = IndustryAction.Survey, SectorId = sector } };
            Assert.That(sim.Enqueue(order).Status, Is.EqualTo(ReceiptStatus.Queued));
            Assert.That(sim.Step().Commands.Single().Status, Is.EqualTo(ReceiptStatus.Accepted));
            Assert.That(sim.ObserveRival().SurveyPending, Is.True);
            Assert.That(sim.ObserveRival().Deposits.All(d => d.Id != hidden.Id), Is.True);
            while (sim.CurrentTick < 151 + config.Industry.SurveyTicks) sim.Step();
            Assert.That(sim.ObserveRival().Deposits.Any(d => d.Id == hidden.Id), Is.True);
        }

        [Test]
        public void FormatNineRestoresBothWorldsAndPreservesLegacyBackup()
        {
            var config = EventRules.Config(IndustryDifficulty.Normal);
            var player = new Simulation(config, 4);
            var rival = RivalSession.Start(config, 4);
            while (player.CurrentTick < 360) player.Step();
            rival.Advance(240, 240, double.PositiveInfinity);
            var root = Path.Combine(Path.GetTempPath(), "vl-m5-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var store = new SaveStore(root, config);
                Assert.That(store.SaveAsync("game", player.Capture()).GetAwaiter().GetResult().Success, Is.True);
                var main = Path.Combine(root, "game.vlsave");
                Assert.That(BitConverter.ToInt32(File.ReadAllBytes(main), 8), Is.EqualTo(8));
                Assert.That(store.SaveSessionAsync("game", player.Capture(), new HostMetadata(), rival.Capture()).GetAwaiter().GetResult().Success, Is.True);
                Assert.That(BitConverter.ToInt32(File.ReadAllBytes(main), 8), Is.EqualTo(9));
                var load = store.ValidateLoadAsync("game", null).GetAwaiter().GetResult();
                Assert.That(load.Success, Is.True, load.Reason.ToString());
                Assert.That(load.Rival.Summary.Tick, Is.EqualTo(240));
                Assert.That(Hash(load.Candidate), Is.EqualTo(Hash(player)));

                var failed = store.SaveSessionAsync("game", player.Capture(), new HostMetadata(), rival.Capture(), checkpoint => {
                    if (checkpoint == 11) throw new IOException("Injected before replace");
                }).GetAwaiter().GetResult();
                Assert.That(failed.Success, Is.False);
                Assert.That(store.ValidateLoadAsync("game", null).GetAwaiter().GetResult().Rival.Summary.Tick, Is.EqualTo(240));
                Assert.That(store.ValidateLoadAsync("game", null, true).GetAwaiter().GetResult().Rival, Is.Null);

                rival.Advance(360, 120, double.PositiveInfinity);
                load.Rival.Advance(360, 120, double.PositiveInfinity);
                Assert.That(load.Rival.Capture().WorldHash, Is.EqualTo(rival.Capture().WorldHash));

                var corrupted = SaveValidator.Validate(File.ReadAllBytes(main), config);
                corrupted.Rival.World.Seed = 5;
                File.WriteAllBytes(main, SaveValidator.Envelope(corrupted));
                Assert.That(store.ValidateLoadAsync("game", null).GetAwaiter().GetResult().Reason, Is.EqualTo(Reason.SaveInvariantFailed));
                Assert.That(store.ValidateLoadAsync("game", null, true).GetAwaiter().GetResult().Success, Is.True);
            }
            finally { Directory.Delete(root, true); }
        }

        [Test]
        public void VictoryComparisonUsesExactTicksAndRequiresTwoVictories()
        {
            Assert.That(new RivalSummary(29999, Outcome.Won, RivalFailure.None).CompareVictory(Outcome.Won, 30000), Is.EqualTo(1));
            Assert.That(new RivalSummary(30000, Outcome.Won, RivalFailure.None).CompareVictory(Outcome.Won, 30000), Is.EqualTo(0));
            Assert.That(new RivalSummary(30001, Outcome.Won, RivalFailure.None).CompareVictory(Outcome.Won, 30000), Is.EqualTo(-1));
            Assert.That(new RivalSummary(29999, Outcome.Running, RivalFailure.None).CompareVictory(Outcome.Won, 30000), Is.Null);
            Assert.That(new RivalSummary(30000, Outcome.Won, RivalFailure.None).CompareVictory(Outcome.LostInsolvency, 30000), Is.Null);
            Assert.That(new RivalSummary(30000, Outcome.Running, RivalFailure.Simulation).CompareVictory(Outcome.Won, 30000), Is.Null);
        }

        private static string Hash(Simulation simulation) => CanonicalStateWriter.Hex(simulation.ComputeLogicalHash());
    }
}
