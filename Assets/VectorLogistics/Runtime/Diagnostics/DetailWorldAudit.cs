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
    public sealed class DetailWorldAudit:MonoBehaviour
    {
        private GameHost host;private string output;private readonly List<object> captures=new List<object>();
        public void Initialize(GameHost game,string directory){host=game;output=directory;StartCoroutine(Run());}
        private IEnumerator Capture(string name)
        {
            yield return new WaitForSecondsRealtime(.4f);yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(output,name+".png"));captures.Add(new{name,seed=host.State.Seed,tick=host.State.Tick,camera=Camera.main.transform.position.ToString(),target=host.CameraController.Target.ToString(),width=Screen.width,height=Screen.height,simulationHash=CanonicalStateWriter.Hex(host.Simulation.ComputeLogicalHash())});yield return null;
        }
        private void View(Vector3 local,float distance,float yaw=0){host.CameraController.Target=host.World.LocalPoint(local);host.CameraController.Distance=distance;host.CameraController.Yaw=host.World.InitialYaw+yaw;host.CameraController.Snap();}
        private IEnumerator Run()
        {
            host.HarnessMode=true;host.Settings.Quality=GraphicsPreset.Medium;host.Settings.Width=1920;host.Settings.Height=1080;host.ApplyDiagnosticSettings();yield return new WaitForSecondsRealtime(.5f);
            var driver=new ScenarioDriver(PresetCatalog.Get("m0-endurance-v2"),20261101,"nominal"){ScheduleRoadWork=false};
            while(driver.NominalStartTick==0){for(int i=0;i<40&&driver.NominalStartTick==0;i++)driver.Step();yield return null;}
            host.InstallSimulation(driver.Simulation);host.SetSpeed(0);host.Ui.Close();
            View(new Vector3(65,2,73),75);yield return Capture("industry-medium");
            View(new Vector3(90,2,78),37,30);yield return Capture("mine-close");
            View(new Vector3(72,2,78),35,-35);yield return Capture("steelworks-close");
            View(new Vector3(38,2,66),18,20);yield return Capture("workers-vehicles-close");
            var meadow=new Vector3(51,2,99);
            View(meadow,15,10);yield return Capture("ground-wind-0");yield return new WaitForSecondsRealtime(1.3f);yield return Capture("ground-wind-1");
            host.Settings.Quality=GraphicsPreset.Low;host.ApplySettings();View(meadow,15,10);yield return Capture("ground-low");
            View(new Vector3(65,2,73),75);yield return Capture("industry-low");host.Settings.Quality=GraphicsPreset.Medium;host.ApplySettings();
            var shore=Enumerable.Range(0,128*128).First(i=>i/128>=32&&i/128<96&&i%128>=16&&i%128<111
                &&host.State.Cells[i].Surface==Surface.Water&&host.State.Cells[i+1].Surface!=Surface.Water);
            View(new Vector3(shore%128*4,1,shore/128*4),33,25);yield return Capture("shore-medium");
            var slope=Enumerable.Range(0,128*128).First(i=>i/128>=32&&i/128<96&&i%128>=16&&i%128<111
                &&host.State.Cells[i].HeightDm>=160&&host.State.Cells[i+1].HeightDm<160);
            View(new Vector3(slope%128*4,host.State.Cells[slope].HeightDm*.1f,slope/128*4),42,55);yield return Capture("slope-medium");
            foreach(uint seed in new[]{1u,2u,3u,42u,20261101u})
            {
                host.NewM0DiagnosticGame(seed);host.SetSpeed(0);host.Ui.Close();
                // Fixed world north, rather than rotating every seed into the same composition.
                host.CameraController.Target=new Vector3(254,2,254);host.CameraController.Distance=240;host.CameraController.Yaw=0;host.CameraController.Snap();yield return Capture("seed-"+seed);
                View(new Vector3(40,2,72),42);yield return Capture("start-"+seed);
                var forest=Enumerable.Range(0,16384).First(i=>host.State.Cells[i].Surface==Surface.Forest&&i/128>35);View(new Vector3(forest%128*4,0,forest/128*4),35);yield return Capture("forest-"+seed);
            }
            File.WriteAllText(Path.Combine(output,"detail-captures.json"),SystemJson.Write(new{build=host.Content.BuildId,generator=3,captures,scope="actual Unity DX11/OpenGL runtime; no concept images or image editing"}));Application.Quit(0);
        }
    }
}
#endif
