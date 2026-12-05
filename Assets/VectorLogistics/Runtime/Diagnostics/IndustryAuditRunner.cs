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
using Timer = System.Diagnostics.Stopwatch;

namespace VectorLogistics.Runtime
{
    internal sealed class IndustryAuditRunner : MonoBehaviour
    {
        private GameHost host;
        private string[] args;

        public static void Attach(GameHost host)
        {
            var arguments=Environment.GetCommandLineArgs();
            if(!arguments.Any(a=>a.StartsWith("--m3-",StringComparison.Ordinal)))return;
            var runner=host.gameObject.AddComponent<IndustryAuditRunner>();
            runner.host=host;
            runner.args=arguments;
            runner.StartCoroutine(runner.Guard(runner.Run()));
        }

        private string Arg(string name,string fallback=null)=>
            args.FirstOrDefault(a=>a.StartsWith(name+"=",StringComparison.Ordinal))?.Substring(name.Length+1)??fallback;

        private IEnumerator Guard(IEnumerator task)
        {
            while(true)
            {
                object result;
                try
                {
                    if(!task.MoveNext())break;
                    result=task.Current;
                }
                catch(Exception exception)
                {
                    Debug.LogException(exception);
                    Application.Quit(1);
                    break;
                }
                yield return result;
            }
        }

        private static string EventCheckpoint(GameState state, HashSet<string> checkedAt)
        {
            foreach(var item in EventRules.Records(state.Events))
            {
                string key=null;
                if(state.Tick+1==item.StartTick)key="before-start";
                else if(state.Tick==item.StartTick)key="start";
                else if(item.EndTick!=0&&state.Tick+1==item.EndTick)key="before-end";
                else if(item.EndTick!=0&&state.Tick==item.EndTick)key="end";
                else if(item.Repair!=null&&item.Repair.PaidTick==state.Tick)key="repair-order";
                else if(item.Repair!=null&&item.Repair.MaterialsTick==state.Tick)key="repair-materials";
                if(key==null)continue;
                string name=item.Kind+"-"+item.Id+"-"+key;
                if(!checkedAt.Contains(name))return name;
            }
            return null;
        }

