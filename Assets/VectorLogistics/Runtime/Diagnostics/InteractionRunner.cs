#if UNITY_EDITOR || VL_INTERNAL_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
namespace VectorLogistics.Runtime
{
    public sealed class InteractionRunner : MonoBehaviour
    {
        public void Initialize(GameHost host,string output){StartCoroutine(Run(host,output));}

        public void AuditMusic(GameHost host,string output)
        {
            if(!Environment.GetCommandLineArgs().Contains("--m5-output="+output))
                throw new InvalidDataException("Use the same isolated directory for --m0-output and --m5-output.");
            StartCoroutine(RunMusicAudit(host,output));
        }

        private IEnumerator RunMusicAudit(GameHost host,string output)
        {
            host.HarnessMode=true;
            host.Settings.Music=100;
            host.Settings.Sfx=100;
            host.Audio.Apply(host.Settings);
            var channels=host.GetComponents<AudioSource>()
                .Where(source=>source.outputAudioMixerGroup?.name=="Music").ToArray();
            var crisis=new RegionalEvent{Id=1,Kind=RegionalEventKind.Crisis,Phase=RegionalEventPhase.Warning};
            var fire=new RegionalEvent{Id=2,Kind=RegionalEventKind.Fire,Phase=RegionalEventPhase.Warning};
            var accident=new RegionalEvent{Id=3,Kind=RegionalEventKind.Accident,Phase=RegionalEventPhase.Skipped};
            var strike=new RegionalEvent{Id=4,Kind=RegionalEventKind.Strike,Phase=RegionalEventPhase.Warning};
            var events=new EventState{Crisis=crisis,Fire=fire,Accident=accident,Strikes={strike}};
            var observations=new List<object>();
            var loops=new Dictionary<string,bool>(StringComparer.Ordinal);
            bool passed=channels.Length==2;

            AudioSource Playing()
            {
                var sounding=channels.Where(source=>source.isPlaying).ToArray();
                return sounding.Length==1?sounding[0]:null;
            }

            IEnumerator Check(string state,string expected,bool menu=false,Outcome outcome=Outcome.Running,bool keepPosition=false)
            {
                var previous=Playing();
                int beforeChange=previous!=null?previous.timeSamples:0;
                host.Audio.SetContext(menu,outcome,events);
                yield return new WaitForSecondsRealtime(1f);
                var source=Playing();
                bool correct=source!=null&&source.clip.name==expected&&source.loop&&source.spatialBlend==0&&source.volume>0;
                bool positionKept=!keepPosition||source!=null&&source==previous&&source.timeSamples>beforeChange;
                int before=source!=null?source.timeSamples:0;
                host.Audio.SetContext(menu,outcome,events);
                yield return new WaitForSecondsRealtime(.23f);
                bool continues=source!=null&&source==Playing()&&source.timeSamples>before;
                int activeEvents=EventRules.Records(events).Where(EventRules.Active).Select(item=>item.Id).Distinct().Count();
                observations.Add(new{state,expected,actual=source?.clip.name,activeEvents,continues,correct,positionKept});
                passed&=correct&&continues&&positionKept;
                if(!correct||loops.ContainsKey(expected))yield break;
                source.timeSamples=source.clip.samples-source.clip.frequency/2;
                yield return new WaitForSecondsRealtime(.85f);
                loops.Add(expected,source.isPlaying&&source.timeSamples<source.clip.frequency*2);
            }

            host.enabled=false;
            yield return Check("menu","Menu",menu:true);
            yield return Check("warnings","mus_work_01");
            fire.Phase=RegionalEventPhase.Active;
            yield return Check("one-active-with-warnings","Tension");
            accident.Phase=RegionalEventPhase.Containment;
            host.Audio.Play(SfxId.alert_warning);
            yield return Check("fire-and-accident","Critical");
            strike.Phase=RegionalEventPhase.Active;
            yield return Check("three-active","Critical",keepPosition:true);
            fire.Phase=RegionalEventPhase.Completed;
            yield return Check("back-to-two","Critical",keepPosition:true);
            strike.Phase=RegionalEventPhase.Completed;
            yield return Check("one-in-containment","Tension");
            accident.Phase=RegionalEventPhase.Completed;
            yield return Check("all-resolved","mus_work_01");
            crisis.Phase=fire.Phase=RegionalEventPhase.Active;
            yield return Check("two-start-together","Critical");
            crisis.Phase=fire.Phase=RegionalEventPhase.Completed;
            yield return Check("two-end-together","mus_work_01");
            crisis.Phase=fire.Phase=RegionalEventPhase.Active;
            host.Audio.Play(SfxId.result_win);
            yield return Check("win","Result",outcome:Outcome.Won);
            yield return Check("deadline","Result",outcome:Outcome.LostDeadline,keepPosition:true);
            yield return Check("insolvency","Result",outcome:Outcome.LostInsolvency,keepPosition:true);
            yield return Check("back-to-menu","Menu",menu:true);
            passed&=loops.Count==5&&loops.Values.All(wrapped=>wrapped);
            host.enabled=true;
            var credits=new Dictionary<string,bool>(StringComparer.Ordinal);
            foreach(string language in new[]{"ru","en"})
            {
                host.SetLanguage(language);
                host.Ui.Show("credits");
                string attribution=host.L.Text("credits.music.critical");
                credits[language]=host.Ui.CurrentPanel.GetComponentsInChildren<TMPro.TMP_Text>()
                    .Any(label=>label.text==attribution&&label.text.Contains("Alexander Nakarada"));
                if(Application.platform==RuntimePlatform.WindowsPlayer)
                {
                    yield return new WaitForSecondsRealtime(.38f);
                    yield return new WaitForEndOfFrame();
                    ScreenCapture.CaptureScreenshot(Path.Combine(output,"music-credits-"+language+".png"));
                    yield return null;
                }
            }
            // Under the installed load preset these two events both start on tick 7200.
            const uint seed=11;
            var config=PresetCatalog.Get(EventRules.LoadPreset);
            var overlap=new Simulation(config,seed);
            var forest=overlap.Capture().State.Industry.Deposits.Single(deposit=>deposit.Resource==Resource.Timber);
            if(!forest.Revealed)
                overlap.Enqueue(new GameCommand{Kind=CommandKind.Industry,Sequence=1,TargetTick=1,
                    Industry=new IndustryCommand{Action=IndustryAction.Survey,SectorId=forest.SectorId}});
            long fireStart=EventRules.FirstFireCheck(config,seed)+config.Events.FireWarning;
            while(overlap.CurrentTick<fireStart&&overlap.Result==Outcome.Running)overlap.Step();
            host.InstallSimulation(overlap);
            host.SetSpeed(0);
            int savedEvents=EventRules.Records(host.State.Events).Count(EventRules.Active);
            string hash=CanonicalStateWriter.Hex(overlap.ComputeLogicalHash());
            host.Save("critical-music");
            double ioDeadline=Time.realtimeSinceStartupAsDouble+30;
            while(host.IoBusy&&Time.realtimeSinceStartupAsDouble<ioDeadline)yield return null;
            host.NewM0DiagnosticGame(seed);
            host.SetSpeed(0);
            yield return new WaitForSecondsRealtime(1.8f);
            var beforeLoad=host.Simulation;
            bool workBeforeLoad=Playing()?.clip.name=="mus_work_01";
            host.Load("critical-music");
            ioDeadline=Time.realtimeSinceStartupAsDouble+30;
            while(host.IoBusy&&Time.realtimeSinceStartupAsDouble<ioDeadline)yield return null;
            yield return new WaitForSecondsRealtime(1f);
            var loaded=Playing();
            int loadedEvents=EventRules.Records(host.State.Events).Count(EventRules.Active);
            bool loadedCritical=workBeforeLoad&&!host.IoBusy&&host.Simulation!=beforeLoad&&savedEvents==2&&loadedEvents==2&&
                hash==CanonicalStateWriter.Hex(host.Simulation.ComputeLogicalHash())&&loaded?.clip.name=="Critical";

            int beforePause=loaded!=null?loaded.timeSamples:0;
            host.Ui.Show("menu");
            bool pauseOpened=host.Ui.Page=="menu";
            yield return new WaitForSecondsRealtime(1f);
            bool pauseContinuous=loadedCritical&&pauseOpened&&Playing()==loaded&&loaded.timeSamples>beforePause;
            int beforeResume=loaded!=null?loaded.timeSamples:0;
            host.Ui.Close();
            yield return new WaitForSecondsRealtime(1f);
            bool resumeContinuous=pauseContinuous&&host.Ui.Page==""&&Playing()==loaded&&loaded.timeSamples>beforeResume;
            passed&=loadedCritical&&pauseContinuous&&resumeContinuous&&credits.Values.All(present=>present);
            File.WriteAllText(Path.Combine(output,"music-audit.json"),SystemJson.Write(new{
                passed,build=host.Content.BuildId,observations,loops,credits,
                save=new{seed,tick=fireStart,savedEvents,loadedEvents,hash,loadedCritical,pauseContinuous,resumeContinuous},
                api=SystemInfo.graphicsDeviceType.ToString(),width=Screen.width,height=Screen.height
            }));
            Application.Quit(passed?0:1);
        }

