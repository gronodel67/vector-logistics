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
    internal static class IndustryBenchmark
    {
        private static readonly string[] UltraPhases={"settlement","industry","bridge-water","weather","fire"};

        public static IEnumerator Run(GameHost host,string output,bool medium,bool quick,bool load,bool profiling,int speed,bool m4=false,bool neutral=false,bool withRival=false,bool activeStrategy=false)
        {
            if(UnityEngine.Rendering.GraphicsDeviceType.Null==SystemInfo.graphicsDeviceType)
                throw new InvalidOperationException("M3 benchmark requires graphics");
            var arguments=Environment.GetCommandLineArgs();
            bool wildlifeProfile=arguments.Contains("--m0-wildlife-profile");
            bool ultra=arguments.Contains("--m6-benchmark-ultra");
            const string referenceSwitch="--m6-benchmark-ultra-reference=";
            string reference=arguments.FirstOrDefault(arg=>arg.StartsWith(referenceSwitch,StringComparison.Ordinal))
                ?.Substring(referenceSwitch.Length);
            GraphicsPreset basePreset=medium?GraphicsPreset.Medium:GraphicsPreset.Low;
            if(reference!=null)
                basePreset=reference switch
                {
                    "Low"=>GraphicsPreset.Low,
                    "Medium"=>GraphicsPreset.Medium,
                    "High"=>GraphicsPreset.High,
                    _=>throw new InvalidOperationException("Ultra reference preset must be Low, Medium, or High")
                };
            bool ultraRoute=ultra||reference!=null;
            if(ultraRoute&&(!load||!m4||!withRival||!activeStrategy||ultra&&reference!=null))
                throw new InvalidOperationException("Choose one Ultra comparison preset and use the full event network with the active rival");
            Simulation source;
            if(load)
            {
                var events=m4?PresetCatalog.Get(EventRules.LoadPreset):null;
                if(events!=null)events.Events.Neutral=neutral;
                source=IndustryLoadScenario.Create(events);
                if(m4)
                {
                    var driver=new IndustryLoadDriver(source);
                    var tick=EventRules.FirstFireCheck(events,IndustryRules.LoadSeed)+events.Events.FireWarning;
                    while(source.CurrentTick<tick)
                    {
                        for(int i=0;i<20&&source.CurrentTick<tick;i++)driver.Step();
                        yield return null;
                    }
                }
            }
            else
            {
                var demo=new IndustryDemo(IndustryDifficulty.Easy,6,false,m4?EventRules.Config(IndustryDifficulty.Easy):null);
                while(demo.Simulation.Result==Outcome.Running&&demo.Simulation.Capture().State.Delivered==0)
                {
                    for(int i=0;i<90&&demo.Simulation.Result==Outcome.Running;i++)demo.Step();
                    if(demo.Simulation.CurrentTick%900==0)yield return null;
                }
                source=demo.Simulation;
            }
            var initial=source.Capture();
            var config=source.Config;
            RivalSnapshot initialRival=null;
            if(withRival&&(!load||activeStrategy))
            {
                var warmRival=RivalSession.Start(config,initial.State.Seed);
                while(!warmRival.Summary.Finished && warmRival.Summary.Tick<initial.State.Tick)
                {
                    warmRival.Advance(initial.State.Tick,120,double.PositiveInfinity);
                    yield return null;
                }
                initialRival=warmRival.Capture();
            }
            host.Settings.Quality=ultra?GraphicsPreset.High:basePreset;
            host.Settings.Width=ultraRoute?(wildlifeProfile?1920:2560):medium?1920:1280;
            host.Settings.Height=ultraRoute?(wildlifeProfile?1080:1440):medium?1080:720;
            host.Settings.VSync=!profiling&&(!ultraRoute||arguments.Contains("--m6-benchmark-vsync"));
            host.Settings.FrameLimit=0;
            host.Settings.Fullscreen=false;
            host.ApplySettings(!ultraRoute);
            Screen.SetResolution(host.Settings.Width,host.Settings.Height,false);
            double coldLoadSeconds=0;
            if(ultra)
            {
                var timer=Timer.StartNew();
                var loading=host.LoadDiagnosticUltra();
                while(!loading.IsCompleted)yield return null;
                loading.GetAwaiter().GetResult();
                coldLoadSeconds=timer.Elapsed.TotalSeconds;
            }

            int repetitions=ultraRoute||quick?1:3, warmup=quick?5:120, sample=quick?10:600;
            var runs=new List<object>();
            bool thresholdsPassed=true;
            for(int pass=1;pass<=repetitions;pass++)
            {
                var sim=Simulation.Restore(config,initial);
                var profile=profiling?new TownCpuProfile():null;
                sim.Profile=profile;
                host.InstallSimulation(sim);host.SetSpeed(speed);
                var route=ultraRoute?UltraRoute(host,initial.State):null;
                var quiet=wildlifeProfile?FindQuietCameraTarget(initial.State):null;
                host.World.Traffic.ProfileNavigation=profiling;
                var driver=load?new IndustryLoadDriver(sim):null;
                var rival=initialRival==null?null:RivalSession.Restore(config,initialRival);
                var loadRival=withRival&&load&&!activeStrategy?Simulation.Restore(config,initial):null;
                var rivalDriver=loadRival==null?null:new IndustryLoadDriver(loadRival);
                Action step=load?(Action)(()=>driver.Step()):()=>sim.Step();
                var clock=new FixedTickClock();
                clock.SetSpeed(speed);
                var times=new List<double>();
                double start=Time.realtimeSinceStartupAsDouble,last=start,logicMs=0,rivalMs=0;
                int steps=0,rivalSteps=0;
                long peakLag=0;
                long wildlifeTicks=0,wildlifeAllocated=0,previousWildlifeTicks=0,previousWildlifeAllocated=0;
                int wildlifePeak=0,wildlifeSamples=0;
                bool dimensions=true;
                using var engine=new TownFrameProfile(profiling,output,pass);
                using(var csv=new StreamWriter(Path.Combine(output,$"frames-{pass}.csv")))
                {
                    string header=withRival?"frame,tick,milliseconds,width,height,logicMilliseconds,rivalTick,rivalMilliseconds":"frame,tick,milliseconds,width,height,logicMilliseconds";
                    if(ultraRoute)header+=",phase,weather,fire,renderScale";
                    if(wildlifeProfile)header+=",wildlifeMilliseconds,wildlifeAllocatedBytes,wildlifeCrows,wildlifeDeer";
                    csv.WriteLine(header);
                    while(last-start<warmup+sample)
                    {
                        yield return null;
                        double now=Time.realtimeSinceStartupAsDouble;
                        double dt=now-last;
                        if(dt<=0)continue;
                        last=now;
                        int phaseIndex=0;
                        float wildlifeTime=quiet.HasValue?Mathf.Clamp01((float)((now-start-warmup)/sample)):0;
                        if(quiet.HasValue&&wildlifeTime<.55f)
                        {
                            float angle=host.World.InitialYaw+(float)(now-start)*1.5f;
                            var outward=Quaternion.Euler(0,angle,0)*Vector3.forward;
                            var point=host.World.Position(quiet.Value)+outward*Mathf.Lerp(19,-22,wildlifeTime/.55f);
                            host.CameraController.Center(point);
                            host.CameraController.Distance=43;
                            host.CameraController.Yaw=angle;
                        }
                        else if(ultraRoute)
                        {
                            float phaseProgress=Mathf.Clamp((float)((now-start-warmup)/sample)*route.Length,0,route.Length-.001f);
                            phaseIndex=(int)phaseProgress;
                            var startPoint=route[Math.Max(0,phaseIndex-1)];
                            var point=Vector3.Lerp(startPoint,route[phaseIndex],Mathf.SmoothStep(0,1,(phaseProgress-phaseIndex)*3));
                            host.CameraController.Center(point);
                            host.CameraController.Distance=90;
                            host.CameraController.Yaw=host.World.InitialYaw+(float)(now-start)*.2f;
                        }
                        else if(load)
                        {
                            CenterLoadCamera(host,initial.State,now-start);
                            if(quiet.HasValue)host.CameraController.Distance=105;
                        }
                        else
                        {
                            float phase=(float)(now-start)*.045f;
                            var terrain=host.World.LocalPoint(new Vector3(92+Mathf.Sin(phase)*62,2,66+Mathf.Cos(phase)*32));
                            host.CameraController.Center(terrain);
                            host.CameraController.Yaw=host.World.InitialYaw+phase*22;
                        }
                        var timer=Timer.StartNew();
                        long beforeTick=sim.CurrentTick;
                        clock.Advance(dt,step);
                        int advanced=(int)(sim.CurrentTick-beforeTick);
                        timer.Stop();
                        if(advanced>0)host.RefreshState();
                        var other=Timer.StartNew();
                        int rivalAdvanced=0;
                        if(rival!=null)rivalAdvanced=rival.Advance(sim.CurrentTick,4,2);
                        if(rivalDriver!=null)
                            while(loadRival.CurrentTick<sim.CurrentTick && rivalAdvanced<4 && other.Elapsed.TotalMilliseconds<2 &&
                                loadRival.Result==Outcome.Running)
                            {
                                rivalDriver.Step();
                                rivalAdvanced++;
                            }
                        other.Stop();
                        bool warming=now-start<warmup;
                        engine.Sample(Time.frameCount,warming);
                        var fauna=host.World.Wildlife;
                        long faunaCpu=(fauna?.ProfileTicks??0)-previousWildlifeTicks;
                        long faunaGc=(fauna?.ProfileAllocated??0)-previousWildlifeAllocated;
                        previousWildlifeTicks+=faunaCpu;
                        previousWildlifeAllocated+=faunaGc;
                        if(warming)continue;
                        double ms=dt*1000;
                        times.Add(ms);logicMs+=timer.Elapsed.TotalMilliseconds;steps+=advanced;
                        long rivalTick=loadRival?.CurrentTick??rival?.Summary.Tick??0;
                        if(withRival)
                        {
                            rivalMs+=other.Elapsed.TotalMilliseconds;rivalSteps+=rivalAdvanced;
                            peakLag=Math.Max(peakLag,sim.CurrentTick-rivalTick);
                        }
                        dimensions&=Screen.width==host.Settings.Width&&Screen.height==host.Settings.Height;
                        string row=FormattableString.Invariant($"{times.Count},{sim.CurrentTick},{ms:F5},{Screen.width},{Screen.height},{timer.Elapsed.TotalMilliseconds:F5}");
                        if(withRival)row+=FormattableString.Invariant($",{rivalTick},{other.Elapsed.TotalMilliseconds:F5}");
                        if(ultraRoute)row+=FormattableString.Invariant($",{UltraPhases[phaseIndex]},{host.Weather.Current.Kind},{host.State.Events?.Fire?.Phase},{PlayerBenchmarkReport.CurrentRenderScale():F3}");
                        if(wildlifeProfile)
                        {
                            int crows=fauna?.ActiveCrows??0,deer=fauna?.ActiveDeer??0;
                            wildlifeTicks+=faunaCpu;wildlifeAllocated+=faunaGc;wildlifeSamples++;
                            wildlifePeak=Math.Max(wildlifePeak,crows+deer);
                            row+=FormattableString.Invariant($",{faunaCpu*1000.0/Timer.Frequency:F5},{faunaGc},{crows},{deer}");
                        }
                        csv.WriteLine(row);
                    }
                }
                double elapsed=times.Sum()/1000;
                double average=elapsed>0?times.Count/elapsed:0;
                var ordered=times.OrderBy(x=>x).ToArray();
                int tail=Math.Max(1,(int)Math.Ceiling(ordered.Length*.01));
                double low=ordered.Length>0?1000/ordered.Skip(Math.Max(0,ordered.Length-tail)).Average():0;
                double p99=ordered.Length>0?ordered[(int)Math.Ceiling(ordered.Length*.99)-1]:0;
                double cpu=elapsed>0?(logicMs+rivalMs)/elapsed:0;
                bool measured=dimensions&&times.Count>0;
                bool fps=measured&&average>=(ultra||medium?60:30)&&low>=(ultra?45:medium?48:24)&&(!ultra||p99<=25);
                bool cadence=measured&&steps>=Math.Floor(elapsed*10*speed)-1;
                bool budget=measured&&(ultra||speed!=1||medium||cpu<=300);
                thresholdsPassed&=fps&&cadence&&budget;
                object timings=profile==null?null:new{
                    engine=engine.Summary(),stepMs=TownCpuProfile.Milliseconds(profile.Total),snapshotMs=TownCpuProfile.Milliseconds(profile.Snapshots),
                    uiMs=TownCpuProfile.Milliseconds(profile.Ui),refreshMs=TownCpuProfile.Milliseconds(profile.Presentation),
                    movementMs=host.World.PresentationStepMs,view=host.World.PresentationTimings,navigation=host.World.Traffic.Timings
                };
                runs.Add(new{pass,frames=times.Count,elapsed,measured,average,onePercentLow=low,p99Ms=p99,logicMsPerSecond=cpu,steps,
                    playerMsPerSecond=elapsed>0?logicMs/elapsed:0,rivalMsPerSecond=elapsed>0?rivalMs/elapsed:0,
                    rivalTicksPerSecond=elapsed>0?rivalSteps/elapsed:0,peakLag,
                    ticksPerSecond=elapsed>0?steps/elapsed:0,clock.BacklogSeconds,timings,
                    wildlife=wildlifeProfile?new{disabled=host.World.Wildlife==null,samples=wildlifeSamples,peak=wildlifePeak,
                        quietCell=quiet.HasValue?new[]{quiet.Value.X,quiet.Value.Y}:null,
                        cpuMilliseconds=wildlifeTicks*1000.0/Timer.Frequency,allocatedBytes=wildlifeAllocated}:null,
                    sim.CurrentTick,fps,cadence,budget,initial=IndustryLoadAudit.Counts(initial.State),final=IndustryLoadAudit.Counts(sim.Capture().State)});
            }
            long measuredPeak=withRival&&Application.platform==RuntimePlatform.WindowsPlayer?host.Memory.PeakPrivateWorkingSet:host.Memory.PeakResident;
            bool memoryBudget=measuredPeak>0&&measuredPeak<=(ultra?16L:2L)*1024*1024*1024;
            thresholdsPassed&=memoryBudget;
            File.WriteAllText(Path.Combine(output,"performance.json"),SystemJson.Write(new{
                passed=thresholdsPassed&&!profiling&&!ultraRoute,quick,profiling,speed,memoryBudget,withRival,activeStrategy,scope=load?"Full standalone industry network":"Compact standalone industry route",warmupSeconds=warmup,sampleSeconds=sample,runs,
                ultraDiagnostic=ultra,comparisonReference=reference,pilot=host.ActiveUltraPilot,coldLoadSeconds,
                vramCounter=ultra?"unavailable":null,boundUltraVisuals=ultra?host.World.UltraBoundVisuals():null,
                width=host.Settings.Width,height=host.Settings.Height,vsync=QualitySettings.vSyncCount,cap=Application.targetFrameRate,
                appliedPreset=host.AppliedGraphicsPreset.ToString(),requestedPreset=host.RequestedGraphicsPreset.ToString(),
                presetFailure=host.GraphicsPresetFailure,renderScale=PlayerBenchmarkReport.CurrentRenderScale(),
                windowMode=Screen.fullScreenMode.ToString(),
                seed=initial.State.Seed,configHash=initial.State.ConfigHash,buildId=host.Content.BuildId,
                cpu=SystemInfo.processorType,gpu=SystemInfo.graphicsDeviceName,os=SystemInfo.operatingSystem,
                graphics=SystemInfo.graphicsDeviceType.ToString(),host.Memory.PeakResident,host.Memory.PeakPrivateWorkingSet
            }));
            Application.Quit(((profiling||ultraRoute)?runs.Count==repetitions&&runs.Count>0:thresholdsPassed)?0:1);
        }

        internal static CellPos? FindQuietCameraTarget(GameState state)
        {
            CellPos? best=null;
            int minimum=int.MaxValue;
            var loadCenter=new CellPos(38,46);
            for(int z=11;z<state.WorldSize-10;z+=3)
            for(int x=11;x<state.WorldSize-10;x+=3)
            {
                var candidate=new CellPos(x,z);
                int distance=CellPos.Distance(candidate,loadCenter);
                if(distance>=minimum)continue;
                var surface=state.Cells[state.Index(candidate)];
                if(surface.Surface!=Surface.Ground||surface.HeightDm<4||EventRules.ClosedCell(state,candidate))continue;
                bool forest=false;
                int ground=0;
                for(int dz=-3;dz<=3;dz++)
                for(int dx=-3;dx<=3;dx++)
                {
                    var cell=state.Cells[state.Index(new CellPos(x+dx,z+dz))];
                    forest|=cell.Surface==Surface.Forest;
                    if(cell.Surface==Surface.Ground&&Math.Abs(cell.HeightDm-surface.HeightDm)<5)ground++;
                }
                if(!forest||ground<28||state.Buildings.Any(b=>b.Stage!=Stage.Cancelled&&CellPos.Distance(candidate,b.Access)<9)||
                    state.Roads.Any(r=>CellPos.Distance(candidate,r.A)<6||CellPos.Distance(candidate,r.B)<6))continue;
                best=candidate;minimum=distance;
            }
            return best;
        }

        private static Vector3[] UltraRoute(GameHost host,GameState state)
        {
            Vector3 Near(BuildingKind kind)=>host.World.Position(state.Buildings.First(building=>building.Kind==kind&&building.Stage==Stage.Ready).Origin);
            var bridge=state.Freight.Links.First(link=>link.Bridge&&link.Mode==TransportMode.Rail);
            var bank=(host.World.Position(bridge.A)+host.World.Position(bridge.B))*.5f;
            Vector3 fire=state.Events?.Fire==null?bank:host.World.Position(state.Events.Fire.Center);
            return new[]{Near(BuildingKind.Residence),Near(BuildingKind.Sawmill),bank,
                Vector3.Lerp(bank,fire,.45f),fire};
        }

        internal static void CenterLoadCamera(GameHost host, GameState world, double time)
        {
            var bridge=world.Freight.Links.First(link=>link.Bridge&&link.Mode==TransportMode.Rail);
            float phase=(float)time/25;
            var point=new Vector3(150+Mathf.Sin(phase)*85,2,186+Mathf.Sin(phase*1.3f)*128);
            float coast=Mathf.SmoothStep(0,1,Mathf.Max(0, -Mathf.Cos(phase*.5f) * 2 - 1));
            var bank=new Vector3((bridge.A.X+bridge.B.X)*2,2,(bridge.A.Y+bridge.B.Y)*2);
            host.CameraController.Center(host.World.LocalPoint(Vector3.Lerp(point,bank,coast)));
            host.CameraController.Yaw=host.World.InitialYaw+(float)time*1.5f;
        }
    }
}
#endif
