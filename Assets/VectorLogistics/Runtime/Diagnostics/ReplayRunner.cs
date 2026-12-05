#if UNITY_EDITOR || VL_INTERNAL_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
namespace VectorLogistics.Runtime
{
    public sealed class ReplayRunner : MonoBehaviour
    {
        private GameHost host;
        private string[] arguments;
        private string output;
        private ScenarioDriver driver;
        public void Initialize(GameHost host,string[] args){if(FindFirstObjectByType<UltraLoadingAudit>()!=null){Destroy(this);return;}this.host=host;arguments=args;Application.logMessageReceived+=Fail;StartCoroutine(Run());}
        private void Fail(string message,string stack,LogType type){if(type==LogType.Exception||type==LogType.Error){try{if(output!=null)File.WriteAllText(Path.Combine(output,"runtime-error.txt"),message+"\n"+stack);}catch{}Application.Quit(1);}}
        private void OnDestroy(){Application.logMessageReceived-=Fail;}
        public static string OutputDirectory(string[] args)
        {
            string playerRoot=Path.GetFullPath(Path.Combine(Application.dataPath,".."));
            string evidenceRoot=Application.isEditor?Path.GetFullPath(Path.Combine(Application.dataPath,"..","out","M0","evidence")):Path.GetFullPath(Path.Combine(playerRoot,"..","..","evidence"));
            string arg=args.FirstOrDefault(x=>x.StartsWith("--m0-output=",StringComparison.Ordinal));string path=arg==null?Path.Combine(evidenceRoot,DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff")+"-local"):Path.GetFullPath(arg.Substring("--m0-output=".Length));
            if(!path.StartsWith(evidenceRoot+Path.DirectorySeparatorChar,Path.DirectorySeparatorChar=='\\'?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal))throw new InvalidDataException("Internal report directory must be below out/M0/evidence");
            new SavePathPolicy(path);return path;
        }
        private async System.Threading.Tasks.Task<bool> CheckOnline()
        {
            host.HarnessMode = true;
            string url = GameAccountClient.ConfiguredUrl;
            var guest = new PublicContentClient(url, Path.Combine(output, "public-cache"));
            var accounts = new GameAccountClient(url);
            var cancellation = System.Threading.CancellationToken.None;
            var response = await accounts.Public<OnlineSmokeCapabilities>("GET", "capabilities", null, "ru", cancellation);
            var news = await guest.News("ru", "m4.1", host.Content.BuildId, null, null, null, cancellation);
            return response.ApiVersion == 1 && news.Items.Any(item => item.Key == "help-on-staging");
        }

        private sealed class OnlineSmokeCapabilities
        {
            public int ApiVersion = 0;
        }

        private IEnumerator Run()
        {
            yield return null;
            try{output=OutputDirectory(arguments);}catch(Exception e){UnityEngine.Debug.LogException(e);Application.Quit(2);yield break;}
            File.WriteAllText(Path.Combine(output,"environment.json"),SystemJson.Write(new{unity=Application.unityVersion,os=SystemInfo.operatingSystem,cpu=SystemInfo.processorType,cores=SystemInfo.processorCount,ramMb=SystemInfo.systemMemorySize,gpu=SystemInfo.graphicsDeviceName,driver=SystemInfo.graphicsDeviceVersion,api=SystemInfo.graphicsDeviceType.ToString(),backend="Mono",displayServer=Application.platform==RuntimePlatform.WindowsPlayer?"Win32":"unverified",width=Screen.width,height=Screen.height,build=host.Content.BuildId,qualification="observed machine; minimum/recommended equivalence not approved",arguments}));
            if (arguments.Contains("--m0-online-smoke"))
            {
                var test = CheckOnline();
                while (!test.IsCompleted) yield return null;
                bool passed = test.Status == System.Threading.Tasks.TaskStatus.RanToCompletion && test.Result;
                File.WriteAllText(Path.Combine(output, "online-smoke.json"), SystemJson.Write(new {
                    passed, buildId = host.Content.BuildId, error = test.Exception?.GetBaseException().GetType().Name,
                    failure = test.Exception?.GetBaseException().ToString()
                }));
                Application.Quit(passed ? 0 : 1);
                yield break;
            }
            const string cloudParity = "--m0-cloud-save-parity=";
            var parityInput = arguments.FirstOrDefault(value => value.StartsWith(cloudParity, StringComparison.Ordinal));
            if (parityInput != null)
            {
                bool passed = OnlineSaveAudit.Run(output, parityInput.Substring(cloudParity.Length));
                Application.Quit(passed ? 0 : 1);
                yield break;
            }
            string replay=arguments.FirstOrDefault(x=>x.StartsWith("--m0-replay=",StringComparison.Ordinal));
            if(arguments.Contains("--m0-animation-audit")){gameObject.AddComponent<AnimationAudit>().Initialize(host,output);yield break;}
            if(arguments.Contains("--m0-world-audit")){gameObject.AddComponent<WorldPresentationAudit>().Initialize(host,output);yield break;}
            if(arguments.Contains("--m0-occupancy")){gameObject.AddComponent<OccupancyAudit>().Initialize(host,output,arguments);yield break;}
            if(arguments.Contains("--m0-detail-audit")){gameObject.AddComponent<DetailWorldAudit>().Initialize(host,output);yield break;}
            if(arguments.Contains("--m0-weather-audit")){gameObject.AddComponent<WeatherAuditRunner>().Initialize(host,output);yield break;}
            if(arguments.Contains("--m0-controls-audit")){gameObject.AddComponent<ControlAuditRunner>().Initialize(host,output);yield break;}
            if(arguments.Contains("--m0-window-audit")){gameObject.AddComponent<InteractionRunner>().AuditWindow(host,output);yield break;}
            if(arguments.Contains("--m0-session-audit")){gameObject.AddComponent<InteractionRunner>().AuditSession(host,output,arguments.Contains("--m0-session-minimize"));yield break;}
            if(arguments.Contains("--m0-music-audit")){gameObject.AddComponent<InteractionRunner>().AuditMusic(host,output);yield break;}
            if(arguments.Contains("--m0-player-benchmark-audit")){gameObject.AddComponent<PlayerBenchmarkAudit>().Initialize(host,output);yield break;}
            if(arguments.Contains("--m0-ultra-audit")){gameObject.AddComponent<UltraGraphicsAudit>().Initialize(host,output,!arguments.Contains("--m0-ultra-missing"));yield break;}
            if(arguments.Contains("--m0-loading-audit")){new GameObject("Ultra Loading Audit").AddComponent<UltraLoadingAudit>().Initialize(host,output,arguments);yield break;}
            if(arguments.Contains("--m0-fire-audit")||arguments.Contains("--m0-fire-preview")){gameObject.AddComponent<FireVisualAudit>().Initialize(host,output,arguments.Contains("--m0-fire-preview"));yield break;}
            if(arguments.Contains("--m0-settings-reset-audit")){gameObject.AddComponent<InteractionRunner>().AuditSettingsReset(host,output);yield break;}
            if(arguments.Contains("--m0-water-audit")){gameObject.AddComponent<WaterAuditRunner>().Initialize(host,output);yield break;}
            if(arguments.Contains("--m0-fence-audit")){gameObject.AddComponent<FenceAuditRunner>().Initialize(host,output);yield break;}
            if(arguments.Contains("--m0-visual-audit")||arguments.Contains("--m0-outcome-audit")||arguments.Contains("--m0-pan")||arguments.Contains("--m0-main-menu-audit")){gameObject.AddComponent<VisualAuditRunner>().Initialize(host,output,arguments);yield break;}
            if(arguments.Contains("--m0-wildlife-audit")){gameObject.AddComponent<WildlifeAudit>().Initialize(host,output,arguments);yield break;}
            string benchmark=arguments.FirstOrDefault(x=>x.StartsWith("--m0-benchmark=",StringComparison.Ordinal));
            if(benchmark!=null){var runner=gameObject.AddComponent<BenchmarkRunner>();runner.Initialize(host,output,benchmark.Split('=')[1],arguments);yield break;}
            if(replay==null)yield break;
            string scenario=replay.Split('=')[1];if(!new[]{"win","deadline","insolvency","parity","endurance"}.Contains(scenario)){Application.Quit(2);yield break;}
            host.HarnessMode=true;
            if(scenario=="parity")
            {
                var parity=new List<object>();bool passed=true;
                foreach(uint seed in ScenarioCommands.Seeds)
                {
                    string[] baseline=null;var variants=new List<object>();
                    for(int variant=0;variant<2;variant++)
                    {
                        var cfg=PresetCatalog.Get("m0-endurance-v2");driver=new ScenarioDriver(cfg,seed,"parity");host.InstallSimulation(driver.Simulation);
                        var storage=new SaveStore(Path.Combine(output,"saves-"+seed+"-"+variant),cfg);bool restored=false;int renderedFrames=0;
                        while(driver.Simulation.CurrentTick<18000)
                        {
                            int fps=new[]{15,30,60,144}[(int)(driver.Simulation.CurrentTick/1500)%4];int speed=new[]{1,2,4}[(int)(driver.Simulation.CurrentTick/1000)%3];
                            Application.targetFrameRate=variant==0?60:fps;host.Clock.SetSpeed(variant==0?1:speed);
                            for(int i=0;i<40 && driver.Simulation.CurrentTick<18000;i++)
                            {
                                driver.Step();if(variant==1 && !restored && driver.Simulation.CurrentTick==7777)
                                {
                                    var save=storage.SaveAsync("parity",driver.Simulation.Capture());while(!save.IsCompleted)yield return null;if(!save.Result.Success)throw new InvalidDataException("Parity save failed");
                                    var load=storage.ValidateLoadAsync("parity",cfg);while(!load.IsCompleted)yield return null;if(!load.Result.Success)throw new InvalidDataException("Parity load failed");
                                    if(!driver.Simulation.ComputeLogicalHash().SequenceEqual(load.Result.Candidate.ComputeLogicalHash()))throw new InvalidDataException("Parity restore mismatch");driver.Simulation=load.Result.Candidate;restored=true;
                                }
                            }
                            renderedFrames++;host.InstallHarnessReference(driver.Simulation);host.RefreshState();yield return null;
                        }
                        var hashes=driver.Recording.Hashes.Select(x=>x.Tick+":"+x.Hash).ToArray();bool equal=variant==0||baseline.SequenceEqual(hashes);if(variant==0)baseline=hashes;passed&=equal;
                        ReplayStore.Write(Path.Combine(output,"parity-"+seed+"-"+variant+".json"),driver.Recording);variants.Add(new{variant,equal,saveResume=restored,frames=renderedFrames,mode=variant==0?"baseline 60 FPS cap":"15/30/60/144 FPS caps; x1/x2/x4 host settings; save/resume at 7777",hashes=driver.Recording.Hashes});
                    }
                    parity.Add(new{seed,ticks=18000,variants});
                }
                host.Memory.Export(Path.Combine(output,"memory-samples.csv"));File.WriteAllText(Path.Combine(output,"parity-comparison.json"),SystemJson.Write(new{platform=Application.platform.ToString(),passed,crossPlatformComparison="compare standalone reports with scripts/compare-m0-parity.py",scope="fast logical replay; FPS caps and host speed settings vary, real-time scheduling independently tested by FixedTickClock tests",runs=parity}));Application.Quit(passed?0:1);yield break;
            }

            bool fast=arguments.Contains("--m0-fast"),saveResumed=false,calendarRoundtrip=false;
            driver=new ScenarioDriver(PresetCatalog.Get(scenario=="endurance"?"m0-endurance-v2":"m0-test-v2"),20261101,scenario);host.InstallSimulation(driver.Simulation);
            var frames=new List<double>();var cpu=new List<double>();var memory=new List<long>();double accumulator=0;var watch=Stopwatch.StartNew();
            double previousElapsed=0;long lastScreenshot=0;int videoFrame=0;double nextVideoSecond=0;bool record=arguments.Contains("--m0-record");if(record)Directory.CreateDirectory(Path.Combine(output,"video"));
            while(driver.Simulation.Result==Outcome.Running && driver.Simulation.CurrentTick<18000)
            {
                frames.Add(Time.unscaledDeltaTime*1000);double elapsedNow=watch.Elapsed.TotalSeconds;accumulator+=elapsedNow-previousElapsed;previousElapsed=elapsedNow;
                int count=0;var logical=Stopwatch.StartNew();
                while((fast || accumulator>=0.1) && count++<40 && driver.Simulation.Result==Outcome.Running && driver.Simulation.CurrentTick<18000)
                {if(!fast)accumulator-=0.1;var tick=driver.Step();host.Observe(tick);}
                logical.Stop();cpu.Add(logical.Elapsed.TotalMilliseconds);memory.Add(ProcessMemory.Read().Resident);
                if(scenario=="win"&&!saveResumed&&driver.Simulation.CurrentTick>=3800)
                {
                    var calendar=host.Calendar.Capture(driver.Simulation.CurrentTick);
                    var storage=new SaveStore(Path.Combine(output,"resume-save"),driver.Simulation.Config);
                    var saved=storage.SaveAsync("checkpoint",driver.Simulation.Capture(),new HostMetadata{Calendar=calendar,BuildId=host.Content.BuildId});while(!saved.IsCompleted)yield return null;
                    if(!saved.Result.Success)throw new InvalidDataException("Replay checkpoint write failed");
                    var loaded=storage.ValidateLoadAsync("checkpoint",driver.Simulation.Config);while(!loaded.IsCompleted)yield return null;
                    if(!loaded.Result.Success||!driver.Simulation.ComputeLogicalHash().SequenceEqual(loaded.Result.Candidate.ComputeLogicalHash()))throw new InvalidDataException("Replay checkpoint restore failed");
                    calendarRoundtrip=StrictJson.Encode(calendar).SequenceEqual(StrictJson.Encode(loaded.Result.Host.Calendar));
                    if(!calendarRoundtrip)throw new InvalidDataException("Calendar checkpoint mismatch");
                    driver.Simulation=loaded.Result.Candidate;host.InstallHarnessReference(driver.Simulation);saveResumed=true;
                }
                host.Clock.ResetSession(watch.Elapsed.TotalSeconds,0);host.RefreshState();
                if(record && watch.Elapsed.TotalSeconds>=nextVideoSecond){nextVideoSecond+=1;ScreenCapture.CaptureScreenshot(Path.Combine(output,"video",(videoFrame++).ToString("D6")+".png"));}
                if(driver.Simulation.CurrentTick-lastScreenshot>=600){lastScreenshot=driver.Simulation.CurrentTick;ScreenCapture.CaptureScreenshot(Path.Combine(output,"tick-"+lastScreenshot+".png"));}
                yield return null;
            }
            watch.Stop();var state=driver.Simulation.Capture().State;
            ReplayStore.Write(Path.Combine(output,scenario+".json"),driver.Recording);
            File.WriteAllText(Path.Combine(output,"result.json"),SystemJson.Write(new{scenario,saveResumed,calendarRoundtrip,outcome=state.Outcome.ToString(),tick=state.Tick,cash=state.Cash,advance=state.Advance,profit=state.Cash-state.Advance,delivered=state.Delivered,negativeTicks=state.NegativeTicks,elapsedRealSeconds=watch.Elapsed.TotalSeconds,activeX1Qualification=!fast,pausedSeconds=0,preset=state.PresetId,configHash=state.ConfigHash,hash=CanonicalStateWriter.Hex(driver.Simulation.ComputeLogicalHash()),frames=frames.Count,averageFps=frames.Count/(frames.Sum()/1000),cpuMilliseconds=cpu.Sum(),workingSetPeakBytes=host.Memory.PeakResident,privateWorkingSetPeakBytes=host.Memory.PeakPrivateWorkingSet,privateCommitPeakBytes=host.Memory.PeakPrivateCommit,memorySamplerIntervalMs=100,memorySamplerError=host.Memory.Error,measurements="run observations; not the three-run target-hardware protocol"}));
            File.WriteAllLines(Path.Combine(output,"frames.csv"),new[]{"frame_ms,logic_cpu_ms,working_set_bytes"}.Concat(frames.Select((x,i)=>x.ToString("F5",System.Globalization.CultureInfo.InvariantCulture)+","+cpu[i].ToString("F5",System.Globalization.CultureInfo.InvariantCulture)+","+memory[i])));
            host.Memory.Export(Path.Combine(output,"memory-samples.csv"));
            host.RefreshState();
            if(state.Outcome!=Outcome.Running)
            {
                // This is a result still, taken after the measurement ended.
                UiTheme.MotionMode=2;host.Ui.Show("outcome");yield return null;
            }
            ScreenCapture.CaptureScreenshot(Path.Combine(output,"outcome.png"));yield return new WaitForEndOfFrame();yield return null;
            bool expected=scenario=="win"?state.Outcome==Outcome.Won&&state.Tick<=9000:scenario=="deadline"?state.Outcome==Outcome.LostDeadline&&state.Tick==9000:scenario=="insolvency"?state.Outcome==Outcome.LostInsolvency&&state.Tick==4799:state.Outcome==Outcome.Running&&state.Tick>=18000;
            Application.Quit(expected?0:1);
        }
    }
}
#endif