        public void AuditSettingsReset(GameHost host,string output)
        {
            if(!Environment.GetCommandLineArgs().Contains("--m5-output="+output))
                throw new InvalidDataException("Use the same isolated directory for --m0-output and --m5-output.");
            StartCoroutine(RunSettingsReset(host,output));
        }

        private IEnumerator RunSettingsReset(GameHost host,string output)
        {
            host.HarnessMode=true;
            host.NewGame(42);
            host.SetSpeed(0);
            byte[] hash=host.Simulation.ComputeLogicalHash();
            var displays=new List<object>();

            void Click(string key)=>host.Ui.CurrentPanel.GetComponentsInChildren<Button>()
                .Single(button=>button.name==host.L.Text(key)).onClick.Invoke();

            IEnumerator Capture(string name)
            {
                yield return new WaitForSecondsRealtime(.35f);
                yield return new WaitUntil(()=>host.Ui.CurrentPanel.GetComponent<CanvasGroup>().alpha>=.99f);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(output,name+".png"));
                yield return null;
            }

            foreach(string language in new[]{"ru","en"})
            {
                host.SetLanguage(language);
                host.Ui.ClearNotifications();
                host.Settings.UiScale=language=="en"?125:100;
                host.Settings.Music=33;
                host.Settings.Sfx=20;
                host.Settings.Weather=false;
                host.ApplySettings();
                GameHost.ApplyDisplayMode(language=="en"?900:1280,720,FullScreenMode.Windowed);
                yield return new WaitForSecondsRealtime(.25f);
                host.Ui.ShowSettingsTab(1);
                Click("settings.resetAll");
                yield return Capture("warning-"+language);
                var cancel=EventSystem.current.currentSelectedGameObject;
                bool safeFocus=cancel!=null&&cancel.name==host.L.Text("action.cancel");
                Click("action.cancel");
                bool cancelled=host.Ui.Page=="settings"&&host.Settings.Music==33&&host.Settings.Sfx==20;
                if(language=="en")
                {
                    Canvas.ForceUpdateCanvases();
                    host.Ui.CurrentPanel.GetComponentInChildren<ScrollRect>().verticalNormalizedPosition=0;
                }
                Click("settings.resetAudio");
                yield return Capture("audio-reset-"+language);
                bool audioOnly=host.Settings.Music==HostSettings.DefaultMusic&&host.Settings.Sfx==HostSettings.DefaultSfx&&
                    !host.Settings.Weather&&host.Settings.Language==language;
                displays.Add(new{language,width=Screen.width,height=Screen.height,safeFocus,cancelled,audioOnly});
                if(!safeFocus||!cancelled||!audioOnly)throw new InvalidDataException("Reset scope or default focus is incorrect.");
            }

