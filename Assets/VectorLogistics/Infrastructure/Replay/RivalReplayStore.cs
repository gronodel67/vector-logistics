using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using VectorLogistics.Core;

namespace VectorLogistics.Infrastructure
{
    public sealed class RivalReplay
    {
        public const int CurrentSchema = 4;
        public int SchemaVersion = CurrentSchema;
        public int SessionSchema = RivalSnapshot.CurrentSchema;
        public string Strategy = RivalSnapshot.CurrentStrategy;
        public uint Seed;
        public string PresetId = "", ConfigHash = "";
        public IndustryReplayContract Contract = new IndustryReplayContract();
        public RivalReplayTrace Player = new RivalReplayTrace();
        public RivalReplayTrace Rival = new RivalReplayTrace();
    }

    public sealed class RivalReplayTrace
    {
        public string InitialHash = "", FinalHash = "";
        public long FinalTick;
        public Outcome Outcome;
        public List<RivalDecisionRecord> Decisions = new List<RivalDecisionRecord>();
        public List<HashSample> Hashes = new List<HashSample>();

        public void Observe(TickResult tick, IReadOnlyList<RivalDecisionRecord> decisions)
        {
            Decisions.AddRange(decisions);
            if (tick.DailyHash != null) Hashes.Add(new HashSample { Tick = tick.Tick, Hash = CanonicalStateWriter.Hex(tick.DailyHash) });
            FinalTick = tick.Tick;
            Outcome = tick.Outcome;
        }
    }

    public static class RivalReplayStore
    {
        public static RivalReplay Create(GameConfig config, uint seed, string initialHash)
        {
            var assignment = IndustryRules.Assign(config.Industry, seed);
            return new RivalReplay {
                Seed = seed, PresetId = config.PresetId, ConfigHash = CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(config)),
                Contract = new IndustryReplayContract { RulesVersion = config.RulesVersion, GeneratorVersion = config.GeneratorVersion,
                    Difficulty = config.Industry.Difficulty, Product = assignment.Product, Quantity = assignment.Quantity },
                Player = new RivalReplayTrace { InitialHash = initialHash }, Rival = new RivalReplayTrace { InitialHash = initialHash }
            };
        }

        public static void Write(string path, RivalReplay replay)
        {
            using var file = File.Create(path);
            StrictJson.Encode(file, replay);
        }

        public static RivalReplay Read(string path, out GameConfig config)
        {
            using var file = File.OpenRead(path);
            if (file.Length == 0 || file.Length > StrictJson.MaximumRivalPayload) throw new InvalidDataException("SaveLimitsExceeded");
            var replay = StrictJson.Decode<RivalReplay>(file, SaveValidator.RivalFormatVersion);
            config = PresetCatalog.Get(replay.PresetId);
            if (replay.SchemaVersion != RivalReplay.CurrentSchema || replay.SessionSchema != RivalSnapshot.CurrentSchema ||
                replay.Strategy != RivalSnapshot.CurrentStrategy || config.Events == null ||
                replay.ConfigHash != CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(config))) throw new InvalidDataException("ConfigInvalid");
            var expected = IndustryRules.Assign(config.Industry, replay.Seed);
            if (replay.Contract.Difficulty != config.Industry.Difficulty || replay.Contract.RulesVersion != config.RulesVersion ||
                replay.Contract.GeneratorVersion != config.GeneratorVersion || replay.Contract.Product != expected.Product ||
                replay.Contract.Quantity != expected.Quantity || replay.Player.InitialHash != replay.Rival.InitialHash)
                throw new InvalidDataException("ConfigInvalid");
            ValidateTrace(replay.Player, config);
            ValidateTrace(replay.Rival, config);
            return replay;
        }

        private static void ValidateTrace(RivalReplayTrace trace, GameConfig config)
        {
            if (trace.FinalTick < 0 || trace.FinalTick > config.DeadlineTicks || trace.Hashes.Count > config.DeadlineTicks / config.DayTicks + 1 ||
                trace.Hashes.Any(hash => hash.Tick < 1 || hash.Tick > trace.FinalTick) ||
                trace.Decisions.Select(d => d.Command.Sequence).Distinct().Count() != trace.Decisions.Count ||
                trace.Decisions.Any(d => d.ObservationTick < 0 || d.Command.TargetTick <= d.ObservationTick ||
                    d.Command.TargetTick > trace.FinalTick || d.Command.SenderId != 1 || d.Command.Sequence == 0) ||
                !trace.Decisions.Select(d => d.ObservationTick).SequenceEqual(trace.Decisions.Select(d => d.ObservationTick).OrderBy(t => t)))
                throw new InvalidDataException("SaveInvariantFailed");
        }

        public static GameState Play(GameConfig config, uint seed, RivalReplayTrace trace)
        {
            ValidateTrace(trace, config);
            var sim = new Simulation(config, seed);
            Match(CanonicalStateWriter.Hex(sim.ComputeLogicalHash()) == trace.InitialHash, 0, "initial hash");
            int command = 0, checkpoint = 0;
            var expectedResults = new Dictionary<ulong, CommandReceipt>();
            while (sim.CurrentTick < trace.FinalTick)
            {
                long tick = sim.CurrentTick;
                while (command < trace.Decisions.Count && trace.Decisions[command].ObservationTick == tick)
                {
                    var record = trace.Decisions[command++];
                    var actual = sim.Enqueue(record.Command);
                    Match(Equal(record.Admission, actual), tick, "admission " + actual.Sequence);
                    if (record.Result != null) expectedResults.Add(record.Command.Sequence, record.Result);
                }
                var step = sim.Step();
                Match(step.Advanced, tick, "advanced");
                foreach (var result in step.Commands)
                {
                    Match(expectedResults.TryGetValue(result.Sequence, out var expected) && Equal(expected, result),
                        step.Tick, "receipt " + result.Sequence);
                    expectedResults.Remove(result.Sequence);
                }
                if (step.DailyHash == null) continue;
                Match(checkpoint < trace.Hashes.Count && trace.Hashes[checkpoint].Tick == step.Tick &&
                    trace.Hashes[checkpoint].Hash == CanonicalStateWriter.Hex(step.DailyHash), step.Tick, "checkpoint");
                checkpoint++;
            }
            Match(command == trace.Decisions.Count && checkpoint == trace.Hashes.Count && expectedResults.Count == 0 &&
                sim.Result == trace.Outcome && CanonicalStateWriter.Hex(sim.ComputeLogicalHash()) == trace.FinalHash,
                sim.CurrentTick, "final trace");
            return sim.Capture().State;
        }

        private static bool Equal(CommandReceipt left, CommandReceipt right) =>
            CanonicalStateWriter.Hash(left).SequenceEqual(CanonicalStateWriter.Hash(right));

        private static void Match(bool condition, long tick, string subject)
        {
            if (!condition) throw new InvalidDataException($"Rival replay mismatch at {tick}: {subject}");
        }
    }
}
