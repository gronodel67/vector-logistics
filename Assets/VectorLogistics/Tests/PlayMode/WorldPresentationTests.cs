using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class WorldPresentationTests
    {
        [UnityTest]
        public IEnumerator IdleWorkerWalksToShelterAndReturnsThroughItsEntrance()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();
            host.HarnessMode=true;
            host.NewM0DiagnosticGame(20261101);
            host.SetSpeed(0);
            for(int i=0;i<150;i++)host.Simulation.Step(true);
            var hash=host.Simulation.ComputeLogicalHash();
            var snapshot=host.Simulation.GetSnapshot().State;
            var camp=snapshot.Buildings.Single(b=>b.Kind==BuildingKind.Camp);
            var worker=snapshot.Workers.First();
            foreach(var other in snapshot.Workers)other.Employed=other==worker;
            snapshot.Vehicles.Clear();
            var start=new CellPos(camp.Access.X+4,camp.Access.Y);
            worker.Motion.Cell=start;
            worker.Motion.Path.Clear();
            worker.Motion.Progress=0;
            worker.Task=WorkerTask.Idle;

            var world=host.World;
            world.ManualPresentation=true;
            world.Present(snapshot,true);
            var initial=Person().transform.position;
            for(int i=0;i<45;i++)
            {
                snapshot.Tick++;
                world.Present(snapshot);
                world.Paused=true;
                world.StepPresentation(.1f);
            }
            Assert.That(Person().transform.position,Is.EqualTo(initial));
            Assert.That(Person().gameObject.activeSelf,Is.True);

            for(int i=0;i<360&&Person().gameObject.activeSelf;i++)
            {
                world.Paused=false;
                world.StepPresentation(.1f);
                snapshot.Tick++;
                world.Present(snapshot);
            }
            Assert.That(Person().gameObject.activeSelf,Is.False);
            Assert.That(world.Traffic.Contains(worker.Id),Is.False);
            var door=Person().transform.position;
            Assert.That(Vector3.Distance(door,world.Position(camp.Access)),Is.LessThan(3.51f));

            worker.Task=WorkerTask.Build;
            snapshot.Tick++;
            world.Present(snapshot);
            Assert.That(Person().gameObject.activeSelf,Is.True);
            Assert.That(Person().transform.position,Is.EqualTo(door));
            for(int i=0;i<360&&Vector3.Distance(Person().transform.position,initial)>2;i++)world.StepPresentation(.1f);
            Assert.That(Vector3.Distance(Person().transform.position,initial),Is.LessThan(2));
            Assert.That(host.Simulation.ComputeLogicalHash(),Is.EqualTo(hash));

            EntityIdentity Person()=>world.GetComponentsInChildren<EntityIdentity>(true).Single(e=>e.Id==worker.Id);
        }

        [UnityTest]
        public IEnumerator TerrainQualitySwitchReusesTheFieldAndKeepsTheSimulation()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();
            host.HarnessMode=true;
            host.NewM0DiagnosticGame(20261101);
            host.SetSpeed(0);
            var world=host.World;
            var chunks=world.GetComponentsInChildren<MeshCollider>().Where(c=>c.name.StartsWith("Smooth terrain ",StringComparison.Ordinal)).ToArray();
            Assert.That(chunks.Length,Is.EqualTo(64));
            var mesh=chunks[0].sharedMesh;
            var material=chunks[0].GetComponent<MeshRenderer>().sharedMaterial;
            Assert.That(material,Is.Not.SameAs(host.Content.TerrainMaterial));
            Assert.That(chunks.All(c=>c.GetComponent<MeshRenderer>().sharedMaterial==material),Is.True);
            Assert.That(world.transform.Find("Unplayable landscape backdrop").GetComponent<MeshRenderer>().sharedMaterial,Is.SameAs(material));
            var atlas=material.GetTexture("_DetailMap") as Texture2D;
            Assert.That(atlas,Is.Not.Null);
            Assert.That(atlas.width,Is.EqualTo(256));
            Assert.That(atlas.mipmapCount,Is.GreaterThan(1));
            var hash=host.Simulation.ComputeLogicalHash();
            var position=world.LocalPoint(new Vector3(48,0,72));
            float ground=world.GroundHeight(position);
            var originalQuality=host.Settings.Quality;
            try
            {
                foreach(bool medium in new[]{false,true,false})
                {
                    host.Settings.Quality=medium?GraphicsPreset.Medium:GraphicsPreset.Low;
                    host.ApplySettings();
                    Assert.That(host.World,Is.SameAs(world));
                    Assert.That(material.IsKeywordEnabled("_GROUND_RELIEF"),Is.EqualTo(medium));
                    Assert.That(host.Content.TerrainMaterial.IsKeywordEnabled("_GROUND_RELIEF"),Is.False);
                    Assert.That(chunks[0].sharedMesh,Is.SameAs(mesh));
                    Assert.That(world.GroundHeight(position),Is.EqualTo(ground));
                    CollectionAssert.AreEqual(hash,host.Simulation.ComputeLogicalHash());
                }
            }
            finally
            {
                host.Settings.Quality=originalQuality;
                host.ApplySettings();
            }
        }

        [UnityTest]public IEnumerator PlacementReasonsRejectCommandsAndTintTheActualSilhouette()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();host.HarnessMode=true;
            foreach(string scenario in new[]{"occupied","water","slope","mine","path","cash","outside"})
            {
                var sim=new Simulation(host.Config,20261101);while(sim.CurrentTick<130)sim.Step();host.InstallSimulation(sim);host.SetSpeed(0);yield return null;
                // Isolated invalid-state fixtures exercise the production preview path;
                // they are never persisted, stepped or used as replay evidence.
                var state=(GameState)typeof(Simulation).GetField("s",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(sim);
                var cell=new CellPos(10,17);var kind=scenario=="mine"?BuildingKind.Mine:BuildingKind.Warehouse;Reason expected=Reason.InvalidPlacement;
                if(scenario=="occupied")state.Buildings.Add(new Building{Kind=BuildingKind.Warehouse,Origin=cell,Stage=Stage.Ready,Access=new CellPos(10,16)});
                if(scenario=="water")state.Cells[FixedMath.Index(cell)].Surface=Surface.Water;
                if(scenario=="slope")state.Cells[FixedMath.Index(new CellPos(11,17))].HeightDm++;
                if(scenario=="path")
                {
                    var plot=PlacementValidator.Footprint(host.Config,kind,cell,0);plot.Add(new CellPos(10,16));
                    for(int y=0;y<128;y++)for(int x=0;x<128;x++)if(!plot.Contains(new CellPos(x,y)))state.Cells[FixedMath.Index(new CellPos(x,y))].Surface=Surface.Water;
                    expected=Reason.NoPath;
                }
                if(scenario=="cash"){state.Cash=0;expected=Reason.InsufficientCash;}
                if(scenario=="outside")cell=new CellPos(127,127);
                host.RefreshState();host.SetBuildTool(kind);
                Assert.That(sim.PreviewBuilding(kind,cell,0,new CellPos(cell.X,cell.Y-1)),Is.EqualTo(expected),scenario);
                int pending=state.Pending.Count;long cash=state.Cash;host.UpdatePlacement(cell,true);
                Assert.That(state.Pending.Count,Is.EqualTo(pending),scenario);Assert.That(state.Cash,Is.EqualTo(cash),scenario);
                Assert.That(host.World.BuildingPreview.Visible,Is.True,scenario);
                var tint=host.World.BuildingPreview.Model.GetComponentInChildren<MeshRenderer>().sharedMaterial.GetColor("_BaseColor");
                Assert.That(tint.r,Is.EqualTo(UiTheme.Coral.r).Within(.001f),scenario);Assert.That(tint.g,Is.EqualTo(UiTheme.Coral.g).Within(.001f),scenario);
                var hint=host.Ui.Canvas.transform.Find("Placement hint").GetComponentInChildren<TMPro.TMP_Text>();
                Assert.That(hint.text,Does.Contain(host.L.Text("reason."+expected)),scenario);yield return null;
            }
        }
        [UnityTest]public IEnumerator HostSaveBetweenUpdateAndLateUpdateRestoresTheSameLightSample()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();host.HarnessMode=true;
            host.SystemTimeSource=()=>new DateTimeOffset(2026,11,3,18,0,0,TimeSpan.FromHours(7));host.NewM0DiagnosticGame(42);
            for(int i=0;i<6;i++)host.Simulation.Step();host.RefreshState();host.Clock.Advance(.035,()=>{});
            string slot="wp-"+Guid.NewGuid().ToString("N").Substring(0,24);host.Save(slot);
            for(int i=0;i<600&&host.IoBusy;i++)yield return null;Assert.That(host.IoBusy,Is.False);
            yield return null;double savedTick=host.Calendar.RenderTick,phase=host.DayNight.Phase;long epoch=host.Calendar.Metadata.StartUtcUnixSeconds;
            Assert.That(savedTick,Is.EqualTo(5.35).Within(.00001));var hash=host.Simulation.ComputeLogicalHash();host.NewGame(1);
            Assert.That(host.State.Freight,Is.Not.Null);host.Load(slot);
            for(int i=0;i<600&&host.IoBusy;i++)yield return null;Assert.That(host.IoBusy,Is.False);yield return null;
            Assert.That(host.Simulation.CurrentTick,Is.EqualTo(6));Assert.That(host.Calendar.Metadata.StartUtcUnixSeconds,Is.EqualTo(epoch));
            Assert.That(host.State.Freight,Is.Null);Assert.That(host.Simulation.ComputeLogicalHash(),Is.EqualTo(hash));
            Assert.That(host.Calendar.RenderTick,Is.EqualTo(savedTick).Within(.00001));Assert.That(host.DayNight.Phase,Is.EqualTo(phase).Within(.000001));
            string root=System.IO.Path.Combine(Application.persistentDataPath,"VectorLogistics","Saves");
            foreach(string suffix in new[]{".vlsave",".bak"}){string path=System.IO.Path.Combine(root,slot+suffix);if(System.IO.File.Exists(path))System.IO.File.Delete(path);}
        }
        [UnityTest]public IEnumerator MissingSurfaceCannotConfirmStalePreviewAndPausedCommandsAreRevalidated()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();host.HarnessMode=true;
            var sim=new Simulation(host.Config,20261101);while(sim.CurrentTick<130)sim.Step();host.InstallSimulation(sim);host.SetSpeed(0);
            // The actor envelope now includes open tailgates. Spawn spacing may change;
            // this stale-pointer test requires a genuinely vacant, logically valid plot.
            var cell=Enumerable.Range(14,12).SelectMany(y=>Enumerable.Range(8,15).Select(x=>new CellPos(x,y))).First(p=>sim.PreviewBuilding(BuildingKind.Warehouse,p,0,new CellPos(p.X,p.Y-1))==Reason.None&&host.World.VacantPlot(BuildingKind.Warehouse,p,0));
            host.SetBuildTool(BuildingKind.Warehouse);host.UpdatePlacement(cell,false);
            Assert.That(host.World.BuildingPreview.Visible,Is.True);var before=sim.Capture().State;
            host.UpdatePlacement(null,true);Assert.That(host.World.BuildingPreview.Visible,Is.False);Assert.That(sim.Capture().State.Pending.Count,Is.EqualTo(before.Pending.Count));
            host.UpdatePlacement(new CellPos(-1,17),true);Assert.That(host.World.BuildingPreview.Visible,Is.False);Assert.That(sim.Capture().State.Pending.Count,Is.EqualTo(before.Pending.Count));
            host.UpdatePlacement(cell,true);host.UpdatePlacement(cell,true);
            Assert.That(sim.CurrentTick,Is.EqualTo(130));Assert.That(sim.Capture().State.Cash,Is.EqualTo(before.Cash));Assert.That(sim.Capture().State.Pending.Count,Is.EqualTo(2));
            var result=sim.Step();host.Observe(result);host.RefreshState();
            Assert.That(result.Commands.Count(x=>x.Status==ReceiptStatus.Accepted),Is.EqualTo(1));Assert.That(result.Commands.Count(x=>x.Status==ReceiptStatus.Rejected),Is.EqualTo(1));
            Assert.That(sim.Capture().State.Buildings.Count(x=>x.Kind==BuildingKind.Warehouse),Is.EqualTo(1));
            int pending=sim.Capture().State.Pending.Count;host.UpdatePlacement(cell,true);Assert.That(sim.Capture().State.Pending.Count,Is.EqualTo(pending));
            host.InstallSimulation(new Simulation(host.Config,42));host.SetSpeed(0);yield return null;Assert.That(host.World.BuildingPreview.Visible,Is.False);
        }
        [UnityTest]public IEnumerator CalendarPauseLoadAndProfilesShareOneEpoch()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();host.HarnessMode=true;var start=new DateTimeOffset(2026,12,31,23,59,0,TimeSpan.FromHours(7));
            host.SystemTimeSource=()=>start;host.NewM0DiagnosticGame(42);host.SetSpeed(0);yield return null;
            var epoch=host.Calendar.Metadata.StartUtcUnixSeconds;var phase=host.DayNight.Phase;
            host.SystemTimeSource=()=>start.AddDays(1);yield return null;
            Assert.That(host.Calendar.Metadata.StartUtcUnixSeconds,Is.EqualTo(epoch));Assert.That(host.DayNight.Phase,Is.EqualTo(phase));
            host.Ui.Show("build");host.World.Preview(new CellPos(16,20),BuildingKind.Warehouse,1,true,true);yield return null;
            Assert.That(host.World.BuildingPreview.Visible,Is.True);Assert.That(host.Simulation.CurrentTick,Is.Zero);Assert.That(host.DayNight.Phase,Is.EqualTo(phase));
            var saved=host.Calendar.Capture(0);host.InstallSimulation(new Simulation(host.Config,42),saved);host.SetSpeed(0);yield return null;
            Assert.That(host.DayNight.Phase,Is.EqualTo(phase));Assert.That(UnityEngine.Object.FindObjectsByType<VectorLogistics.Runtime.DayNightController>(FindObjectsSortMode.None).Length,Is.EqualTo(1));
            var before=RenderSettings.ambientLight;host.DayNight.Apply(.5);var noon=RenderSettings.ambientLight;host.DayNight.Apply(0);var midnight=RenderSettings.ambientLight;
            Assert.That(noon.grayscale,Is.GreaterThan(midnight.grayscale));host.DayNight.Apply(1);Assert.That(RenderSettings.ambientLight,Is.EqualTo(midnight));
        }
        [UnityTest]public IEnumerator EveryMapOrientationAndBuildingRotationMatchesPrefabAndHasNoGameplayComponents()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();var orientations=new Dictionary<int,uint>();
            for(uint seed=0;orientations.Count<4&&seed<100;seed++)orientations[WorldGenerator.QuarterTurns(seed)]=seed;
            Assert.That(orientations.Count,Is.EqualTo(4));
            foreach(var seed in orientations.Values)
            {
                host.NewM0DiagnosticGame(seed);host.SetSpeed(0);yield return null;var hash=host.Simulation.ComputeLogicalHash();
                var boundary=host.World.Boundary;Assert.That(boundary.GetComponentsInChildren<Collider>().Length,Is.Zero);
                var sections=boundary.GetComponentsInChildren<MeshFilter>();
                Assert.That(sections.Length,Is.EqualTo(16));
                Assert.That(sections.Select(section=>section.GetComponent<MeshRenderer>().sharedMaterial).Distinct().Count(),Is.EqualTo(1));
                int submerged=0;
                foreach(var section in sections)
                {
                    var flags=new List<Vector2>();var mesh=section.sharedMesh;
                    mesh.GetUVs(1,flags);
                    var vertices=mesh.vertices;
                    for(int i=0;i<vertices.Length;i++)
                    {
                        if(flags[i].x<.5f)continue;
                        var p=vertices[i];
                        Assert.That(p.x,Is.InRange(-2f,510f));Assert.That(p.z,Is.InRange(-2f,510f));
                        Assert.That(Mathf.Abs(p.x+2)<.01f||Mathf.Abs(p.x-510)<.01f||Mathf.Abs(p.z+2)<.01f||Mathf.Abs(p.z-510)<.01f,Is.True);
                        if(flags[i].x>1.5f&&p.y<WaterLandscape.Level&&p.y<=host.World.GroundHeight(host.World.LocalPoint(p))-.11f)submerged++;
                        Assert.That(p.x>-1.99f||p.z<=57.601f||p.z>=70.399f,Is.True,"Keep the service gate clear");
                    }
                }
                Assert.That(submerged,Is.GreaterThan(0));
                foreach(var kind in new[]{BuildingKind.Warehouse,BuildingKind.Bunkhouse,BuildingKind.Mine,BuildingKind.Steelworks})for(int rotation=0;rotation<4;rotation++)
                {
                    var cell=new CellPos(18,20);host.World.Preview(cell,kind,rotation,true,true);var model=host.World.BuildingPreview.Model;
                    Assert.That(Vector3.Distance(model.position,host.World.Position(cell)),Is.LessThan(.001f));Assert.That(Quaternion.Angle(model.rotation,host.World.transform.rotation*Quaternion.Euler(0,-rotation*90,0)),Is.LessThan(.001));
                    Assert.That(model.GetComponentsInChildren<Collider>().Length,Is.Zero);Assert.That(model.GetComponentsInChildren<VectorLogistics.Runtime.EntityIdentity>().Length,Is.Zero);
                    Assert.That(model.GetComponentsInChildren<MeshFilter>().Length,Is.GreaterThan(0));
                    var reference=UnityEngine.Object.Instantiate(host.Content.Models[(int)kind],model.position,model.rotation);
                    var expected=reference.GetComponentsInChildren<MeshFilter>(true).Where(x=>!x.name.StartsWith("LOD")).ToArray();var actual=model.GetComponentsInChildren<MeshFilter>();
                    Assert.That(actual.Length,Is.EqualTo(expected.Length));
                    for(int i=0;i<actual.Length;i++)
                    {
                        Assert.That(actual[i].sharedMesh,Is.EqualTo(expected[i].sharedMesh));var bounds=actual[i].sharedMesh.bounds;
                        foreach(var corner in new[]{bounds.min,bounds.max,bounds.center})Assert.That(Vector3.Distance(actual[i].transform.TransformPoint(corner),expected[i].transform.TransformPoint(corner)),Is.LessThan(.001f));
                    }
                    UnityEngine.Object.DestroyImmediate(reference);
                    host.World.Preview(cell,kind,rotation,false,true);Assert.That(host.World.BuildingPreview.Visible,Is.True);
                    var material=host.World.BuildingPreview.Model.GetComponentInChildren<MeshRenderer>().sharedMaterial;
                    Assert.That(material.GetColor("_BaseColor").r,Is.EqualTo(UiTheme.Coral.r).Within(.001f),"Invalid silhouette must use its actual shader tint");
                    Assert.That(material.GetColor("_BaseColor").g,Is.EqualTo(UiTheme.Coral.g).Within(.001f));
                }
                host.World.Preview(new CellPos(-1,20),BuildingKind.Warehouse,0,false,true);Assert.That(host.World.BuildingPreview.Visible,Is.False);
                Assert.That(host.Simulation.ComputeLogicalHash(),Is.EqualTo(hash));
            }
        }
        [UnityTest]public IEnumerator PreviewAndBoundaryResourcesRemainBoundedAcrossRepeatedSelection()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();host.NewM0DiagnosticGame(42);host.SetSpeed(0);
            var kinds=new[]{BuildingKind.Warehouse,BuildingKind.Bunkhouse,BuildingKind.Mine,BuildingKind.Steelworks};
            foreach(var kind in kinds)host.World.Preview(new CellPos(20,20),kind,0,true,true);yield return null;
            int objects=host.World.BuildingPreview.GetComponentsInChildren<Transform>(true).Length;
            for(int i=0;i<200;i++){host.World.Preview(new CellPos(20+i%3,20),kinds[i%4],i%4,i%2==0,true);host.World.Preview(new CellPos(),kinds[i%4],0,false,false);}
            Assert.That(host.World.BuildingPreview.GetComponentsInChildren<Transform>(true).Length,Is.EqualTo(objects));Assert.That(host.World.BuildingPreview.Visible,Is.False);
            Assert.That(host.World.Boundary.TriangleCount,Is.LessThan(12000));
            var snapshot=host.Simulation.Capture();var metadata=host.Calendar.Capture(host.Simulation.CurrentTick);
            for(int i=0;i<20;i++)
            {
                host.InstallSimulation(Simulation.Restore(host.Config,snapshot),metadata);host.SetSpeed(0);yield return null;yield return null;
                Assert.That(UnityEngine.Object.FindObjectsByType<WorldBoundaryView>(FindObjectsSortMode.None).Length,Is.EqualTo(1));
                Assert.That(UnityEngine.Object.FindObjectsByType<BuildingPreviewView>(FindObjectsSortMode.None).Length,Is.EqualTo(1));
                Assert.That(UnityEngine.Object.FindObjectsByType<DayNightController>(FindObjectsSortMode.None).Length,Is.EqualTo(1));
            }
            using(var suspension=new VectorLogistics.Runtime.HostSuspension())
            {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
                Assert.That(suspension.RegistrationError,Is.Zero,"Windows power event registration");
#endif
                suspension.Notify(true);Assert.That(suspension.IsSuspended,Is.True);suspension.Notify(false);Assert.That(suspension.ConsumeResume(),Is.True);Assert.That(suspension.ConsumeResume(),Is.False);
            }
        }
    }
}
