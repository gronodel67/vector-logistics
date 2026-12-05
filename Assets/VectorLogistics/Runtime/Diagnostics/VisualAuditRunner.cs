#if UNITY_EDITOR || VL_INTERNAL_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
namespace VectorLogistics.Runtime
{
    public sealed class VisualAuditRunner:MonoBehaviour
    {
        private GameHost host;private string output,language;private int requestedWidth,requestedHeight;private RenderTexture target;
        private readonly List<object> captures=new List<object>();
        public void Initialize(GameHost game,string directory,string[] args){host=game;output=directory;host.HarnessMode=true;StartCoroutine(
            args.Contains("--m0-main-menu-audit")?MainMenuAudit():args.Contains("--m0-liveliness-ui")?LivelinessUi():args.Contains("--m0-pan")?Pan(args):args.Contains("--m0-outcome-audit")?OutcomeAudit():Audit());}
        private void ConfigureViewport(int width,int height,bool exactTarget=false)
        {
            var camera=Camera.main;
            if(target!=null){camera.targetTexture=null;target.Release();Destroy(target);target=null;}
            Screen.SetResolution(Math.Min(width,1920),Math.Min(height,1080),FullScreenMode.Windowed);
            bool offscreen=exactTarget||width==2560;
            if(offscreen){target=new RenderTexture(width,height,24,RenderTextureFormat.ARGB32);target.Create();camera.targetTexture=target;camera.aspect=(float)width/height;}
            foreach(var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                canvas.renderMode=offscreen?RenderMode.ScreenSpaceCamera:RenderMode.ScreenSpaceOverlay;canvas.worldCamera=offscreen?camera:null;canvas.planeDistance=.5f;
                var scaler=canvas.GetComponent<CanvasScaler>();if(scaler==null)continue;scaler.uiScaleMode=offscreen?CanvasScaler.ScaleMode.ConstantPixelSize:CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.scaleFactor=offscreen?height/720f:1;
            }
        }
        private IEnumerator Capture(string state,bool forceRender=false)
        {
            yield return null;yield return null;Canvas.ForceUpdateCanvases();yield return new WaitForEndOfFrame();
            if(forceRender&&target!=null)Camera.main.Render();
            var findings=new List<object>();
            foreach(var label in FindObjectsByType<TMP_Text>(FindObjectsSortMode.None).Where(x=>x.isActiveAndEnabled&&!string.IsNullOrEmpty(x.text)))
            {
                label.ForceMeshUpdate();var b=label.textBounds;var r=label.rectTransform.rect;
                if(b.min.x<r.xMin-2||b.max.x>r.xMax+2||b.min.y<r.yMin-2||b.max.y>r.yMax+2)findings.Add(new{path=PathOf(label.transform),text=label.text,rect=new[]{r.xMin,r.yMin,r.xMax,r.yMax},glyphBounds=new[]{b.min.x,b.min.y,b.max.x,b.max.y},masked=label.GetComponentInParent<RectMask2D>()!=null,mode=label.overflowMode.ToString()});
            }
            int width=target!=null?target.width:Screen.width,height=target!=null?target.height:Screen.height;
            string file=captures.Count.ToString("D4")+"-"+language+"-"+requestedWidth+"x"+requestedHeight+"-"+state+".png";
            if(target==null)ScreenCapture.CaptureScreenshot(Path.Combine(output,file));
            else{var previous=RenderTexture.active;RenderTexture.active=target;var pixels=new Texture2D(width,height,TextureFormat.RGBA32,false);pixels.ReadPixels(new Rect(0,0,width,height),0,0);pixels.Apply();File.WriteAllBytes(Path.Combine(output,file),pixels.EncodeToPNG());Destroy(pixels);RenderTexture.active=previous;}
            captures.Add(new{state,language,requestedWidth,requestedHeight,width,height,windowWidth=Screen.width,windowHeight=Screen.height,captureMode=target==null?"native window":"offscreen camera at exact requested resolution; not physical display",canvasWidth=((RectTransform)host.Ui.Canvas.transform).rect.width,canvasHeight=((RectTransform)host.Ui.Canvas.transform).rect.height,file,overflowCandidates=findings,scrolls=FindObjectsByType<ScrollRect>(FindObjectsSortMode.None).Where(x=>x.isActiveAndEnabled).Select(x=>new{path=PathOf(x.transform),overflow=x.content!=null&&x.viewport!=null&&x.content.rect.height>x.viewport.rect.height,hasScrollbar=x.verticalScrollbar!=null,scrollbarVisible=x.verticalScrollbar!=null&&x.verticalScrollbar.gameObject.activeInHierarchy}).ToArray()});yield return null;
        }
        private IEnumerator MainMenuAudit()
        {
            host.Settings.UiScale=100;
            host.Settings.Animations=0;
            host.Settings.ReducedMotion=false;
            host.ApplyDiagnosticSettings();
            yield return new WaitForSecondsRealtime(1.2f);
            var measurements=new List<double>();
            var idle=new List<double>();
            var frames=new List<string>{"phase,frame_ms,width,height,vsync,cap"};
            const int cycles=30;
            for(int frame=0;frame<60;frame++)yield return null;
            var idleTimer=Stopwatch.StartNew();
            for(int frame=0;frame<120;frame++)
            {
                yield return null;
                Record("idle",idleTimer.Elapsed.TotalMilliseconds,idle);
                idleTimer.Restart();
            }
            MenuResources();
            yield return null;
            var before=MenuResources();
            bool restored=true;
            for(int cycle=0;cycle<cycles;cycle++)
            {
                host.Ui.ShowSettingsTab(GameUi.ControlsTab);
                var button=host.Ui.CurrentPanel.GetComponentsInChildren<Button>().Single(x=>x.name=="binding.Save");
                button.Select();
                var scroll=host.Ui.CurrentPanel.GetComponentInChildren<SmoothUiScroll>();
                Canvas.ForceUpdateCanvases();
                scroll.verticalNormalizedPosition=.18f;
                var timer=Stopwatch.StartNew();
                host.Ui.Show("help");
                yield return new WaitForEndOfFrame();
                Record("settings_to_help",timer.Elapsed.TotalMilliseconds,measurements);
                host.Ui.Close();
                restored&=host.Ui.Page=="settings"&&
                    UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject?.name=="binding.Save"&&
                    Mathf.Abs(host.Ui.CurrentPanel.GetComponentInChildren<SmoothUiScroll>().verticalNormalizedPosition-.18f)<.03f;
                host.Ui.Close();
                yield return null;
            }
            yield return new WaitForSecondsRealtime(.25f);
            var after=MenuResources();
            File.WriteAllLines(Path.Combine(output,"menu-frames.csv"),frames);
            foreach(string locale in new[]{"ru","en"})
            {
                language=locale;
                host.SetLanguage(language);
                foreach(var size in new[]{new[]{1280,720,100},new[]{1920,1080,100},new[]{2560,1440,100},
                    new[]{960,540,100},new[]{1280,720,125},new[]{1280,720,150},new[]{960,540,150}})
                {
                    requestedWidth=size[0];requestedHeight=size[1];
                    ConfigureViewport(size[0],size[1]);
                    host.Ui.ApplyScale(size[2]);
                    if(target!=null)host.Ui.Canvas.GetComponent<CanvasScaler>().scaleFactor=size[1]/720f*size[2]/100f;
                    yield return new WaitForSecondsRealtime(.5f);
                    Show("menu");
                    yield return new WaitForSecondsRealtime(.24f);
                    yield return Capture("home-s"+size[2]);
                    Show("new");
                    yield return new WaitForSecondsRealtime(.18f);
                    yield return Capture("new-s"+size[2]);
                    host.Ui.ShowSettingsTab(GameUi.ControlsTab);
                    yield return new WaitForSecondsRealtime(.18f);
                    yield return Bottom("controls-s"+size[2]);
                }
                host.Ui.ApplyScale(100);
                requestedWidth=1280;requestedHeight=720;ConfigureViewport(1280,720);
                yield return new WaitForSecondsRealtime(.4f);
                foreach(string route in new[]{"save","help","profile","news","credits","about","report","benchmarkSetup","settingsReset","quit"})
                {
                    Show("menu");
                    Show(route);
                    yield return new WaitForSecondsRealtime(.24f);
                    yield return Capture(route);
                }
            }
            host.NewGame(20261101);
            host.SetSpeed(0);
            var saved=host.SaveSlot("menu-audit-named-slot-0123456789");
            while(!saved.IsCompleted)yield return null;
            Show("menu");yield return new WaitForSecondsRealtime(.24f);yield return Capture("pause");
            Show("save");
            double deadline=Time.realtimeSinceStartupAsDouble+8;
            var load=host.Ui.CurrentPanel.GetComponentsInChildren<Button>().Single(x=>x.name==host.L.Text("save.load"));
            while(!load.interactable&&Time.realtimeSinceStartupAsDouble<deadline)yield return null;
            bool localSlotReady=load.interactable;
            yield return Capture("named-save");
            host.Ui.CurrentPanel.GetComponentsInChildren<Button>().Single(x=>x.name==host.L.Text("save.save")).onClick.Invoke();
            yield return new WaitForSecondsRealtime(.24f);yield return Capture("overwrite-focus");
            File.WriteAllText(Path.Combine(output,"main-menu-audit.json"),SystemJson.Write(new{
                buildId=host.Content.BuildId,cycles,restored,before,after,localSlotReady,
                settings=host.Settings.Quality.ToString(),
                idleP50=Percentile(idle,.5),idleP99=Percentile(idle,.99),
                routeP50=Percentile(measurements,.5),routeP99=Percentile(measurements,.99),captured=captures,
                scope="Frame intervals and settings-to-help call through WaitForEndOfFrame. Object counts are live Unity resources."
            }));
            Application.Quit(restored&&saved.Result==Reason.None?0:1);

            void Record(string phase,double milliseconds,List<double> samples)
            {
                samples.Add(milliseconds);
                frames.Add(string.Join(",",phase,milliseconds.ToString("F4",CultureInfo.InvariantCulture),
                    Screen.width,Screen.height,QualitySettings.vSyncCount,Application.targetFrameRate));
            }
            static double Percentile(List<double> values,double p)=>values.OrderBy(x=>x).ElementAt((int)Math.Ceiling(values.Count*p)-1);
        }

