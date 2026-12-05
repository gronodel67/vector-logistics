#if UNITY_EDITOR || VL_INTERNAL_BUILD
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Runtime
{
    internal sealed class WeatherAuditRunner : MonoBehaviour
    {
        private GameHost host;
        private string output;
        private bool passed=true;
        private readonly List<object> captures=new List<object>();

        public void Initialize(GameHost game,string directory)
        {
            host=game;
            output=directory;
            StartCoroutine(Run());
        }

        private IEnumerator Capture(string name,WeatherKind kind,int expectedCount,bool lightning=false)
        {
            yield return null;
            yield return new WaitForEndOfFrame();
            var weather=host.Weather;
            bool valid=weather.Current.Kind==kind&&weather.VisibleParticles==expectedCount&&weather.BoltVisible==lightning;
            passed&=valid;
            ScreenCapture.CaptureScreenshot(Path.Combine(output,name+".png"));
            captures.Add(new{name,kind=weather.Current.Kind.ToString(),weather.Current.Strength,weather.Current.Flash,
                particles=weather.VisibleParticles,lightning=weather.BoltVisible,profile=host.Settings.Medium?"Medium":"Low",
                enabled=host.Settings.Weather,language=host.Settings.Language,width=Screen.width,height=Screen.height,
                tick=host.Simulation.CurrentTick,valid});
            yield return null;
        }

        private IEnumerator Run()
        {
            host.HarnessMode=true;
            host.Settings.Width=1280;
            host.Settings.Height=720;
            host.Settings.Weather=true;
            host.ApplyDiagnosticSettings();
            var driver=new ScenarioDriver(PresetCatalog.Get("m0-endurance-v2"),20261101,"nominal"){ScheduleRoadWork=false};
            while(driver.NominalStartTick==0)
            {
                for(int i=0;i<40&&driver.NominalStartTick==0;i++)driver.Step();
                yield return null;
            }
            host.InstallSimulation(driver.Simulation);
            host.SetSpeed(0);
            host.Ui.Close();
            host.CameraController.Target=host.World.LocalPoint(new Vector3(65,2,73));
            host.CameraController.Distance=70;
            host.CameraController.Yaw=host.World.InitialYaw+22;
            host.CameraController.Snap();
            host.Weather.DiagnosticMotion=0;
            string hash=CanonicalStateWriter.Hex(host.Simulation.ComputeLogicalHash());

            foreach(bool medium in new[]{false,true})
            {
                host.Settings.Quality=medium?GraphicsPreset.Medium:GraphicsPreset.Low;
                host.ApplySettings();
                string profile=medium?"medium":"low";
                int count=medium?WorldWeather.MediumParticles:WorldWeather.LowParticles;
                foreach(var kind in new[]{WeatherKind.Clear,WeatherKind.Rain,WeatherKind.Snow,WeatherKind.Storm})
                {
                    host.Weather.DiagnosticFrame=new WeatherFrame(kind,kind==WeatherKind.Clear?0:1);
                    yield return Capture(profile+"-"+kind.ToString().ToLowerInvariant(),kind,kind==WeatherKind.Clear?0:count);
                }
            }
            host.Weather.DiagnosticFrame=new WeatherFrame(WeatherKind.Storm,1,987);
            yield return Capture("medium-lightning",WeatherKind.Storm,WorldWeather.MediumParticles,true);
            yield return new WaitForSecondsRealtime(.31f);
            yield return Capture("paused-strike-expired",WeatherKind.Storm,WorldWeather.MediumParticles);
            host.Weather.DiagnosticMotion=1;
            host.Weather.DiagnosticFrame=new WeatherFrame(WeatherKind.Storm,1,988);
            yield return Capture("reduced-motion",WeatherKind.Storm,WorldWeather.MediumParticles/2);
            host.Weather.DiagnosticMotion=2;
            yield return Capture("motion-off",WeatherKind.Storm,0);

            host.Weather.DiagnosticMotion=0;
            host.Weather.DiagnosticFrame=new WeatherFrame(WeatherKind.Storm,1);
            host.SetLanguage("ru");
            host.Ui.ShowSettingsTab(4);
            yield return Capture("ru-world-settings",WeatherKind.Storm,WorldWeather.MediumParticles);
            var dropdown=host.Ui.Canvas.GetComponentsInChildren<TMP_Dropdown>()
                .First(d=>d.options.Count==2&&d.options[0].text==host.L.Text("display.on")&&d.options[1].text==host.L.Text("display.off"));
            dropdown.value=1;
            yield return Capture("weather-off",WeatherKind.Clear,0);
            var shader=Shader.GetGlobalVector("_VLWeather");
            bool reset=shader.x==0&&shader.y==0&&shader.z==0&&Mathf.Abs(RenderSettings.fogEndDistance-680)<.01f;
            bool persisted=!SettingsStore.OpenForGame(Path.Combine(Application.persistentDataPath,"VectorLogistics")).Load().Weather;
            host.Settings.Width=1920;host.Settings.Height=1080;
            host.ApplyDiagnosticSettings();
            host.SetLanguage("en");
            host.Ui.ShowSettingsTab(4);
            yield return new WaitForSecondsRealtime(.3f);
            yield return Capture("en-world-settings",WeatherKind.Clear,0);
            Screen.SetResolution(800,600,false);
            yield return new WaitForSecondsRealtime(.3f);
            yield return Capture("en-minimum-settings",WeatherKind.Clear,0);
            host.Ui.Close();
            host.Settings.Width=1280;host.Settings.Height=720;host.Settings.Weather=true;
            host.ApplyDiagnosticSettings();
            var shore=Enumerable.Range(0,128*128).First(i=>i/128>=32&&i/128<96&&i%128>=16&&i%128<111
                &&host.State.Cells[i].Surface==Surface.Water&&host.State.Cells[i+1].Surface!=Surface.Water);
            host.CameraController.Target=host.World.LocalPoint(new Vector3(shore%128*4,1,shore/128*4));
            host.CameraController.Distance=33;
            host.CameraController.Snap();
            host.Weather.DiagnosticFrame=new WeatherFrame(WeatherKind.Clear,0);
            yield return new WaitForSecondsRealtime(.3f);
            yield return Capture("shore-clear",WeatherKind.Clear,0);
            host.Weather.DiagnosticFrame=new WeatherFrame(WeatherKind.Rain,1);
            yield return Capture("shore-rain",WeatherKind.Rain,WorldWeather.MediumParticles);
            yield return new WaitForSecondsRealtime(.18f);
            yield return Capture("shore-rain-motion",WeatherKind.Rain,WorldWeather.MediumParticles);
            bool simulationUnchanged=hash==CanonicalStateWriter.Hex(host.Simulation.ComputeLogicalHash());
            passed&=reset&&persisted&&simulationUnchanged;
            File.WriteAllText(Path.Combine(output,"weather.json"),SystemJson.Write(new{passed,reset,persisted,simulationUnchanged,
                build=host.Content.BuildId,seed=host.State.Seed,hash,captures}));
            Application.Quit(passed?0:1);
        }
    }
}
#endif
