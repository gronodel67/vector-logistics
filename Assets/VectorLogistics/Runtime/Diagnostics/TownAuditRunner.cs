#if UNITY_EDITOR || VL_INTERNAL_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Runtime
{
    public sealed class TownAuditRunner:MonoBehaviour
    {
        private string output;
        public static void Attach(GameHost host)
        {
            var args=Environment.GetCommandLineArgs();if(!args.Any(a=>a=="--m2-input"||a=="--m2-benchmark"||a=="--m2-soak"||a=="--m2-crisis"||a=="--m2-demo"||a=="--m2-load"||a=="--m2-parity"||a=="--m2-io"||a=="--m2-visual"||a=="--m2-clearance"))return;
            var runner=host.gameObject.AddComponent<TownAuditRunner>();runner.StartCoroutine(runner.Run(host,args));
        }
        private void OnEnable()=>Application.logMessageReceived+=Unhandled;
        private void OnDisable()=>Application.logMessageReceived-=Unhandled;
        private void Unhandled(string message,string stack,LogType type)
        {if(type!=LogType.Exception||output==null)return;File.WriteAllText(Path.Combine(output,"failure.json"),SystemJson.Write(new{passed=false,message,stack}));Application.Quit(1);}
        private IEnumerator Run(GameHost host,string[] args)
        {
            host.HarnessMode=true;yield return null;yield return null;
            output=args.FirstOrDefault(a=>a.StartsWith("--m2-output=",StringComparison.Ordinal))?.Substring(12)??Path.Combine(Application.persistentDataPath,"M2-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ"));Directory.CreateDirectory(output);
            string runPreset=args.Any(a=>a=="--m2-input"||a=="--m2-load"||a=="--m2-benchmark"||a=="--m2-soak")?"m2-load-v1":args.Any(a=>a=="--m2-parity"||a=="--m2-crisis")?"m2-endurance-v1":"m2-town-v1";
            var runConfig=PresetCatalog.Get(runPreset);File.WriteAllText(Path.Combine(output,"config.json"),StrictJson.Pretty(runConfig));
            File.WriteAllText(Path.Combine(output,"run.json"),SystemJson.Write(new{utc=DateTime.UtcNow.ToString("O"),build=host.Content.BuildId,preset=runPreset,configHash=CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(runConfig)),arguments=args,unity=Application.unityVersion,os=SystemInfo.operatingSystem,cpu=SystemInfo.processorType,gpu=SystemInfo.graphicsDeviceName,graphics=SystemInfo.graphicsDeviceType.ToString(),ramMiB=SystemInfo.systemMemorySize,gpuMiB=SystemInfo.graphicsMemorySize}));
            if(args.Contains("--m2-benchmark")||args.Contains("--m2-soak")){gameObject.AddComponent<TownBenchmarkRunner>().Initialize(host,output,args.Contains("--m2-soak"));yield break;}
            if(args.Contains("--m2-parity")){yield return Parity(host,args);yield break;}
            if(args.Contains("--m2-input")){yield return InputAudit(host,output,TownLoadScenario.Create());yield break;}
            if(args.Contains("--m2-visual")){yield return Visual(host);yield break;}
            if(args.Contains("--m2-clearance")){gameObject.AddComponent<TownClearanceAudit>().Initialize(host,output,args.Contains("--m2-load"),args.Contains("--m2-crisis"));yield break;}
            if(args.Contains("--m2-io"))
            {
                Simulation candidate;
                if(args.Contains("--m2-load")){var driver=new TownLoadDriver();for(int i=0;i<123;i++)driver.Step();candidate=driver.Simulation;}
                else{var d=new TownDemo();while(d.Simulation.CurrentTick<10500){for(int j=0;j<100&&d.Simulation.CurrentTick<10500;j++)d.Step();yield return null;}candidate=d.Simulation;}
                host.InstallSimulation(candidate);host.SetSpeed(0);host.Ui.Close();host.World.ManualPresentation=true;
                var ioStart=candidate.Capture().State;File.WriteAllText(Path.Combine(output,"io-context.json"),SystemJson.Write(new{load=args.Contains("--m2-load"),tick=ioStart.Tick,workers=ioStart.Workers.Count,residents=TownPopulation.Total(ioStart),fixture=args.Contains("--m2-load")?TownLoadScenario.Version:null,configHash=ioStart.ConfigHash,hash=CanonicalStateWriter.Hex(candidate.ComputeLogicalHash()),os=SystemInfo.operatingSystem,graphics=SystemInfo.graphicsDeviceType.ToString(),gpu=SystemInfo.graphicsDeviceName,unity=Application.unityVersion,build=host.Content.BuildId}));
                var task=System.Threading.Tasks.Task.Run(()=>TownSaveDiagnostics.Run(candidate,Path.Combine(output,"Saves")));while(!task.IsCompleted)yield return null;
                if(task.IsFaulted)throw task.Exception;File.WriteAllText(Path.Combine(output,"io.json"),SystemJson.Write(task.Result));host.Memory.Export(Path.Combine(output,"memory.csv"));
                File.WriteAllText(Path.Combine(output,"io-memory.json"),SystemJson.Write(new{host.Memory.PeakResident,host.Memory.PeakPrivateWorkingSet,host.Memory.PeakPrivateCommit,error=host.Memory.Error,width=Screen.width,height=Screen.height,scope="Graphical Player with loaded scene and HUD; paused simulation; twenty save/load cycles plus fault and corruption probes"}));Application.Quit(0);yield break;
            }
            bool load=args.Contains("--m2-load"),crisisMode=args.Contains("--m2-crisis"),fast=args.Contains("--m2-fast");var crisis=crisisMode?new TownCrisis():null;var demo=load||crisisMode?null:new TownDemo();var loadDriver=load?new TownLoadDriver():null;var sim=load?loadDriver.Simulation:crisisMode?crisis.Simulation:demo.Simulation;
            var profile=new TownCpuProfile();sim.Profile=profile;var initial=sim.Capture().State;host.InstallSimulation(sim);host.World.ManualPresentation=fast;host.SetSpeed(1);long end=load?sim.CurrentTick+18000:crisisMode?TownCrisis.Horizon:36000;
            var hashes=new List<object>();var clock=new FixedTickClock();clock.SetSpeed(1);double last=Time.realtimeSinceStartupAsDouble;long frames=0;var watch=Stopwatch.StartNew();
            using(var events=new StreamWriter(Path.Combine(output,"town-events.csv")))
            using(var days=new StreamWriter(Path.Combine(output,"town-days.csv")))
            using(var transfers=new StreamWriter(Path.Combine(output,"transfers.csv")))
            using(var frameCsv=new StreamWriter(Path.Combine(output,"frames.csv")))
            {
                events.WriteLine("tick,eventId,rules,entity,reason");days.WriteLine("tick,workers,present,permanent,total,additional,incoming,productive,approach,food,goods,moodMin,moodMean,debt,leaving,departed");
                transfers.WriteLine("tick,carrier,from,to,lot,parent,production,source,resource,origin,quantity");frameCsv.WriteLine("frame,milliseconds,width,height,scale,speed,warmup");
                while(sim.CurrentTick<end&&sim.Result==Core.Outcome.Running)
                {
                    double now=Time.realtimeSinceStartupAsDouble;int count=fast?100:clock.Advance(Math.Max(0,now-last),()=>{});last=now;
                    if(!fast)frameCsv.WriteLine($"{frames++},{(Time.unscaledDeltaTime*1000).ToString("R",CultureInfo.InvariantCulture)},{Screen.width},{Screen.height},{((UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)QualitySettings.renderPipeline).renderScale.ToString("R",CultureInfo.InvariantCulture)},1,{watch.Elapsed.TotalSeconds<120}");
                    for(int i=0;i<count&&sim.CurrentTick<end&&sim.Result==Core.Outcome.Running;i++)
                    {
                        var tick=load?loadDriver.Step():crisisMode?crisis.Step():demo.Step();foreach(var e in tick.Events){events.WriteLine($"{e.Tick},{e.Id},{TownRules.Version},{e.EntityId},{e.Code}");if(e.Transfer!=null){var t=e.Transfer;transfers.WriteLine($"{e.Tick},{e.EntityId},{t.FromInventory},{t.ToInventory},{t.LotId},{t.ParentId},{t.ProductionId},{t.SourceEventId},{t.Resource},{t.Origin},{t.Quantity}");}}
                        if(tick.Tick%600==0)
                        {
                            var s=sim.Capture().State;InvariantChecker.Validate(sim.Config,s,true);var people=s.Workers.Where(w=>w.Employed).ToArray();
                            days.WriteLine($"{s.Tick},{people.Length},{s.Town.People.Count(p=>p.Presence==Presence.OnMap)},{TownPopulation.Permanent(s)},{TownPopulation.Total(s)},{s.Town.Houses.Sum(h=>h.ResidentSlots.Count)},{TownPopulation.Incoming(s)},{s.Town.People.Sum(p=>p.ProductiveTicks)},{s.Town.People.Sum(p=>p.ApproachTicks)},{s.Town.ServiceConsumed[0]},{s.Town.ServiceConsumed[1]},{people.Select(w=>w.Mood).DefaultIfEmpty().Min()},{(people.Length==0?0:people.Sum(w=>(long)w.Mood)/people.Length)},{s.Obligations.Where(o=>o.Kind==0).Sum(o=>o.Unpaid)},{s.Town.People.Count(p=>p.Employment==Employment.Leaving)},{s.Town.Departed.Count}");
                            hashes.Add(new{tick=s.Tick,hash=CanonicalStateWriter.Hex(sim.ComputeLogicalHash())});File.WriteAllText(Path.Combine(output,"progress.json"),SystemJson.Write(new{tick=s.Tick,end}));
                        }
                    }
                    host.RefreshState();yield return null;
                }
            }
            if(demo!=null||crisis!=null)ReplayStore.Write(Path.Combine(output,"commands.json"),crisisMode?crisis.Recording:demo.Recording);
            var final=sim.Capture().State;bool passed=load?sim.CurrentTick==end:crisisMode?final.Tick==end&&final.Town.Departed.Count==20&&TownPopulation.Total(final)==0:final.Outcome==Core.Outcome.Won;
            host.Memory.Export(Path.Combine(output,"memory.csv"));
            File.WriteAllText(Path.Combine(output,"result.json"),SystemJson.Write(new{passed,scenario=load?TownLoadScenario.Version:crisisMode?"m2-crisis-v1":"m2-town-v1",ticks=final.Tick,outcome=final.Outcome.ToString(),permanent=TownPopulation.Permanent(final),residents=TownPopulation.Total(final),initialWorkers=initial.Workers.Count,initialResidents=TownPopulation.Total(initial),agents=final.Freight.Carriers.Select(c=>new{c.Id,c.Class,c.Steps,c.Deliveries}).ToArray(),workers=final.Workers.Count,additional=final.Town.Houses.Sum(h=>h.ResidentSlots.Count),final.Delivered,final.Cash,hash=CanonicalStateWriter.Hex(sim.ComputeLogicalHash()),configHash=final.ConfigHash,hashes,fast,seconds=watch.Elapsed.TotalSeconds,logicMs=TownCpuProfile.Milliseconds(profile.Total),profile.Steps,assignmentMs=TownCpuProfile.Milliseconds(profile.Assignment),walkingPathMs=TownCpuProfile.Milliseconds(profile.Paths),invariantMs=TownCpuProfile.Milliseconds(profile.Invariants),serviceMs=TownCpuProfile.Milliseconds(profile.Services),snapshotMs=TownCpuProfile.Milliseconds(profile.Snapshots),os=SystemInfo.operatingSystem,graphics=SystemInfo.graphicsDeviceType.ToString(),gpu=SystemInfo.graphicsDeviceName,cpu=SystemInfo.processorType,host.Memory.PeakResident,host.Memory.PeakPrivateWorkingSet,scope=fast?"Accelerated logic and integration; not FPS or visible-goal qualification":"Real-time Player; hardware qualification requires comparable repeated runs"}));
            Application.Quit(passed?0:1);
        }
        internal static IEnumerator InputAudit(GameHost host,string output,Simulation simulation,bool medium=true)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                throw new InvalidOperationException("Input audit requires graphics");
            host.InstallSimulation(simulation);host.SetSpeed(1);
            var service=host.State.Buildings.First(b=>b.Kind==BuildingKind.Canteen);host.Selection=service.Id;host.Ui.Show("inspector");
            host.Settings.Width=medium?1920:1280;host.Settings.Height=medium?1080:720;host.Settings.Quality=medium?GraphicsPreset.Medium:GraphicsPreset.Low;host.Settings.VSync=true;
            host.Settings.FrameLimit=0;host.Settings.Fullscreen=false;host.ApplySettings();
            Screen.SetResolution(host.Settings.Width,host.Settings.Height,false);
            yield return null;yield return new WaitForEndOfFrame();
            var samples=new List<object>();var rendered=new List<double>();var clock=new FixedTickClock();double last=Time.realtimeSinceStartupAsDouble;
            var notifications = host.Ui.Canvas.transform.Find("Notifications");
            for(int i=0;i<100;i++)
            {
                bool enabled=host.State.Town.Workplaces.FirstOrDefault(p=>p.BuildingId==service.Id)?.Enabled??true;
                string expected=host.L.Text(enabled?"town.disable":"town.enable");
                var button=host.Ui.CurrentPanel.GetComponentsInChildren<UnityEngine.UI.Button>().Single(b=>b.GetComponentInChildren<TMPro.TMP_Text>()?.text==expected);
                host.Ui.ClearNotifications();
                long tick=simulation.CurrentTick;var watch=Stopwatch.StartNew();
                UnityEngine.EventSystems.ExecuteEvents.Execute(button.gameObject,new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current){button=UnityEngine.EventSystems.PointerEventData.InputButton.Left},UnityEngine.EventSystems.ExecuteEvents.pointerClickHandler);
                yield return new WaitForEndOfFrame();double acknowledged=watch.Elapsed.TotalMilliseconds;
                bool visible = notifications.gameObject.activeInHierarchy &&
                    notifications.GetComponentsInChildren<TMPro.TMP_Text>().Any(label => label.text == host.L.Text("command.queued"));
                while(simulation.CurrentTick==tick)
                {
                    double now=Time.realtimeSinceStartupAsDouble;clock.Advance(Math.Max(0,now-last),()=>host.Observe(simulation.Step()));last=now;host.RefreshState();yield return null;
                }
                var state=host.State;bool applied=state.Town.Workplaces.Single(p=>p.BuildingId==service.Id).Enabled!=enabled;
                if(!applied||!state.Receipts.Any(r=>r.TargetTick==tick+1&&r.Status==ReceiptStatus.Accepted))throw new InvalidOperationException("M2 input command did not apply at its next tick");
                yield return new WaitForEndOfFrame();double appliedRendered=watch.Elapsed.TotalMilliseconds;
                rendered.Add(acknowledged);samples.Add(new{sample=i+1,dispatchedTick=tick,appliedTick=tick+1,
                    visible,width=Screen.width,height=Screen.height,acknowledgementMilliseconds=acknowledged,appliedRenderedMilliseconds=appliedRendered});
                if (!visible || Screen.width != host.Settings.Width || Screen.height != host.Settings.Height)
                    throw new InvalidOperationException("Input acknowledgement was missing or the frame size differed from the requested size");
            }
            host.Memory.Export(Path.Combine(output,"memory.csv"));double p95=rendered.OrderBy(x=>x).ElementAt(94);
            File.WriteAllText(Path.Combine(output,"input.json"),SystemJson.Write(new{passed=samples.Count==100,inputP95Milliseconds=p95,observedLatencyBudgetMet=p95<=100,qualifiedTargetHardware=false,fixture=simulation.Config.PresetId,workers=host.State.Workers.Count,residents=TownPopulation.Total(host.State),width=Screen.width,height=Screen.height,quality=medium?"Medium":"Low",samples,scope="EventSystem synthetic pointer dispatch to rendered acknowledgement; command application verified at next tick. Excludes OS device and physical display latency; hardware qualification is separate."}));Application.Quit(0);
        }
        private IEnumerator Parity(GameHost host,string[] args)
        {
            bool variant=args.Contains("--m2-clock-variant");var runs=new List<object>();
            foreach(uint seed in ScenarioCommands.Seeds)
            {
                var demo=new TownDemo(seed,"m2-endurance-v1");var clock=new FixedTickClock();int frame=0;var hashes=new List<object>();var restored=new List<long>();
                while(demo.Simulation.CurrentTick<18000)
                {
                    for(int j=0;j<100&&demo.Simulation.CurrentTick<18000;j++)
                    {
                        void Advance()
                        {
                            if(demo.Simulation.CurrentTick>=18000)return;var tick=demo.Step();
                            if(new long[]{777,2777,6777,10333,12333}.Contains(tick.Tick))
                            {var dto=new SnapshotDto{Config=demo.Simulation.Config,State=demo.Simulation.Capture().State,LogicalHash=CanonicalStateWriter.Hex(demo.Simulation.ComputeLogicalHash())};var read=SaveValidator.Validate(SaveValidator.Envelope(dto),dto.Config);demo.Simulation=Simulation.Restore(dto.Config,new LogicalSnapshot{State=read.State});restored.Add(tick.Tick);}
                            if(tick.Tick%600==0){hashes.Add(new{tick=tick.Tick,hash=CanonicalStateWriter.Hex(demo.Simulation.ComputeLogicalHash())});File.WriteAllText(Path.Combine(output,"progress.json"),SystemJson.Write(new{seed,tick=tick.Tick,completed=runs.Count}));}
                        }
                        if(variant){int phase=(int)(demo.Simulation.CurrentTick/1000);clock.SetSpeed(frame>=100&&frame<110?0:new[]{1,2,4}[phase%3]);clock.Advance(1.0/new[]{15,30,60,144}[phase%4],Advance);frame++;}else Advance();
                    }
                    yield return null;
                }
                string commands=$"commands-{seed}.json";ReplayStore.Write(Path.Combine(output,commands),demo.Recording);
                string commandsHash;using(var sha=System.Security.Cryptography.SHA256.Create())commandsHash=CanonicalStateWriter.Hex(sha.ComputeHash(File.ReadAllBytes(Path.Combine(output,commands))));
                runs.Add(new{seed,configHash=demo.Simulation.Capture().State.ConfigHash,commands,commandsHash,restored,hashes,finalHash=CanonicalStateWriter.Hex(demo.Simulation.ComputeLogicalHash())});
                File.WriteAllText(Path.Combine(output,"parity.json"),SystemJson.Write(new{passed=runs.Count==10,completed=runs.Count,variant,rules=TownRules.Version,os=SystemInfo.operatingSystem,graphics=SystemInfo.graphicsDeviceType.ToString(),runs}));
            }
            Application.Quit(0);
        }
        private IEnumerator Visual(GameHost host)
        {
            var demo=new TownDemo();while(demo.Simulation.Result==Core.Outcome.Running){for(int i=0;i<100&&demo.Simulation.Result==Core.Outcome.Running;i++)demo.Step();yield return null;}
            host.InstallSimulation(demo.Simulation);host.Settings.Weather=false;host.SetSpeed(0);host.SetCalendarForDiagnostics(CalendarMetadata.FromStart(new DateTimeOffset(2026,11,6,14,0,0,TimeSpan.FromHours(7)).AddSeconds(-host.Simulation.CurrentTick*CalendarMetadata.SecondsPerTick),CalendarOrigin.TestClock));
            host.CameraController.Target=host.World.Position(new CellPos(13,20));host.CameraController.Distance=85;host.CameraController.Snap();var captures=new List<object>();
            foreach(string language in new[]{"ru","en"})
            foreach(var size in new[]{new[]{1280,720},new[]{1920,1080},new[]{2560,1440},new[]{800,600}})
            foreach(int scale in new[]{100,125,150})
            foreach(bool longStrings in size[0]==1280&&scale==150?new[]{false,true}:new[]{false})
            {
                host.SetLanguage(language);host.L.LongStrings=longStrings;host.Ui.Rebuild();host.Ui.ApplyScale(scale);var camera=Camera.main;var rt=new RenderTexture(size[0],size[1],24);rt.Create();camera.targetTexture=rt;camera.aspect=(float)size[0]/size[1];
                var canvas=host.Ui.Canvas;canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=.5f;var scaler=canvas.GetComponent<UnityEngine.UI.CanvasScaler>();scaler.uiScaleMode=UnityEngine.UI.CanvasScaler.ScaleMode.ConstantPixelSize;scaler.scaleFactor=size[1]/720f*scale/100f;
                foreach(string page in new[]{"new","hire","town","build","inspector","contract","outcome"})
                {
                    host.Selection=host.State.Buildings.Single(b=>b.Kind==BuildingKind.Canteen).Id;host.World.SetTownLinks(page=="inspector",host.Selection);host.Ui.Show(page);yield return null;yield return null;Canvas.ForceUpdateCanvases();yield return new WaitForEndOfFrame();camera.Render();
                    var previous=RenderTexture.active;RenderTexture.active=rt;var pixels=new Texture2D(size[0],size[1],TextureFormat.RGBA32,false);pixels.ReadPixels(new Rect(0,0,size[0],size[1]),0,0);pixels.Apply();string file=$"{language}-{size[0]}x{size[1]}-{scale}-{page}{(longStrings?"-long":"")}.png";File.WriteAllBytes(Path.Combine(output,file),pixels.EncodeToPNG());Destroy(pixels);RenderTexture.active=previous;
                    var overflows=canvas.GetComponentsInChildren<TMPro.TMP_Text>().Where(t=>t.isActiveAndEnabled&&t.isTextOverflowing).Select(t=>new{text=t.text,mode=t.overflowMode.ToString(),masked=t.GetComponentInParent<UnityEngine.UI.RectMask2D>()!=null}).ToArray();captures.Add(new{file,language,width=size[0],height=size[1],scale,page,longStrings,overflows});
                }
                camera.targetTexture=null;rt.Release();Destroy(rt);
            }
            File.WriteAllText(Path.Combine(output,"visual.json"),SystemJson.Write(new{passed=true,captureCompleted=true,scope="RenderTexture; requires visual review; not monitor qualification",captures}));Application.Quit(0);
        }
    }
}
#endif