        private object MenuResources()=>new
        {
            objects=FindObjectsByType<GameObject>(FindObjectsSortMode.None).Length,
            buttons=host.Ui.Canvas.GetComponentsInChildren<Button>().Length,
            textures=Resources.FindObjectsOfTypeAll<Texture>().Length,
            materials=Resources.FindObjectsOfTypeAll<Material>().Length,
            allocatedBytes=UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong(),
            reservedBytes=UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong()
        };

        private static string PathOf(Transform item){return item.parent==null?item.name:PathOf(item.parent)+"/"+item.name;}
        private void Show(string page){host.Ui.ClearNotifications();host.Ui.Show(page);}
        private IEnumerator LivelinessUi()
        {
            host.NewGame(20261101);host.SetSpeed(0);host.Ui.Close();
            host.Settings.Animations=2;host.Settings.ReducedMotion=true;host.Settings.Weather=false;
            host.ApplyDiagnosticSettings();
            host.World.ManualPresentation=true;
            var overlay=host.GetComponent<FramePacingOverlay>();
            var overlayCanvas=overlay.transform.Find("Frame diagnostics").GetComponent<Canvas>();
            var text=overlayCanvas.GetComponentInChildren<TMP_Text>(true);
            host.CameraController.Distance=85;
            var keyboard=InputSystem.AddDevice<Keyboard>();
            var frames=new List<object>();
            var scaledLayouts=new List<object>();
            float timeScale=Time.timeScale;
            try
            {
                Time.timeScale=0;
                foreach(string locale in new[]{"ru","en"})
                foreach(var size in new[]{new Vector2Int(800,600),new Vector2Int(1280,720),new Vector2Int(1920,1080),new Vector2Int(2560,1440)})
                {
                    language=locale;host.SetLanguage(locale);
                    requestedWidth=size.x;requestedHeight=size.y;ConfigureViewport(size.x,size.y,size.x>=1920);
                    yield return null;yield return null;
                    foreach(string scene in new[]{"concrete","forest","water","snow","night"})
                    {
                        if(size.x!=1280&&scene!="concrete")continue;
                        var background=AimOverlayBackground(scene);
                        host.Settings.Weather=scene=="snow";
                        host.Weather.DiagnosticFrame=scene=="snow"?new WeatherFrame(WeatherKind.Snow,1):null;
                        var date=new DateTimeOffset(2026,scene=="snow"?1:11,3,scene=="night"?0:14,0,0,TimeSpan.FromHours(7));
                        host.SetCalendarForDiagnostics(CalendarMetadata.FromStart(date,CalendarOrigin.TestClock));
                        host.Ui.ClearNotifications();overlay.Hide();
                        yield return Capture(scene+"-off",true);
                        host.HarnessMode=false;
                        InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.F3));
                        yield return null;
                        bool byKey=overlay.Visible;
                        if(!byKey)overlay.Toggle();
                        host.HarnessMode=true;
                        InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                        yield return Capture(scene+"-on",true);
                        var corners=new Vector3[4];
                        ((RectTransform)overlayCanvas.transform.Find("F3")).GetWorldCorners(corners);
                        var lower=RectTransformUtility.WorldToScreenPoint(overlayCanvas.worldCamera,corners[0]);
                        var upper=RectTransformUtility.WorldToScreenPoint(overlayCanvas.worldCamera,corners[2]);
                        frames.Add(new{locale,scene,requestedWidth,requestedHeight,byKey,content=text.text,outline=text.outlineWidth,
                            rect=new[]{lower.x,lower.y,upper.x,upper.y},overUi=host.Ui.IsPointerOver((lower+upper)*.5f),
                            raycastTarget=text.raycastTarget,background=overlayCanvas.GetComponentInChildren<Image>()!=null,
                            surfaceUnderText=background});
                    }
                }
                overlay.Hide();ConfigureViewport(1280,720);
                yield return FrozenOverlayPair(overlay);
                foreach(string locale in new[]{"ru","en"})
                foreach(int scale in new[]{125,150})
                {
                    language=locale;
                    host.Settings.UiScale=scale;
                    host.SetLanguage(locale);
                    requestedWidth=800;requestedHeight=600;
                    ConfigureViewport(800,600);
                    overlay.Toggle();
                    yield return Capture("overlay-scale-"+scale);
                    var rect=text.rectTransform.rect;
                    var bounds=text.textBounds;
                    var corners=new Vector3[4];
                    text.rectTransform.GetWorldCorners(corners);
                    bool withinText=bounds.min.x>=rect.xMin&&bounds.min.y>=rect.yMin&&
                        bounds.max.x<=rect.xMax&&bounds.max.y<=rect.yMax;
                    bool withinScreen=corners.All(corner=>corner.x>=0&&corner.x<=Screen.width&&corner.y>=0&&corner.y<=Screen.height);
                    scaledLayouts.Add(new{locale,scale,withinText,withinScreen,screenWidth=Screen.width,screenHeight=Screen.height,
                        textRect=new[]{rect.xMin,rect.yMin,rect.xMax,rect.yMax},glyphBounds=new[]{bounds.min.x,bounds.min.y,bounds.max.x,bounds.max.y}});
                    overlay.Hide();
                }
                host.Settings.UiScale=100;
                host.ApplyDiagnosticSettings();
                ConfigureViewport(1280,720);
                var input=new List<object>();
                host.HarnessMode=false;
                var view=host.CameraController;
                foreach(uint seed in new uint[]{20261101,42,187})
                {
                    host.NewGame(seed);host.SetSpeed(0);host.Ui.Close();
                    var gate=host.State.Buildings.Single(b=>b.Kind==BuildingKind.Gate);
                    var at=host.World.Position(gate.Access);
                    var hash=host.Simulation.ComputeLogicalHash();
                    foreach(float distance in new[]{8f,240f})
                    foreach(float yaw in new[]{0f,90f,180f,270f})
                    {
                        view.Distance=distance;view.Yaw=yaw;view.SnapTo(host.World.InitialFocus);
                        InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.Home));
                        yield return null;
                        var projected=Camera.main.WorldToViewportPoint(at);
                        float error=Vector2.Distance(new Vector2(at.x,at.z),new Vector2(view.Target.x,view.Target.z));
                        input.Add(new{seed,distance,yaw,error,x=projected.x,y=projected.y,z=projected.z,
                            lensPreserved=view.Distance==distance&&view.Yaw==yaw,hashSame=host.Simulation.ComputeLogicalHash().SequenceEqual(hash),
                            focused=Application.isFocused});
                        InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                        yield return null;
                    }
                }
                File.WriteAllText(Path.Combine(output,"liveliness-ui.json"),SystemJson.Write(new{
                    build=host.Content.BuildId,api=SystemInfo.graphicsDeviceType.ToString(),captures,frames,scaledLayouts,input}));
            }
            finally
            {
                Time.timeScale=timeScale;host.Weather.DiagnosticFrame=null;
                host.HarnessMode=true;InputSystem.RemoveDevice(keyboard);
            }
            Application.Quit(0);
        }

        private object AimOverlayBackground(string scene)
        {
            var view=host.CameraController;
            view.Distance=85;
            if(scene!="forest"&&scene!="water")
            {
                view.SnapTo(host.World.Position(new CellPos(12,18)));
                return null;
            }
            var surface=scene=="forest"?Surface.Forest:Surface.Water;
            var state=host.State;
            var cell=new CellPos(12,18);
            int best=-1;
            for(int y=7;y<state.WorldSize-7;y++)
            for(int x=7;x<state.WorldSize-7;x++)
            {
                var candidate=new CellPos(x,y);
                if(state.Cells[state.Index(candidate)].Surface!=surface)continue;
                int score=0;
                for(int dz=-3;dz<=3;dz++)
                for(int dx=-3;dx<=3;dx++)
                    if(state.Cells[state.Index(new CellPos(x+dx,y+dz))].Surface==surface)score++;
                if(score>best){best=score;cell=candidate;}
            }
            var center=host.World.Position(cell);
            view.Distance=46;
            view.SnapTo(center);
            var camera=Camera.main;
            var anchor=new Vector2(.82f,.59f);
            var plane=new Plane(Vector3.up,center);
            for(int pass=0;pass<3;pass++)
            {
                var ray=camera.ViewportPointToRay(anchor);
                if(plane.Raycast(ray,out float distance))view.SnapTo(view.Target+center-ray.GetPoint(distance));
            }
            var projected=camera.WorldToViewportPoint(center);
            return new{cellX=cell.X,cellY=cell.Y,surface=state.Cells[state.Index(cell)].Surface.ToString(),
                adjacentSurfaceCells=best,x=projected.x,y=projected.y};
        }

        private IEnumerator FrozenOverlayPair(FramePacingOverlay overlay)
        {
            host.SetLanguage("en");
            host.Ui.Close();
            host.Ui.ClearNotifications();
            ConfigureViewport(1280,720,true);
            host.CameraController.SnapTo(host.World.Position(new CellPos(12,18)));
            overlay.Toggle();
            yield return null;
            yield return new WaitForEndOfFrame();
            var camera=Camera.main;
            var pixels=new Texture2D(target.width,target.height,TextureFormat.RGBA32,false);
            try
            {
                Write("on");
                overlay.Hide();
                Write("off");
            }
            finally{Destroy(pixels);}
            void Write(string suffix)
            {
                Canvas.ForceUpdateCanvases();
                camera.Render();
                var previous=RenderTexture.active;
                try
                {
                    RenderTexture.active=target;
                    pixels.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
                    pixels.Apply();
                    File.WriteAllBytes(Path.Combine(output,"frozen-overlay-"+suffix+".png"),pixels.EncodeToPNG());
                }
                finally{RenderTexture.active=previous;}
            }
        }
        private IEnumerator OutcomeAudit()
        {
            var demo=new FreightDemo();
            while(demo.Simulation.CurrentTick<2500)demo.Step();
            host.InstallSimulation(demo.Simulation);host.SetSpeed(0);
            host.CameraController.Target=host.World.Position(new CellPos(7,19));host.CameraController.Distance=64;host.CameraController.Snap();
            host.Settings.Animations=2;host.Settings.ReducedMotion=true;host.Settings.Weather=false;UiTheme.MotionMode=2;
            void Fixture(Outcome result)
            {
                var snapshot=host.Simulation.GetSnapshot();
                snapshot.State.Outcome=result;
                snapshot.State.Delivered=result==Outcome.Won?44:result==Outcome.LostDeadline?32:14;
                snapshot.State.Cash=result==Outcome.Won?snapshot.State.Advance+126500:result==Outcome.LostDeadline?snapshot.State.Advance+73000:-186000;
                host.RefreshState(snapshot);Show("outcome");
            }
            foreach(string locale in new[]{"ru","en"})foreach(var size in new[]{new[]{1280,720},new[]{1920,1080},new[]{2560,1440},new[]{800,600}})
            {
                language=locale;host.SetLanguage(locale);requestedWidth=size[0];requestedHeight=size[1];
                ConfigureViewport(size[0],size[1],true);yield return null;yield return null;
                foreach(int scale in size[0]==1280||size[0]==800?new[]{100,125,150}:new[]{100})
                {
                    host.Ui.ApplyScale(scale);
                    host.Ui.Canvas.GetComponent<CanvasScaler>().scaleFactor=requestedHeight/720f*(scale/100f);
                    foreach(var result in new[]{Outcome.Won,Outcome.LostDeadline,Outcome.LostInsolvency})
                    {
                        Fixture(result);yield return Capture("outcome-"+result+"-"+scale,true);
                    }
                }
            }
            requestedWidth=1280;requestedHeight=720;ConfigureViewport(1280,720,true);host.Ui.ApplyScale(100);
            yield return null;yield return null;
            Fixture(Outcome.Won);
            var motion=host.Ui.CurrentPanel.GetComponent<OutcomeMotion>();
            motion.CaptureRevealAt(.28f);yield return Capture("outcome-Won-reveal",true);
            motion.CaptureRevealAt(1.45f);yield return Capture("outcome-Won-settled",true);
            File.WriteAllText(Path.Combine(output,"outcome-audit.json"),SystemJson.Write(new{build=host.Content.BuildId,
                reducedSystemMotion=UiTheme.SystemReduced,revealSamplesSeconds=new[]{.28f,1.45f},seed=FreightDemo.Seed,
                scope="Presentation fixtures; exact RenderTexture dimensions, not physical display",captures}));
            Application.Quit(0);
        }
        private IEnumerator Audit()
        {
            host.Settings.Animations=2;host.Settings.ReducedMotion=true;UiTheme.MotionMode=2;var initial=host.Config;
            foreach(string locale in new[]{"ru","en"})foreach(var size in new[]{new[]{1280,720},new[]{1920,1080},new[]{2560,1440},new[]{800,600}})
            {
                language=locale;host.SetLanguage(locale);requestedWidth=size[0];requestedHeight=size[1];ConfigureViewport(size[0],size[1]);yield return null;yield return null;
                typeof(GameHost).GetProperty("Simulation").SetValue(host,null);typeof(GameHost).GetProperty("State").SetValue(host,null);typeof(GameHost).GetProperty("Config").SetValue(host,initial);typeof(GameHost).GetProperty("CanContinue").SetValue(host,false);
                var slots=new SaveStore(Path.Combine(output,"ui-slots-"+language+"-"+requestedWidth),initial);typeof(GameHost).GetField("saves",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(host,slots);host.Ui.ApplyScale(100);host.Ui.Rebuild();
                Show("menu");yield return Capture("startup-menu");Show("new");yield return Capture("new-fixed-difficulty");Show("save");yield return Capture("load-empty");
                for(int tab=0;tab<GameUi.SettingsTabCount;tab++){host.Ui.ShowSettingsTab(tab);yield return Capture("menu-settings-"+tab);}
                yield return Bottom("menu-controls-bottom");
                Show("credits");yield return Capture("credits");
                host.NewM0DiagnosticGame(20261101);host.SetSpeed(0);host.Ui.Close();yield return Capture("hud-paused-arrival");Show("route");yield return Capture("route-empty");Show("orders");yield return Capture("orders-empty");
                host.Selection=host.State.DepositId;Show("inspector");yield return Capture("deposit-tooltip");
                foreach(string error in new[]{"new.invalidSeed","reason.InsufficientCash","command.queued","reason.SaveVersionUnsupported"}){host.Ui.ClearNotifications();host.Ui.Toast(host.L.Text(error));yield return Capture(error.Replace('.','-'));}
                Show("menu");yield return Capture("pause-menu");
                var driver=new ScenarioDriver(PresetCatalog.Get("m0-endurance-v2"),20261101,"nominal"){ScheduleRoadWork=false};
                while(driver.NominalStartTick==0){for(int i=0;i<40&&driver.NominalStartTick==0;i++)driver.Step();yield return null;}host.InstallSimulation(driver.Simulation);host.SetSpeed(0);
                foreach(string page in new[]{"build","route","market","hire","contract","ledger","save","orders"}){Show(page);yield return Capture(page+"-top");yield return Bottom(page+"-bottom");}
                for(int tab=0;tab<GameUi.SettingsTabCount;tab++){host.Ui.ShowSettingsTab(tab);yield return Capture("game-settings-"+tab);}
                yield return Bottom("game-controls-bottom");
                foreach(var b in host.State.Buildings.Where(x=>x.Kind==BuildingKind.Mine||x.Kind==BuildingKind.Steelworks||x.Kind==BuildingKind.Warehouse||x.Kind==BuildingKind.Bunkhouse).ToArray()){host.Selection=b.Id;Show("inspector");yield return Capture("inspector-"+b.Kind);}
                host.Selection=host.State.Vehicles.First(x=>x.Kind==VehicleKind.Truck).Id;Show("inspector");yield return Capture("inspector-truck");host.Selection=host.State.Workers.First().Id;Show("inspector");yield return Capture("inspector-worker");
                var fixture=host.Simulation.GetSnapshot();var site=fixture.State.Buildings.First(x=>x.Kind==BuildingKind.Warehouse);site.Stage=Stage.Site;host.RefreshState(fixture);host.Selection=site.Id;Show("inspector");yield return Capture("construction-frame");site.Stage=Stage.Frame;host.RefreshState(fixture);yield return Capture("construction-cladding");host.RefreshState();
                Show("route");host.Ui.ShowRouteMap();yield return Capture("route-map");
                foreach(var result in new[]{Outcome.Won,Outcome.LostDeadline,Outcome.LostInsolvency}){var snapshot=host.Simulation.GetSnapshot();snapshot.State.Outcome=result;host.RefreshState(snapshot);Show("outcome");yield return Capture("outcome-"+result);}host.RefreshState();
                foreach(int scale in new[]{125,150}){host.Ui.ApplyScale(scale);if(target!=null)host.Ui.Canvas.GetComponent<CanvasScaler>().scaleFactor=requestedHeight/720f*(scale/100f);foreach(string page in new[]{"route","save","settings"}){Show(page);yield return Capture("scale-"+scale+"-"+page);}}host.Ui.ApplyScale(100);if(target!=null)host.Ui.Canvas.GetComponent<CanvasScaler>().scaleFactor=requestedHeight/720f;
                host.Ui.Close();yield return Capture("hud-nominal");var overlay=host.GetComponent<FramePacingOverlay>();overlay.Toggle();yield return Capture("hud-f3");overlay.Toggle();
                foreach(uint seed in new[]{1u,42u,20261101u}){host.NewM0DiagnosticGame(seed);host.SetSpeed(0);host.CameraController.Target=new Vector3(350,35,380);host.CameraController.Distance=240;host.CameraController.Snap();host.Ui.ClearNotifications();yield return Capture("terrain-"+seed);}
            }
            File.WriteAllText(Path.Combine(output,"visual-audit.json"),SystemJson.Write(new{build=host.Content.BuildId,languages=new[]{"ru","en"},animations="disabled for stable layout captures; motion tested separately",scope="native720p/1080p; exact2560x1440 offscreen camera; 800x600 stress; outcomes/construction are presentation fixtures, not gameplay transition evidence; no player save writes",captures}));Application.Quit(0);
        }
        private IEnumerator Bottom(string name){Canvas.ForceUpdateCanvases();foreach(var scroll in FindObjectsByType<ScrollRect>(FindObjectsSortMode.None).Where(x=>x.isActiveAndEnabled&&x.content!=null&&x.viewport!=null&&x.content.rect.height>x.viewport.rect.height)){if(scroll is SmoothUiScroll smooth)smooth.StopWheel();scroll.verticalNormalizedPosition=0;}yield return Capture(name);}
        private IEnumerator Pan(string[] args)
        {
            bool low=args.Contains("--m0-profile=Low");host.Settings.Quality=low?GraphicsPreset.Low:GraphicsPreset.Medium;host.Settings.Width=low?1280:1920;host.Settings.Height=low?720:1080;host.ApplyDiagnosticSettings();
            var speedArgument=args.FirstOrDefault(a=>a.StartsWith("--m0-speed="));int speed=speedArgument==null?1:int.Parse(speedArgument.Substring(11));
            if(args.Contains("--m0-vsync-off")){QualitySettings.vSyncCount=0;Application.targetFrameRate=120;}
            var driver=new ScenarioDriver(PresetCatalog.Get("m0-endurance-v2"),20261101,"nominal"){ScheduleRoadWork=false};
            while(driver.NominalStartTick==0){for(int i=0;i<40&&driver.NominalStartTick==0;i++)driver.Step();yield return null;}
            host.InstallSimulation(driver.Simulation);host.SetSpeed(speed);host.Ui.Close();host.CameraController.Distance=75;host.CameraController.Snap();
            if(args.Contains("--m0-weather-storm"))
            {
                host.Settings.Weather=true;
                host.Weather.DiagnosticMotion=0;
                host.Weather.DiagnosticFrame=new WeatherFrame(WeatherKind.Storm,1);
            }
            bool preview=args.Contains("--m0-pan-preview");if(preview)host.World.Preview(new CellPos(18,20),BuildingKind.Steelworks,0,false,true);
            var overlay=host.GetComponent<FramePacingOverlay>();if(overlay!=null&&!args.Contains("--m0-vsync-off"))overlay.Toggle();
            var warmup=Stopwatch.StartNew();while(warmup.Elapsed.TotalSeconds<5)yield return null;
            var frames=new List<double>();var csv=new List<string>{"elapsed_s,frame_ms,logic_ms,tick,vsync,frame_cap,width,height"};
            var timer=Stopwatch.StartNew();double previous=0,accumulator=0;
            while(timer.Elapsed.TotalSeconds<60)
            {
                double elapsed=timer.Elapsed.TotalSeconds;accumulator+=elapsed-previous;previous=elapsed;var logic=Stopwatch.StartNew();
                while(accumulator>=0.1/speed){driver.Step();accumulator-=0.1/speed;}host.RefreshState();logic.Stop();
                host.CameraController.Target=host.World.LocalPoint(new Vector3(65+Mathf.Sin((float)elapsed*0.16f)*28,2,73+Mathf.Cos((float)elapsed*0.12f)*16));host.CameraController.Yaw=host.World.InitialYaw+(float)elapsed*4;
                double ms=Time.unscaledDeltaTime*1000;frames.Add(ms);csv.Add(string.Join(",",elapsed.ToString("F6",CultureInfo.InvariantCulture),ms.ToString("F6",CultureInfo.InvariantCulture),logic.Elapsed.TotalMilliseconds.ToString("F6",CultureInfo.InvariantCulture),driver.Simulation.CurrentTick,QualitySettings.vSyncCount,Application.targetFrameRate,Screen.width,Screen.height));
                if(frames.Count==1||elapsed>=30&&previous-ms/1000<30)ScreenCapture.CaptureScreenshot(Path.Combine(output,"pan-"+(int)elapsed+".png"));
                yield return null;
            }
            var ordered=frames.OrderBy(x=>x).ToArray();File.WriteAllLines(Path.Combine(output,"pan-frames.csv"),csv);
            File.WriteAllText(Path.Combine(output,"pan-summary.json"),SystemJson.Write(new{seconds=timer.Elapsed.TotalSeconds,frames=frames.Count,averageFrameMs=frames.Average(),averageFps=1000/frames.Average(),p99Ms=ordered[(int)Math.Ceiling(ordered.Length*0.99)-1],width=Screen.width,height=Screen.height,quality=low?"Low":"Medium",previewActive=preview,refreshHz=Screen.currentResolution.refreshRateRatio.value,vSyncCount=QualitySettings.vSyncCount,frameCap=Application.targetFrameRate,window=Screen.fullScreenMode.ToString(),speed,simulationHash=CanonicalStateWriter.Hex(driver.Simulation.ComputeLogicalHash()),scope="60-second automatic camera pan on available laptop; engine frame intervals, no display scan-out/tearing measurement; nominal fixture at recorded speed; 5-second warmup"}));
            Application.Quit(0);
        }
    }
}
#endif