            var pause=host.Bindings.Slots.Single(slot=>slot.Action.name=="Pause");
            if(!host.SaveBinding(pause,"<Keyboard>/p"))throw new IOException("Cannot store the test binding.");
            host.Settings.Fullscreen=true;
            GameHost.ApplyDisplayMode(1280,720,FullScreenMode.FullScreenWindow);
            yield return new WaitForSecondsRealtime(.4f);
            bool startedFullscreen=Screen.fullScreen;
            Click("settings.resetAll");
            Click("settings.resetConfirm");
            yield return new WaitForSecondsRealtime(.4f);
            bool expectedMode=Screen.fullScreenMode==FullScreenMode.Windowed;
            bool allReset=host.Settings.Language==LocalizationCatalog.SystemPreference&&host.Settings.Weather&&
                pause.Path==pause.DefaultPath&&host.Settings.UiScale==100&&host.Ui.Page=="settings";
            bool sameSession=hash.SequenceEqual(host.Simulation.ComputeLogicalHash());
            bool passed=startedFullscreen&&expectedMode&&allReset&&sameSession;
            File.WriteAllText(Path.Combine(output,"settings-reset.json"),SystemJson.Write(new{
                passed,build=host.Content.BuildId,displays,startedFullscreen,expectedMode,allReset,sameSession
            }));
            Application.Quit(passed?0:1);
        }

