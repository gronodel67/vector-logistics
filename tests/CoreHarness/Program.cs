using System;
using System.Linq;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
using System.IO;

static class Program
{
    static ulong sequence;
    static void Command(Simulation sim,GameCommand c) {c.Sequence=++sequence;c.TargetTick=sim.CurrentTick+1;var receipt=sim.Enqueue(c);if(receipt.Status==ReceiptStatus.Rejected)throw new Exception(receipt.Reason.ToString());}
    static void Main(string[] args)
    {
        if(args.Contains("town-soak-transition"))
        {
            var driver=new TownSoakDriver();string folder="out/M2/evidence/core-soak-transition-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ");Directory.CreateDirectory(folder);
            using(var events=new StreamWriter(Path.Combine(folder,"events.csv")))
            {
                events.WriteLine("tick,eventId,entity,reason");
                while(driver.Simulation.CurrentTick<42061)
                {
                    var tick=driver.Step();foreach(var e in tick.Events)events.WriteLine($"{e.Tick},{e.Id},{e.EntityId},{e.Code}");
                    if(tick.Tick%600==0){var s=driver.Simulation.Capture().State;Console.WriteLine($"M2 soak tick={s.Tick} workers={s.Workers.Count} residents={TownPopulation.Total(s)} departed={driver.Departed} arrived={driver.Arrived} settled={driver.Settled}");}
                }
            }
            var end=driver.Simulation.Capture().State;InvariantChecker.Validate(driver.Simulation.Config,end,true);
            bool passed=driver.Complete&&end.Workers.Count==300&&TownPopulation.Total(end)==1000;
            File.WriteAllText(Path.Combine(folder,"result.json"),SystemJson.Write(new{passed,scope="Accelerated social-transition logic; not two-hour Player or FPS qualification",tick=end.Tick,driver.Departed,driver.Arrived,driver.Settled,workers=end.Workers.Count,residents=TownPopulation.Total(end),hash=CanonicalStateWriter.Hex(driver.Simulation.ComputeLogicalHash())}));
            if(!passed)Environment.Exit(1);return;
        }
        if(args.Contains("town-crisis"))
        {
            var driver=new TownCrisis();string folder="out/M2/evidence/core-crisis-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ");Directory.CreateDirectory(folder);
            while(driver.Simulation.CurrentTick<TownCrisis.Horizon)
            {
                var tick=driver.Step();if(tick.Tick%600!=0)continue;var state=driver.Simulation.Capture().State;
                Console.WriteLine("M2 crisis tick="+tick.Tick+" workers="+state.Workers.Count+" employed="+state.Workers.Count(w=>w.Employed)+" N="+TownPopulation.Total(state)+" mood="+state.Workers.Select(w=>w.Mood).DefaultIfEmpty().Min()+" departed="+state.Town.Departed.Count);
                if(tick.Tick>=24000)File.WriteAllText(Path.Combine(folder,"state-"+tick.Tick+".json"),StrictJson.Pretty(state));
            }
            ReplayStore.Write(Path.Combine(folder,"commands.json"),driver.Recording);return;
        }
        if(args.Contains("town-load"))
        {
            var driver=new TownLoadDriver();var profile=new TownCpuProfile();driver.Simulation.Profile=profile;var timer=System.Diagnostics.Stopwatch.StartNew();string folder="out/M2/evidence/core-load-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ");Directory.CreateDirectory(folder);var days=new System.Collections.Generic.List<object>();
            long loadEnd=args.FirstOrDefault(a=>a.StartsWith("until=")) is string loadUntil?long.Parse(loadUntil.Substring(6)):18310;
            while(driver.Simulation.CurrentTick<loadEnd)
            {
                var tick=driver.Step();if(tick.Tick%600!=0)continue;var state=driver.Simulation.Capture().State;
                Console.WriteLine("M2 load tick="+state.Tick+" workers="+state.Workers.Count+" residents="+TownPopulation.Total(state)+" food="+state.Town.ServiceConsumed[0]+" goods="+state.Town.ServiceConsumed[1]+" departed="+state.Town.Departed.Count);
                days.Add(new{tick=state.Tick,workers=state.Workers.Count,residents=TownPopulation.Total(state),food=state.Town.ServiceConsumed[0],goods=state.Town.ServiceConsumed[1],departed=state.Town.Departed.Count,hash=CanonicalStateWriter.Hex(driver.Simulation.ComputeLogicalHash())});
                InvariantChecker.Validate(driver.Simulation.Config,state,true);File.WriteAllText(Path.Combine(folder,"load.json"),SystemJson.Write(new{passed=false,progressTick=state.Tick,days}));
                if(state.Tick%3000==0)File.WriteAllText(Path.Combine(folder,"state-"+state.Tick+".json"),StrictJson.Pretty(state));
            }
            var end=driver.Simulation.Capture().State;
            File.WriteAllText(Path.Combine(folder,"load.json"),SystemJson.Write(new{passed=end.Tick==18310,finalTick=end.Tick,workers=end.Workers.Count,residents=TownPopulation.Total(end),seconds=timer.Elapsed.TotalSeconds,logicMs=TownCpuProfile.Milliseconds(profile.Total),steps=profile.Steps,assignmentMs=TownCpuProfile.Milliseconds(profile.Assignment),pathMs=TownCpuProfile.Milliseconds(profile.Paths),invariantsMs=TownCpuProfile.Milliseconds(profile.Invariants),serviceMs=TownCpuProfile.Milliseconds(profile.Services),days}));
            return;
        }
        if(args.Contains("town"))
        {
            var d=new TownDemo();string root="out/M2/evidence/core-town-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ");Directory.CreateDirectory(root);
            while(d.Simulation.Result==Outcome.Running)
            {
                var tick=d.Step();
                if(tick.Tick%600==0){var state=d.Simulation.Capture().State;Console.WriteLine("tick="+state.Tick+" roads="+state.Roads.Count+" workers="+state.Workers.Count(w=>w.Employed)+" N="+TownPopulation.Permanent(state)+" V="+state.Delivered+" mood="+state.Workers.Where(w=>w.Employed).Select(w=>w.Mood).DefaultIfEmpty().Min()+" buildings="+string.Join(",",state.Buildings.Where(b=>b.Kind!=BuildingKind.Camp&&b.Kind!=BuildingKind.Gate).Select(b=>b.Kind+":"+b.Stage+":"+b.Work))+" tasks="+string.Join(",",state.Workers.GroupBy(w=>w.Task).Select(g=>g.Key+":"+g.Count())));File.WriteAllText(Path.Combine(root,"day-"+state.Tick+".json"),StrictJson.Pretty(state));}
                if(tick.Tick>1000&&tick.Tick%600==0&&!d.Simulation.Capture().State.Workers.Any(w=>w.Employed))break;
            }
            ReplayStore.Write(Path.Combine(root,"commands.json"),d.Recording);var townFinal=d.Simulation.Capture().State;
            File.WriteAllText(Path.Combine(root,"result.json"),SystemJson.Write(new{passed=townFinal.Outcome==Outcome.Won,tick=townFinal.Tick,townFinal.Outcome,population=TownPopulation.Permanent(townFinal),townFinal.Delivered,townFinal.Cash,hash=CanonicalStateWriter.Hex(d.Simulation.ComputeLogicalHash())}));
            Console.WriteLine(root);if(townFinal.Outcome!=Outcome.Won)Environment.Exit(1);return;
        }
        if(args.Contains("headway"))
        {
            var d=new ScenarioDriver(PresetCatalog.Get("m0-endurance-v2"),20261101,"endurance");var field=typeof(Simulation).GetField("s",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);long pairs=0,min=long.MaxValue;
            while(d.Simulation.CurrentTick<18000)
            {
                d.Step();var state=(GameState)field.GetValue(d.Simulation);var trucks=state.Vehicles.Where(v=>v.Kind==VehicleKind.Truck&&v.Assigned&&v.ParkedAt==0&&v.Motion.Path.Count>0).ToArray();
                for(int i=0;i<trucks.Length;i++)for(int j=i+1;j<trucks.Length;j++)
                {
                    var a=trucks[i].Motion;var b=trucks[j].Motion;int dx=a.Path[0].X-a.Cell.X,dy=a.Path[0].Y-a.Cell.Y;if(dx!=b.Path[0].X-b.Cell.X||dy!=b.Path[0].Y-b.Cell.Y)continue;
                    long ax=a.Cell.X*4000L+a.Progress*dx,ay=a.Cell.Y*4000L+a.Progress*dy,bx=b.Cell.X*4000L+b.Progress*dx,by=b.Cell.Y*4000L+b.Progress*dy;
                    if((dx!=0&&ay!=by)||(dy!=0&&ax!=bx))continue;long distance=Math.Abs(ax-bx)+Math.Abs(ay-by);min=Math.Min(min,distance);pairs++;if(distance<4000)throw new Exception("Following distance "+distance+" tick "+state.Tick+" A="+SystemJson.Write(trucks[i])+" B="+SystemJson.Write(trucks[j]));
                }
            }
            var s=d.Simulation.Capture().State;Directory.CreateDirectory("out/M0/evidence/build6-headway");File.WriteAllText("out/M0/evidence/build6-headway/headway.json",SystemJson.Write(new{passed=true,ticks=18000,checkedCollinearSameHeadingPairs=pairs,minimumCenterDistanceMillimeters=min,requiredMillimeters=4000,vehicles=s.Vehicles,route=s.Route,delivered=s.Delivered,workers=s.Workers.Count(x=>x.Employed),trucks=s.Vehicles.Count(x=>x.Kind==VehicleKind.Truck),hash=CanonicalStateWriter.Hex(d.Simulation.ComputeLogicalHash()),scope="logical center distance on same-heading cardinal lanes; rendered widths/parking offsets reviewed separately"}));Console.WriteLine("Headway pairs "+pairs+" min "+min+" delivered "+s.Delivered);return;
        }
        if(args.Contains("clock-parity"))
        {
            string root=Path.GetFullPath("out/M0/evidence/build6-clock-driven-parity");Directory.CreateDirectory(root);
            var runs=new System.Collections.Generic.List<object>();int comparisons=0;
            foreach(uint seed in ScenarioCommands.Seeds)
            {
                var cfg=PresetCatalog.Get("m0-endurance-v2");var native=ReplayStore.Read(File.ReadAllBytes("out/M0/evidence/build6-windows-parity/parity-"+seed+"-0.json"),cfg);
                var expected=native.Hashes.ToDictionary(x=>x.Tick,x=>x.Hash);var driver=new ScenarioDriver(cfg,seed,"parity");var clock=new FixedTickClock();int frame=0;bool restored=false;double maxBacklog=0;
                var samples=new System.Collections.Generic.List<object>();
                while(driver.Simulation.CurrentTick<18000)
                {
                    int phase=(int)(driver.Simulation.CurrentTick/1000);int fps=new[]{15,30,60,144}[phase%4];int speed=new[]{1,2,4}[phase%3];clock.SetSpeed(speed);
                    clock.Advance(1.0/fps,()=>{
                        if(driver.Simulation.CurrentTick>=18000)return;var tick=driver.Step();
                        if(tick.Tick==7777){var dto=new SnapshotDto{Config=cfg,State=driver.Simulation.Capture().State,LogicalHash=CanonicalStateWriter.Hex(driver.Simulation.ComputeLogicalHash())};var parsed=SaveValidator.Validate(SaveValidator.Envelope(dto),cfg);driver.Simulation=Simulation.Restore(cfg,new LogicalSnapshot{State=parsed.State});restored=true;}
                        if(tick.Tick%600==0){string actual=CanonicalStateWriter.Hex(driver.Simulation.ComputeLogicalHash());if(actual!=expected[tick.Tick])throw new Exception("Clock parity mismatch seed="+seed+" tick="+tick.Tick+" expected="+expected[tick.Tick]+" actual="+actual);comparisons++;samples.Add(new{tick=tick.Tick,hash=actual});}
                    });frame++;maxBacklog=Math.Max(maxBacklog,clock.BacklogSeconds);
                }
                runs.Add(new{seed,frames=frame,ticks=driver.Simulation.CurrentTick,restored,maxBacklog,hashes=samples});Console.WriteLine("Clock-driven seed "+seed+" passed");
            }
            File.WriteAllText(Path.Combine(root,"clock-parity.json"),SystemJson.Write(new{passed=true,comparisons,runner="auxiliary .NET 8; actual FixedTickClock and pure game sources; virtual frame durations, not physical rendering",protocol="15/30/60/144 virtual FPS; x1/x2/x4 by completed tick; envelope restore 7777; daily comparison to actual native Windows baseline also matched to Linux",runs}));return;
        }
        if(args.Contains("export"))
        {
            string folder="Assets/VectorLogistics/Content/Replays";Directory.CreateDirectory(folder);
            foreach(string scenario in new[]{"win","deadline","insolvency","endurance"}){var d=new ScenarioDriver(PresetCatalog.Get(scenario=="endurance"?"m0-endurance-v2":"m0-test-v2"),20261101,scenario);while(d.Simulation.Result==Outcome.Running && d.Simulation.CurrentTick<18000)d.Step();ReplayStore.Write(Path.Combine(folder,"m0-"+scenario+"-v1.json"),d.Recording);Console.WriteLine(scenario+" "+d.Simulation.CurrentTick+" "+CanonicalStateWriter.Hex(d.Simulation.ComputeLogicalHash()));}
            File.WriteAllText(Path.Combine(folder,"m0-parity-manifest-v1.json"),SystemJson.Write(new{schemaVersion=1,presetId="m0-endurance-v2",seeds=ScenarioCommands.Seeds,ticks=18000,dailyInterval=600,protocol="Standalone baseline and FPS/speed/save variant; compare actual reports"}));return;
        }
        if(args.Length>1 && args[0].StartsWith("fault-",StringComparison.Ordinal))
        {
            string root=Path.GetFullPath(args[1]);Directory.CreateDirectory(root);var candidate=VectorLogistics.Tests.TestSessions.Arrived();var storage=new SaveStore(root,candidate.Config);
            if(args[0]=="fault-prepare"){if(!storage.SaveAsync("slot",candidate.Capture()).Result.Success || !storage.SaveAsync("slot",candidate.Capture()).Result.Success)throw new Exception("Prepare failed");File.WriteAllText(Path.Combine(root,"old-hash.txt"),CanonicalStateWriter.Hex(candidate.ComputeLogicalHash()));return;}
            if(args[0]=="fault-child"){candidate.Step();storage.SaveAsync("slot",candidate.Capture(),new HostMetadata(),point=>{if(point==20){File.WriteAllText(Path.Combine(root,"pre-replace.ready"),"ready");System.Threading.Thread.Sleep(System.Threading.Timeout.Infinite);}}).GetAwaiter().GetResult();throw new Exception("Child was not terminated");}
            if(args[0]=="fault-verify"){var loaded=storage.ValidateLoadAsync("slot",candidate.Config).Result;var backup=storage.ValidateLoadAsync("slot",candidate.Config,true).Result;bool passed=loaded.Success && backup.Success && CanonicalStateWriter.Hex(loaded.Candidate.ComputeLogicalHash())==File.ReadAllText(Path.Combine(root,"old-hash.txt"));File.WriteAllText(Path.Combine(root,"process-termination.json"),SystemJson.Write(new{caseId=20,passed,method="separate writer process killed while pre-replace hook is blocked",targetValid=loaded.Success,backupValid=backup.Success,liveHash=loaded.Success?CanonicalStateWriter.Hex(loaded.Candidate.ComputeLogicalHash()):""}));if(!passed)Environment.Exit(1);return;}
        }
        var config=args.Contains("endurance")?GameConfig.Endurance():new GameConfig();
        if(args.Contains("v2")){config.WorkerSpeed=400;config.PresetId=args.Contains("endurance")?"m0-endurance-v2":"m0-test-v2";}
        var sim=new Simulation(config,20261101);
        if(args.Contains("json")){var bytes=StrictJson.Encode(config);Console.WriteLine(System.Text.Encoding.UTF8.GetString(bytes));var restored=StrictJson.Decode<GameConfig>(bytes);Console.WriteLine(CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(config)));Console.WriteLine(CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(restored)));Console.WriteLine(StrictJson.Pretty(restored));return;}
        if(args.Contains("suite")){RunSuite(args.FirstOrDefault(x=>x.StartsWith("filter="))?.Substring(7),args.FirstOrDefault(x=>x.StartsWith("method="))?.Substring(7));return;}
        if(args.Contains("driver"))
        {
            string scenario=args.Contains("endurance")?"endurance":args.Contains("insolvency")?"insolvency":args.Contains("deadline")?"deadline":"win";
            var driver=new ScenarioDriver(config,20261101,scenario);foreach(var arg in args.Where(x=>x.StartsWith("delay=")))driver.StartDelayTicks=long.Parse(arg.Substring(6));
            var folder=Path.GetFullPath("out/M0/evidence/"+(args.Any(x=>x.StartsWith("delay="))?"core-boundary":"core-build3"));Directory.CreateDirectory(folder);
            var store=new SaveStore(Path.Combine(folder,"Saves"),config);
            while(driver.Simulation.Result==Outcome.Running && driver.Simulation.CurrentTick<18000)
            {
                var result=driver.Step();
                if(result.Tick%600==0)
                {
                    var state=driver.Simulation.Capture().State;InvariantChecker.Validate(config,state,true);
                    Console.WriteLine($"{result.Tick}: {state.Outcome}, C={state.Cash/100}, V={state.Delivered}, people={state.Workers.Count(x=>x.Employed)}, nominal={driver.NominalStartTick}, trucks={string.Join(",",state.Vehicles.Where(x=>x.Kind==VehicleKind.Truck).GroupBy(x=>x.Status).Select(x=>x.Key+":"+x.Count()))}");
                }
                if(result.Tick%777==0)
                {
                    var saved=store.SaveAsync("roundtrip",driver.Simulation.Capture()).GetAwaiter().GetResult();if(!saved.Success)throw new Exception("Save "+saved.Reason);
                    var loaded=store.ValidateLoadAsync("roundtrip",config).GetAwaiter().GetResult();if(!loaded.Success)throw new Exception("Load "+loaded.Reason);
                    if(!driver.Simulation.ComputeLogicalHash().SequenceEqual(loaded.Candidate.ComputeLogicalHash()))throw new Exception("Roundtrip mismatch");driver.Simulation=loaded.Candidate;
                }
            }
            var stateFinal=driver.Simulation.Capture().State;
            ReplayStore.Write(Path.Combine(folder,scenario+".json"),driver.Recording);
            File.WriteAllText(Path.Combine(folder,scenario+"-result.json"),StrictJson.Pretty(stateFinal));
            Console.WriteLine($"{stateFinal.Outcome} at {stateFinal.Tick}, V={stateFinal.Delivered}, C={stateFinal.Cash}");return;
        }
        while(sim.CurrentTick<130)sim.Step();
        if(args.Contains("deadline")){while(sim.Result==Outcome.Running)sim.Step();Console.WriteLine($"Deadline: {sim.Result}, tick {sim.CurrentTick}");return;}
        Command(sim,new GameCommand {Kind=CommandKind.OrderGoods,Goods={new GoodsLine{Resource=Resource.Boards,Quantity=40},new GoodsLine{Resource=Resource.Steel,Quantity=24},new GoodsLine{Resource=Resource.Coal,Quantity=40}}});
        foreach(var item in new[]{(BuildingKind.Warehouse,10,17),(BuildingKind.Bunkhouse,10,21),(BuildingKind.Mine,24,17),(BuildingKind.Steelworks,18,17)})Command(sim,new GameCommand {Kind=CommandKind.PlaceBuilding,Building=item.Item1,Origin=new CellPos(item.Item2,item.Item3),Access=new CellPos(item.Item2,item.Item3-1)});
        Command(sim,new GameCommand {Kind=CommandKind.PlaceRoadPolyline,Cells=Enumerable.Range(0,25).Select(x=>new CellPos(x,16)).ToList()});
        bool routed=false;
        while(sim.Result==Outcome.Running && sim.CurrentTick<18000)
        {
            var tick=sim.Step();foreach(var receipt in tick.Commands)if(receipt.Status==ReceiptStatus.Rejected)throw new Exception("Command rejected "+receipt.Reason);
            if(tick.Events.Any(x=>x.Code=="BuildComplete"))Console.WriteLine($"Build at {tick.Tick}: {string.Join(",",tick.Events.Where(x=>x.Code=="BuildComplete").Select(x=>x.EntityId))}");
            if(tick.Tick%600==0){var state=sim.Capture().State;Console.WriteLine($"{tick.Tick}: C={state.Cash/100} V={state.Delivered} sites={state.Buildings.Count(x=>x.Stage<Stage.Ready)} workers={string.Join(",",state.Workers.GroupBy(x=>x.Task).Select(x=>x.Key+":"+x.Count()))}");InvariantChecker.Validate(config,state,true);}
            if(!routed && tick.Tick%10==0)
            {
                var state=sim.Capture().State;
                if(state.Buildings.Any(x=>x.Stage<Stage.Ready)||state.Roads.Count<24)continue;
                long B(BuildingKind kind)=>state.Buildings.Single(x=>x.Kind==kind).Id;
                RouteOperation O(OperationKind kind,Resource resource,int quantity,bool own=false,int timeout=250)=>new RouteOperation{Kind=kind,Resource=resource,Quantity=quantity,OwnOnly=own,Timeout=timeout};
                var route=new Route {Name="Р РЋРЎвЂљР В°Р В»РЎРЉР Р…Р В°РЎРЏ РЎвЂ Р ВµР С—РЎРЉ"};
                void S(BuildingKind kind,params RouteOperation[] ops){route.Stops.Add(new RouteStop{BuildingId=B(kind),Operations=ops.ToList()});}
                S(BuildingKind.Gate,O(OperationKind.Load,Resource.Coal,5,false,50));S(BuildingKind.Steelworks,O(OperationKind.Unload,Resource.Coal,10));S(BuildingKind.Mine,O(OperationKind.Load,Resource.IronOre,10));S(BuildingKind.Steelworks,O(OperationKind.Unload,Resource.IronOre,10),O(OperationKind.Load,Resource.Steel,5,true));S(BuildingKind.Warehouse,O(OperationKind.Unload,Resource.Steel,10,true));S(BuildingKind.Warehouse,O(OperationKind.Load,Resource.Steel,5,true,50));S(BuildingKind.Gate,O(OperationKind.Unload,Resource.Steel,10,true));
                Command(sim,new GameCommand{Kind=CommandKind.ReplaceRoute,Route=route});Command(sim,new GameCommand{Kind=CommandKind.AssignTruck,EntityId=state.Vehicles.Single(x=>x.Kind==VehicleKind.Truck).Id});Command(sim,new GameCommand{Kind=CommandKind.SetRouteEnabled,Enabled=true});routed=true;Console.WriteLine("Route at "+tick.Tick);
            }
        }
        var final=sim.Capture().State;Console.WriteLine($"{final.Outcome}: tick={final.Tick}, C={final.Cash/100}, F={(final.Cash-final.Advance)/100}, V={final.Delivered}, hash={CanonicalStateWriter.Hex(sim.ComputeLogicalHash())}");
        if(final.Outcome!=Outcome.Won && !args.Contains("endurance"))Environment.Exit(1);
    }
    static void RunSuite(string filter=null,string methodFilter=null)
    {
        string evidence="out/M2/evidence/core-suite-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ");Directory.CreateDirectory(evidence);
        var records=new System.Collections.Generic.List<object>();int passed=0,failed=0;
        foreach(var type in typeof(Program).Assembly.GetTypes().Where(x=>x.Namespace=="VectorLogistics.Tests" && (filter==null||x.Name.Contains(filter))).OrderBy(x=>x.Name))
        foreach(var method in type.GetMethods().Where(x=>(methodFilter==null||x.Name.Contains(methodFilter))&&(x.GetCustomAttributes(typeof(NUnit.Framework.TestAttribute),false).Length>0 || x.GetCustomAttributes(typeof(NUnit.Framework.TestCaseAttribute),false).Length>0)).OrderBy(x=>x.Name))
        {
            var cases=method.GetCustomAttributes(typeof(NUnit.Framework.TestCaseAttribute),false).Cast<NUnit.Framework.TestCaseAttribute>().Select(x=>x.Arguments).ToList();if(cases.Count==0)cases.Add(Array.Empty<object>());
            foreach(var arguments in cases)
            {
                string name=type.Name+"."+method.Name+"("+string.Join(",",arguments.Select(x=>x?.ToString()))+")";var watch=System.Diagnostics.Stopwatch.StartNew();string error="";
                try{method.Invoke(Activator.CreateInstance(type),arguments);passed++;}catch(Exception exception){error=(exception is System.Reflection.TargetInvocationException?exception.InnerException:exception).ToString();failed++;}
                watch.Stop();records.Add(new{name,passed=error=="",milliseconds=watch.Elapsed.TotalMilliseconds,error});Console.WriteLine((error==""?"PASS ":"FAIL ")+name+(error==""?"":"\n"+error));
                File.WriteAllText(Path.Combine(evidence,"results.json"),SystemJson.Write(new{runner="auxiliary reflection harness; CLR "+Environment.Version+"; same authored NUnit pure-core cases; not Unity editor/player qualification",passed,failed,tests=records}));
            }
        }
        Console.WriteLine($"Passed {passed}, failed {failed}");if(failed>0)Environment.Exit(1);
    }
}

