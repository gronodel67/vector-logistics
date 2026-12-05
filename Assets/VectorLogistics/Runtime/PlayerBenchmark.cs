using System;
using UnityEngine;
using UnityEngine.InputSystem;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Runtime
{
    internal sealed class PlayerBenchmark
    {
        // Real-time pacing and the tick horizon at each camera waypoint.
        private static readonly int[] Ends={130,1440,3500,5600,8650,BenchmarkScenario.FinalTick};
        private static readonly float[] Lengths={9,19,21,20,24,30};
        private static readonly (int x,int z,float distance,float yaw)[] Waypoints={
            (26,36,168,-38),(10,16,92,-29),(17,17,69,-49),(29,31,96,-62),
            (38,20,92,-13),(33,22,105,3),(25,22,150,-32)
        };
        private const float NominalSeconds=123;
        private const int MaxTicksPerFrame=24;
        private readonly GameHost host;
        private readonly IndustryDemo demo;
        private readonly GameplayAudio audio;
        private readonly SessionCalendar calendar;
        private GameState state;
        private RegionalEvent incident;
        private int phase, nextPresentationTick;
        private float phaseProgress;
        private double previousFrame, warmup, phaseElapsed, completedSeconds;
        private bool finalFrame, interrupted;

        internal PlayerBenchmarkReport Report {get;}
        internal bool Complete {get;private set;}
        internal GameConfig Config=>demo.Simulation.Config;
        internal GameState State=>state;

        internal PlayerBenchmark(GameHost host)
        {
            this.host=host;
            Report=new PlayerBenchmarkReport(host,Ends.Length);
            demo=BenchmarkScenario.Create();
            audio=new GameplayAudio(host,Config);
            state=demo.Simulation.GetSnapshot().State;
            calendar=new SessionCalendar(CalendarMetadata.FromStart(
                new DateTimeOffset(2026,11,3,7,30,0,TimeSpan.Zero),CalendarOrigin.TestClock));
        }

        internal void Begin()
        {
            host.World.SimulationSpeed=4;
            audio.Reset(state);
            PositionCamera(0);
            host.CameraController.Snap();
        }

        internal void RebaseClock()=>previousFrame=0;

        internal void Update(bool pause)
        {
            var world=host.World;
            world.Paused=pause||Complete;
            if(Complete)return;
            double now=Time.realtimeSinceStartupAsDouble;
            double delta=previousFrame>0?now-previousFrame:0;
            previousFrame=pause?0:now;
            if(pause||interrupted)
            {
                interrupted=pause;
                host.Ui.SetBenchmarkProgress(phase,Progress,pause,incident);
                return;
            }
            if(!Report.DisplayMatches())
            {
                host.ClosePlayerBenchmark("benchmark.displayChanged");
                return;
            }
            if(warmup<2)
            {
                warmup+=delta;
                return;
            }

            Report.Record(delta,Progress,phase);
            if(finalFrame)
            {
                Complete=true;
                world.Paused=true;
                host.Audio.Feedback(SfxId.ui_confirm,4);
                host.Ui.Show("benchmarkResults");
                return;
            }
            phaseElapsed=Math.Min(Lengths[phase],phaseElapsed+delta);
            int start=phase==0?0:Ends[phase-1];
            int end=Ends[phase];
            double fraction=phaseElapsed/Lengths[phase];
            long target=start+(long)Math.Floor((end-start)*fraction);
            long current=demo.Simulation.CurrentTick;
            for(int tick=0;tick<MaxTicksPerFrame&&demo.Simulation.CurrentTick<target;tick++)
            {
                var result=demo.Step();
                if(result.Outcome!=Outcome.Running&&result.Tick<BenchmarkScenario.FinalTick)
                    throw new InvalidOperationException($"Benchmark ended early at tick {result.Tick}: {result.Outcome}");
                audio.Observe(result);
            }
            if(demo.Simulation.CurrentTick!=current&&
                (demo.Simulation.CurrentTick>=nextPresentationTick||demo.Simulation.CurrentTick==end))
            {
                state=demo.Simulation.GetSnapshot().State;
                world.Present(state);
                audio.Capture(state);
                incident=null;
                foreach(var item in EventRules.Records(state.Events))
                {
                    if(item.Phase==RegionalEventPhase.Warning)incident??=item;
                    if(EventRules.Active(item)){incident=item;break;}
                }
                nextPresentationTick=(int)state.Tick+9;
            }
            phaseProgress=(float)Math.Min(fraction,(demo.Simulation.CurrentTick-start)/(double)(end-start));
            PositionCamera(phaseProgress);
            host.Ui.SetBenchmarkProgress(phase,Progress,false,incident);
            if(phaseElapsed<Lengths[phase]||demo.Simulation.CurrentTick!=end)return;
            if(phase==Ends.Length-1){finalFrame=true;return;}
            completedSeconds+=Lengths[phase];
            phase++;
            phaseElapsed=0;
            phaseProgress=0;
        }

        private float Progress => (float)((completedSeconds+phaseProgress*Lengths[phase])/NominalSeconds);

        private void PositionCamera(float fraction)
        {
            var from=Waypoints[phase];
            var to=Waypoints[phase+1];
            var world=host.World;
            var camera=host.CameraController;
            float blend=Mathf.SmoothStep(0,1,fraction);
            var focus=world.LocalPoint(new Vector3(Mathf.Lerp(from.x,to.x,blend)*4,2,Mathf.Lerp(from.z,to.z,blend)*4));
            camera.Center(focus);
            camera.Distance=Mathf.Lerp(from.distance,to.distance,blend);
            camera.Yaw=world.InitialYaw+Mathf.Lerp(from.yaw,to.yaw,blend);
        }

        internal void Present(bool suspended)
        {
            int motion=host.Settings.Animations;
            if(motion==0&&(host.Settings.ReducedMotion||UiTheme.SystemReduced))motion=1;
            // The world clock and weather advance from the same benchmark simulation tick.
            double tick=demo.Simulation.CurrentTick;
            var weather=host.Weather.Present(state.Seed,tick,host.World,host.CameraController,
                Report.Weather,Report.Medium,motion);
            host.DayNight.Apply(calendar.PhaseAt(tick),weather,Report.Medium,motion==0);
            host.Audio.SetContext(false,Complete?Outcome.Won:Outcome.Running,state.Events);
            audio.Frame(state,weather,false,host.World.Paused,suspended);
        }
    }

    public sealed partial class GameHost
    {
        internal PlayerBenchmark ActiveBenchmark {get;private set;}
        private WorldView suspendedBenchmarkWorld, benchmarkWorld;
        private Vector3 benchmarkReturnTarget;
        private float benchmarkReturnDistance, benchmarkReturnYaw, benchmarkReturnLimit;
        private bool benchmarkReturnInput;

        internal void StartPlayerBenchmark()
        {
            if(IoBusy||quitting||returningToMenu||GraphicsChanging)
            {
                Ui.Toast(L.Text("save.busy"));
                return;
            }
            if(ActiveBenchmark!=null)
            {
                if(!ActiveBenchmark.Complete)return;
                ClosePlayerBenchmark();
            }
            try
            {
                ActiveBenchmark=new PlayerBenchmark(this);
                suspendedBenchmarkWorld=World;
                benchmarkReturnTarget=CameraController.Target;
                benchmarkReturnDistance=CameraController.Distance;
                benchmarkReturnYaw=CameraController.Yaw;
                benchmarkReturnLimit=CameraController.MapLimit;
                benchmarkReturnInput=CameraController.InputBlocked;

                benchmarkWorld=new GameObject("Benchmark world").AddComponent<WorldView>();
                benchmarkWorld.Initialize(Content,ActiveBenchmark.State,ActiveBenchmark.Config);
                ApplyWorldGraphics(benchmarkWorld);
                suspendedBenchmarkWorld.gameObject.SetActive(false);
                World=benchmarkWorld;
                CameraController.GroundSampler=World.GroundHeight;
                CameraController.MapLimit=(ActiveBenchmark.State.WorldSize-1)*4;
                CameraController.InputBlocked=true;
                Weather.ResetWeather();
                sfx?.Suspend();
                ActiveBenchmark.Begin();
                Ui.ClearNotifications();
                Ui.Rebuild();
                Ui.Show("benchmarkRun");
            }
            catch(Exception error)
            {
                Debug.LogWarning("Player benchmark: "+error);
                ClosePlayerBenchmark("benchmark.failed");
            }
        }

        internal void ClosePlayerBenchmark(string notice=null)
        {
            ActiveBenchmark=null;
            if(benchmarkWorld!=null)
            {
                benchmarkWorld.gameObject.SetActive(false);
                Destroy(benchmarkWorld.gameObject);
                benchmarkWorld=null;
            }
            if(suspendedBenchmarkWorld!=null)
            {
                World=suspendedBenchmarkWorld;
                suspendedBenchmarkWorld=null;
                World.gameObject.SetActive(true);
                CameraController.GroundSampler=World.GroundHeight;
                CameraController.MapLimit=benchmarkReturnLimit;
                CameraController.Target=benchmarkReturnTarget;
                CameraController.Yaw=benchmarkReturnYaw;
                CameraController.Distance=benchmarkReturnDistance;
                CameraController.InputBlocked=benchmarkReturnInput;
                CameraController.Snap();
                Weather.ResetWeather();
                Audio.ResetAfterLoad();
                Audio.SetListener(World,CameraController);
                clockTime=HostSuspension.NowSeconds;
                Ui.Rebuild();
            }
            Ui.ReturnFromBenchmark();
            if(notice!=null)Ui.Toast(L.Text(notice));
        }

        private void UpdatePlayerBenchmark()
        {
            var keyboard=Keyboard.current;
            if(keyboard?.escapeKey.wasPressedThisFrame==true)
            {
                Audio.Gesture(Ui.Close);
                return;
            }
            if(keyboard?.tabKey.wasPressedThisFrame==true)CycleUiFocus(keyboard.shiftKey.isPressed);
            Ui.Tick();
            try{ActiveBenchmark.Update(SystemSuspended||audioFocusLost);}
            catch(Exception error)
            {
                Debug.LogWarning("Player benchmark: "+error);
                ClosePlayerBenchmark("benchmark.failed");
            }
        }
    }
}