        private IEnumerator Run()
        {
            host.HarnessMode=true;
            bool m4=args.Contains("--m4");
            string requestedPreset=Arg("--m3-preset");
            string output=Path.GetFullPath(Arg("--m3-output",Path.Combine("out",m4?"M4":"M3","evidence",DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ"))));
            Directory.CreateDirectory(output);
            if(args.Contains("--m3-benchmark"))
            {
                int benchmarkSpeed=int.Parse(Arg("--m3-speed","1"),CultureInfo.InvariantCulture);
                if(benchmarkSpeed!=1&&benchmarkSpeed!=2&&benchmarkSpeed!=4)throw new ArgumentException("M3 benchmark speed must be 1, 2, or 4");
                var audit=IndustryBenchmark.Run(host,output,args.Contains("--m3-medium"),args.Contains("--m3-quick"),args.Contains("--m3-load"),args.Contains("--m3-profile"),benchmarkSpeed,m4,args.Contains("--m4-neutral"),args.Contains("--m5-paired"),args.Contains("--m6-active-strategy"));
                while(audit.MoveNext())yield return audit.Current;
                yield break;
            }
            if(args.Contains("--m3-visual"))
            {
                var audit=IndustryVisualAudit.Run(host,output,m4,args.Contains("--m5-visual"),args.Contains("--m6-visual"));
                while(audit.MoveNext())yield return audit.Current;
                yield break;
            }
            if (m4 && args.Contains("--m3-input"))
            {
                var simulation = IndustryLoadScenario.Create(PresetCatalog.Get(EventRules.LoadPreset));
                var audit = TownAuditRunner.InputAudit(host, output, simulation, args.Contains("--m3-medium"));
                while (audit.MoveNext()) yield return audit.Current;
                yield break;
            }
            if(args.Contains("--m3-clearance"))
            {
                var detector=host.gameObject.AddComponent<TownClearanceAudit>();
                IEnumerator audit;
                if(args.Contains("--m3-load"))
                {
                    var events=m4?PresetCatalog.Get(EventRules.LoadPreset):null;
                    var driver=new IndustryLoadDriver(events==null?null:IndustryLoadScenario.Create(events));
                    if(m4)
                    {
                        var until=EventRules.FirstFireCheck(events,IndustryRules.LoadSeed)+events.Events.FireWarning-120;
                        while(driver.Simulation.CurrentTick<until)
                        {
                            for(int i=0;i<30&&driver.Simulation.CurrentTick<until;i++)driver.Step();
                            yield return null;
                        }
                    }
                    audit=detector.RunIndustryLoad(host,output,driver);
                }
                else
                {
                    var events=m4?EventRules.Config(IndustryDifficulty.Easy):null;
                    var demoForClearance=new IndustryDemo(IndustryDifficulty.Easy,6,args.Contains("--m3-mixed"),events);
                    long until=m4?EventRules.FirstFireCheck(events,6)+events.Events.FireWarning-120:6500;
                    while(demoForClearance.Simulation.CurrentTick<until)demoForClearance.Step();
                    audit=detector.RunIndustry(host,output,demoForClearance);
                }
                while(audit.MoveNext())yield return audit.Current;
                yield break;
            }
            if(args.Contains("--m3-load")||args.Contains("--m3-soak"))
            {
                var audit=IndustryLoadAudit.Run(host,output,args.Contains("--m3-soak"),args.Contains("--m3-quick"),m4,args.Contains("--m5-paired"));
                while(audit.MoveNext())yield return audit.Current;
                yield break;
            }
            if(args.Contains("--m3-map"))
            {
                var samples=new List<object>();
                int passed=0;
                foreach(var preset in Enum.GetValues(typeof(IndustryDifficulty)).Cast<IndustryDifficulty>().Select(d=>m4?EventRules.Config(d):IndustryRules.Config(d)))
                {
                    foreach(uint seed in IndustryMapQualification.Seeds)
                    {
                        var result=IndustryMapQualification.Check(preset,seed);
                        if(result.Passed)passed++;
                        samples.Add(result.Evidence);
                        if(samples.Count%5==0)yield return null;
                    }
                }
                Write("map.json",new{passed=passed==300,checkedCases=samples.Count,passedCases=passed,samples});
                Application.Quit(passed==300?0:1);
                yield break;
            }
            if(args.Contains("--m3-io"))
            {
                string snapshot = m4 ? Arg("--m4-snapshot") : null;
                bool passed = snapshot == null ? IndustrySaveAudit.Run(output,Arg("--m3-compatibility"),m4)
                    : IndustrySaveAudit.RunLargeSnapshot(output, snapshot);
                Application.Quit(passed?0:1);
                yield break;
            }

            string playback=Arg("--m3-playback");
            IndustryDemo demo=null;
            ReplayDto replay;
            GameConfig config;
            Simulation sim;
            if(playback==null)
            {
                var difficulty=(IndustryDifficulty)Enum.Parse(typeof(IndustryDifficulty),Arg("--m3-difficulty","Normal"),true);
                uint seed=uint.Parse(Arg("--m3-seed","20261101"),CultureInfo.InvariantCulture);
                var events=m4?(requestedPreset==null?EventRules.Config(difficulty):PresetCatalog.Get(requestedPreset)):null;
                if(events!=null)difficulty=events.Industry.Difficulty;
                demo=new IndustryDemo(difficulty,seed,args.Contains("--m3-mixed"),events,args.Contains("--m4-strike"));
                replay=demo.Recording;
                sim=demo.Simulation;
                config=sim.Config;
            }
            else
            {
                config=PresetCatalog.Get(requestedPreset??(m4?EventRules.DefaultPreset:IndustryRules.DefaultPreset));
                replay=ReplayStore.Read(File.ReadAllBytes(playback),config);
                sim=new Simulation(config,replay.Seed);
            }

            bool fast=args.Contains("--m3-fast"), files=args.Contains("--m3-checkpoints"), variant=args.Contains("--m3-clock-variant");
            int speed=int.Parse(Arg("--m3-speed","1"),CultureInfo.InvariantCulture);
            var clock=new FixedTickClock();
            clock.SetSpeed(speed);
            var timer=Timer.StartNew();
            double last=Time.realtimeSinceStartupAsDouble;
            long horizon=long.Parse(Arg("--m3-until",(playback==null?config.DeadlineTicks:replay.FinalTick).ToString(CultureInfo.InvariantCulture)),CultureInfo.InvariantCulture);
            var commands=playback==null?null:replay.Commands.ToLookup(c=>c.TargetTick);
            var expected=playback==null?null:replay.Hashes.ToDictionary(h=>h.Tick,h=>h.Hash);
            var hashes=new List<HashSample>();
            var economy=new List<object>();
            var checkpoints=new List<object>();
            var checkedAt=new HashSet<string>();
            var pauses=new List<long>();
            var regionalTimeline=new List<object>();
            long surveyFinish=0;
            var profile=new TownCpuProfile();sim.Profile=profile;
            if(!fast)
            {
                host.InstallSimulation(sim);
                host.Clock.SetSpeed(speed);
            }

            using(var transfers=new StreamWriter(Path.Combine(output,"transfers.csv")))
            {
                transfers.WriteLine("tick,carrier,from,to,lot,parent,batch,source,resource,origin,quantity");
                while(sim.CurrentTick<horizon && sim.Result==Outcome.Running)
                {
                    int frameSteps=0;
                    double now=Time.realtimeSinceStartupAsDouble;
                    if(variant)
                    {
                        long period=sim.CurrentTick/600;
                        int nextSpeed=period%3==0?1:period%3==1?2:4;
                        if(period<3 && pauses.Count<=period)
                        {
                            var before=sim.ComputeLogicalHash();
                            clock.SetSpeed(0);
                            if(clock.Advance(.65,()=>sim.Step())!=0 || !before.SequenceEqual(sim.ComputeLogicalHash()))
                                throw new InvalidOperationException("Clock changed paused simulation");
                            pauses.Add(sim.CurrentTick);
                        }
                        clock.SetSpeed(nextSpeed);
                        if(!fast)host.Clock.SetSpeed(nextSpeed);
                    }
                    int allowance=fast&&!variant?80:clock.Advance(fast?.43:Math.Max(0,now-last),()=>{});
                    last=now;
                    for(int i=0;i<allowance&&sim.CurrentTick<horizon&&sim.Result==Outcome.Running;i++)
                    {
                        if(commands!=null)
                            foreach(var command in commands[sim.CurrentTick+1].OrderBy(c=>c.Sequence))
                                if(sim.Enqueue(command).Status!=ReceiptStatus.Queued)throw new InvalidDataException("Replay enqueue "+command.Sequence);
                        var result=demo==null?sim.Step():demo.Step();
                        foreach(var receipt in result.Commands)
                            if(receipt.Status!=ReceiptStatus.Accepted)throw new InvalidDataException("Replay command "+receipt.Sequence+": "+receipt.Reason);
                        foreach(var item in result.Events.Where(e=>e.Code.StartsWith("Regional",StringComparison.Ordinal)||
                            e.Code.StartsWith("Repair",StringComparison.Ordinal)||e.Code=="FireContained"||e.Code=="StrikeRisk"))
                            regionalTimeline.Add(new{item.Tick,item.Code,item.EntityId});
                        foreach(var item in result.Events.Where(e=>e.Transfer!=null))
                        {
                            var t=item.Transfer;
                            transfers.WriteLine($"{item.Tick},{item.EntityId},{t.FromInventory},{t.ToInventory},{t.LotId},{t.ParentId},{t.ProductionId},{t.SourceEventId},{t.Resource},{t.Origin},{t.Quantity}");
                        }
                        if(!fast)host.Observe(result);
                        if(result.DailyHash!=null)
                        {
                            var hash=CanonicalStateWriter.Hex(result.DailyHash);
                            if(expected!=null && (!expected.TryGetValue(result.Tick,out var original) || original!=hash))
                                throw new InvalidDataException("Replay hash mismatch at "+result.Tick);
                            hashes.Add(new HashSample{Tick=result.Tick,Hash=hash});
                            var sample=sim.Capture().State;
                            economy.Add(new{sample.Tick,sample.Cash,profit=sample.Cash-sample.Advance,volume=sample.Delivered,
                                residents=TownPopulation.Permanent(sample),sample.NegativeTicks,outcome=sample.Outcome.ToString()});
                        }
                        if(files&&(result.Commands.Count>0||result.Events.Count>0||result.Tick%30==0||result.Tick+1==surveyFinish||m4&&result.Tick%300==299))
                        {
                            var state=sim.Capture().State;
                            surveyFinish=state.Industry.Surveys.FirstOrDefault(o=>!o.Completed)?.FinishTick??0;
                            string marker=m4?EventCheckpoint(state,checkedAt):null;
                            if(marker==null)
                            {
                                if(!checkedAt.Contains("survey-before") && state.Industry.Surveys.Any(o=>!o.Completed&&o.FinishTick==state.Tick+1))marker="survey-before";
                                else if(!checkedAt.Contains("survey-after") && result.Events.Any(e=>e.Code=="SurveyComplete"))marker="survey-after";
                                else if(!checkedAt.Contains("sale") && state.Industry.Sales.Count>0)marker="sale";
                                else if(!checkedAt.Contains("transfer") && result.Events.Any(e=>e.Transfer!=null))marker="transfer";
                                else if(!checkedAt.Contains("wip") && state.Industry.Batches.Any(b=>b.WipInventoryId!=0&&b.CompletedTick==0))marker="wip";
                                else if(!checkedAt.Contains("production") && state.Industry.Batches.Any(b=>b.WipInventoryId!=0&&b.CompletedTick>0))marker="production";
                                else if(!checkedAt.Contains("daily") && state.Tick%600==0)marker="daily";
                            }
                            if(marker!=null)
                            {
                                checkedAt.Add(marker);
                                var store=new SaveStore(Path.Combine(output,"checkpoints"),config);
                                var watch=Timer.StartNew();
                                var saved=store.SaveAsync(marker,new LogicalSnapshot{State=state}).GetAwaiter().GetResult();
                                var loaded=store.ValidateLoadAsync(marker,config).GetAwaiter().GetResult();
                                string hash=CanonicalStateWriter.Hex(sim.ComputeLogicalHash());
                                if(!saved.Success||!loaded.Success||hash!=CanonicalStateWriter.Hex(loaded.Candidate.ComputeLogicalHash()))
                                    throw new InvalidDataException("Checkpoint "+marker+" "+saved.Reason+" "+loaded.Reason);
                                checkpoints.Add(new{marker,state.Tick,hash,elapsedMs=watch.Elapsed.TotalMilliseconds});
                                sim=loaded.Candidate;sim.Profile=profile;
                                if(demo!=null)demo.Simulation=sim;
                                if(!fast)host.InstallSimulation(sim);
                                last=Time.realtimeSinceStartupAsDouble;
                            }
                        }
                        frameSteps++;
                    }
                    if(!fast&&frameSteps>0)host.RefreshState();
                    yield return null;
                }
            }
            var final=sim.Capture().State;
            InvariantChecker.Validate(config,final,true);
            ReplayStore.Write(Path.Combine(output,"commands.json"),replay);
            Write("batches.json",final.Industry.Batches);
            Write("market.json",final.Industry.Sales);
            if(m4)Write("events.json",new{timeline=regionalTimeline,state=final.Events});
            bool verified=playback!=null?final.Tick==replay.FinalTick&&hashes.Count==replay.Hashes.Count : final.Outcome==Outcome.Won;
            if(args.Contains("--m4-strike"))
                verified&=final.Events.Strikes.Any(e=>e.Phase==RegionalEventPhase.Completed&&e.Conclusion==EventConclusion.Recovered);
            Write("result.json",new {
                passed=verified,replay.Scenario,final.PresetId,final.Seed,product=final.Industry.Product,deliveryTarget=final.Industry.DeliveryTarget,
                final.Delivered,population=TownPopulation.Permanent(final),prosperity=final.Cash-final.Advance,final.Cash,
                final.ConfigHash,tick=final.Tick,outcome=final.Outcome.ToString(),final.GeneratorVersion,final.RulesVersion,
                hash=CanonicalStateWriter.Hex(sim.ComputeLogicalHash()),hashes,economy,checkpoints,pauses,fast,speed,variant,
                seconds=timer.Elapsed.TotalSeconds,logicMs=TownCpuProfile.Milliseconds(profile.Total),profile.Steps,
                workers=final.Workers.Count,carriers=final.Freight.Carriers.Count,batches=final.Industry.Batches.Count,sales=final.Industry.Sales.Count,
                transport=final.Freight.Carriers.Select(c=>new{c.Id,c.Class,c.Steps,c.Deliveries,c.BridgeCrossings})
            });
            Application.Quit(verified?0:1);

            void Write(string name,object data)=>File.WriteAllText(Path.Combine(output,name),SystemJson.Write(data));
        }
    }
}
#endif
