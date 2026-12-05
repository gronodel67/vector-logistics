using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using VectorLogistics.Core;

namespace VectorLogistics.Infrastructure
{
    public enum RivalFailure { None, Initialization, Planning, Simulation }

    public readonly struct RivalSummary
    {
        public readonly long Tick;
        public readonly Outcome Outcome;
        public readonly RivalFailure Failure;
        public RivalSummary(long tick, Outcome outcome, RivalFailure failure)
        {
            Tick = tick; Outcome = outcome; Failure = failure;
        }

        public bool Finished => Failure != RivalFailure.None || Outcome != Outcome.Running;
        public int? CompareVictory(Outcome playerOutcome, long playerTick) =>
            Failure == RivalFailure.None && Outcome == Outcome.Won && playerOutcome == Outcome.Won
                ? (int?)playerTick.CompareTo(Tick) : null;
    }

    public sealed class RivalSnapshot
    {
        public const int CurrentSchema = 1;
        public const string CurrentStrategy = "m5-rival-v1";
        public int SessionSchema = CurrentSchema;
        public string Strategy = CurrentStrategy;
        public long ConfirmedTick;
        public RivalFailure Failure;
        public string WorldHash = "";
        public string SessionHash = "";
        public RivalPlanState Plan = new RivalPlanState();
        [VersionedExtension] public GameState World;
    }

    public sealed class RivalDecisionRecord
    {
        public long ObservationTick;
        public string Goal = "";
        public GameCommand Command = new GameCommand();
        public CommandReceipt Admission = new CommandReceipt();
        [VersionedExtension] public CommandReceipt Result;
    }

    public sealed class RivalSession
    {
        public static readonly IReadOnlyList<uint> NormalSeeds =
            Array.AsReadOnly(new[] { 31u, 2u, 20261101u, 4u, 0u, 5u, uint.MaxValue, 1u, 11u, 37u });

        private Simulation world;
        private readonly RivalStrategy strategy;
        private readonly RivalPlanState plan;
        private long confirmedTick;
        private RivalFailure failure;
        public RivalSummary Summary => new RivalSummary(confirmedTick, world?.Result ?? Outcome.Running, failure);

        private RivalSession(Simulation world, GameConfig config, Resource product, RivalPlanState plan, long tick, RivalFailure failure)
        {
            this.world = world;
            this.plan = plan;
            this.failure = failure;
            confirmedTick = tick;
            if (world != null) strategy = new RivalStrategy(config, product);
        }

        public static RivalSession Start(GameConfig config, uint seed)
        {
            if (config.Events == null) throw new InvalidOperationException("ConfigInvalid");
            try
            {
                var world = new Simulation(config, seed);
                return new RivalSession(world, config, IndustryRules.Assign(config.Industry, seed).Product, new RivalPlanState(), 0, RivalFailure.None);
            }
            catch (Exception error) when (Recoverable(error))
            {
                return new RivalSession(null, config, default, new RivalPlanState(), 0, RivalFailure.Initialization);
            }
        }

        public static RivalSession Restore(GameConfig config, RivalSnapshot snapshot)
        {
            var world = snapshot.World == null ? null : Simulation.Restore(config, new LogicalSnapshot { State = snapshot.World });
            return new RivalSession(world, config, snapshot.World?.Industry.Product ?? default,
                CanonicalStateWriter.Clone(snapshot.Plan), snapshot.ConfirmedTick, snapshot.Failure);
        }

        public RivalSnapshot Capture(bool includeHash = true)
        {
            var savedWorld = world?.Capture().State;
            return new RivalSnapshot {
                ConfirmedTick = confirmedTick, Failure = failure, World = savedWorld,
                WorldHash = includeHash && savedWorld != null ? CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(savedWorld)) : "",
                Plan = CanonicalStateWriter.Clone(plan)
            };
        }

        public int Advance(long targetTick, int maxTicks, double milliseconds,
            Action<TickResult, IReadOnlyList<RivalDecisionRecord>> observer = null)
        {
            if (Summary.Finished || confirmedTick >= targetTick || maxTicks <= 0) return 0;
            long started = Stopwatch.GetTimestamp();
            int count = 0;
            while (!Summary.Finished && confirmedTick < targetTick && count < maxTicks)
            {
                var result = Step(out var decisions);
                if (result == null) break;
                count++;
                observer?.Invoke(result, decisions);
                if ((Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency >= milliseconds) break;
            }
            return count;
        }

        private TickResult Step(out IReadOnlyList<RivalDecisionRecord> decisions)
        {
            var failedDuring = RivalFailure.Planning;
            List<RivalDecisionRecord> pending = null;
            decisions = Array.Empty<RivalDecisionRecord>();
            try
            {
                if (confirmedTick % RivalStrategy.Interval == 0)
                {
                    var view = world.ObserveRival();
                    plan.Retries.RemoveAll(retry => retry.Until <= confirmedTick);
                    var intents = strategy.Decide(view, plan, world.PreviewBuilding, world.PreviewRivalRoad,
                        world.CheckFreightRoute, world.PreviewRecruitment, world.QuoteRivalGoods);
                    plan.LastDecisionTick = confirmedTick;
                    if (intents.Count != 0) pending = new List<RivalDecisionRecord>(intents.Count);
                    foreach (var intent in intents)
                    {
                        intent.Command.TargetTick = confirmedTick + 1;
                        intent.Command.Sequence = ++plan.Sequence;
                        var admission = world.Enqueue(intent.Command);
                        pending.Add(new RivalDecisionRecord { ObservationTick = confirmedTick, Goal = intent.Key,
                            Command = intent.Command, Admission = admission });
                    }
                }
                failedDuring = RivalFailure.Simulation;
                var result = world.Step();
                if (pending != null)
                {
                    foreach (var record in pending)
                    {
                        record.Result = result.Commands.FirstOrDefault(receipt => receipt.Sequence == record.Command.Sequence);
                        var receipt = record.Result ?? record.Admission;
                        if (receipt.Status != ReceiptStatus.Rejected) continue;
                        plan.Retries.Add(new RivalRetry { Key = record.Goal, Reason = receipt.Reason, Until = result.Tick + 599 });
                    }
                    decisions = pending;
                }
                confirmedTick = result.Tick;
                return result;
            }
            catch (Exception error) when (Recoverable(error))
            {
                world = null;
                failure = failedDuring;
                plan.Retries.Clear();
                plan.Sequence = 0;
                plan.LastDecisionTick = -1;
                return null;
            }
        }

        private static bool Recoverable(Exception error) =>
            !(error is OutOfMemoryException) && !(error is AccessViolationException);
    }
}
