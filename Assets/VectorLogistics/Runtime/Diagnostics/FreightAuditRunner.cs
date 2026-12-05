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
    public sealed class FreightAuditRunner : MonoBehaviour
    {
        private string evidenceOutput;
        private void OnEnable() => Application.logMessageReceived += RecordUnhandled;
        private void OnDisable() => Application.logMessageReceived -= RecordUnhandled;
        private void RecordUnhandled(string message,string stack,LogType type)
        {
            if(type!=LogType.Exception || evidenceOutput==null)return;
            try{File.WriteAllText(Path.Combine(evidenceOutput,"failure.json"),SystemJson.Write(new{passed=false,message,stack}));}
            catch(IOException){}
            Application.Quit(1);
        }
        public static void Attach(GameHost host)
        {
            var args = Environment.GetCommandLineArgs();
            if (!args.Any(x => x == "--m1-demo" || x == "--m1-load" || x == "--m1-visual" || x == "--m1-clearance" || x == "--m1-parity" || x == "--m1-io")) return;
            var runner = host.gameObject.AddComponent<FreightAuditRunner>();
            runner.StartCoroutine(runner.Run(host, args));
        }

        private IEnumerator Run(GameHost host, string[] args)
        {
            host.HarnessMode = true;
            yield return null;yield return null;
            string output = args.FirstOrDefault(x => x.StartsWith("--m1-output=", StringComparison.Ordinal))?.Substring(12) ??
                Path.Combine(Application.persistentDataPath, "M1-" + DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ"));
            Directory.CreateDirectory(output);
            evidenceOutput=output;
            if(args.Contains("--m1-io")){gameObject.AddComponent<FreightSaveAudit>().Initialize(host,output);yield break;}
            if(args.Contains("--m1-parity")){gameObject.AddComponent<FreightParityRunner>().Initialize(host,output);yield break;}
            if(args.Contains("--m1-clearance")){gameObject.AddComponent<FreightClearanceAudit>().Initialize(host,output,args.Contains("--m1-load"));yield break;}
            if (args.Contains("--m1-visual"))
            {
                yield return Visual(host, output);
                yield break;
            }
            bool load = args.Contains("--m1-load"), fast = args.Contains("--m1-fast");
            var demo = load ? null : new FreightDemo();
            var simulation = load ? FreightLoadScenario.Create() : demo.Simulation;
            host.InstallSimulation(simulation);
            if(fast)host.World.ManualPresentation=true;
            host.SetSpeed(1);
            long start = simulation.CurrentTick;
            long final = start + (load ? FreightLoadScenario.Ticks : FreightDemo.Horizon);
            var hash = new List<object>();
            var deadlock = new FreightDeadlockAudit();
            string failure = null;
            var elapsed = Stopwatch.StartNew();
            var realtimeClock=new FixedTickClock();realtimeClock.SetSpeed(1);
            double lastFrame=Time.realtimeSinceStartupAsDouble;
            var frameTimes=new List<double>();
            using(var frameCsv=new StreamWriter(Path.Combine(output,"frames.csv"),false))
            using(var transfers=new StreamWriter(Path.Combine(output,"transfers.csv"),false))
            using (var records = new StreamWriter(Path.Combine(output, "agents.csv"), false))
            {
                records.WriteLine("tick,id,class,steps,deliveries,reason,blocker,entity,x,y");
                transfers.WriteLine("tick,carrier,from,to,lot,parent,production,source,resource,origin,quantity");
                frameCsv.WriteLine("frame,milliseconds,width,height,speed,warmup");
                while (simulation.CurrentTick < final)
                {
                    double now=Time.realtimeSinceStartupAsDouble;
                    int count=fast?100:realtimeClock.Advance(Math.Max(0,now-lastFrame),()=>{});
                    lastFrame=now;
                    if(!fast){double ms=Time.unscaledDeltaTime*1000.0;bool warmup=elapsed.Elapsed.TotalSeconds<120;
                        frameCsv.WriteLine($"{Time.frameCount},{ms.ToString("R",CultureInfo.InvariantCulture)},{Screen.width},{Screen.height},1,{warmup}");
                        if(!warmup)frameTimes.Add(ms);}
                    for (int i = 0; i < count && simulation.CurrentTick < final; i++)
                    {
                        try
                        {
                            var result = load ? simulation.Step() : demo.Step();
                            if (!result.Advanced) throw new InvalidOperationException("Stopped at " + simulation.CurrentTick);
                            foreach(var transferEvent in result.Events.Where(x=>x.Transfer!=null))
                            {
                                var t=transferEvent.Transfer;
                                transfers.WriteLine($"{result.Tick},{transferEvent.EntityId},{t.FromInventory},{t.ToInventory},{t.LotId},{t.ParentId},{t.ProductionId},{t.SourceEventId},{t.Resource},{t.Origin},{t.Quantity}");
                            }
                            if (result.Tick % 20 == 0)
                            {
                                var state = simulation.Capture().State;
                                foreach (var agent in state.Freight.Carriers)
                                    records.WriteLine($"{state.Tick},{agent.Id},{agent.Class},{agent.Steps},{agent.Deliveries},{agent.Reason},{agent.BlockingId},{agent.BlockerEntity},{agent.Cell.X},{agent.Cell.Y}");
                                if (deadlock.Observe(state, c => FreightLoadScenario.CanDeliver(state, c)).Length != 0)
                                    throw new InvalidOperationException("Permanent freight wait cycle");
                            }
                            if (result.Tick % 600 == 0)
                            {
                                InvariantChecker.Validate(simulation.Config, simulation.Capture().State, true);
                                hash.Add(new { tick = result.Tick, hash = CanonicalStateWriter.Hex(simulation.ComputeLogicalHash()) });
                            }
                        }
                        catch (Exception exception) { failure = exception.ToString(); break; }
                    }
                    if (failure != null) break;
                    if(count>0 && !fast)host.RefreshState();
                    yield return null;
                }
            }
            var end = simulation.Capture().State;
            var sortedFrames=frameTimes.OrderByDescending(x=>x).ToArray();
            int slowCount=Math.Max(1,(int)Math.Ceiling(sortedFrames.Length*.01));
            object frameStatistics=sortedFrames.Length==0?null:new{frames=sortedFrames.Length,meanMs=sortedFrames.Average(),
                meanFps=1000/sortedFrames.Average(),onePercentLow=1000/sortedFrames.Take(slowCount).Average(),p99Ms=sortedFrames[sortedFrames.Length-(int)Math.Ceiling(sortedFrames.Length*.99)]};
            if (failure == null && load && end.Freight.Carriers.Any(x => x.Steps == 0 || x.Deliveries == 0)) failure = "A carrier made no deliveries";
            File.WriteAllText(Path.Combine(output, "result.json"), SystemJson.Write(new
            {
                passed = failure == null, failure, scenario = load ? FreightLoadScenario.Version : "m1-demo-v1", seed = end.Seed,
                startTick = start, endTick = end.Tick, ticks = end.Tick - start, fast, elapsedSeconds = elapsed.Elapsed.TotalSeconds,
                rules = end.RulesVersion, configHash = end.ConfigHash, unity = Application.unityVersion,
                os = SystemInfo.operatingSystem, graphics = SystemInfo.graphicsDeviceType.ToString(), gpu = SystemInfo.graphicsDeviceName,
                finalHash = CanonicalStateWriter.Hex(simulation.ComputeLogicalHash()), checkpoints = hash,
                agents = end.Freight.Carriers, performanceQualification = false,
                frameStatistics,host.Memory.PeakResident,host.Memory.PeakPrivateWorkingSet,host.Memory.PeakPrivateCommit,
                scope = "Logical permits, real freight stocks and per-agent progress. Rendered clearance requires the separate visual audit."
            }));
            host.Memory.Export(Path.Combine(output,"memory.csv"));
            if (demo != null) ReplayStore.Write(Path.Combine(output, "commands.json"), demo.Recording);
            Application.Quit(failure == null ? 0 : 1);
        }

        private IEnumerator Visual(GameHost host, string output)
        {
            var demo = new FreightDemo();
            while (demo.Simulation.CurrentTick < 2500) demo.Step();
            host.InstallSimulation(demo.Simulation);
            host.Settings.Weather=false;
            host.SetCalendarForDiagnostics(CalendarMetadata.FromStart(new DateTimeOffset(2026,11,5,14,0,0,TimeSpan.FromHours(7)).AddSeconds(-host.Simulation.CurrentTick*CalendarMetadata.SecondsPerTick),CalendarOrigin.TestClock));
            host.SetSpeed(0);
            host.CameraController.Target = host.World.Position(new CellPos(7, 19));
            host.CameraController.Distance = 55;
            host.CameraController.Snap();
            var screenshots = new List<object>();
            foreach (string language in new[] { "ru", "en" })
            foreach (var size in new[] { new[] { 1280, 720 }, new[] { 1920, 1080 }, new[] { 2560, 1440 }, new[] { 800, 600 } })
            foreach (int scale in size[0] <= 1920 && size[0] >= 1280 ? new[] { 100, 125, 150 } : new[] { 100 })
            foreach(bool longStrings in size[0]==1280 && scale==150?new[]{false,true}:new[]{false})
            {
                host.SetLanguage(language);
                host.L.LongStrings=longStrings;host.Ui.Rebuild();
                var camera = Camera.main;
                var texture = new RenderTexture(size[0], size[1], 24);
                texture.Create();
                camera.targetTexture = texture;
                camera.aspect = (float)size[0] / size[1];
                host.Ui.ApplyScale(scale);
                var canvas = host.Ui.Canvas;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = .5f;
                var scaler = canvas.GetComponent<UnityEngine.UI.CanvasScaler>();
                scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ConstantPixelSize;
                scaler.scaleFactor = size[1] / 720f * scale / 100f;
                foreach (string page in new[] { "new", "build", "route", "market", "inspector", "editor" })
                {
                    host.Selection = host.State.Freight.Carriers.First(x => x.Class == FreightClass.Train).Id;
                    host.Ui.Show(page=="editor"?"route":page);
                    if(page=="editor")host.Ui.CurrentPanel.GetComponentsInChildren<UnityEngine.UI.Button>().First(x=>x.GetComponentInChildren<TMPro.TMP_Text>(true)?.text=="A feeder").onClick.Invoke();
                    yield return null;
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    yield return new WaitForEndOfFrame();
                    camera.Render();
                    var previous = RenderTexture.active;
                    RenderTexture.active = texture;
                    var pixels = new Texture2D(size[0], size[1], TextureFormat.RGBA32, false);
                    pixels.ReadPixels(new Rect(0, 0, size[0], size[1]), 0, 0);
                    pixels.Apply();
                    string file = $"{language}-{size[0]}x{size[1]}-{scale}-{page}{(longStrings?"-long":"")}.png";
                    File.WriteAllBytes(Path.Combine(output, file), pixels.EncodeToPNG());
                    Destroy(pixels);
                    RenderTexture.active = previous;
                    var overflows=host.Ui.Canvas.GetComponentsInChildren<TMPro.TMP_Text>().Where(x=>x.isActiveAndEnabled && x.isTextOverflowing).Select(x=>new{text=x.text,mode=x.overflowMode.ToString(),masked=x.GetComponentInParent<UnityEngine.UI.RectMask2D>()!=null}).ToArray();
                    screenshots.Add(new { file, language, width = size[0], height = size[1], scale, page,longStrings,overflows,
                        capture = "RenderTexture including screen-space camera UI. No physical display qualification." });
                }
                camera.targetTexture = null;
                texture.Release();
                Destroy(texture);
            }
            host.Settings.Quality=GraphicsPreset.Medium;host.ApplySettings();host.RefreshState();
            host.Ui.Canvas.gameObject.SetActive(false);
            foreach(var subject in new[]{"station","train","dump","bridge","load"})
            {
                if(subject=="bridge")
                {
                    host.InstallSimulation(FreightLoadScenario.Create());host.SetSpeed(0);host.Settings.Quality=GraphicsPreset.Medium;host.ApplySettings();
                    host.SetCalendarForDiagnostics(CalendarMetadata.FromStart(new DateTimeOffset(2026,11,5,14,0,0,TimeSpan.FromHours(7)).AddSeconds(-host.Simulation.CurrentTick*CalendarMetadata.SecondsPerTick),CalendarOrigin.TestClock));
                    host.Ui.Canvas.gameObject.SetActive(false);
                }
                var camera=Camera.main;
                var carrier=subject=="train"?host.State.Freight.Carriers.First(x=>x.Class==FreightClass.Train):
                    subject=="dump"?host.State.Freight.Carriers.First(x=>x.Class==FreightClass.DumpTruck):null;
                var actor=carrier==null?null:host.World.GetComponentsInChildren<EntityIdentity>().First(x=>x.Id==carrier.Id).transform;
                host.CameraController.Target=actor==null?host.World.Position(FreightDemo.StationA)+Vector3.up:actor.position+Vector3.up*.8f;
                host.CameraController.Yaw=host.World.InitialYaw+35;
                host.CameraController.Distance=subject=="station"?18:13;
                if(subject=="bridge")
                {
                    var bridge=host.State.Freight.Links.Single(x=>x.Bridge);
                    host.CameraController.Target=(host.World.Position(bridge.A)+host.World.Position(bridge.B))/2;
                    host.CameraController.Distance=Mathf.Max(24,bridge.Length/1000f*1.35f);
                }
                if(subject=="load"){host.CameraController.Target=host.World.Position(new CellPos(16,20));host.CameraController.Distance=125;}
                host.CameraController.Snap();
                host.Ui.Close();
                var target=new RenderTexture(1600,1000,24);target.Create();camera.targetTexture=target;camera.aspect=1.6f;
                yield return null;yield return new WaitForEndOfFrame();
                camera.Render();
                var previous=RenderTexture.active;RenderTexture.active=target;
                var pixels=new Texture2D(1600,1000,TextureFormat.RGBA32,false);
                pixels.ReadPixels(new Rect(0,0,1600,1000),0,0);pixels.Apply();
                File.WriteAllBytes(Path.Combine(output,"detail-"+subject+".png"),pixels.EncodeToPNG());
                Destroy(pixels);RenderTexture.active=previous;camera.targetTexture=null;target.Release();Destroy(target);
            }
            var meshes=host.World.GetComponentsInChildren<EntityIdentity>().Where(x=>host.State.Freight.Carriers.Any(c=>c.Id==x.Id)||
                host.State.Buildings.Any(b=>b.Id==x.Id&&b.Kind==BuildingKind.FreightStation)||host.State.Freight.Links.Any(l=>l.Id==x.Id)).Select(x=>new{
                    id=x.Id,name=x.name,lods=x.GetComponentsInChildren<LODGroup>().SelectMany(g=>g.GetLODs()).Select(l=>new{height=l.screenRelativeTransitionHeight,triangles=l.renderers.Sum(r=>r.GetComponent<MeshFilter>().sharedMesh.triangles.Length/3)}).ToArray(),parts=x.GetComponentsInChildren<MeshFilter>().Select(m=>new{name=m.name,mesh=m.sharedMesh.name,triangles=m.sharedMesh.triangles.Length/3}).ToArray()
                }).ToArray();
            File.WriteAllText(Path.Combine(output,"mesh-budgets.json"),SystemJson.Write(new{atlasSize=256,materials=1,models=meshes,quality=host.Settings.Medium?"Medium":"Low"}));
            File.WriteAllText(Path.Combine(output, "visual.json"), SystemJson.Write(new { passed = true, captureCompleted=true,layoutAcceptance="Rendered frames and overflow candidates require visual review", screenshots }));
            Application.Quit(0);
        }
    }
}
#endif
