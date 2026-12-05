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
    public sealed class BenchmarkRunner : MonoBehaviour
    {
        private GameHost host;private string output,kind;private string[] args;
        public void Initialize(GameHost host,string output,string kind,string[] args){this.host=host;this.output=output;this.kind=kind;this.args=args;StartCoroutine(Run());}
        private IEnumerator Run()
        {
            host.HarnessMode=true;host.BenchmarkMode=true;host.Settings.Quality=args.Contains("--m0-profile=Medium")?GraphicsPreset.Medium:GraphicsPreset.Low;host.Settings.UiScale=100;host.Settings.Width=host.Settings.Medium?1920:1280;host.Settings.Height=host.Settings.Medium?1080:720;host.ApplyDiagnosticSettings();
            bool quick=args.Contains("--m0-quick");if(kind=="synthetic"){yield return Synthetic(quick);yield break;}
            if(kind=="interaction"){gameObject.AddComponent<InteractionRunner>().Initialize(host,output);yield break;}
            if(kind=="security"){gameObject.AddComponent<PersistenceQualification>().Initialize(host,output);yield break;}
            if(kind=="traffic"){gameObject.AddComponent<TrafficRenderAudit>().Initialize(host,output);yield break;}
            if(kind!="nominal"){Application.Quit(2);yield break;}
            int speed=1;var speedArg=args.FirstOrDefault(x=>x.StartsWith("--m0-speed="));if(speedArg!=null && (!int.TryParse(speedArg.Split('=')[1],out speed)||!new[]{1,2,4}.Contains(speed)))throw new InvalidDataException("Invalid benchmark speed");host.Clock.SetSpeed(speed);
            var cfg=PresetCatalog.Get("m0-endurance-v2");var driver=new ScenarioDriver(cfg,20261101,"nominal"){ScheduleRoadWork=false};
            var setup=Stopwatch.StartNew();
            while(driver.NominalStartTick==0){for(int i=0;i<40 && driver.NominalStartTick==0;i++)driver.Step();yield return null;}
            setup.Stop();var checkpoint=driver.Simulation.Capture();
            var runs=new List<object>();var cpuSeconds=new List<string>{"run,real_second,logic_and_snapshot_cpu_ms"};
            for(int run=1;run<=(quick?1:3);run++)
            {
                driver.RestoreCheckpoint(cfg,checkpoint);driver.ScheduleRoadWork=false;host.InstallSimulation(driver.Simulation);host.Selection=checkpoint.State.Buildings.First(x=>x.Kind==BuildingKind.Steelworks).Id;host.Ui.Show("inspector");
                double accumulator=0;float warmup=quick?2:120;var timer=Stopwatch.StartNew();
                while(timer.Elapsed.TotalSeconds<warmup){accumulator+=Time.unscaledDeltaTime*speed;bool advanced=false;while(accumulator>=0.1){driver.Step();accumulator-=0.1;advanced=true;}if(advanced)host.RefreshState();yield return null;}
                driver.ScheduleRoadWork=true;driver.NominalStartTick=driver.Simulation.CurrentTick;var frames=new List<double>();var cpu=new List<double>();var rss=new List<long>();var committed=new List<long>();var ticks=new List<long>();var gpu=new List<double?>();
                timer.Restart();accumulator=0;var perSecond=new Dictionary<int,double>();double sampleSeconds=quick?10:600;
                while(timer.Elapsed.TotalSeconds<sampleSeconds)
                {
                    double elapsed=timer.Elapsed.TotalSeconds;accumulator+=Time.unscaledDeltaTime*speed;var watch=Stopwatch.StartNew();int count=0;
                    while(accumulator>=0.1 && count++<40){driver.Step();accumulator-=0.1;}
                    var snapshot=count>0?driver.Simulation.GetSnapshot():null;watch.Stop();if(snapshot!=null)host.RefreshState(snapshot);int second=(int)elapsed;if(!perSecond.ContainsKey(second))perSecond[second]=0;perSecond[second]+=watch.Elapsed.TotalMilliseconds;
                    int segment=(int)(elapsed/120)%5;Vector3[] centers={new Vector3(35,2,65),new Vector3(96,2,72),new Vector3(72,2,72),new Vector3(48,2,64),new Vector3(250,5,250)};
                    var center=host.World.LocalPoint(centers[segment]);if(segment==3){var truck=snapshot==null?host.State.Vehicles.First(x=>x.Kind==VehicleKind.Truck):snapshot.State.Vehicles.First(x=>x.Kind==VehicleKind.Truck);center=host.World.Position(truck.Motion.Cell);if(truck.Motion.Path.Count>0)center=Vector3.Lerp(center,host.World.Position(truck.Motion.Path[0]),truck.Motion.Progress/4000f);}
                    host.CameraController.Target=center+new Vector3(Mathf.Sin((float)elapsed*0.06f)*12,0,Mathf.Cos((float)elapsed*0.05f)*8);host.CameraController.Distance=segment==4?220:55+Mathf.Sin((float)elapsed*0.04f)*25;host.CameraController.Yaw=host.World.InitialYaw+(float)elapsed*0.4f;
                    gpu.Add(PerformanceRecorder.GpuMilliseconds());var process=ProcessMemory.Read();frames.Add(Time.unscaledDeltaTime*1000);cpu.Add(watch.Elapsed.TotalMilliseconds);rss.Add(process.Resident);committed.Add(process.PrivateCommit);ticks.Add(driver.Simulation.CurrentTick);
                    yield return null;
                }
                timer.Stop();var slow=frames.OrderByDescending(x=>x).Take((int)Math.Ceiling(frames.Count*0.01)).Average();
                runs.Add(new{run,frameCount=frames.Count,seconds=timer.Elapsed.TotalSeconds,averageFps=frames.Count/(frames.Sum()/1000),onePercentLow=1000/slow,peakWorkingSetBytes=rss.Max(),peakPrivateCommitBytes=committed.Max(),speed,logicCpuMilliseconds=cpu.Sum(),maximumLogicCpuMillisecondsPerRealSecond=perSecond.Where(x=>x.Key<(int)timer.Elapsed.TotalSeconds).Max(x=>x.Value),backlogLogicalSeconds=accumulator,achievedTicksPerSecond=(ticks.Last()-ticks.First())/timer.Elapsed.TotalSeconds,gpuFrameMilliseconds=gpu.Any(x=>x.HasValue)?gpu.Where(x=>x.HasValue).Average():(double?)null,gpuStatus=gpu.Any(x=>x.HasValue)?"FrameTimingManager measured GPU frame timing":"FrameTimingManager returned no supported GPU samples",sampleInterval="each presented frame; working set includes shared pages; private commit also recorded"});
                cpuSeconds.AddRange(perSecond.Select(x=>run+","+x.Key+","+x.Value.ToString("F5",CultureInfo.InvariantCulture)));
                File.WriteAllLines(Path.Combine(output,"nominal-"+run+".csv"),new[]{"frame_ms,logic_cpu_ms,working_set_bytes,private_commit_bytes,tick,gpu_frame_ms"}.Concat(frames.Select((v,i)=>v.ToString("F5",CultureInfo.InvariantCulture)+","+cpu[i].ToString("F5",CultureInfo.InvariantCulture)+","+rss[i]+","+committed[i]+","+ticks[i]+","+(gpu[i].HasValue?gpu[i].Value.ToString("F5",CultureInfo.InvariantCulture):""))));
            }
            File.WriteAllText(Path.Combine(output,"performance.json"),SystemJson.Write(new{kind,protocol=quick?"preliminary quick smoke; no performance acceptance":"120s warmup and three 600s windows",qualifiedTargetHardware=false,peakResidentBytes=host.Memory.PeakResident,peakPrivateWorkingSetBytes=host.Memory.PeakPrivateWorkingSet,peakPrivateCommitBytes=host.Memory.PeakPrivateCommit,memorySamplerIntervalMs=100,memorySamplerError=host.Memory.Error,setupElapsedSeconds=setup.Elapsed.TotalSeconds,checkpointTick=checkpoint.State.Tick,workers=checkpoint.State.Workers.Count(x=>x.Employed),trucks=checkpoint.State.Vehicles.Count(x=>x.Kind==VehicleKind.Truck),runs}));
            File.WriteAllLines(Path.Combine(output,"cpu-samples.csv"),cpuSeconds);host.Memory.Export(Path.Combine(output,"memory-samples.csv"));
            ScreenCapture.CaptureScreenshot(Path.Combine(output,"nominal.png"));yield return new WaitForEndOfFrame();Application.Quit(0);
        }
        private static void DrawForecast(GameObject prefab,List<Matrix4x4> roots)
        {
            foreach(var filter in prefab.GetComponentsInChildren<MeshFilter>())
            {
                if(filter.name=="Cargo")continue;var renderer=filter.GetComponent<MeshRenderer>();bool leg=filter.name=="LeftLeg"||filter.name=="RightLeg";var matrices=roots.Select((root,i)=>root*filter.transform.localToWorldMatrix*(leg?Matrix4x4.Rotate(Quaternion.Euler(Mathf.Sin(Time.unscaledTime*9+i)*25*(filter.name=="LeftLeg"?1:-1),0,0)):Matrix4x4.identity)).ToArray();
                for(int sub=0;sub<filter.sharedMesh.subMeshCount;sub++)if(filter.sharedMesh.GetIndexCount(sub)>0)Graphics.DrawMeshInstanced(filter.sharedMesh,sub,renderer.sharedMaterials[sub],matrices,matrices.Length,null,UnityEngine.Rendering.ShadowCastingMode.Off,true);
            }
        }
        private IEnumerator Synthetic(bool quick)
        {
            host.EnterBenchmarkScene();host.Ui.HideForBenchmark();if(host.World!=null)host.World.gameObject.SetActive(false);RenderSettings.fog=false;
            bool logicOnly=args.Contains("--m0-logic-only");if(logicOnly)AudioListener.pause=true;
            var workload=new SyntheticWorkload(20261101);var watch=Stopwatch.StartNew();for(int i=0;i<18000;i++){workload.Step();if(i%100==0)yield return null;}watch.Stop();
            double headlessWall=watch.Elapsed.TotalMilliseconds;double headlessCpu=workload.WorkerCpuMilliseconds+workload.RoadCpuMilliseconds+workload.IndustryCpuMilliseconds;var headlessSystems=new{workersMs=workload.WorkerCpuMilliseconds,roadMs=workload.RoadCpuMilliseconds,industryMs=workload.IndustryCpuMilliseconds,jobs=workload.JobsCompleted};workload=new SyntheticWorkload(20261101);
            if(logicOnly){File.WriteAllText(Path.Combine(output,"synthetic-headless.json"),SystemJson.Write(new{ticks=18000,headlessCpu,headlessWall,headlessSystems,timedScopes="workers, routing and industry; wall time also includes daily aggregate updates, loop overhead and coroutine yields",scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().name,graphicsDevice=SystemInfo.graphicsDeviceType.ToString(),headless=SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null}));host.Memory.Export(Path.Combine(output,"memory-samples.csv"));Application.Quit(0);yield break;}
            if(host.World!=null)host.World.gameObject.SetActive(false);host.CameraController.Target=new Vector3(512,4,512);host.CameraController.Distance=1400;host.CameraController.Snap();host.CameraController.enabled=false;Camera.main.farClipPlane=3500;
            var ground=new GameObject("Synthetic 256 terrain",typeof(MeshFilter),typeof(MeshRenderer));var terrain=new Mesh{indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};var vertices=new Vector3[257*257];var triangles=new int[256*256*6];
            for(int y=0;y<=256;y++)for(int x=0;x<=256;x++)vertices[y*257+x]=new Vector3(x*4,workload.Terrain[Math.Min(255,y)*256+Math.Min(255,x)].HeightDm*0.1f,y*4);
            for(int y=0;y<256;y++)for(int x=0;x<256;x++){int v=y*257+x,t=(y*256+x)*6;triangles[t]=v;triangles[t+1]=v+257;triangles[t+2]=v+258;triangles[t+3]=v;triangles[t+4]=v+258;triangles[t+5]=v+1;}
            terrain.vertices=vertices;terrain.triangles=triangles;terrain.RecalculateNormals();ground.GetComponent<MeshFilter>().sharedMesh=terrain;ground.GetComponent<MeshRenderer>().sharedMaterial=host.Content.Palette[5];
            var frames=new List<double>();var stepCpu=new List<double>();var gpu=new List<double?>();double accumulator=0;watch.Restart();
            var road=new List<Matrix4x4>();var rail=new List<Matrix4x4>();var people=new List<Matrix4x4>();var factories=new List<Matrix4x4>();
            Vector3 Grounded(CellPos p)=>new Vector3(p.X*4,workload.Terrain[p.Y*256+p.X].HeightDm*0.1f,p.Y*4);
            while(watch.Elapsed.TotalSeconds<(quick?10:600))
            {
                accumulator+=Time.unscaledDeltaTime;var logic=Stopwatch.StartNew();int count=0;while(accumulator>=0.1 && count++<40){workload.Step();accumulator-=0.1;}logic.Stop();stepCpu.Add(logic.Elapsed.TotalMilliseconds);
                road.Clear();rail.Clear();people.Clear();factories.Clear();
                for(int i=0;i<70;i++){var p=workload.AgentPosition(i);(i<60?road:rail).Add(Matrix4x4.TRS(Grounded(p),Quaternion.identity,Vector3.one));}
                for(int i=0;i<150;i++){var p=workload.WorkerPosition(i);people.Add(Matrix4x4.TRS(Grounded(p),Quaternion.identity,Vector3.one));}
                for(int i=0;i<30;i++){var p=workload.FacilityPosition(i);factories.Add(Matrix4x4.TRS(Grounded(p),Quaternion.identity,Vector3.one));}
                DrawForecast(host.Content.Models[5],road);DrawForecast(host.Content.Models[8],rail);DrawForecast(host.Content.Models[7],people);DrawForecast(host.Content.Models[4],factories);
                gpu.Add(PerformanceRecorder.GpuMilliseconds());frames.Add(Time.unscaledDeltaTime*1000);yield return null;
            }
            watch.Stop();DrawForecast(host.Content.Models[5],road);DrawForecast(host.Content.Models[8],rail);DrawForecast(host.Content.Models[7],people);DrawForecast(host.Content.Models[4],factories);
            ScreenCapture.CaptureScreenshot(Path.Combine(output,"synthetic.png"));yield return new WaitForEndOfFrame();yield return null;
            File.WriteAllText(Path.Combine(output,"synthetic.json"),SystemJson.Write(new{terrain="65536 actual cells and 256x256 rendered mesh; 32x32 Dijkstra lattice at 8-cell spacing",workers=300,aggregatedResidents=700,peopleTotal=1000,facilities=30,roadAgents=60,railAgentProxies=10,renderedAgents=220,renderedWorkers=150,animatedFigureLimit=150,renderedFacilities=30,headlessTicks=18000,headlessCpuMilliseconds=headlessCpu,headlessWallMilliseconds=headlessWall,headlessSystems,renderedSeconds=watch.Elapsed.TotalSeconds,averageFps=frames.Count/(frames.Sum()/1000),onePercentLow=1000/frames.OrderByDescending(x=>x).Take((int)Math.Ceiling(frames.Count*0.01)).Average(),gpuMilliseconds=gpu.Any(x=>x.HasValue)?gpu.Where(x=>x.HasValue).Average():(double?)null,peakResidentBytes=host.Memory.PeakResident,peakPrivateWorkingSetBytes=host.Memory.PeakPrivateWorkingSet,workload.Tick,workload.PathSearches,workload.Transactions,workload.JobsCompleted,workload.LotCount,renderedSystems=new{workersMs=workload.WorkerCpuMilliseconds,roadMs=workload.RoadCpuMilliseconds,industryMs=workload.IndustryCpuMilliseconds},backlogLogicalSeconds=accumulator,renderedLogicCpuMilliseconds=stepCpu.Sum(),scope="early forecast with simplified individual walkers, aggregated residents, rail path/occupancy proxies and shared M0 lot reservation/transfer and steel WIP transactions; forecast buffers; no city/train/bot or 1.0 certification"}));
            File.WriteAllLines(Path.Combine(output,"synthetic-frames.csv"),new[]{"frame_ms,logic_cpu_ms,gpu_ms"}.Concat(frames.Select((v,i)=>v.ToString("F5",CultureInfo.InvariantCulture)+","+stepCpu[i].ToString("F5",CultureInfo.InvariantCulture)+","+(gpu[i].HasValue?gpu[i].Value.ToString("F5",CultureInfo.InvariantCulture):""))));host.Memory.Export(Path.Combine(output,"memory-samples.csv"));Destroy(ground);Destroy(terrain);Application.Quit(0);
        }
    }
}
#endif
