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
    public sealed class TrafficRenderAudit : MonoBehaviour
    {
        public void Initialize(GameHost host,string output){StartCoroutine(Run(host,output));}
        private static float Gap(Bounds a,Bounds b)
        {var d=a.center-b.center;var e=a.extents+b.extents;return Mathf.Max(Mathf.Abs(d.x)-e.x,Mathf.Abs(d.y)-e.y,Mathf.Abs(d.z)-e.z);}
        private static object Box(Bounds b)=>new{center=new[]{b.center.x,b.center.y,b.center.z},size=new[]{b.size.x,b.size.y,b.size.z}};
        private IEnumerator Run(GameHost host,string output)
        {
            host.HarnessMode=true;var cfg=PresetCatalog.Get("m0-endurance-v2");var driver=new ScenarioDriver(cfg,20261101,"nominal"){ScheduleRoadWork=false};
            bool junction=Environment.GetCommandLineArgs().Contains("--m0-traffic-junction"),hired=false,routed=false;if(junction)driver.StartDelayTicks=36001;
            while(driver.NominalStartTick==0)
            {
                for(int i=0;i<40&&driver.NominalStartTick==0;i++)
                {
                    long tick=driver.Simulation.CurrentTick;
                    if(junction&&tick==130)
                    {
                        foreach(var command in ScenarioCommands.Setup(true)){if(command.Kind==CommandKind.PlaceBuilding&&command.Building==BuildingKind.Warehouse){command.Origin=new CellPos(14,21);command.Access=new CellPos(14,20);}driver.Send(command);}
                        driver.Send(new GameCommand{Kind=CommandKind.PlaceRoadPolyline,Cells=Enumerable.Range(16,5).Select(y=>new CellPos(14,y)).ToList()});
                    }
                    if(junction&&tick>130&&tick%10==0)
                    {
                        var state=driver.Simulation.Capture().State;
                        if(!hired&&state.Buildings.Any(x=>x.Kind==BuildingKind.Bunkhouse&&x.Stage==Stage.Ready)){driver.Send(new GameCommand{Kind=CommandKind.Recruit,Quantity=12});hired=true;}
                        if(!routed&&state.Buildings.All(x=>x.Stage>=Stage.Ready)&&state.Roads.Count>=28)
                        {
                            var route=ScenarioCommands.CanonicalRoute(state);route.Stops[0].Operations[0].Quantity=1;route.Stops[2].Operations[0].Quantity=2;route.Stops[3].Operations[1].Quantity=1;route.Stops[5].Operations[0].Quantity=1;
                            driver.Send(new GameCommand{Kind=CommandKind.ReplaceRoute,Route=route});foreach(var truck in state.Vehicles.Where(x=>x.Kind==VehicleKind.Truck).OrderBy(x=>x.Id))driver.Send(new GameCommand{Kind=CommandKind.AssignTruck,EntityId=truck.Id});driver.Send(new GameCommand{Kind=CommandKind.SetRouteEnabled,Enabled=true});routed=true;
                        }
                        if(routed&&state.Workers.Count(x=>x.Employed)==20&&state.Vehicles.Count(x=>x.Kind==VehicleKind.Truck)==5)driver.NominalStartTick=tick;
                    }
                    driver.Step();if(driver.Simulation.CurrentTick>10000&&driver.NominalStartTick==0)throw new InvalidDataException("Paid junction fixture did not become ready");
                }
                yield return null;
            }
            host.InstallSimulation(driver.Simulation);host.Ui.Close();yield return null;
            var ids=new HashSet<long>(host.State.Vehicles.Where(v=>v.Kind!=VehicleKind.Machine).Select(v=>v.Id));
            var actors=host.World.GetComponentsInChildren<EntityIdentity>().Where(x=>ids.Contains(x.Id)).OrderBy(x=>x.Id).ToArray();
            if(actors.Length!=ids.Count||host.State.Vehicles.Count(v=>v.Kind==VehicleKind.Truck)!=5)throw new InvalidDataException("Five-truck rendered fixture incomplete");
            var rows=new List<string>{"frame,tick,pairs,minimum_axis_clearance_m"};var clock=new FixedTickClock();var watch=Stopwatch.StartNew();double prior=0;int frames=0;long comparisons=0;float minimum=float.MaxValue;object failure=null;
            while(watch.Elapsed.TotalSeconds<180)
            {
                double now=watch.Elapsed.TotalSeconds;int count=clock.Advance(now-prior,()=>driver.Step());prior=now;if(count>0){host.InstallHarnessReference(driver.Simulation);host.RefreshState();}
                host.CameraController.Target=actors[frames/600%actors.Length].transform.position;host.CameraController.Distance=55;
                yield return new WaitForEndOfFrame();float frameMinimum=float.MaxValue;int pairs=0;
                for(int i=0;i<actors.Length;i++)for(int j=i+1;j<actors.Length;j++)
                {
                    var a=actors[i].GetComponent<MeshRenderer>().bounds;var b=actors[j].GetComponent<MeshRenderer>().bounds;float gap=Gap(a,b);frameMinimum=Mathf.Min(frameMinimum,gap);minimum=Mathf.Min(minimum,gap);pairs++;comparisons++;
                    if(gap<-0.02f&&failure==null)
                    {
                        failure=new{frame=frames,tick=driver.Simulation.CurrentTick,first=actors[i].Id,second=actors[j].Id,axisClearanceMeters=gap,firstBounds=Box(a),secondBounds=Box(b)};
                        host.CameraController.Target=(a.center+b.center)*0.5f;host.CameraController.Distance=28;host.CameraController.Snap();host.CameraController.enabled=false;host.World.enabled=false;
                    }
                }
                rows.Add(frames+","+driver.Simulation.CurrentTick+","+pairs+","+frameMinimum.ToString("F6",CultureInfo.InvariantCulture));frames++;
                if(failure!=null)break;yield return null;
            }
            watch.Stop();ScreenCapture.CaptureScreenshot(Path.Combine(output,failure==null?"traffic.png":"traffic-overlap.png"));yield return null;yield return new WaitForEndOfFrame();
            File.WriteAllText(Path.Combine(output,"rendered-traffic.json"),SystemJson.Write(new{passed=failure==null,scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().name,seconds=watch.Elapsed.TotalSeconds,frames,comparisons,minimumAxisClearanceMeters=minimum,penetrationToleranceMeters=0.02f,vehicleIds=actors.Select(x=>x.Id),startWorkers=20,startTrucks=5,endTick=driver.Simulation.CurrentTick,clock.BacklogSeconds,failure,scope="native real-x1 frames and actual world-space root mesh bounds for five trucks and recruiting bus, including parking; no fast replay; excludes machine/pedestrian collision behavior; this instrumented check is not an FPS qualification"}));
            File.WriteAllLines(Path.Combine(output,"traffic-frames.csv"),rows);host.Memory.Export(Path.Combine(output,"memory-samples.csv"));Application.Quit(failure==null?0:1);
        }
    }
}
