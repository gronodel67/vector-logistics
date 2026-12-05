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
    public sealed class TownClearanceAudit : MonoBehaviour
    {
        private sealed class Probe
        {
            public long Owner;
            public bool Freight, Moving;
            public Transform Transform;
            public Bounds Local;
            public Bounds Broad;
            public Vector3 Previous;
            public Quaternion PreviousRotation;
            public Vector3 Position,Size;
            public Quaternion Rotation;
            public void Sample(){Position=Transform.TransformPoint(Local.center);Size=Vector3.Scale(Local.size,Transform.lossyScale);Rotation=Transform.rotation;}
        }

        public void Initialize(GameHost host, string output, bool load=false,bool crisis=false) => StartCoroutine(Run(host,output,load,crisis));

        internal IEnumerator RunIndustry(GameHost host,string output,IndustryDemo industry)=>Run(host,output,false,false,industry);
        internal IEnumerator RunIndustryLoad(GameHost host,string output,IndustryLoadDriver driver)=>Run(host,output,true,false,industryLoad:driver);

        private IEnumerator Run(GameHost host, string output,bool load,bool crisisMode,IndustryDemo industry=null,IndustryLoadDriver industryLoad=null)
        {
            var arguments=Environment.GetCommandLineArgs();
            bool geometryMeasured=!arguments.Contains("--m2-motion-only");
            bool wildlifeMeasured=arguments.Contains("--m0-wildlife-clearance");
            var demo=load||crisisMode||industry!=null?null:new TownDemo();var crisis=crisisMode?new TownCrisis():null;
            if(demo!=null)while(demo.Simulation.CurrentTick<11000)demo.Step();
            if(crisis!=null)while(crisis.Simulation.CurrentTick<24000)crisis.Step();
            var simulation=industry?.Simulation??industryLoad?.Simulation??(load?TownLoadScenario.Create():crisisMode?crisis.Simulation:demo.Simulation);
            host.InstallSimulation(simulation);
            long startTick=simulation.CurrentTick;
            host.HarnessMode = true;
            host.World.ManualPresentation = true;
            host.SetSpeed(1);
            host.World.Paused = false;
            host.Settings.Weather = false;
            var quiet=wildlifeMeasured?IndustryBenchmark.FindQuietCameraTarget(host.State):null;
            if(quiet.HasValue)host.CameraController.Distance=43;
            var sensor = new GameObject("Freight probe", typeof(BoxCollider)).GetComponent<BoxCollider>();
            var other = new GameObject("Freight control", typeof(BoxCollider)).GetComponent<BoxCollider>();
            sensor.transform.position = other.transform.position = Vector3.one * -10000;
            sensor.size = other.size = Vector3.one;
            bool control = Physics.ComputePenetration(sensor, Vector3.zero, Quaternion.identity, other, Vector3.right * .25f,
                Quaternion.identity, out _, out float depth) && depth > .5f &&
                !Physics.ComputePenetration(sensor, Vector3.zero, Quaternion.identity, other, Vector3.right * 2, Quaternion.identity, out _, out _);
            var forbidden = new List<object>();
            var probes = new List<Probe>();
            var history = new Dictionary<Transform, (Vector3, Quaternion)>();
            var probeBins=new Dictionary<Vector2Int,List<int>>();
            var pairs=new HashSet<long>();
            long comparisons = 0;
            double accumulator = 0;
            var initial = host.State.Freight.Carriers.ToDictionary(x => x.Id, x => x.Steps);
            int frames = load?6000:4800, framesTested=0;
            if(!geometryMeasured)
            {
                string requested=Environment.GetCommandLineArgs().FirstOrDefault(x=>x.StartsWith("--m2-motion-frames=",StringComparison.Ordinal));
                if(requested!=null && int.TryParse(requested.Substring(19),out int limit) && limit>=600 && limit<=6000)frames=limit;
            }
            int drainSeconds=load?120:60;
            string drainOption=Environment.GetCommandLineArgs().FirstOrDefault(x=>x.StartsWith("--m2-drain-seconds=",StringComparison.Ordinal));
            if(drainOption!=null&&(!int.TryParse(drainOption.Substring(19),out drainSeconds)||drainSeconds<60||drainSeconds>1800))throw new ArgumentException("M2 drain seconds must be 60..1800");
            bool Unsettled(PresentationTraffic.Agent a)=>a.GoalUnavailable||(a.Position-a.Goal).magnitude>.45f||a.PinnedRoute&&Mathf.Abs(Mathf.DeltaAngle(a.Yaw,a.DesiredYaw))>2||a.RoadYield||a.Person&&a.YieldTime>0;
            bool PresentationSettled()=>!host.World.HasPendingTownPresentation&&!host.World.Traffic.Agents.Any(Unsettled)&&host.World.FreightPoseGaps().All(g=>g.Root<=.45f&&g.Wagon<=.45f&&g.RoadPoints==0&&g.RailPoints==0);
            for (int frame = 0; frame < frames+drainSeconds*60 && forbidden.Count < 20; frame++)
            {
                framesTested++;
                int speed = frame>=frames?1:frame < 1200 ? 1 : frame < 2400 ? 2 : 4;
                bool pause = frame >= 1800 && frame < 1860;
                host.SetSpeed(pause ? 0 : speed);
                host.World.Paused = pause;
                host.World.SimulationSpeed = speed;
                if(frame>=frames)host.World.Traffic.AllowTerminalRoadYield=true;
                if (!pause && frame<frames) accumulator += speed / 6.0;
                while (accumulator >= 1)
                {
                    if(industry!=null)industry.Step();else if(industryLoad!=null)industryLoad.Step();else if(load)simulation.Step();else if(crisisMode)crisis.Step();else demo.Step();
                    accumulator--;
                    host.RefreshState();
                }
                if(wildlifeMeasured)
                {
                    if(quiet.HasValue&&frame%60==0)
                    {
                        float angle=host.World.InitialYaw+frame*.025f;
                        var offset=Quaternion.Euler(0,angle,0)*Vector3.forward*18;
                        host.CameraController.Yaw=angle;
                        host.CameraController.SnapTo(host.World.Position(quiet.Value)+offset);
                    }
                    host.World.StepPresentationFrame(1f/60);
                }
                else host.World.StepPresentation(1f/60);
                if(frame%600==0)File.WriteAllText(Path.Combine(output,"navigation-geometry.json"),SystemJson.Write(new{frame,solids=host.World.Traffic.NavigationGeometry()}));
                if(frame%600==0)File.WriteAllText(Path.Combine(output,"navigation-context.json"),SystemJson.Write(new{frame,context=host.World.Traffic.NavigationContext()}));
                if(frame%600==0)File.WriteAllText(Path.Combine(output,"motion-progress.json"),SystemJson.Write(new{
                    frame,tick=host.State.Tick,geometryMeasured,poseGaps=host.World.FreightPoseGaps(),
                    agents=host.World.Traffic.Agents.Select(a=>host.World.Traffic.Describe(a)).ToArray(),buses=host.World.TownBusQueueDiagnostics(),parking=host.World.FreightParkingDiagnostics()}));
                if(!geometryMeasured){if(frame>=frames&&frame%60==0&&PresentationSettled())break;if(frame%30==0)yield return null;continue;}
                // Passenger transitions can replace renderers between snapshots.
                // Enumerate the live transforms before sampling each geometry frame.
                probes.Clear();
                var freightIds = new HashSet<long>(host.State.Freight.Carriers.Select(x => x.Id));
                var workerIds=new HashSet<long>(host.State.Workers.Select(x=>x.Id));
                var vehicleIds=new HashSet<long>(host.State.Vehicles.Select(x=>x.Id));
                foreach (var entity in host.World.GetComponentsInChildren<EntityIdentity>())
                {
                    var geometry = entity.GetComponent<VisualGeometry>();
                    bool person=geometry?.ModelName?.StartsWith("Worker")??false;
                    if(entity.Id<=0&&!person)continue;
                    bool freight = freightIds.Contains(entity.Id);
                    bool actor = person || freight || workerIds.Contains(entity.Id) || vehicleIds.Contains(entity.Id);
                    if (freight)
                    {
                        foreach (var mesh in entity.GetComponentsInChildren<MeshFilter>())
                        {
                            var renderer=mesh.GetComponent<Renderer>();
                            if (renderer==null||!renderer.enabled||mesh.sharedMesh==null) continue;
                            probes.Add(new Probe { Owner = entity.Id, Freight = true, Moving = true,
                                Transform = mesh.transform, Local = mesh.sharedMesh.bounds });
                        }
                    }
                    else if (geometry != null)
                    {
                        if (actor) probes.Add(new Probe { Owner = entity.Id, Moving = true, Transform = entity.transform, Local = geometry.Body });
                        else foreach (var solid in geometry.Solids.Where(x => x.max.y > .23f))
                            probes.Add(new Probe { Owner = entity.Id, Transform = entity.transform, Local = solid });
                    }
                }
                foreach (var probe in probes)
                {
                    probe.Sample();var pose = (probe.Position, probe.Rotation);
                    if (probe.Moving && history.TryGetValue(probe.Transform, out var prior)) { probe.Previous = prior.Item1; probe.PreviousRotation = prior.Item2; }
                    else { probe.Previous = pose.Item1; probe.PreviousRotation = pose.Item2; }
                    var size=Vector3.one*probe.Size.magnitude;
                    probe.Broad=new Bounds(probe.Previous,size);
                    probe.Broad.Encapsulate(new Bounds(probe.Position,size));
                }
                foreach(long pair in Pairs(probes,probeBins,pairs))
                {
                    int a=(int)(pair>>32),b=(int)pair;
                    var left = probes[a]; var right = probes[b];
                    if (left.Owner == right.Owner || !left.Moving && !right.Moving) continue;
                    if (!left.Broad.Intersects(right.Broad)) continue;
                    int subdivisions = Math.Max(1, Mathf.CeilToInt(Mathf.Max(
                        Mathf.Max(Vector3.Distance(left.Previous, left.Position), Vector3.Distance(right.Previous, right.Position)) / .1f,
                        Mathf.Max(Quaternion.Angle(left.PreviousRotation, left.Rotation), Quaternion.Angle(right.PreviousRotation, right.Rotation)) / 2)));
                    sensor.size = left.Size; other.size = right.Size;
                    for (int sample = 1; sample <= subdivisions; sample++)
                    {
                        float t = (float)sample / subdivisions;
                        comparisons++;
                        if (Physics.ComputePenetration(sensor, Vector3.Lerp(left.Previous, left.Position, t), Quaternion.Slerp(left.PreviousRotation, left.Rotation, t),
                            other, Vector3.Lerp(right.Previous, right.Position, t), Quaternion.Slerp(right.PreviousRotation, right.Rotation, t), out _, out float penetration) && penetration > .025f)
                        {
                            forbidden.Add(new { frame, tick = host.State.Tick, speed, a = left.Owner, b = right.Owner,
                                left = left.Transform.name, right = right.Transform.name, penetration, sample, subdivisions,
                                fromA=left.Previous.ToString("F4"),toA=left.Position.ToString("F4"),fromB=right.Previous.ToString("F4"),toB=right.Position.ToString("F4"),
                                traffic=host.World.Traffic.Agents.Where(actor=>actor.Id==left.Owner||actor.Id==right.Owner).Select(actor=>host.World.Traffic.Describe(actor)).ToArray() });
                            break;
                        }
                    }
                }
                history.Clear();
                foreach (var probe in probes.Where(x=>x.Moving)) history[probe.Transform] = (probe.Position, probe.Rotation);
                if(frame>=frames&&frame%60==0&&PresentationSettled())break;
                if (frame % 30 == 0) yield return null;
            }
            var end = host.State;
            var poseGaps=host.World.FreightPoseGaps();
            var stationary=end.Freight.Carriers.Where(x=>x.Arrived&&x.Steps<=(initial.TryGetValue(x.Id,out int before)?before:0)).ToArray();
            // The crisis deliberately disables consumption. A carrier waiting
            // at a full receiver has completed its visible goal. Keep this
            // explicit exception separate from actual path/pose stagnation.
            bool ExpectedStockWait(FreightCarrier carrier)=>crisisMode&&carrier.Reason==Reason.DestinationFull&&carrier.RoadBay>=0&&carrier.Path.Count==0&&
                poseGaps.Any(p=>p.Id==carrier.Id&&p.Root<=.45f&&p.Wagon<=.45f&&p.RoadPoints==0&&p.RailPoints==0);
            bool UnassignedSpare(FreightCarrier carrier)=>end.Industry!=null&&carrier.RouteId==0&&carrier.RequestedRouteId==0&&
                carrier.RoadBay>=0&&carrier.Path.Count==0&&poseGaps.Any(p=>p.Id==carrier.Id&&p.Root<=.45f&&p.RoadPoints==0);
            var logicalStalled=stationary.Where(x=>!ExpectedStockWait(x)&&!UnassignedSpare(x)).Select(x=>x.Id).ToArray();
            var logicalStationary=stationary.Select(x=>new{x.Id,reason=x.Reason.ToString(),x.Steps,x.RoadBay,path=x.Path.Count,
                expectedStockWait=ExpectedStockWait(x),unassignedSpare=UnassignedSpare(x)}).ToArray();
            // A pose from an earlier lap can coincide with the final target.
            // Require the represented route to have reached that lap as well.
            var workerGaps=host.World.Traffic.Agents.Where(Unsettled).Select(a=>a.Id).ToArray();
            var pendingPassengers=host.World.TownPendingPresentationGoals();
            var stalled=workerGaps.Concat(pendingPassengers).Concat(logicalStalled).Concat(poseGaps.Where(x=>x.Root>.45f || x.Wagon>.45f || x.RoadPoints!=0 || x.RailPoints!=0).Select(x=>x.Id)).Distinct().ToArray();
            var wildlife=host.World.Wildlife;
            File.WriteAllText(Path.Combine(output, geometryMeasured?"clearance.json":"motion.json"), SystemJson.Write(new
            {
                passed = control && forbidden.Count == 0 && stalled.Length == 0, completionPolicy="all-visible-goals-v3", geometryMeasured, control, comparisons, frames=framesTested,requestedDrainSeconds=drainSeconds,settlingSeconds=Math.Max(0,framesTested-frames)/60.0, counts = forbidden, stalled, poseGaps,pendingPassengers,
                buildId=host.Content.BuildId,logicalHash=CanonicalStateWriter.Hex(simulation.ComputeLogicalHash()),
                wildlife=wildlifeMeasured?new{disabled=wildlife==null,quietCell=quiet.HasValue?new[]{quiet.Value.X,quiet.Value.Y}:null,
                    spawned=wildlife?.Spawned,peak=wildlife?.Peak,reached=wildlife?.Reached,detours=wildlife?.Detoured,
                    intersections=wildlife?.Intersections,emergencyRemovals=wildlife?.Removed}:null,
                settled=host.World.Traffic.Agents.Select(a=>host.World.Traffic.Describe(a)).ToArray(),buses=host.World.TownBusQueueDiagnostics(),passengerTransitions=host.World.TownPassengerTransitionDiagnostics(),logicalStationary,parking=host.World.FreightParkingDiagnostics(),
                startTick, endTick = end.Tick, agents=end.Freight.Carriers.Count,workers=end.Workers.Count,residents=TownPopulation.Total(end),load,fixture=industry?.Recording.Scenario??(industryLoad!=null?IndustryLoadScenario.Version:load?TownLoadScenario.Version:null),crisisMode,departed=end.Town.Departed.Count,bridgeCrossings=end.Freight.Carriers.Sum(x=>x.BridgeCrossings),speeds = new[] { 1, 2, 4 }, pause = true,
                bodySource = industry==null && industryLoad==null ? "M2 editable building parts, M1 rigid meshes, authored pedestrian and vehicle envelopes" :
                    "M3 and M2 editable building parts, M1 rigid meshes, authored pedestrian and vehicle envelopes",
                samplingMeters = .1, samplingDegrees = 2,
                scope = geometryMeasured?"Virtual frame geometry in graphical Player. Samples interpolated translation and rotation. Not a continuous mathematical clearance proof or FPS qualification.":
                    "Movement smoke only. Mesh clearance sampling disabled; this report cannot qualify intersections."
            }));
            Destroy(sensor.gameObject); Destroy(other.gameObject);
            Application.Quit(control && forbidden.Count == 0 && stalled.Length == 0 ? 0 : 1);
        }

        private static IEnumerable<long> Pairs(List<Probe> probes,Dictionary<Vector2Int,List<int>> bins,HashSet<long> result)
        {
            foreach(var bucket in bins.Values)bucket.Clear();
            result.Clear();
            for(int i=0;i<probes.Count;i++)
            {
                var p=probes[i];var bounds=p.Broad;
                for(int x=Mathf.FloorToInt(bounds.min.x/8);x<=Mathf.FloorToInt(bounds.max.x/8);x++)
                for(int z=Mathf.FloorToInt(bounds.min.z/8);z<=Mathf.FloorToInt(bounds.max.z/8);z++)
                {
                    var key=new Vector2Int(x,z);
                    if(!bins.TryGetValue(key,out var occupants))bins[key]=occupants=new List<int>();
                    foreach(int prior in occupants)
                        if(probes[prior].Owner!=p.Owner && (probes[prior].Moving||p.Moving))
                            result.Add(((long)prior<<32)|(uint)i);
                    occupants.Add(i);
                }
            }
            return result.OrderBy(x=>x);
        }
    }
}
#endif
