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
    public sealed class OccupancyAudit:MonoBehaviour
    {
        public void Initialize(GameHost host,string output,string[] args){StartCoroutine(Run(host,output,args));}
        static bool Mover(VisualGeometry v)=>v.ModelName=="Worker"||v.ModelName=="WorkerB"||v.ModelName=="Truck"||v.ModelName=="RecruitmentBus"||v.ModelName=="ConstructionMachine";
        static bool Worker(VisualGeometry v)=>v.ModelName.StartsWith("Worker");
        static Bounds LocalBody(VisualGeometry v){var b=v.Body;b.SetMinMax(b.min+Vector3.up*.23f,b.max);return b;}
        static float Depth(Bounds a,Bounds b){var d=a.extents+b.extents;var c=a.center-b.center;return Mathf.Min(d.x-Mathf.Abs(c.x),d.y-Mathf.Abs(c.y),d.z-Mathf.Abs(c.z));}
        private IEnumerator Run(GameHost host,string output,string[] args)
        {
            host.HarnessMode=true;host.Settings.Quality=GraphicsPreset.Medium;host.ApplySettings();QualitySettings.vSyncCount=0;Application.targetFrameRate=-1;int samples=0;long checks=0;var failures=new List<object>();var counts=new Dictionary<string,int>();var hashes=new List<object>();
            var sensorA=new GameObject("Occupancy sensor A").AddComponent<BoxCollider>();var sensorB=new GameObject("Occupancy sensor B").AddComponent<BoxCollider>();
            sensorA.gameObject.layer=sensorB.gameObject.layer=2;sensorA.transform.position=new Vector3(-10000,-10000,-10000);sensorB.transform.position=new Vector3(-10020,-10000,-10000);
            sensorA.center=sensorB.center=Vector3.zero;sensorA.size=sensorB.size=Vector3.one;
            yield return new WaitForFixedUpdate();Physics.SyncTransforms();
            bool positiveControlPassed=Physics.ComputePenetration(sensorA,Vector3.zero,Quaternion.identity,sensorB,Vector3.right*.25f,Quaternion.identity,out _,out float controlDepth)&&controlDepth>.5f&&!Physics.ComputePenetration(sensorA,Vector3.zero,Quaternion.identity,sensorB,Vector3.right*3,Quaternion.identity,out _,out _);
            if(!positiveControlPassed)throw new InvalidOperationException("Occupancy physics positive control failed");
            bool Penetrates(VisualGeometry a,VisualGeometry b,Bounds localB,bool mover,out float depth)
            {
                var body=LocalBody(a);sensorA.center=body.center;sensorA.size=body.size;
                Vector3 position;Quaternion rotation;
                if(mover){sensorB.center=localB.center;sensorB.size=localB.size;position=b.transform.position;rotation=b.transform.rotation;}
                else{var box=b.WorldBox(localB);sensorB.center=Vector3.zero;sensorB.size=box.size;position=box.center;rotation=Quaternion.identity;}
                return Physics.ComputePenetration(sensorA,a.transform.position,a.transform.rotation,sensorB,position,rotation,out _,out depth);
            }
            IEnumerator Sample(string stage)
            {
                yield return null;yield return new WaitForEndOfFrame();samples++;var all=host.World.GetComponentsInChildren<VisualGeometry>();
                if(stage.StartsWith("arrival-")||stage=="settled"||stage=="construction-and-traffic"&&host.State.Tick%500==0)ScreenCapture.CaptureScreenshot(Path.Combine(output,stage.StartsWith("arrival-")||stage=="settled"?stage+".png":"tick-"+host.State.Tick+".png"));
                foreach(var a in all.Where(Mover))foreach(var b in all.Where(b=>b!=a&&b.ModelName!="Road"))
                {
                    if(Mover(b)&&b.GetInstanceID()<a.GetInstanceID())continue;float depth=0;
                    if(Mover(b)){if(!Penetrates(a,b,LocalBody(b),true,out depth))depth=0;}else foreach(var solid in b.Solids)if(Penetrates(a,b,solid,false,out float d))depth=Mathf.Max(depth,d);
                    checks++;if(depth<=.025f)continue;
                    string type=Worker(a)?Mover(b)?Worker(b)?"person/person":"person/vehicle":"person/object":Mover(b)?Worker(b)?"person/vehicle":"vehicle/vehicle":"vehicle/object";
                    counts[type]=counts.TryGetValue(type,out int n)?n+1:1;
                    if(failures.Count<40){failures.Add(new{stage,tick=host.State.Tick,type,first=a.ModelName,second=b.ModelName,depth,firstPosition=a.transform.position.ToString(),secondPosition=b.transform.position.ToString()});if(failures.Count<=8)ScreenCapture.CaptureScreenshot(Path.Combine(output,"overlap-"+failures.Count+".png"));}
                }
                foreach(var a in all.Where(Mover))foreach(var box in host.World.ScenerySolids)
                {
                    var body=LocalBody(a);sensorA.center=body.center;sensorA.size=body.size;sensorB.center=Vector3.zero;sensorB.size=box.size;checks++;
                    if(Physics.ComputePenetration(sensorA,a.transform.position,a.transform.rotation,sensorB,box.center,Quaternion.identity,out _,out float depth)&&depth>.025f){counts["actor/scenery"]=counts.TryGetValue("actor/scenery",out int n)?n+1:1;if(failures.Count<40)failures.Add(new{stage,tick=host.State.Tick,type="actor/scenery",actor=a.ModelName,depth});}
                }
            }
            foreach(uint seed in new[]{1u,42u,20261101u})
            {
                host.NewM0DiagnosticGame(seed);host.SetSpeed(0);host.Ui.Close();var sim=new Simulation(host.Config,seed);while(sim.CurrentTick<130)sim.Step();host.InstallSimulation(sim);host.SetSpeed(0);yield return Sample("arrival-"+seed);hashes.Add(new{seed,tick=sim.CurrentTick,hash=CanonicalStateWriter.Hex(sim.ComputeLogicalHash())});
            }
            var driver=new ScenarioDriver(PresetCatalog.Get("m0-endurance-v2"),20261101,"nominal"){ScheduleRoadWork=false};host.InstallSimulation(driver.Simulation);host.World.ManualPresentation=true;host.World.Paused=false;
            int until=args.Contains("--m0-quick")?4000:6000;var limit=args.FirstOrDefault(a=>a.StartsWith("--m0-until="));if(limit!=null)until=int.Parse(limit.Substring(11));
            var speedArg=args.FirstOrDefault(a=>a.StartsWith("--m0-speed="));int speed=speedArg==null?1:int.Parse(speedArg.Substring(11));
            while(driver.Simulation.CurrentTick<until)
            {
                driver.Step();host.InstallHarnessReference(driver.Simulation);host.RefreshState();host.World.Paused=false;host.World.SimulationSpeed=speed;host.World.StepPresentation(.1f/speed);
                if(driver.Simulation.CurrentTick%250==0)File.WriteAllText(Path.Combine(output,"progress.json"),SystemJson.Write(new{tick=driver.Simulation.CurrentTick,samples,checks,counts,plans=host.World.Traffic.Plans,planFailures=host.World.Traffic.PlanFailures,agents=host.World.Traffic.Agents.Select(a=>new{a.Id,a.Person,a.Machine,a.Standing,a.Blocked,a.Yaw,pendingSearch=a.Search!=null,a.SearchNodes,staticClear=host.World.Traffic.StaticFree(a),blockers=host.World.Traffic.Blockers(a),position=a.Position.ToString(),goal=a.Goal.ToString(),raw=a.Raw.ToString(),path=a.Path.Count,next=a.Path.Count>0?a.Path[0].ToString():""})}));
                if(driver.Simulation.CurrentTick%5==0)yield return Sample("construction-and-traffic");
            }
            var waitsAtEnd=host.World.Traffic.Agents.Where(a=>a.Blocked>3&&(a.Position-a.Goal).sqrMagnitude>4).Select(a=>new{a.Id,a.Person,a.Standing,a.Blocked,distanceToGoal=Vector2.Distance(a.Position,a.Goal)}).ToArray();
            // A queue at one instant is not a deadlock. Freeze logical targets and require
            // the same bodies to finish their manoeuvres within60 simulated seconds.
            var settlingTrace=new List<object>();
            for(int i=0;i<1200;i++){host.World.Paused=false;host.World.SimulationSpeed=speed;host.World.StepPresentation(.05f/speed);if(i%20==0||i>=1100)settlingTrace.Add(new{seconds=(i+1)*.05f,agents=host.World.Traffic.Agents.Select(a=>host.World.Traffic.Describe(a)).ToArray()});if(i%20==0)yield return Sample("settling");}
            File.WriteAllText(Path.Combine(output,"settling-trace.json"),SystemJson.Write(settlingTrace));
            yield return Sample("settled");
            var stalled=host.World.Traffic.Agents.Where(a=>(a.Position-a.Goal).sqrMagnitude>4).Select(a=>new{a.Id,a.Person,a.Standing,a.Blocked,distanceToGoal=Vector2.Distance(a.Position,a.Goal)}).ToArray();
            File.WriteAllText(Path.Combine(output,"occupancy.json"),SystemJson.Write(new{passed=positiveControlPassed&&counts.Count==0&&stalled.Length==0,positiveControlPassed,samples,checks,counts,failures,waitsAtEnd,stalled,settledAgents=host.World.Traffic.Agents.Select(a=>new{a.Id,a.Person,a.Blocked,a.Yaw,pendingSearch=a.Search!=null,a.SearchNodes,raw=a.Raw.ToString(),position=a.Position.ToString(),goal=a.Goal.ToString(),path=a.Path.Count}),hashes,finalHash=CanonicalStateWriter.Hex(driver.Simulation.ComputeLogicalHash()),plans=host.World.Traffic.Plans,planFailures=host.World.Traffic.PlanFailures,speed,until,settlingSimulatedSeconds=60,scope="Independent Unity Physics.ComputePenetration on rendered oriented actor boxes versus mesh-component solids, all pedestrians and excavator included. Virtual presentation substeps accompany every logical tick at the recorded speed; actual native frames sampled. Records current queues, then freezes logical targets and requires all actors to approach their goals within60 simulated seconds. No simulation writes."}));Application.Quit(0);
        }
    }
}
#endif
