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
    public sealed class TownBenchmarkRunner:MonoBehaviour
    {
        public void Initialize(GameHost host,string output,bool soak)=>StartCoroutine(Run(host,output,soak));
        private IEnumerator Run(GameHost host,string output,bool soak)
        {
            var args=Environment.GetCommandLineArgs();bool quick=args.Contains("--m2-quick"),medium=args.Contains("--m2-medium");
            host.Settings.Width=medium?1920:1280;host.Settings.Height=medium?1080:720;host.Settings.Quality=medium?GraphicsPreset.Medium:GraphicsPreset.Low;host.Settings.Fullscreen=medium;
            host.Settings.Weather=false;host.Settings.VSync=!args.Contains("--m2-vsync-off");host.ApplyDiagnosticSettings();host.HarnessMode=true;
            yield return null;yield return null;
            var runs=new List<object>();int count=soak?1:3;
            for(int run=1;run<=count;run++)
            {
                var driver=soak?null:new TownLoadDriver();var social=soak?new TownSoakDriver():null;var sim=soak?social.Simulation:driver.Simulation;var profile=new TownCpuProfile();sim.Profile=profile;
                host.InstallSimulation(sim);host.SetSpeed(1);host.Ui.Close();host.Settings.Weather=false;host.World.Traffic.ProfileNavigation=Environment.GetCommandLineArgs().Contains("--m2-navigation-profile");
                host.CameraController.Target=host.World.Position(new CellPos(18,32));host.CameraController.Distance=110;host.CameraController.Snap();
                string initialHash=CanonicalStateWriter.Hex(sim.ComputeLogicalHash());long startTick=sim.CurrentTick;
                using var engineProfile=new TownFrameProfile(host.World.Traffic.ProfileNavigation,output,run);
                var frames=new List<double>();var perSecond=new Dictionary<int,double>();var timer=Stopwatch.StartNew();var clock=new FixedTickClock();clock.SetSpeed(1);
                double last=Time.realtimeSinceStartupAsDouble,warmup=quick?5:120,duration=soak?7200:warmup+(quick?10:600);long presented=0;
                using(var csv=new StreamWriter(Path.Combine(output,"frames-"+run+".csv")))
                using(var events=new StreamWriter(Path.Combine(output,"events-"+run+".csv")))
                {
                    csv.WriteLine("frame,seconds,milliseconds,width,height,render_scale,speed,warmup,tick,logic_cpu_ms,ui_ms,presentation_ms,rss,private_working_set,unity_unscaled_ms,frame_start_seconds");
                    events.WriteLine("tick,eventId,entity,reason");
                    while(timer.Elapsed.TotalSeconds<duration)
                    {
                        double frameStart=timer.Elapsed.TotalSeconds;double now=Time.realtimeSinceStartupAsDouble;double frameMs=Math.Max(0,now-last)*1000;long before=profile.Total,ui=profile.Ui,presentation=profile.Presentation;
                        int ticks=clock.Advance(Math.Max(0,now-last),()=>{var advanced=soak?social.Step():driver.Step();if(!advanced.Advanced)throw new InvalidOperationException("M2 benchmark stopped before horizon");foreach(var e in advanced.Events)events.WriteLine($"{e.Tick},{e.Id},{e.EntityId},{e.Code}");});last=now;
                        if(ticks>0)host.RefreshState();double seconds=timer.Elapsed.TotalSeconds;bool warming=frameStart<warmup;
                        double logicMs=TownCpuProfile.Milliseconds(profile.Total-before);
                        int second=(int)seconds;if(!perSecond.ContainsKey(second))perSecond[second]=0;perSecond[second]+=logicMs;
                        if(!warming&&frameMs>0)frames.Add(frameMs);engineProfile.Sample(presented,warming);var memory=ProcessMemory.Read();
                        float renderScale=((UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)QualitySettings.renderPipeline).renderScale;
                        csv.WriteLine(string.Join(",",presented++,seconds.ToString("R",CultureInfo.InvariantCulture),frameMs.ToString("R",CultureInfo.InvariantCulture),Screen.width,Screen.height,renderScale.ToString("R",CultureInfo.InvariantCulture),1,warming,sim.CurrentTick,logicMs.ToString("R",CultureInfo.InvariantCulture),TownCpuProfile.Milliseconds(profile.Ui-ui).ToString("R",CultureInfo.InvariantCulture),TownCpuProfile.Milliseconds(profile.Presentation-presentation).ToString("R",CultureInfo.InvariantCulture),memory.Resident,memory.PrivateWorkingSet,(Time.unscaledDeltaTime*1000).ToString("R",CultureInfo.InvariantCulture),frameStart.ToString("R",CultureInfo.InvariantCulture)));
                        host.CameraController.Target=host.World.Position(new CellPos(18,32))+host.World.transform.TransformVector(new Vector3(Mathf.Sin((float)seconds*.025f)*38,0,Mathf.Cos((float)seconds*.02f)*24));
                        if(presented%300==0){csv.Flush();File.WriteAllText(Path.Combine(output,"progress.json"),SystemJson.Write(new{run,seconds,duration,tick=sim.CurrentTick,workers=host.State.Workers.Count,residents=TownPopulation.Total(host.State)}));}
                        if(soak&&ticks>0&&sim.CurrentTick%6000<ticks)
                        {
                            InvariantChecker.Validate(sim.Config,sim.Capture().State,true);
                            var dto=new SnapshotDto{Config=sim.Config,State=sim.Capture().State,LogicalHash=CanonicalStateWriter.Hex(sim.ComputeLogicalHash())};
                            byte[] bytes=SaveValidator.Envelope(dto);var restored=SaveValidator.Validate(bytes,dto.Config);
                            if(restored.LogicalHash!=dto.LogicalHash)throw new InvalidOperationException("M2 soak restore mismatch");
                            File.WriteAllBytes(Path.Combine(output,"checkpoint-"+sim.CurrentTick+".vlm"),bytes);
                        }
                        yield return null;
                    }
                }
                var sorted=frames.OrderByDescending(x=>x).ToArray();var end=sim.Capture().State;InvariantChecker.Validate(sim.Config,end,true);
                var measuredSeconds=Enumerable.Range((int)warmup,Math.Max(1,(int)timer.Elapsed.TotalSeconds-(int)warmup)).Select(second=>perSecond.TryGetValue(second,out double value)?value:0).ToArray();
                var result=new{run,initialHash,startTick,seconds=timer.Elapsed.TotalSeconds,warmup,frames=frames.Count,meanMs=frames.Average(),meanFps=1000/frames.Average(),p99Ms=sorted[Math.Max(0,sorted.Length-(int)Math.Ceiling(sorted.Length*.99))],onePercentLow=1000/sorted.Take(Math.Max(1,(int)Math.Ceiling(sorted.Length*.01))).Average(),logicMsPerSecondMean=measuredSeconds.Average(),logicMsPerSecondMaximum=measuredSeconds.Max(),tick=end.Tick,achievedTicksPerSecond=(end.Tick-310)/timer.Elapsed.TotalSeconds,workers=end.Workers.Count,residents=TownPopulation.Total(end),hash=CanonicalStateWriter.Hex(sim.ComputeLogicalHash()),engineProfile=engineProfile.Summary(),scopes=new{assignmentMs=TownCpuProfile.Milliseconds(profile.Assignment),walkingPathMs=TownCpuProfile.Milliseconds(profile.Paths),profile.PathCalls,invariantMs=TownCpuProfile.Milliseconds(profile.Invariants),serviceFinanceMoodMs=TownCpuProfile.Milliseconds(profile.Services),snapshotMs=TownCpuProfile.Milliseconds(profile.Snapshots),uiRefreshMs=TownCpuProfile.Milliseconds(profile.Ui),presentationRefreshMs=TownCpuProfile.Milliseconds(profile.Presentation),totalStepMs=TownCpuProfile.Milliseconds(profile.Total),visualMovementMs=host.World.PresentationStepMs,host.World.PresentationSubsteps,viewScopes=host.World.PresentationTimings.ToDictionary(p=>p.Key,p=>p.Value),navigationScopes=host.World.Traffic.Timings.ToDictionary(p=>p.Key,p=>p.Value),goalSearches=host.World.Traffic.GoalSearches.Values.OrderByDescending(p=>p.Milliseconds).Take(12).ToArray()}};
                if(soak&&(!social.Complete||end.Workers.Count!=300||TownPopulation.Total(end)!=1000))throw new InvalidOperationException("M2 soak: departure/recruitment/settlement or population incomplete");
                if(soak){File.WriteAllText(Path.Combine(output,"social-transitions.json"),SystemJson.Write(new{passed=social.Complete,social.Departed,social.Arrived,social.Settled,workers=end.Workers.Count,residents=TownPopulation.Total(end)}));File.WriteAllText(Path.Combine(output,"passenger-views.json"),SystemJson.Write(host.World.TownPassengerTransitionDiagnostics()));}
                runs.Add(result);host.Memory.Export(Path.Combine(output,"memory.csv"));
                File.WriteAllText(Path.Combine(output,soak?"soak.json":"performance.json"),SystemJson.Write(new{passed=runs.Count==count,quick,soak,socialScenario=soak?TownSoakDriver.Version:null,qualifiedTargetHardware=false,frameClock="Unity realtimeSinceStartupAsDouble consecutive coroutine starts; Unity unscaledDeltaTime recorded separately",protocol=soak?"7200 seconds real wall time, active HUD and routes; periodic save validation":quick?"5s warmup, 3x10s smoke; no FPS acceptance":"Three independent fixture resets, each 120s warmup plus 600s measurement",quality=medium?"Medium":"Low",fixture=TownLoadScenario.Version,seed=end.Seed,configHash=end.ConfigHash,unity=Application.unityVersion,os=SystemInfo.operatingSystem,cpu=SystemInfo.processorType,gpu=SystemInfo.graphicsDeviceName,graphics=SystemInfo.graphicsDeviceType.ToString(),graphicsVersion=SystemInfo.graphicsDeviceVersion,weather=host.Settings.Weather,cameraProfile="m2-load-orbit-v1",navigationProfile=host.World.Traffic.ProfileNavigation,ramMiB=SystemInfo.systemMemorySize,gpuMiB=SystemInfo.graphicsMemorySize,displayMode=Screen.fullScreenMode.ToString(),desktopWidth=Screen.currentResolution.width,desktopHeight=Screen.currentResolution.height,vsync=QualitySettings.vSyncCount,cap=Application.targetFrameRate,host.Memory.PeakResident,host.Memory.PeakPrivateWorkingSet,host.Memory.PeakPrivateCommit,memoryError=host.Memory.Error,scope="Walking paths are a subset of step scopes; UI refresh excludes render/GPU and input latency. Available machine observations; inspect every CSV dimension. Geometry qualification is separate.",runs}));
            }
            Application.Quit(0);
        }
    }
}
#endif
