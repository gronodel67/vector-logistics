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
    public sealed class FreightClearanceAudit : MonoBehaviour
    {
        private sealed class Probe
        {
            public long Owner;
            public bool Freight, Moving;
            public Transform Transform;
            public Bounds Local;
            public Vector3 Previous;
            public Quaternion PreviousRotation;
            public Vector3 Position => Transform.TransformPoint(Local.center);
            public Vector3 Size => Vector3.Scale(Local.size, Transform.lossyScale);
        }

        public void Initialize(GameHost host, string output, bool load=false) => StartCoroutine(Run(host, output,load));

        private IEnumerator Run(GameHost host, string output,bool load)
        {
            bool geometryMeasured=!Environment.GetCommandLineArgs().Contains("--m1-motion-only");
            var demo = load?null:new FreightDemo();
            if(demo!=null)while (demo.Simulation.CurrentTick < 2000) demo.Step();
            var simulation=load?FreightLoadScenario.Create():demo.Simulation;
            host.InstallSimulation(simulation);
            long startTick=simulation.CurrentTick;
            host.HarnessMode = true;
            host.World.ManualPresentation = true;
            host.SetSpeed(1);
            host.World.Paused = false;
            host.Settings.Weather = false;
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
            long comparisons = 0;
            double accumulator = 0;
            var initial = host.State.Freight.Carriers.ToDictionary(x => x.Id, x => x.Steps);
            int frames = load?6000:4800, framesTested=0;
            if(!geometryMeasured)
            {
                string requested=Environment.GetCommandLineArgs().FirstOrDefault(x=>x.StartsWith("--m1-motion-frames=",StringComparison.Ordinal));
                if(requested!=null && int.TryParse(requested.Substring(19),out int limit) && limit>=600 && limit<=6000)frames=limit;
            }
            for (int frame = 0; frame < frames+(load?1200:300) && forbidden.Count < 20; frame++)
            {
                framesTested++;
                int speed = frame>=frames?1:frame < 1200 ? 1 : frame < 2400 ? 2 : 4;
                bool pause = frame >= 1800 && frame < 1860;
                host.SetSpeed(pause ? 0 : speed);
                host.World.Paused = pause;
                host.World.SimulationSpeed = speed;
                if (!pause && frame<frames) accumulator += speed / 6.0;
                while (accumulator >= 1)
                {
                    if(load)simulation.Step();else demo.Step();
                    accumulator--;
                    host.RefreshState();
                }
                host.World.StepPresentation(1f / 60);
                if(frame%600==0)File.WriteAllText(Path.Combine(output,"motion-progress.json"),SystemJson.Write(new{
                    frame,tick=host.State.Tick,geometryMeasured,poseGaps=host.World.FreightPoseGaps(),
                    agents=host.World.Traffic.Agents.Select(a=>host.World.Traffic.Describe(a)).ToArray()}));
                if(!geometryMeasured){if(frame%30==0)yield return null;continue;}
                probes.Clear();
                var freightIds = new HashSet<long>(host.State.Freight.Carriers.Select(x => x.Id));
                foreach (var entity in host.World.GetComponentsInChildren<EntityIdentity>())
                {
                    if (entity.Id <= 0) continue;
                    var geometry = entity.GetComponent<VisualGeometry>();
                    bool freight = freightIds.Contains(entity.Id);
                    bool actor = freight || host.State.Workers.Any(x => x.Id == entity.Id) || host.State.Vehicles.Any(x => x.Id == entity.Id);
                    if (freight)
                    {
                        foreach (var mesh in entity.GetComponentsInChildren<MeshFilter>())
                        {
                            if (!mesh.GetComponent<Renderer>().enabled) continue;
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
                    var pose = (probe.Position, probe.Transform.rotation);
                    if (probe.Moving && history.TryGetValue(probe.Transform, out var prior)) { probe.Previous = prior.Item1; probe.PreviousRotation = prior.Item2; }
                    else { probe.Previous = pose.Item1; probe.PreviousRotation = pose.Item2; }
                }
                foreach(long pair in Pairs(probes))
                {
                    int a=(int)(pair>>32),b=(int)pair;
                    var left = probes[a]; var right = probes[b];
                    if (left.Owner == right.Owner || !left.Freight && !right.Freight || !left.Moving && !right.Moving) continue;
                    var broadA = new Bounds(left.Previous, Vector3.one * left.Size.magnitude);
                    broadA.Encapsulate(new Bounds(left.Position, Vector3.one * left.Size.magnitude));
                    var broadB = new Bounds(right.Previous, Vector3.one * right.Size.magnitude);
                    broadB.Encapsulate(new Bounds(right.Position, Vector3.one * right.Size.magnitude));
                    if (!broadA.Intersects(broadB)) continue;
                    int subdivisions = Math.Max(1, Mathf.CeilToInt(Mathf.Max(
                        Mathf.Max(Vector3.Distance(left.Previous, left.Position), Vector3.Distance(right.Previous, right.Position)) / .1f,
                        Mathf.Max(Quaternion.Angle(left.PreviousRotation, left.Transform.rotation), Quaternion.Angle(right.PreviousRotation, right.Transform.rotation)) / 2)));
                    sensor.size = left.Size; other.size = right.Size;
                    for (int sample = 1; sample <= subdivisions; sample++)
                    {
                        float t = (float)sample / subdivisions;
                        comparisons++;
                        if (Physics.ComputePenetration(sensor, Vector3.Lerp(left.Previous, left.Position, t), Quaternion.Slerp(left.PreviousRotation, left.Transform.rotation, t),
                            other, Vector3.Lerp(right.Previous, right.Position, t), Quaternion.Slerp(right.PreviousRotation, right.Transform.rotation, t), out _, out float penetration) && penetration > .025f)
                        {
                            forbidden.Add(new { frame, tick = host.State.Tick, speed, a = left.Owner, b = right.Owner,
                                left = left.Transform.name, right = right.Transform.name, penetration, sample, subdivisions });
                            break;
                        }
                    }
                }
                history.Clear();
                foreach (var probe in probes.Where(x=>x.Moving)) history[probe.Transform] = (probe.Position, probe.Transform.rotation);
                if (frame % 30 == 0) yield return null;
            }
            var end = host.State;
            var logicalStalled = end.Freight.Carriers.Where(x => x.Steps <= initial[x.Id]).Select(x => x.Id).ToArray();
            var poseGaps=host.World.FreightPoseGaps();
            // A pose from an earlier lap can coincide with the final target.
            // Require the represented route to have reached that lap as well.
            var stalled=logicalStalled.Concat(poseGaps.Where(x=>x.Root>.45f || x.Wagon>.45f || x.RoadPoints!=0 || x.RailPoints!=0).Select(x=>x.Id)).Distinct().ToArray();
            File.WriteAllText(Path.Combine(output, geometryMeasured?"clearance.json":"motion.json"), SystemJson.Write(new
            {
                passed = control && forbidden.Count == 0 && stalled.Length == 0, geometryMeasured, control, comparisons, frames=framesTested, counts = forbidden, stalled, poseGaps,
                settled=host.World.Traffic.Agents.Select(a=>host.World.Traffic.Describe(a)).ToArray(),
                startTick, endTick = end.Tick, agents=end.Freight.Carriers.Count,load,bridgeCrossings=end.Freight.Carriers.Sum(x=>x.BridgeCrossings),speeds = new[] { 1, 2, 4 }, pause = true,
                bodySource = "M1 rigid part mesh bounds and authored M0 body/solid bounds", samplingMeters = .1, samplingDegrees = 2,
                scope = geometryMeasured?"Virtual frame geometry in graphical Player. Samples interpolated translation and rotation. Not a continuous mathematical clearance proof or FPS qualification.":
                    "Movement smoke only. Mesh clearance sampling disabled; this report cannot qualify intersections."
            }));
            Destroy(sensor.gameObject); Destroy(other.gameObject);
            Application.Quit(control && forbidden.Count == 0 && stalled.Length == 0 ? 0 : 1);
        }

        private static IEnumerable<long> Pairs(List<Probe> probes)
        {
            var bins=new Dictionary<Vector2Int,List<int>>();
            var result=new HashSet<long>();
            for(int i=0;i<probes.Count;i++)
            {
                var p=probes[i];var bounds=new Bounds(p.Previous,Vector3.one*p.Size.magnitude);
                bounds.Encapsulate(new Bounds(p.Position,Vector3.one*p.Size.magnitude));
                for(int x=Mathf.FloorToInt(bounds.min.x/8);x<=Mathf.FloorToInt(bounds.max.x/8);x++)
                for(int z=Mathf.FloorToInt(bounds.min.z/8);z<=Mathf.FloorToInt(bounds.max.z/8);z++)
                {
                    var key=new Vector2Int(x,z);
                    if(!bins.TryGetValue(key,out var occupants))bins[key]=occupants=new List<int>();
                    foreach(int prior in occupants)
                        if(probes[prior].Owner!=p.Owner && (probes[prior].Freight||p.Freight) && (probes[prior].Moving||p.Moving))
                            result.Add(((long)prior<<32)|(uint)i);
                    occupants.Add(i);
                }
            }
            return result.OrderBy(x=>x);
        }
    }
}
#endif
