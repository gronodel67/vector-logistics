#if UNITY_EDITOR || VL_INTERNAL_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace VectorLogistics.Runtime
{
    internal sealed class RivalAuditRunner : MonoBehaviour
    {
        private string[] args;
        private string output;

        public static void Attach(GameHost host)
        {
            var arguments = Environment.GetCommandLineArgs();
            if (!arguments.Contains("--m5-audit") && !arguments.Any(arg => arg.StartsWith("--m5-playback=", StringComparison.Ordinal)))
                return;
            host.HarnessMode = true;
            var runner = host.gameObject.AddComponent<RivalAuditRunner>();
            runner.args = arguments;
            runner.output = Path.GetFullPath(runner.Argument("--m5-output") ??
                Path.Combine("out", "M5", "evidence", DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ", CultureInfo.InvariantCulture)));
            Directory.CreateDirectory(runner.output);
            runner.StartCoroutine(runner.Guard(runner.Run()));
        }

        private string Argument(string name) =>
            args.FirstOrDefault(arg => arg.StartsWith(name + "=", StringComparison.Ordinal))?.Substring(name.Length + 1);

        private IEnumerator Guard(IEnumerator work)
        {
            using var lifetime = work as IDisposable;
            while (true)
            {
                try { if (!work.MoveNext()) yield break; }
                catch (Exception error)
                {
                    Debug.LogException(error);
                    Write("result.json", new { passed = false, error = error.ToString() });
                    Application.Quit(1);
                    yield break;
                }
                yield return work.Current;
            }
        }

        private IEnumerator Run()
        {
            yield return null;
            if (Argument("--m5-playback") is string recording)
            {
                var replay = RivalReplayStore.Read(recording, out var config);
                var player = RivalReplayStore.Play(config, replay.Seed, replay.Player);
                var rival = RivalReplayStore.Play(config, replay.Seed, replay.Rival);
                Write("result.json", new { passed = true, replay.Seed, player = Summarize(player), rival = Summarize(rival) });
                Application.Quit();
                yield break;
            }

            var difficulty = Enum.TryParse(Argument("--m5-difficulty"), true, out IndustryDifficulty requested)
                ? requested : IndustryDifficulty.Normal;
            string single = Argument("--m5-seed");
            bool releaseSeries=args.Contains("--m6-parity");
            if(releaseSeries&&(single!=null||Argument("--m5-player-input")!=null))
                throw new ArgumentException("The 100-seed series uses fixed inputs.");
            IReadOnlyList<uint> seeds = releaseSeries
                ? RivalSession.NormalSeeds.Concat(IndustryMapQualification.Seeds).Distinct().Take(100).ToArray()
                : single == null ? RivalSession.NormalSeeds : new[] { uint.Parse(single, CultureInfo.InvariantCulture) };
            if (Argument("--m5-player-input") != null && seeds.Count != 1) throw new ArgumentException("Player input requires a single seed");
            var summaries = new List<object>();
            bool passed = true;
            for(int seedIndex=0;seedIndex<seeds.Count;seedIndex++)
            {
                uint seed=seeds[seedIndex];
                var selectedDifficulty=releaseSeries
                    ? (RivalSession.NormalSeeds.Contains(seed)?IndustryDifficulty.Normal:(IndustryDifficulty)(seedIndex%3))
                    : difficulty;
                var configuration=EventRules.Config(selectedDifficulty);
                var timer = Stopwatch.StartNew();
                var player = new Simulation(configuration, seed);
                var original = CanonicalStateWriter.Hex(player.ComputeLogicalHash());
                var rival = RivalSession.Start(configuration, seed);
                var replay = RivalReplayStore.Create(configuration, seed, original);
                var savedRival = rival.Capture();
                if (savedRival.WorldHash != original) throw new InvalidOperationException("Rival initial state mismatch");

                var path = Argument("--m5-player-input");
                var input = path == null ? null : ReplayStore.Read(File.ReadAllBytes(path), configuration);
                if (input != null && input.Seed != seed) throw new InvalidDataException("ConfigInvalid");
                var commands = input?.Commands.OrderBy(command => command.TargetTick).ThenBy(command => command.Sequence).ToArray();
                int nextCommand = 0;
                var events = new List<object>();
                var checkpoints = new List<object>();
                var saveStore = new SaveStore(Path.Combine(output, "saves"), configuration);
                bool restore = args.Contains("--m5-checkpoints");
                bool savedPlayerOutcome = false;
                int periodicSaves = 0;
                long nextSave = 900;
                double playerMilliseconds = 0, rivalMilliseconds = 0;
                long clock = Stopwatch.GetTimestamp();
                while (player.Result == Outcome.Running || !rival.Summary.Finished)
                {
                    for (int i = 0; i < 120 && player.Result == Outcome.Running; i++)
                    {
                        var actions = new List<RivalDecisionRecord>();
                        while (commands != null && nextCommand < commands.Length && commands[nextCommand].TargetTick == player.CurrentTick + 1)
                        {
                            var command = commands[nextCommand++];
                            actions.Add(new RivalDecisionRecord { ObservationTick = player.CurrentTick, Goal = "player",
                                Command = command, Admission = player.Enqueue(command) });
                        }
                        var result = player.Step();
                        foreach (var record in actions) record.Result = result.Commands.FirstOrDefault(receipt => receipt.Sequence == record.Command.Sequence);
                        replay.Player.Observe(result, actions);
                    }
                    playerMilliseconds += Since(ref clock);
                    long target = player.Result == Outcome.Running ? player.CurrentTick : configuration.DeadlineTicks;
                    bool playerJustFinished = restore && player.Result != Outcome.Running && !savedPlayerOutcome && !rival.Summary.Finished;
                    if (!playerJustFinished)
                        rival.Advance(target, 120, double.PositiveInfinity, (tick, decisions) => {
                            replay.Rival.Observe(tick, decisions);
                            foreach (var item in tick.Events.Where(item => item.Code.StartsWith("Regional", StringComparison.Ordinal) ||
                                item.Code.StartsWith("Repair", StringComparison.Ordinal) || item.Code == "SurveyComplete"))
                                events.Add(new { item.Tick, item.Code, item.EntityId });
                        });
                    rivalMilliseconds += Since(ref clock);

                    string phase = null;
                    if (restore)
                    {
                        if (playerJustFinished) { phase = "player-outcome"; savedPlayerOutcome = true; }
                        else if (player.Result != Outcome.Running && rival.Summary.Finished) phase = "both-terminal";
                        else if (rival.Summary.Tick >= nextSave && periodicSaves < 5)
                        {
                            phase = "contract-progress";
                            periodicSaves++;
                            nextSave += 4200;
                        }
                    }
                    if (phase != null)
                    {
                        var beforePlayer = CanonicalStateWriter.Hex(player.ComputeLogicalHash());
                        var beforeRival = rival.Capture().WorldHash;
                        var write = saveStore.SaveSessionAsync("check", player.Capture(), new HostMetadata(), rival.Capture(false));
                        while (!write.IsCompleted) yield return null;
                        var written = write.GetAwaiter().GetResult();
                        if (!written.Success)
                            throw new InvalidOperationException($"M5 checkpoint write at {player.CurrentTick}, {phase}: {written.Reason}");
                        var load = saveStore.ValidateLoadAsync("check", null);
                        while (!load.IsCompleted) yield return null;
                        var resumed = load.GetAwaiter().GetResult();
                        if (!resumed.Success || beforePlayer != CanonicalStateWriter.Hex(resumed.Candidate.ComputeLogicalHash()) ||
                            beforeRival != resumed.Rival.Capture().WorldHash) throw new InvalidOperationException("M5 checkpoint restore");
                        checkpoints.Add(new { phase, player = player.CurrentTick, rival = rival.Summary.Tick,
                            playerOutcome = player.Result.ToString(), rivalOutcome = rival.Summary.Outcome.ToString(), beforePlayer, beforeRival });
                        player = resumed.Candidate;
                        rival = resumed.Rival;
                    }
                    if (rival.Summary.Tick >= configuration.DeadlineTicks && !rival.Summary.Finished)
                        throw new InvalidOperationException("Rival failed to stop at deadline");
                    yield return null;
                    clock = Stopwatch.GetTimestamp();
                }
                var finalPlayer = player.Capture().State;
                var finalRival = rival.Capture();
                replay.Player.FinalHash = CanonicalStateWriter.Hex(player.ComputeLogicalHash());
                replay.Rival.FinalHash = finalRival.WorldHash;
                Write($"events-{seed}.json", events);
                if (finalRival.World != null)
                {
                    string recordingPath = Path.Combine(output, $"commands-{seed}.json");
                    RivalReplayStore.Write(recordingPath, replay);
                    if (args.Contains("--m5-verify"))
                    {
                        var recorded = RivalReplayStore.Read(recordingPath, out var recordedConfig);
                        RivalReplayStore.Play(recordedConfig, seed, recorded.Player);
                        RivalReplayStore.Play(recordedConfig, seed, recorded.Rival);
                    }
                }
                bool won = rival.Summary.Outcome == Outcome.Won && rival.Summary.Failure == RivalFailure.None;
                int rejected = replay.Rival.Decisions.Count(decision => (decision.Result ?? decision.Admission).Status == ReceiptStatus.Rejected);
                var summary = new { seed, won, rejected, failure = rival.Summary.Failure.ToString(),
                    player = Summarize(finalPlayer), rival = finalRival.World == null ? null : Summarize(finalRival.World),
                    replay.ConfigHash, playerMilliseconds, rivalMilliseconds, elapsedMilliseconds = timer.Elapsed.TotalMilliseconds, checkpoints };
                summaries.Add(summary);
                Write($"seed-{seed}.json", summary);
                bool expectedWin=releaseSeries?RivalSession.NormalSeeds.Contains(seed):difficulty==IndustryDifficulty.Normal;
                passed &= expectedWin ? won : finalRival.World != null&&rival.Summary.Failure==RivalFailure.None;
            }
            Write("result.json", new { passed, count = summaries.Count, difficulty = releaseSeries?"Mixed":difficulty.ToString(),
                platform = Application.platform.ToString(), os = SystemInfo.operatingSystem, build = GetComponent<GameHost>().Content.BuildId, summaries });
            Application.Quit(passed ? 0 : 1);
        }

        private static double Since(ref long previous)
        {
            long now = Stopwatch.GetTimestamp();
            double result = 1000.0 * (now - previous) / Stopwatch.Frequency;
            previous = now;
            return result;
        }

        private static object Summarize(GameState state) => new {
            state.Tick, outcome = state.Outcome.ToString(), profit = state.Cash - state.Advance, state.Delivered,
            residents = TownPopulation.Permanent(state), hash = CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(state)),
            product = state.Industry.Product.ToString(), quantity = state.Industry.DeliveryTarget,
            surveys = state.Industry.Surveys.Count, sales = state.Industry.Sales.Count,
            repairs = EventRules.Records(state.Events).Count(item => item.Repair != null && item.Phase == RegionalEventPhase.Completed)
        };
        private void Write(string path, object value) => File.WriteAllText(Path.Combine(output, path), SystemJson.Write(value));
    }
}
#endif
