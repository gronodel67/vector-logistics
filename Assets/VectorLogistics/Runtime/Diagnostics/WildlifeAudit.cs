#if UNITY_EDITOR || VL_INTERNAL_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Runtime
{
    internal sealed class WildlifeAudit : MonoBehaviour
    {
        internal void Initialize(GameHost host,string output,string[] args)=>StartCoroutine(Run(host,output,args));

        private IEnumerator Run(GameHost host,string output,string[] args)
        {
            host.HarnessMode=true;
            host.Settings.Quality=args.Contains("--m0-profile=Low")?GraphicsPreset.Low:
                args.Contains("--m0-profile=Medium")?GraphicsPreset.Medium:GraphicsPreset.High;
            host.Settings.Width=1280;host.Settings.Height=720;host.Settings.Animations=0;
            host.Settings.ReducedMotion=false;host.Settings.Weather=false;
            host.ApplyDiagnosticSettings();
            if(args.Contains("--m0-wildlife-sfx"))
            {
                yield return RunAudio(host,output,args.Contains("--m0-wildlife-sfx-muted"));
                yield break;
            }
            bool ultra=args.Contains("--m0-wildlife-ultra");
            if(ultra)
            {
                var loading=host.LoadDiagnosticUltra();
                while(!loading.IsCompleted)yield return null;
                loading.GetAwaiter().GetResult();
            }
            var runs=new List<object>();
            bool disabled=args.Contains("--m0-no-wildlife");
            bool positive=WildlifePresentation.PositiveControl();
            bool passed=positive&&(!ultra||host.AppliedGraphicsPreset==GraphicsPreset.Ultra);
            object[] geometry=null;
            object[] skinning=null;
            object qualityCycle=null;
            LoadedWildlifeCheck loadedWorld=null;
            bool recordMotion=args.Contains("--m0-wildlife-motion");
            bool inspectSkinning=args.Contains("--m0-wildlife-skinning");
            var motionFrames=new List<object>();
            foreach(uint seed in new uint[]{20261101,42,187})
            {
                host.NewGame(seed);host.Ui.Close();host.SetSpeed(0);
                var world=host.World;
                var fauna=world.Wildlife;
                world.ManualPresentation=true;
                if(fauna?.Ready==true&&geometry==null)
                    geometry=new[]{fauna.GeometryForAudit(true),fauna.GeometryForAudit(false)};
                if(inspectSkinning&&fauna?.Ready==true&&skinning==null)
                {
                    skinning=new[]{fauna.SkinningForAudit(true,out bool crowFits),fauna.SkinningForAudit(false,out bool deerFits)};
                    passed&=crowFits&&deerFits;
                }
                var checkpoints=new List<object>();
                var camera=host.CameraController;
                camera.Distance=52;
                var initial=host.Simulation.ComputeLogicalHash();
                for(int phase=0;phase<3;phase++)
                {
                    int speed=1<<phase;
                    host.SetSpeed(speed);
                    for(int step=0;step<1200;step++)
                    {
                        world.Paused=false;world.SimulationSpeed=speed;
                        if(step%6==0)
                        {
                            host.Simulation.Step(true);
                            host.RefreshState();
                        }
                        if(step%240==0)
                        {
                            var offset=Quaternion.Euler(0,step*.3f+phase*40,0)*Vector3.forward*(45+step*.035f);
                            camera.SnapTo(world.InitialFocus+offset);
                        }
                        world.StepPresentationFrame(.05f);
                        if(recordMotion&&step%10==0)
                            motionFrames.Add(new{seed,speed,seconds=step*.05f,tick=host.Simulation.CurrentTick,animals=fauna?.Sample()});
                        if(step%60==0)yield return null;
                    }
                    var positions=SystemJson.Write(fauna?.Sample());
                    world.Paused=true;
                    for(int frame=0;frame<6;frame++)world.StepPresentationFrame(.05f);
                    bool pausePreserved=SystemJson.Write(fauna?.Sample())==positions;
                    passed&=pausePreserved;
                    checkpoints.Add(new{speed,tick=host.Simulation.CurrentTick,hash=host.Simulation.ComputeLogicalHash(),
                        pausePreserved,animals=fauna?.Sample(),actors=world.Traffic.Agents.Select(actor=>new{actor.Id,
                            position=new[]{actor.Position.x,actor.Position.y},goal=new[]{actor.Goal.x,actor.Goal.y},actor.Yaw}).ToArray()});
                }
                host.SetSpeed(0);
                if(fauna!=null)
                {
                    foreach(bool crow in new[]{true,false})
                    {
                        if(!fauna.Locate(crow,out var at))continue;
                        camera.Distance=8;camera.SnapTo(at);
                        yield return null;yield return new WaitForEndOfFrame();
                        string name=(crow?"crow":"roe-deer")+"-"+seed;
                        ScreenCapture.CaptureScreenshot(Path.Combine(output,name+".png"));
                        yield return null;
                    }
                    if(ultra&&qualityCycle==null&&fauna.Sample().Length>0)
                    {
                        var before=SystemJson.Write(fauna.Sample());
                        var catalog=host.CurrentCatalogVersion;
                        host.SelectGraphicsPreset(GraphicsPreset.High);
                        bool highPreview=host.GraphicsPreview&&host.AppliedGraphicsPreset==GraphicsPreset.High&&
                            before==SystemJson.Write(fauna.Sample());
                        host.CancelGraphics(false);
                        bool cancelled=host.AppliedGraphicsPreset==GraphicsPreset.Ultra&&host.CurrentCatalogVersion==catalog&&
                            before==SystemJson.Write(fauna.Sample());
                        host.SelectGraphicsPreset(GraphicsPreset.High);
                        host.ConfirmGraphics();
                        bool highConfirmed=host.AppliedGraphicsPreset==GraphicsPreset.High&&
                            before==SystemJson.Write(fauna.Sample())&&host.CurrentPackageConsumerCount==0;
                        var applying=host.LoadDiagnosticUltra();
                        while(!applying.IsCompleted)yield return null;
                        applying.GetAwaiter().GetResult();
                        bool restored=host.AppliedGraphicsPreset==GraphicsPreset.Ultra&&host.CurrentCatalogVersion==catalog&&
                            before==SystemJson.Write(fauna.Sample())&&world.VerifyUltraTargetReady(out _);
                        qualityCycle=new{highPreview,cancelled,highConfirmed,restored,animals=fauna.Sample().Length};
                        passed&=highPreview&&cancelled&&highConfirmed&&restored;
                    }
                }
                passed&=disabled?fauna==null:fauna!=null&&fauna.Spawned>0&&fauna.Reached>0&&fauna.Intersections==0&&fauna.Removed==0;
                runs.Add(new{seed,initial,checkpoints,habitats=fauna?.HabitatCount,spawned=fauna?.Spawned,
                    checkedVolumes=fauna?.Checked,detours=fauna?.Detoured,reached=fauna?.Reached,exited=fauna?.Exited,
                    blocked=fauna?.Blocked,intersections=fauna?.Intersections,emergencyRemovals=fauna?.Removed,
                    peak=fauna?.Peak,crowClips=fauna?.ClipMaskCrow,deerClips=fauna?.ClipMaskDeer});
                if(inspectSkinning&&seed==42&&fauna!=null)
                {
                    loadedWorld=new LoadedWildlifeCheck();
                    yield return CheckLoadedWorld(host,world,loadedWorld);
                }
            }
            object fixture=null;
            if(!disabled)
            {
                host.NewGame(20261101);host.Ui.Close();host.SetSpeed(0);
                var world=host.World;
                world.ManualPresentation=true;
                var fauna=world.Wildlife;
                var unsuitable=new WildlifePresentation(world,Camera.main);
                var emptyHabitat=host.Simulation.Capture().State;
                for(int i=0;i<emptyHabitat.Cells.Length;i++)emptyHabitat.Cells[i].Surface=Surface.Water;
                unsuitable.Initialize(emptyHabitat);
                unsuitable.SetQuality(GraphicsPreset.Low,null);
                unsuitable.Step(.2f,false,0);
                bool unsuitablePassed=unsuitable.HabitatCount==0&&unsuitable.Spawned==0;
                bool prepared=fauna!=null&&fauna.StartDetourFixture();
                if(prepared)
                {
                    host.CameraController.Distance=8;
                    fauna.Locate(false,out var at);
                    host.CameraController.SnapTo(at);
                    var near=world.CellAt(at);
                    world.Preview(near,BuildingKind.Warehouse,0,true,true);
                    for(int i=0;i<320&&fauna.Reached==0;i++)
                    {
                        world.Paused=false;world.StepPresentationFrame(.05f);
                        if(i%30==0)yield return null;
                    }
                    world.Preview(near,BuildingKind.Warehouse,0,false,false);
                }
                bool detourPassed=prepared&&fauna.Reached>0&&fauna.Intersections==0&&fauna.Removed==0;
                int routineIntersections=fauna?.Intersections??0,routineRemovals=fauna?.Removed??0;
                bool trotObserved=(fauna?.ClipMaskDeer&8)==8;
                bool motionSettingPassed=detourPassed&&fauna.RunMotionSettingFixture();
                bool suddenObstaclePassed=detourPassed&&fauna.RunSuddenObstacleFixture(host.State);
                fixture=new{unsuitablePassed,prepared,detourPassed,detours=fauna?.Detoured,reached=fauna?.Reached,
                    intersections=routineIntersections,emergencyRemovals=routineRemovals,
                    trotObserved,motionSettingPassed,suddenObstaclePassed,forcedRemovals=(fauna?.Removed??0)-routineRemovals};
                passed&=unsuitablePassed&&detourPassed&&motionSettingPassed&&suddenObstaclePassed;
            }
            passed&=!ultra||qualityCycle!=null;
            if(recordMotion)
                File.WriteAllText(Path.Combine(output,"wildlife-motion.json"),SystemJson.Write(new{
                    build=host.Content.BuildId,stepSeconds=.05f,sampleSeconds=.5f,frames=motionFrames}));
            if(inspectSkinning)
                passed&=skinning!=null&&loadedWorld?.passed==true;
            File.WriteAllText(Path.Combine(output,"wildlife-audit.json"),SystemJson.Write(new{
                build=host.Content.BuildId,api=SystemInfo.graphicsDeviceType.ToString(),quality=host.AppliedGraphicsPreset.ToString(),
                catalogVersion=host.CurrentCatalogVersion,disabled,positive,passed,runs,fixture,geometry,qualityCycle,skinning,loadedWorld}));
            Application.Quit(passed?0:1);
        }

        private IEnumerator RunAudio(GameHost host,string output,bool muted)
        {
            host.Settings.Music=0;
            host.Settings.Sfx=muted?0:100;
            host.Audio.Apply(host.Settings);
            host.NewGame(20261101);
            host.Ui.Close();
            var world=host.World;
            var fauna=world.Wildlife;
            var camera=host.CameraController;
            world.ManualPresentation=true;
            camera.Distance=23;
            var checkpoints=new List<object>();
            var interval=new WaitForSecondsRealtime(.03f);
            bool fixturePrepared=false;
            bool alertPrepared=false;
            bool quietAtPause=true;
            for(int stage=0;stage<3;stage++)
            {
                int speed=1<<stage;
                host.SetSpeed(speed);
                bool crow=stage==0;
                if(stage==2)fixturePrepared=PrepareDeer(false);
                int steps=stage==0?840:stage==1?440:320;
                for(int step=0;step<steps;step++)
                {
                    if(stage==2&&step==95)alertPrepared=PrepareDeer(true);
                    if(stage==2&&step==118)world.Preview(default,BuildingKind.Warehouse,0,false,false);
                    if(step%6==0)
                    {
                        host.Observe(host.Simulation.Step(true));
                        host.RefreshState();
                    }
                    if(step%4==0&&fauna.Locate(crow,out var at))camera.SnapTo(at);
                    world.StepPresentationFrame(.05f);
                    yield return interval;
                }
                host.SetSpeed(0);
                yield return new WaitForSecondsRealtime(.3f);
                quietAtPause&=host.GetComponents<AudioSource>().All(source=>!source.isPlaying||
                    !source.clip.name.StartsWith("wildlife_",StringComparison.Ordinal));
                checkpoints.Add(new{speed,tick=host.Simulation.CurrentTick,hash=host.Simulation.ComputeLogicalHash()});
            }
            bool passed=fixturePrepared&&alertPrepared&&quietAtPause&&fauna.ClipMaskCrow!=0&&fauna.ClipMaskDeer!=0;
            File.WriteAllText(Path.Combine(output,"wildlife-sfx.json"),SystemJson.Write(new{
                build=host.Content.BuildId,api=SystemInfo.graphicsDeviceType.ToString(),muted,passed,fixturePrepared,alertPrepared,
                quietAtPause,checkpoints,crowClips=fauna.ClipMaskCrow,deerClips=fauna.ClipMaskDeer}));
            Application.Quit(passed?0:1);

            bool PrepareDeer(bool alert)
            {
                if(!fauna.StartDetourFixture(alert)||!fauna.Locate(false,out var at))return false;
                camera.SnapTo(at);
                world.Preview(world.CellAt(at),BuildingKind.Warehouse,0,true,true);
                return true;
            }
        }

        private sealed class LoadedWildlifeCheck
        {
            public bool passed,slotPresent,previousDestroyed,hashRestored,cameraRestored,ready,startsPaused;
            public int activeBefore,activeAfter,creaturesAfterPlayback;
        }

        private static IEnumerator CheckLoadedWorld(GameHost host,WorldView previous,LoadedWildlifeCheck result)
        {
            const string slot="wildlife-cycle";
            result.activeBefore=previous.Wildlife.Sample().Length;
            var hash=host.Simulation.ComputeLogicalHash();
            var camera=host.CameraController;
            var target=camera.Target;
            var yaw=camera.Yaw;
            var zoom=camera.Distance;
            host.Save(slot);
            while(host.IoBusy)yield return null;
            result.slotPresent=host.SaveSlots().Contains(slot);
            if(result.slotPresent)
            {
                host.Load(slot);
                while(host.IoBusy||host.ModalInputLocked||host.Ui.UnlockGuardActive)yield return null;
                yield return null;
                result.previousDestroyed=previous==null;
                result.hashRestored=hash.SequenceEqual(host.Simulation.ComputeLogicalHash());
                result.cameraRestored=(new Vector2(target.x,target.z)-new Vector2(camera.Target.x,camera.Target.z)).sqrMagnitude<.000009f&&
                    Mathf.Abs(Mathf.DeltaAngle(yaw,camera.Yaw))<=1&&Mathf.Abs(zoom-camera.Distance)<.002f;
                var world=host.World;
                var fauna=world.Wildlife;
                result.ready=fauna?.Ready==true;
                result.activeAfter=fauna?.Sample().Length??0;
                result.startsPaused=host.Clock.Speed==0&&world.Paused;
                world.ManualPresentation=true;
                camera.Distance=52;
                for(int step=0;step<720&&result.creaturesAfterPlayback==0;step++)
                {
                    if(step%240==0)
                    {
                        var offset=Quaternion.Euler(0,step*.3f,0)*Vector3.forward*(45+step*.035f);
                        camera.SnapTo(world.InitialFocus+offset);
                    }
                    world.Paused=false;
                    world.StepPresentationFrame(.05f);
                    result.creaturesAfterPlayback=(fauna?.ActiveCrows??0)+(fauna?.ActiveDeer??0);
                    if(step%60==0)yield return null;
                }
            }
            result.passed=result.activeBefore>0&&result.slotPresent&&result.previousDestroyed&&result.hashRestored&&
                result.cameraRestored&&result.ready&&result.activeAfter==0&&result.startsPaused&&result.creaturesAfterPlayback>0;
        }
    }
}
#endif