        public void AuditSession(GameHost host,string output,bool minimize)
        {
            if(!Environment.GetCommandLineArgs().Contains("--m5-output="+output))
                throw new InvalidDataException("Use the same isolated directory for --m0-output and --m5-output.");
            StartCoroutine(minimize?AuditMinimize(host,output):AuditClose(host,output));
        }

        private IEnumerator AuditClose(GameHost host,string output)
        {
            string detected=host.L.Language;
            host.NewGame(42);
            host.SetSpeed(0);
            host.SetLanguage("ru");
            host.Ui.ShowSettingsTab(1);
            var sliders=host.Ui.CurrentPanel.GetComponentsInChildren<Slider>();
            sliders.Single(slider=>slider.name==host.L.Text("settings.music")).value=67;
            sliders.Single(slider=>slider.name==host.L.Text("settings.sfx")).value=41;
            yield return new WaitForSecondsRealtime(.45f);
            yield return new WaitUntil(()=>host.Ui.CurrentPanel.GetComponent<CanvasGroup>().alpha>=.99f);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(output,"audio-ru.png"));
            yield return null;
            host.SetLanguage("en");
            yield return new WaitForSecondsRealtime(.3f);
            yield return new WaitUntil(()=>host.Ui.CurrentPanel.GetComponent<CanvasGroup>().alpha>=.99f);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(output,"audio-en.png"));
            yield return null;
            File.WriteAllText(Path.Combine(output,"exit-ready.json"),SystemJson.Write(new{build=host.Content.BuildId,detected,width=Screen.width,height=Screen.height}));
            float deadline=Time.realtimeSinceStartup+45;
            yield return new WaitUntil(()=>host.Ui.Page=="quit"||Time.realtimeSinceStartup>deadline);
            if(host.Ui.Page!="quit"){host.HarnessMode=true;Application.Quit(1);yield break;}
            var labels=host.Ui.CurrentPanel.GetComponentsInChildren<TMPro.TMP_Text>();
            bool warning=labels.Any(label=>label.text==host.L.Text("quit.unsavedTitle"));
            void Click(string key)=>host.Ui.CurrentPanel.GetComponentsInChildren<Button>()
                .Single(button=>button.name==host.L.Text(key)).onClick.Invoke();
            Click("action.cancel");
            bool restored=host.Ui.Page=="settings";
            host.SetLanguage("ru");
            host.QuitWithFeedback();
            yield return new WaitForSecondsRealtime(.3f);
            yield return new WaitUntil(()=>host.Ui.CurrentPanel.GetComponent<CanvasGroup>().alpha>=.99f);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(output,"exit-ru.png"));
            yield return null;
            var hash=CanonicalStateWriter.Hex(host.Simulation.ComputeLogicalHash());
            Application.quitting+=()=>
            {
                bool saved=host.SaveSlots().Contains("quick");
                File.WriteAllText(Path.Combine(output,"exit-audit.json"),SystemJson.Write(new{
                    passed=warning&&restored&&saved,warning,restored,saved,hash,width=Screen.width,height=Screen.height
                }));
            };
            Click("quit.save");
        }

        private IEnumerator AuditMinimize(GameHost host,string output)
        {
            host.Settings.PauseWhenMinimized=false;
            host.Settings.QuietMusicWhenMinimized=false;
            host.Settings.Music=67;
            host.Settings.Sfx=0;
            host.NewGame(42);
            host.SetSpeed(2);
            host.ApplySettings(false);
            yield return new WaitForSecondsRealtime(1.15f);
            using var window=new DesktopWindowState();
            float MusicLevel()=>host.Audio.GetComponents<AudioSource>()
                .Where(source=>source.outputAudioMixerGroup?.name=="Music"&&source.isPlaying).Sum(source=>source.volume);
            float baseline=MusicLevel();
            File.WriteAllText(Path.Combine(output,"minimize-ready.json"),SystemJson.Write(new{build=host.Content.BuildId,baseline}));
            float deadline=Time.realtimeSinceStartup+45;
            yield return new WaitUntil(()=>window.IsMinimized()||Time.realtimeSinceStartup>deadline);
            bool minimized=window.IsMinimized(),passed=minimized&&baseline>0;
            bool restored=false;
            long resumedTicks=0;
            float restoredGain=0;
            var outcomes=new List<object>();
            if(minimized)
            {
                foreach(var options in new[]{(pause:false,quiet:false),(pause:true,quiet:false),(pause:true,quiet:true),(pause:false,quiet:true)})
                {
                    host.Settings.PauseWhenMinimized=options.pause;
                    host.Settings.QuietMusicWhenMinimized=options.quiet;
                    yield return new WaitForSecondsRealtime(.85f);
                    long start=host.Simulation.CurrentTick;
                    yield return new WaitForSecondsRealtime(.65f);
                    long ticks=host.Simulation.CurrentTick-start;
                    float gain=MusicLevel()/baseline;
                    bool correct=window.IsMinimized()&&host.Clock.Speed==2&&host.World.Paused==options.pause&&
                        (options.pause?ticks==0:ticks>0)&&Mathf.Abs(gain-(options.quiet?.5623f:1))<.08f;
                    passed&=correct;
                    outcomes.Add(new{options.pause,options.quiet,ticks,gain,correct});
                }
                host.Settings.PauseWhenMinimized=true;
                yield return new WaitForSecondsRealtime(.25f);
                long beforeRestore=host.Simulation.CurrentTick;
                File.WriteAllText(Path.Combine(output,"restore-ready.json"),SystemJson.Write(new{beforeRestore}));
                deadline=Time.realtimeSinceStartup+45;
                yield return new WaitUntil(()=>!window.IsMinimized()||Time.realtimeSinceStartup>deadline);
                restored=!window.IsMinimized();
                if(restored)
                {
                    yield return new WaitForSecondsRealtime(.85f);
                    resumedTicks=host.Simulation.CurrentTick-beforeRestore;
                    restoredGain=MusicLevel()/baseline;
                    restored=!host.World.Paused&&host.Clock.Speed==2&&resumedTicks>0&&
                        resumedTicks<30&&Mathf.Abs(restoredGain-1)<.08f;
                }
                passed&=restored;
            }
            File.WriteAllText(Path.Combine(output,"minimize-audit.json"),SystemJson.Write(new{passed,minimized,baseline,outcomes,restored,resumedTicks,restoredGain}));
            host.HarnessMode=true;
            Application.Quit(passed?0:1);
        }

        public void AuditWindow(GameHost host,string output)
        {
            StartCoroutine(RunWindowAudit(host,output));
        }

        private IEnumerator RunWindowAudit(GameHost host,string output)
        {
            if(!Environment.GetCommandLineArgs().Contains("--m5-output="+output))
                throw new InvalidDataException("Use the same isolated directory for --m0-output and --m5-output.");
            host.HarnessMode=true;
            host.NewGame(42);
            host.SetSpeed(0);
            var savedSimulation=host.Simulation;
            byte[] hash=savedSimulation.ComputeLogicalHash();
            host.Save("window-audit");
            yield return new WaitUntil(()=>!host.IoBusy);
            if(!host.SaveSlots().Contains("window-audit"))throw new IOException("Window audit could not save the test slot.");

            var start=new Vector2Int(1144,672);
            GameHost.ApplyDisplayMode(start.x,start.y,FullScreenMode.Windowed);
            yield return new WaitUntil(()=>Screen.width==start.x&&Screen.height==start.y);
            host.Ui.ShowSettingsTab(0);
            var panel=host.Ui.CurrentPanel;
            var size=panel.GetComponentsInChildren<TMPro.TMP_Text>()
                .Single(label=>label.text==host.L.Text("display.windowSize",start.x,start.y));
            File.WriteAllText(Path.Combine(output,"window-ready.json"),SystemJson.Write(new{width=start.x,height=start.y}));

            double deadline=Time.realtimeSinceStartupAsDouble+50;
            yield return new WaitUntil(()=>Screen.width!=start.x||Screen.height!=start.y||Time.realtimeSinceStartupAsDouble>=deadline);
            var resized=new Vector2Int(Screen.width,Screen.height);
            yield return null;
            bool liveResize=resized!=start&&host.Ui.CurrentPanel==panel&&size.text==host.L.Text("display.windowSize",resized.x,resized.y);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(output,"settings-maximized.png"));
            yield return null;

            host.Load("window-audit");
            yield return new WaitUntil(()=>!host.IoBusy);
            bool loaded=host.Simulation!=savedSimulation&&hash.SequenceEqual(host.Simulation.ComputeLogicalHash());
            host.SetLanguage("en");
            host.Settings.Quality=host.Settings.Medium?GraphicsPreset.Low:GraphicsPreset.Medium;
            host.ApplySettings(false);
            yield return new WaitForEndOfFrame();
            var finalSize=new Vector2Int(Screen.width,Screen.height);
            bool passed=liveResize&&loaded&&finalSize==resized&&Screen.fullScreenMode==FullScreenMode.Windowed;
            ScreenCapture.CaptureScreenshot(Path.Combine(output,"loaded-maximized.png"));
            yield return null;
            host.Ui.Show("credits");
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(output,"credits-en.png"));
            yield return null;
            host.SetLanguage("ru");
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(output,"credits-ru.png"));
            yield return null;
            File.WriteAllText(Path.Combine(output,"window-audit.json"),SystemJson.Write(new{
                passed,build=host.Content.BuildId,liveResize,loaded,
                before=new{width=start.x,height=start.y},resized=new{width=resized.x,height=resized.y},
                afterLoadAndSettings=new{width=finalSize.x,height=finalSize.y},mode=Screen.fullScreenMode.ToString()
            }));
            Application.Quit(passed?0:1);
        }

        private IEnumerator Run(GameHost host,string output)
        {
            host.HarnessMode=true;var cfg=PresetCatalog.Get("m0-endurance-v2");var driver=new ScenarioDriver(cfg,20261101,"nominal"){ScheduleRoadWork=false};
            while(driver.NominalStartTick==0){for(int i=0;i<40&&driver.NominalStartTick==0;i++)driver.Step();yield return null;}host.InstallSimulation(driver.Simulation);
            var sample=driver.Simulation.Capture();var store=new SaveStore(Path.Combine(output,"io-slots"),cfg);var io=new List<object>();
            for(int i=0;i<20;i++)
            {
                var watch=Stopwatch.StartNew();var save=store.SaveAsync("cycle",sample);while(!save.IsCompleted)yield return null;watch.Stop();if(!save.Result.Success)throw new IOException("Timing save failed");double saveMs=watch.Elapsed.TotalMilliseconds;
                watch.Restart();var load=store.ValidateLoadAsync("cycle",cfg);while(!load.IsCompleted)yield return null;host.InstallSimulation(load.Result.Candidate);yield return new WaitForEndOfFrame();watch.Stop();
                if(!load.Result.Success || !host.Simulation.ComputeLogicalHash().SequenceEqual(driver.Simulation.ComputeLogicalHash()))throw new InvalidDataException("Timing restore mismatch");io.Add(new{cycle=i+1,saveMilliseconds=saveMs,loadToRenderedMilliseconds=watch.Elapsed.TotalMilliseconds});
            }
            var maps=new List<double>();for(int i=0;i<10;i++){var watch=Stopwatch.StartNew();host.NewM0DiagnosticGame((uint)i);yield return new WaitForEndOfFrame();watch.Stop();maps.Add(watch.Elapsed.TotalMilliseconds);}
            host.InstallSimulation(driver.Simulation);var latency=new List<double>();
            for(int i=0;i<100;i++)
            {
                host.Ui.Close();yield return null;var actions=GameObject.Find("Actions").GetComponentsInChildren<Button>();var button=actions[i%8];var watch=Stopwatch.StartNew();
                ExecuteEvents.Execute(button.gameObject,new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left},ExecuteEvents.pointerClickHandler);yield return new WaitForEndOfFrame();watch.Stop();latency.Add(watch.Elapsed.TotalMilliseconds);
            }
            bool longStrings=Environment.GetCommandLineArgs().Contains("--m0-long-strings");host.L.LongStrings=longStrings;
            var layouts=new List<object>();foreach(int width in new[]{1280,1920})foreach(int scale in new[]{100,125,150})
            {
                host.Settings.Width=width;host.Settings.Height=width==1280?720:1080;host.Settings.UiScale=scale;host.Settings.ReducedMotion=true;host.ApplyDiagnosticSettings();yield return null;yield return new WaitForEndOfFrame();
                foreach(string page in new[]{"build","route","market","hire","contract","ledger","save","settings","credits","outcome"})
                {
                    host.Ui.Show(page);yield return null;yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Path.Combine(output,"ui-"+width+"-"+scale+"-"+page+".png"));layouts.Add(new{width=Screen.width,height=Screen.height,scale,page});yield return null;
                    if(page=="route"&&width==1280&&scale==100)
                    {
                        var before=host.Simulation.ComputeLogicalHash();host.Ui.ShowRouteMap();yield return null;yield return new WaitForEndOfFrame();
                        if(host.Ui.Page!="route-map"||!host.World.GetComponentsInChildren<LineRenderer>().Any(x=>x.enabled&&x.positionCount>1)||!before.SequenceEqual(host.Simulation.ComputeLogicalHash()))throw new InvalidDataException("Route map preview did not preserve state/path");
                        ScreenCapture.CaptureScreenshot(Path.Combine(output,"ui-route-map.png"));yield return null;host.Ui.Show("route");yield return null;
                    }
                }
            }
            File.WriteAllText(Path.Combine(output,"input-io-timing.json"),SystemJson.Write(new{qualifiedTargetHardware=false,longStrings,workers=sample.State.Workers.Count(x=>x.Employed),trucks=sample.State.Vehicles.Count(x=>x.Kind==VehicleKind.Truck),io,newMapToRenderedMilliseconds=maps,inputSamples=latency,inputP95Milliseconds=latency.OrderBy(x=>x).ElementAt(94),inputMetric="EventSystem pointer-click dispatch to end of rendered frame; excludes OS device/display latency; synthetic dispatch, separate from physical keyboard/mouse review",layouts,memoryPeakResident=host.Memory.PeakResident,memoryPeakPrivateWorkingSet=host.Memory.PeakPrivateWorkingSet,memoryPeakPrivateCommit=host.Memory.PeakPrivateCommit}));
            host.Memory.Export(Path.Combine(output,"memory-samples.csv"));host.Settings.Width=1280;host.Settings.Height=720;host.Settings.UiScale=100;host.Settings.ReducedMotion=false;host.ApplyDiagnosticSettings();Application.Quit(0);
        }
    }
}
#endif
