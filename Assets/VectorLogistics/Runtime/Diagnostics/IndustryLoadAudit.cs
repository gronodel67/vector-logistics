#if UNITY_EDITOR || VL_INTERNAL_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
using Timer = System.Diagnostics.Stopwatch;

namespace VectorLogistics.Runtime
{
    internal static class IndustryLoadAudit
    {
        public static IEnumerator Run(GameHost host, string output, bool soak, bool quick, bool m4=false, bool withRival=false)
        {
            if (soak && SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                throw new InvalidOperationException("M3 soak requires graphics");
            var watch = Timer.StartNew();
            var driver = new IndustryLoadDriver(m4?IndustryLoadScenario.Create(PresetCatalog.Get(EventRules.LoadPreset)):null);
            var sim = driver.Simulation;
            var config = sim.Config;
            var start = sim.Capture().State;
            RivalSession rival = null;
            if(withRival)
            {
                rival=RivalSession.Start(config,start.Seed);
                while(!rival.Summary.Finished && rival.Summary.Tick<start.Tick)
                {
                    rival.Advance(start.Tick,120,double.PositiveInfinity);
                    yield return null;
                }
                if(rival.Summary.Failure!=RivalFailure.None)throw new InvalidOperationException("M5 rival startup failed");
            }
            double initializeMs = watch.Elapsed.TotalMilliseconds;
            var detector = new FreightDeadlockAudit();
            var profile = new TownCpuProfile();
            sim.Profile = profile;
            var samples = new List<object>();
            var checkpoints = new List<object>();
            var cycles = new Dictionary<string, object>();
            var saves = new SaveStore(Path.Combine(output, "saves"), config);
            var clock = new FixedTickClock();
            bool countPreserved = KeepsLoad(start);
            long transfers = 0;
            long rivalSteps = 0, peakLag = 0;
            double rivalMilliseconds = 0;
            int seconds = soak ? (quick ? 45 : 7200) : 0;
            int saveCycles = quick ? 3 : 20;
            long logicalTicks = quick ? 600 : IndustryLoadScenario.LogicalDuration;
            long end = start.Tick + logicalTicks;
            File.WriteAllText(Path.Combine(output, "config.json"), StrictJson.Pretty(config));
            if (soak)
            {
                host.InstallSimulation(sim);
                host.SetSpeed(1);
                host.Ui.Close();
            }
            RoundTrip("start");
            watch.Restart();
            double last = Time.realtimeSinceStartupAsDouble;
            double saveInterval = seconds / (saveCycles + 1.0);
            double nextSave = saveInterval;
            int pace = 0;
            using (var cargo = new StreamWriter(Path.Combine(output, "load-transfers.csv")))
            {
                cargo.WriteLine("tick,carrier,from,to,lot,parent,production,source,resource,origin,quantity");
                while (sim.Result == Outcome.Running && (soak ? watch.Elapsed.TotalSeconds < seconds : sim.CurrentTick < end))
                {
                    double now = Time.realtimeSinceStartupAsDouble;
                    int allowance = soak ? clock.Advance(Math.Max(0, now - last), () => { }) : 30;
                    last = now;
                    if (soak)
                    {
                        IndustryBenchmark.CenterLoadCamera(host, start, watch.Elapsed.TotalSeconds);
                        if (watch.Elapsed.TotalSeconds >= nextSave && checkpoints.Count <= saveCycles)
                        {
                            RoundTrip("soak");
                            nextSave += saveInterval;
                            last = Time.realtimeSinceStartupAsDouble;
                        }
                    }
                    for (int i = 0; i < allowance && (soak || sim.CurrentTick < end); i++)
                    {
                        var tick = driver.Step();
                        foreach (var item in tick.Events.Where(e => e.Transfer != null))
                        {
                            var t = item.Transfer;
                            transfers++;
                            cargo.WriteLine($"{item.Tick},{item.EntityId},{t.FromInventory},{t.ToInventory},{t.LotId},{t.ParentId},{t.ProductionId},{t.SourceEventId},{t.Resource},{t.Origin},{t.Quantity}");
                        }
                        foreach (var vertices in sim.ObserveFreightDeadlocks(detector))
                        {
                            var key = string.Join("-", vertices);
                            if (!cycles.ContainsKey(key)) cycles.Add(key, new { tick.Tick, vertices });
                        }
                        if (tick.Tick % config.DayTicks != 0) continue;
                        var observed = sim.Capture().State;
                        InvariantChecker.Validate(config, observed, true);
                        countPreserved &= KeepsLoad(observed);
                        samples.Add(new { tick.Tick, state = Counts(observed), transfers,
                            hash = CanonicalStateWriter.Hex(tick.DailyHash) });
                        File.WriteAllText(Path.Combine(output, "progress.json"), SystemJson.Write(new { tick.Tick, transfers, days = samples.Count }));
                        if (!soak && !quick && ++pace == 15) RoundTrip("midpoint");
                    }
                    if (soak && allowance > 0) host.RefreshState();
                    if(rival!=null)
                    {
                        long measuredAt=Timer.GetTimestamp();
                        rivalSteps+=rival.Advance(sim.CurrentTick,soak?4:30,soak?2:double.PositiveInfinity);
                        rivalMilliseconds+=TownCpuProfile.Milliseconds(Timer.GetTimestamp()-measuredAt);
                        peakLag=Math.Max(peakLag,sim.CurrentTick-rival.Summary.Tick);
                        if(rival.Summary.Failure!=RivalFailure.None)throw new InvalidOperationException("M5 rival audit failed at "+rival.Summary.Tick);
                    }
                    yield return null;
                }
            }
            RoundTrip("end");
            var final = sim.Capture().State;
            var produced = final.Industry.Batches.Where(b => b.CompletedTick > start.Tick).Select(b => b.BuildingId).Distinct().Count();
            countPreserved &= KeepsLoad(final);
            bool fullCoverage = produced == IndustryRules.IndustrialLimit && final.Freight.Carriers.All(c => c.Steps > 0) &&
                final.Freight.Carriers.Where(c => c.Class == FreightClass.Train).All(c => c.BridgeCrossings > 0) &&
                final.Industry.Sales.Select(s => s.Resource).Distinct().Count() == 3;
            bool activity = transfers > 0 && final.Industry.Batches.Any(b => b.CompletedTick > start.Tick);
            long measuredPeak=withRival&&Application.platform==RuntimePlatform.WindowsPlayer?host.Memory.PeakPrivateWorkingSet:host.Memory.PeakResident;
            bool memoryBudget = measuredPeak > 0 && measuredPeak <= 2L*1024*1024*1024;
            var rivalFinal=rival?.Capture();
            bool rivalProgress=rivalFinal==null || rivalSteps>0 && rivalFinal.World!=null &&
                (soak || rivalFinal.ConfirmedTick==final.Tick);
            bool passed = cycles.Count == 0 && countPreserved && activity && (quick || fullCoverage) &&
                rivalProgress &&
                (!soak || memoryBudget && checkpoints.Count == saveCycles + 2) &&
                (soak ? sim.Result == Outcome.Running && watch.Elapsed.TotalSeconds >= seconds :
                    sim.CurrentTick == end && samples.Count == logicalTicks/config.DayTicks);
            host.Memory.Export(Path.Combine(output, "memory.csv"));
            if(m4)File.WriteAllText(Path.Combine(output,"events.json"),SystemJson.Write(final.Events));
            File.WriteAllText(Path.Combine(output, "load.json"), SystemJson.Write(new {
                passed, fullCoverage, countPreserved, quick, soak, memoryBudget, withRival, rivalProgress, fixture = config.PresetId,
                build = host.Content.BuildId, start.Seed, start.ConfigHash, startTick = start.Tick, endTick = final.Tick,
                initial = Counts(start), final = Counts(final), observedProductionSites = produced, transfers,
                samples, checkpoints, deadlocks = cycles.Values, initializeMs, seconds = watch.Elapsed.TotalSeconds,
                logicalCpuMs = TownCpuProfile.Milliseconds(profile.Total), profile.Steps, host.Memory.PeakResident,host.Memory.PeakPrivateWorkingSet,
                rival=rivalFinal==null?null:new{tick=rivalFinal.ConfirmedTick,hash=rivalFinal.WorldHash,steps=rivalSteps,peakLag,cpuMs=rivalMilliseconds},
                hash = CanonicalStateWriter.Hex(sim.ComputeLogicalHash()), outcome = final.Outcome.ToString(),
                os = SystemInfo.operatingSystem, gpu = SystemInfo.graphicsDeviceName, graphics = SystemInfo.graphicsDeviceType.ToString(),
                carriers = final.Freight.Carriers.Select(c => new { c.Id, c.Class, c.Steps, c.Deliveries, c.BridgeCrossings, c.Reason, c.BlockingId })
            }));
            Application.Quit(passed ? 0 : 1);

            void RoundTrip(string phase)
            {
                var snapshot = sim.Capture();
                var expected = CanonicalStateWriter.Hex(sim.ComputeLogicalHash());
                string slot = "load-" + checkpoints.Count;
                var timer = Timer.StartNew();
                var rivalSnapshot=rival?.Capture();
                var written = saves.SaveSessionAsync(slot,snapshot,new HostMetadata(),rivalSnapshot).GetAwaiter().GetResult();
                double writeMs = timer.Elapsed.TotalMilliseconds;
                timer.Restart();
                var restored = saves.ValidateLoadAsync(slot, null).GetAwaiter().GetResult();
                double loadMs = timer.Elapsed.TotalMilliseconds;
                if (!written.Success || !restored.Success || expected != CanonicalStateWriter.Hex(restored.Candidate.ComputeLogicalHash()))
                    throw new InvalidDataException("Load checkpoint: " + phase + " " + written.Reason + " " + restored.Reason);
                if(rivalSnapshot!=null && (restored.Rival==null || restored.Rival.Summary.Tick!=rivalSnapshot.ConfirmedTick ||
                    restored.Rival.Capture().WorldHash!=rivalSnapshot.WorldHash))
                    throw new InvalidDataException("M5 rival checkpoint: "+phase);
                checkpoints.Add(new { phase, snapshot.State.Tick, writeMs, loadMs, hash = expected,
                    rivalTick=rivalSnapshot?.ConfirmedTick,rivalHash=rivalSnapshot?.WorldHash,
                    bytes = new FileInfo(Path.Combine(output, "saves", slot + ".vlsave")).Length });
                File.WriteAllText(Path.Combine(output, "checkpoints.json"),SystemJson.Write(checkpoints));
                // The audit retains the same logical state across reload and uses the restored machine for subsequent ticks.
                sim = driver.Simulation = restored.Candidate;
                rival=restored.Rival;
                sim.Profile = profile;
                if (soak && phase != "end")
                {
                    host.InstallSimulation(sim);
                    host.SetSpeed(1);
                }
            }
        }

        private static bool KeepsLoad(GameState state) => state.Workers.Count == 300 && TownPopulation.Total(state) == 1000 &&
            TownPopulation.Permanent(state) == 1000 && state.Freight.Carriers.Count == 70 &&
            state.Buildings.Count(b => b.Stage == Stage.Ready && IndustryRules.IsProduction(b.Kind)) == IndustryRules.IndustrialLimit;

        internal static object Counts(GameState s) => new
        {
            workers = s.Workers.Count, residents = TownPopulation.Total(s), permanent = TownPopulation.Permanent(s),
            industrial = s.Buildings.Count(b => b.Stage == Stage.Ready && IndustryRules.IsProduction(b.Kind)),
            construction = s.Buildings.Count(b => b.Stage < Stage.Ready),
            truck = s.Freight.Carriers.Count(c => c.Class != FreightClass.Train),
            train = s.Freight.Carriers.Count(c => c.Class == FreightClass.Train),
            railBridges = s.Freight.Links.Count(l => l.Bridge && l.Mode == TransportMode.Rail && !l.Closing),
            deliveries = s.Freight.Carriers.Sum(c => c.Deliveries), crossings = s.Freight.Carriers.Sum(c => c.BridgeCrossings),
            batches = s.Industry.Batches.Count(b => b.CompletedTick != 0), sales = s.Industry.Sales.Count,
            labor = s.Town.People.Sum(p => p.ProductiveTicks), food = s.Town.ServiceConsumed[0], householdGoods = s.Town.ServiceConsumed[1]
        };
    }
}
#endif
