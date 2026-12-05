#if UNITY_EDITOR || VL_INTERNAL_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Unity.Profiling;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Runtime
{
    public sealed class WorldPresentationAudit : MonoBehaviour
    {
        private GameHost host;private string output;private RenderTexture target;
        private readonly List<object> captures=new List<object>(),timeline=new List<object>();
        private int overflows;private bool clockPassed=true;
        private ProfilerRecorder draws,batches,gc;
        public void Initialize(GameHost game,string directory){host=game;output=directory;host.HarnessMode=true;draws=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Draw Calls Count",16);batches=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Batches Count",16);gc=ProfilerRecorder.StartNew(ProfilerCategory.Memory,"GC Allocated In Frame",16);StartCoroutine(Run());}
        private static long Allocations(Action action)
        {
            for(int i=0;i<32;i++)action();long before=GC.GetAllocatedBytesForCurrentThread();for(int i=0;i<1000;i++)action();return GC.GetAllocatedBytesForCurrentThread()-before;
        }
        private void TimeOfDay(int hour,int minute=0)
        {
            var moment=new DateTimeOffset(2026,11,3,hour,minute,0,TimeSpan.FromHours(7));
            host.SetCalendarForDiagnostics(CalendarMetadata.FromStart(moment.AddSeconds(-host.Simulation.CurrentTick*CalendarMetadata.SecondsPerTick),CalendarOrigin.TestClock));
        }
        private IEnumerator Viewport(int width,int height,int scale)
        {
            if(target!=null){Camera.main.targetTexture=null;target.Release();Destroy(target);target=null;}
            host.Settings.Width=width<1280?1280:Math.Min(1920,width);host.Settings.Height=height<720?720:Math.Min(1080,height);host.Settings.UiScale=scale;host.ApplyDiagnosticSettings();
            // Stress sizes are window geometry, not supported persistent display presets.
            if(width<1280)Screen.SetResolution(width,height,false);
            for(int frame=0;frame<4;frame++){yield return null;yield return new WaitForEndOfFrame();}
            if(width>1920){target=new RenderTexture(width,height,24);target.Create();Camera.main.targetTexture=target;Camera.main.aspect=(float)width/height;host.Ui.Canvas.renderMode=RenderMode.ScreenSpaceCamera;host.Ui.Canvas.worldCamera=Camera.main;host.Ui.Canvas.planeDistance=.5f;var scaler=host.Ui.Canvas.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ConstantPixelSize;scaler.scaleFactor=height/720f*scale/100f;}
            else{host.Ui.Canvas.renderMode=RenderMode.ScreenSpaceOverlay;host.Ui.Canvas.GetComponent<CanvasScaler>().uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;}
            yield return null;host.Ui.Rebuild();host.Ui.Close();yield return null;
        }
        private IEnumerator Capture(string name,bool geometry=false)
        {
            host.Ui.ClearNotifications();yield return null;yield return new WaitForEndOfFrame();Canvas.ForceUpdateCanvases();
            var issues=new List<string>();
            if(geometry)
            {
                var hud=host.Ui.Canvas.transform.Find("HUD");
                foreach(var label in hud.GetComponentsInChildren<TMP_Text>().Where(x=>x.isActiveAndEnabled))
                {
                    label.ForceMeshUpdate();var bounds=label.textBounds;var rect=label.rectTransform.rect;
                    if(bounds.min.x<rect.xMin-2||bounds.max.x>rect.xMax+2||bounds.min.y<rect.yMin-2||bounds.max.y>rect.yMax+2)issues.Add(label.name+": "+label.text);
                }
                overflows+=issues.Count;
            }
            string file=captures.Count.ToString("D4")+"-"+name+".png";
            int width=target==null?Screen.width:target.width,height=target==null?Screen.height:target.height;
            var before=RenderTexture.active;RenderTexture.active=target;var pixels=new Texture2D(width,height,TextureFormat.RGBA32,false);pixels.ReadPixels(new Rect(0,0,width,height),0,0);pixels.Apply();File.WriteAllBytes(Path.Combine(output,file),pixels.EncodeToPNG());Destroy(pixels);RenderTexture.active=before;
            captures.Add(new{name,file,width,height,windowWidth=Screen.width,windowHeight=Screen.height,mode=target==null?"native window":"offscreen render target; not physical monitor",language=host.L.Language,scale=host.Settings.UiScale,quality=host.Settings.Medium?"Medium":"Low",seed=host.State.Seed,tick=host.Simulation.CurrentTick,calendar=host.Calendar.At(host.Simulation.CurrentTick).ToString("O"),phase=host.DayNight.Phase,overflowCandidates=issues,profiler=new{drawCalls=draws.Valid?draws.LastValue:-1,batches=batches.Valid?batches.LastValue:-1,totalFrameAllocatedBytes=gc.Valid?gc.LastValue:-1,scope="ProfilerRecorder; entire previous frame, including UI/traffic/audit; separate from clean performance runs"}});yield return null;
        }
        private IEnumerator Run()
        {
            host.Settings.Animations=2;host.Settings.ReducedMotion=true;
            var driver=new ScenarioDriver(PresetCatalog.Get("m0-endurance-v2"),20261101,"nominal"){ScheduleRoadWork=false};
            while(driver.NominalStartTick==0){for(int i=0;i<40&&driver.NominalStartTick==0;i++)driver.Step();yield return null;}
            host.InstallSimulation(driver.Simulation);host.SetSpeed(0);host.Ui.Close();host.CameraController.Distance=90;host.CameraController.Snap();
            yield return Viewport(1920,1080,100);TimeOfDay(0);host.CameraController.Target=host.World.Position(new CellPos(2,16));host.CameraController.Distance=64;host.CameraController.Snap();
            host.SetBuildTool(BuildingKind.Warehouse);host.UpdatePlacement(new CellPos(0,16),false);yield return Capture("combined-night-boundary-placement");host.UpdatePlacement(null,false);host.BuildTool=null;
            TimeOfDay(6);host.SetSpeed(4);yield return Capture("combined-dawn-speed4-entry-queue");host.SetSpeed(0);host.CameraController.Target=host.World.InitialFocus;host.CameraController.Distance=90;host.CameraController.Snap();
            foreach(bool medium in new[]{false,true})
            {
                host.Settings.Quality=medium?GraphicsPreset.Medium:GraphicsPreset.Low;
                foreach(string locale in new[]{"ru","en"})foreach(var size in new[]{new[]{1280,720},new[]{1920,1080},new[]{2560,1440},new[]{800,600}})foreach(int scale in new[]{100,125,150})
                {
                    host.SetLanguage(locale);yield return Viewport(size[0],size[1],scale);
                    foreach(int hour in new[]{0,12}){TimeOfDay(hour);yield return Capture("hud-"+locale+"-"+size[0]+"x"+size[1]+"-s"+scale+"-h"+hour+"-"+(medium?"medium":"low"),true);}
                }
                host.SetLanguage("ru");yield return Viewport(1920,1080,100);
                foreach(int hour in new[]{0,5,6,7,12,17,18,19,23})
                {
                    TimeOfDay(hour,hour==23?59:0);
                    foreach(int distance in new[]{45,120}){host.CameraController.Distance=distance;host.CameraController.Snap();yield return Capture("lighting-h"+hour+"-d"+distance+"-"+(medium?"medium":"low"));}
                }
            }
            var orientations=new Dictionary<int,uint>();for(uint seed=0;orientations.Count<4&&seed<100;seed++)orientations[WorldGenerator.QuarterTurns(seed)]=seed;
            var models=new[]{BuildingKind.Warehouse,BuildingKind.Bunkhouse,BuildingKind.Mine,BuildingKind.Steelworks};
            foreach(var pair in orientations)
            {
                host.NewM0DiagnosticGame(pair.Value);host.SetSpeed(0);host.Ui.Close();yield return null;
                foreach(int hour in new[]{0,12})
                {
                    TimeOfDay(hour);var positions=new[]{new Vector3(0,0,64),new Vector3(254,0,0),new Vector3(508,0,254),new Vector3(254,0,508),new Vector3(0,0,0),new Vector3(508,0,0),new Vector3(508,0,508),new Vector3(0,0,508)};
                    for(int side=0;side<positions.Length;side++){host.CameraController.Target=host.World.LocalPoint(positions[side]);host.CameraController.Distance=100;host.CameraController.Yaw=host.World.InitialYaw+side*45;host.CameraController.Snap();yield return Capture("boundary-q"+pair.Key+"-view"+side+"-h"+hour);}
                    host.CameraController.Target=host.World.Position(new CellPos(18,20));host.CameraController.Distance=46;host.CameraController.Yaw=host.World.InitialYaw;host.CameraController.Snap();
                    foreach(var kind in models)for(int rotation=0;rotation<4;rotation++){host.World.Preview(new CellPos(18,20),kind,rotation,rotation%2==0,true);yield return Capture("silhouette-q"+pair.Key+"-"+kind+"-r"+rotation+"-h"+hour);}
                    host.World.Preview(new CellPos(),BuildingKind.Warehouse,0,false,false);
                }
            }
            // Real host scheduling, including a pause and speed transitions. No synthetic tick loop.
            yield return Viewport(1280,720,100);host.SystemTimeSource=()=>new DateTimeOffset(2026,11,3,17,0,0,TimeSpan.FromHours(7));host.NewM0DiagnosticGame(20261101);host.HarnessMode=false;host.Ui.Close();
            int segment=0;
            foreach(int speed in new[]{1,2,4,0,4,1})
            {
                host.SetSpeed(speed);double frozen=host.Calendar.RenderTick;long pausedTick=host.Simulation.CurrentTick;var timer=Stopwatch.StartNew();
                double duration=segment<3?62.0/speed:2;segment++;
                while(timer.Elapsed.TotalSeconds<duration)
                {
                    yield return new WaitForEndOfFrame();double render=host.Calendar.RenderTick;long tick=host.Simulation.CurrentTick;
                    clockPassed&=render<=tick+.000001&&render>=Math.Max(0,tick-1)-.000001;
                    if(speed==0)clockPassed&=render==frozen&&tick==pausedTick;
                    timeline.Add(new{elapsed=timer.Elapsed.TotalSeconds,speed,tick,renderTick=render,phase=host.DayNight.Phase});yield return null;
                }
                yield return Capture("realtime-speed-"+speed);
            }
            host.SetSpeed(0);host.HarnessMode=true;
            foreach(var kind in models)host.World.BuildingPreview.Show(new CellPos(18,20),kind,0,true);
            int sampleIndex=0;bool emphasized=false;var allocations=new{iterations=1000,lightBytes=Allocations(()=>host.DayNight.Apply(.25)),boundaryBytes=Allocations(()=>{emphasized=!emphasized;host.World.Boundary.SetEmphasis(emphasized);}),previewBytes=Allocations(()=>{sampleIndex++;host.World.BuildingPreview.Show(new CellPos(18+sampleIndex%2,20),BuildingKind.Steelworks,sampleIndex%4,sampleIndex%2==0);}),scope="synchronous warmed component calls on main thread; excludes existing placement validator, HUD formatting, full-frame traffic and capture allocation"};
            var geometry=new{boundaryTriangles=host.World.Boundary.TriangleCount,preview= models.Select(kind=>new{kind=kind.ToString(),triangles=host.Content.Models[(int)kind].GetComponentsInChildren<MeshFilter>(true).Where(x=>!x.name.StartsWith("LOD")).Sum(x=>x.sharedMesh.triangles.Length/3)}),boundaryMaterials=1,previewMaterials=2,additionalLocalLights=0};
            File.WriteAllText(Path.Combine(output,"world-presentation.json"),SystemJson.Write(new{build=host.Content.BuildId,passed=clockPassed&&overflows==0,clockPassed,hudOverflowCount=overflows,geometry,allocations,captures,timeline,scope="visual placement fixtures do not submit construction commands; native HUD matrix and exact 1440p render targets; real scheduling cycle; no physical sleep or target-hardware qualification"}));
            Application.Quit(clockPassed&&overflows==0?0:1);
        }
        private void OnDestroy(){draws.Dispose();batches.Dispose();gc.Dispose();if(target!=null){Camera.main.targetTexture=null;target.Release();Destroy(target);}}
    }
}
#endif
