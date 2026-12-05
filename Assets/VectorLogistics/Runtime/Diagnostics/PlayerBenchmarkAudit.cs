#if UNITY_EDITOR || VL_INTERNAL_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Runtime
{
    internal sealed class PlayerBenchmarkAudit : MonoBehaviour
    {
        internal void Initialize(GameHost host,string output)
        {
            if(!Environment.GetCommandLineArgs().Contains("--m5-output="+output))
                throw new InvalidDataException("Use the same isolated directory for --m0-output and --m5-output.");
            StartCoroutine(Run(host,output));
        }

        private IEnumerator Run(GameHost host,string output)
        {
            void Click(string key)=>host.Ui.CurrentPanel.GetComponentsInChildren<Button>()
                .Single(button=>button.name==host.L.Text(key)).onClick.Invoke();
            IEnumerator Screenshot(string name)
            {
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(output,name+".png"));
                yield return null;
            }

            host.SetLanguage("ru");
            host.Settings.Weather=true;
            host.ApplySettings();
            host.NewGame(31);
            host.SetSpeed(0);
            var player=host.Simulation;
            var world=host.World;
            var rival=host.Rival;
            var hash=player.ComputeLogicalHash();
            host.Ui.ShowSettingsTab(0);
            Click("benchmark.title");
            yield return Screenshot("benchmark-setup");
            Click("benchmark.start");
            var run=host.ActiveBenchmark;
            var weather=new HashSet<string>();
            var events=new HashSet<string>();
            var stages=new[]{600,2200,5100,7600,10600};
            int stage=0;
            double timeout=Time.realtimeSinceStartupAsDouble+315;
            while(host.ActiveBenchmark==run&&run!=null&&!run.Complete&&Time.realtimeSinceStartupAsDouble<timeout)
            {
                var state=run.State;
                weather.Add(host.Weather.Current.Kind.ToString());
                foreach(var item in EventRules.Records(state.Events))events.Add(item.Kind+" "+item.Phase);
                if(stage<stages.Length&&state.Tick>=stages[stage])
                    yield return Screenshot("benchmark-tour-"+(++stage));
                yield return null;
            }

            bool finished=run!=null&&run.Complete&&host.Ui.Page=="benchmarkResults";
            var final=run?.State;
            var report=run?.Report;
            bool repeat=false,restored=false;
            if(finished)
            {
                yield return Screenshot("benchmark-results-ru");
                host.SetLanguage("en");
                if(Application.platform==RuntimePlatform.WindowsPlayer)
                {
                    Screen.SetResolution(1920,1080,FullScreenMode.FullScreenWindow);
                    yield return new WaitForSecondsRealtime(1);
                    if(Screen.width==1920&&Screen.height==1080)yield return Screenshot("benchmark-results-en-1080p");
                }
                host.Settings.UiScale=150;
                host.ApplySettings(false);
                Screen.SetResolution(900,720,FullScreenMode.Windowed);
                yield return new WaitForSecondsRealtime(1);
                yield return Screenshot("benchmark-results-en-compact");
                var scroller=host.Ui.CurrentPanel.GetComponentInChildren<SmoothUiScroll>();
                if(scroller!=null)
                {
                    scroller.verticalNormalizedPosition=0;
                    yield return Screenshot("benchmark-results-en-compact-details");
                }
                Click("benchmark.repeat");
                repeat=host.ActiveBenchmark!=null&&host.ActiveBenchmark!=run&&host.Ui.Page=="benchmarkRun";
                if(repeat)Click("benchmark.stop");
                restored=host.Ui.Page=="settings"&&host.Simulation==player&&host.World==world&&host.Rival==rival&&
                    host.Clock.Speed==0&&hash.SequenceEqual(player.ComputeLogicalHash());
            }

            bool passed=finished&&final.Tick==BenchmarkScenario.FinalTick&&final.Delivered>0&&repeat&&restored&&
                report.Frames>0&&report.Seconds>=123&&report.AverageFps>=report.MinimumFps&&
                weather.Contains("Rain")&&weather.Contains("Snow")&&weather.Contains("Storm")&&events.Contains("Crisis Active");
            File.WriteAllText(Path.Combine(output,"player-benchmark.json"),SystemJson.Write(new
            {
                passed,finished,repeat,restored,weather=weather.OrderBy(value=>value).ToArray(),
                events=events.OrderBy(value=>value).ToArray(),tick=final?.Tick,delivered=final?.Delivered,
                buildings=final?.Buildings.Count,roads=final?.Roads.Count,
                rail=final?.Freight.Carriers.Count(carrier=>carrier.Class==FreightClass.Train),
                frames=report?.Frames,seconds=report?.Seconds,averageFps=report?.AverageFps,minimumFps=report?.MinimumFps,
                longestFrame=report?.LongestFrame,build=host.Content.BuildId,version=report?.Version,
                deviceModel=report?.DeviceModel,gpu=report?.Gpu,vram=report?.Vram,driver=report?.Driver,cpu=report?.Cpu,ram=report?.Ram,
                os=report?.Os,osVersion=report?.OsVersion,renderer=report?.Renderer,width=report?.Width,height=report?.Height,
                windowMode=report?.WindowMode.ToString(),vsync=report?.VSync,fpsLimit=report?.FpsLimit,
                appliedPreset=report?.Preset.ToString(),requestedPreset=report?.RequestedPreset.ToString(),
                presetFailure=report?.PresetFailure,renderScale=report?.RenderScale,targetFrameRate=report?.TargetFps,
                phases=report==null?null:Enumerable.Range(0,report.PhaseFrames.Length).Select(index=>new
                {
                    phase=index,frames=report.PhaseFrames[index],seconds=report.PhaseSeconds[index],
                    longestFrame=report.PhaseLongestFrame[index]
                }).ToArray()
            }));
            host.HarnessMode=true;
            Application.Quit(passed?0:1);
        }
    }
}
#endif
