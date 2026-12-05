using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Tests
{
    public sealed class LeaderboardJournalTests
    {
        [Test]
        public void JournalResumesOnlyAtTheMatchingPlayerAndRivalBoundary()
        {
            const uint seed = 31;
            var config = EventRules.NewGame(IndustryDifficulty.Easy, seed).Config;
            var player = new Simulation(config, seed);
            var rival = RivalSession.Start(config, seed);
            var replay = RivalReplayStore.Create(config, seed, CanonicalStateWriter.Hex(player.ComputeLogicalHash()));
            var recording = new LeaderboardJournal(replay);
            var action = new GameCommand { Kind = CommandKind.PlaceRoadPolyline, TargetTick = 1, Sequence = 1 };
            recording.Submit(0, action, player.Enqueue(action));
            recording.Observe(player.Step());
            rival.Advance(1, 1, double.PositiveInfinity, recording.ObserveRival);
            string playerHash = CanonicalStateWriter.Hex(player.ComputeLogicalHash());
            var bot = rival.Capture();
            byte[] prefix = recording.Capture(playerHash, bot.WorldHash);
            var savedPlayer = Simulation.Restore(config, player.Capture());
            var restored = LeaderboardJournal.Resume(prefix, savedPlayer, bot);
            Assert.That(restored, Is.Not.Null);
            Assert.That(restored.Capture(playerHash, bot.WorldHash), Is.EqualTo(prefix));
            Assert.That(LeaderboardJournal.Resume(prefix, new Simulation(config, seed), bot), Is.Null);
            Assert.That(LeaderboardJournal.Resume(prefix, savedPlayer, RivalSession.Start(config, seed).Capture()), Is.Null);
        }

        [Test]
        public void SidecarUsesAtomicReplacementAndRejectsChangedBytes()
        {
            string directory = Path.Combine(Path.GetTempPath(), "vl-ranked-test-" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(directory, "checkpoint.ranked");
            try
            {
                Assert.That(LeaderboardLocalFile.Read(path), Is.Null);
                var first = new LeaderboardLocalFile { Slot = "quick", AttemptId = Guid.NewGuid().ToString("D"),
                    Replay = new byte[] { 1, 2 }, ExpiresAt = DateTimeOffset.UtcNow.AddDays(7) };
                first.Write(path);
                first.Replay = new byte[] { 3, 4 };
                first.Write(path);
                Assert.That(LeaderboardLocalFile.Read(path).Replay, Is.EqualTo(first.Replay));
                byte[] damaged = File.ReadAllBytes(path);
                damaged[damaged.Length - 1] ^= 1;
                File.WriteAllBytes(path, damaged);
                Assert.Throws<InvalidDataException>(() => LeaderboardLocalFile.Read(path));
                Assert.That(Directory.EnumerateFiles(directory).Count(), Is.EqualTo(1));
            }
            finally
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            }
        }
    }
}
