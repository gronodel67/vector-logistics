#if UNITY_EDITOR || VL_INTERNAL_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Runtime
{
    internal sealed class UltraGraphicsAudit : MonoBehaviour
    {
        internal void Initialize(GameHost host,string output,bool expectPackage)
        {
            host.HarnessMode=true;
            StartCoroutine(Run(host,output,expectPackage));
        }

        private static IEnumerator Preview(GameHost host)
        {
            ChooseUltra(host);
            double timeout=Time.realtimeSinceStartupAsDouble+45;
            while(host.GraphicsChanging&&!host.GraphicsPreview&&Time.realtimeSinceStartupAsDouble<timeout)yield return null;
        }

        private static void ChooseUltra(GameHost host)
        {
            var dropdown=host.Ui.CurrentPanel.GetComponentsInChildren<TMP_Dropdown>().Single(item=>
                item.options.Any(option=>option.text==host.L.Text("settings.ultra")));
            dropdown.value=(int)GraphicsPreset.Ultra;
        }

        private IEnumerator Run(GameHost host,string output,bool expectPackage)
        {
            host.Settings.Quality=GraphicsPreset.High;
            host.ApplySettings(false);
            host.Ui.ShowSettingsTab(GameUi.GraphicsTab);
            var high=QualitySettings.renderPipeline;
            if(expectPackage)yield return Shot(output,"menu-diorama-high");
            bool interrupted=false;
            if(expectPackage)
            {
                ChooseUltra(host);
                bool began=host.GraphicsLoading&&!host.GraphicsPreview;
                host.CancelGraphics(true);
                double cancellationDeadline=Time.realtimeSinceStartupAsDouble+45;
                while(host.GraphicsLoading&&Time.realtimeSinceStartupAsDouble<cancellationDeadline)yield return null;
                interrupted=began&&!host.GraphicsLoading&&host.AppliedGraphicsPreset==GraphicsPreset.High&&QualitySettings.renderPipeline==high;
            }
            yield return Preview(host);
            if(!expectPackage)
            {
                bool rejected=host.Settings.Quality==GraphicsPreset.High&&QualitySettings.renderPipeline==high&&
                    (host.GraphicsPresetFailure=="settings.ultraContentUnavailable"||host.GraphicsPresetFailure=="settings.ultraCorrupt"||host.GraphicsPresetFailure=="settings.ultraApiUnsupported");
                File.WriteAllText(Path.Combine(output,"ultra-graphics.json"),SystemJson.Write(new
                {
                    passed=rejected,build=host.Content.BuildId,requested=host.RequestedGraphicsPreset.ToString(),
                    applied=host.AppliedGraphicsPreset.ToString(),reason=host.GraphicsPresetFailure
                }));
                Application.Quit(rejected?0:1);
                yield break;
            }
            if(!host.GraphicsPreview||!host.ActiveUltraPilot||QualitySettings.renderPipeline==high)
                throw new InvalidOperationException("Ultra preview could not activate: "+host.GraphicsPresetFailure);

            var menuDiorama=host.World.InspectMenuDiorama();
            bool menuDioramaOk=menuDiorama.Length==6&&menuDiorama.All(d=>d.BoundVisualId==d.ExpectedVisualId&&d.Active&&d.Renderable);
            yield return Shot(output,"menu-diorama-ultra");

            host.CancelGraphics(true);
            bool menuCancelled=host.Settings.Quality==GraphicsPreset.High&&QualitySettings.renderPipeline==high&&
                host.World.UltraMenuDioramaCount==0;

            var sim=IndustryLoadScenario.Create(PresetCatalog.Get(EventRules.LoadPreset));
            host.InstallSimulation(sim);
            host.SetSpeed(0);
            var hash=CanonicalStateWriter.Hex(sim.ComputeLogicalHash());
            var world=host.World;
            var midday=CalendarMetadata.FromStart(new DateTimeOffset(2026,11,29,14,0,0,TimeSpan.Zero),CalendarOrigin.TestClock);
            midday.StartUtcUnixSeconds-=CalendarMetadata.SecondsPerTick*sim.CurrentTick;
            host.SetCalendarForDiagnostics(midday);
            host.Settings.Weather=false;
            var bridge=host.State.Freight.Links.FirstOrDefault(link=>link.Mode==TransportMode.Rail&&link.Bridge);
            void AimBridge()
            {
                var w=host.World;
                host.CameraController.Target=(w.Position(bridge.A)+w.Position(bridge.B))*.5f;
                host.CameraController.Distance=49;
                host.CameraController.Yaw=w.InitialYaw-30;
                host.CameraController.Snap();
            }
            if(bridge!=null)
            {
                host.Ui.Close();
                AimBridge();
                yield return new WaitForSecondsRealtime(.35f);
                yield return Shot(output,"bridge-high");
            }
            var configuration=host.Settings.Copy();
            host.Ui.ShowSettingsTab(GameUi.GraphicsTab);
            yield return Preview(host);
            if(!host.GraphicsPreview)throw new InvalidOperationException("Ultra live preview missing: "+host.GraphicsPresetFailure);
            var residence=host.State.Buildings.First(building=>building.Kind==BuildingKind.Residence&&building.Stage==Stage.Ready);
            host.CameraController.Target=host.World.Position(residence.Origin);
            host.CameraController.Distance=23;
            host.CameraController.Yaw=host.World.InitialYaw-30;
            host.CameraController.Snap();
            yield return Shot(output,"live-preview");
            int visuals=world.UltraVisualCount;
            var bindings=world.UltraBoundVisuals();
            var appearances=world.UltraWorkerAppearances();
            bool targetVerified=world.VerifyUltraTargetReady(out string targetFailure);
            var peopleInspect=world.InspectUltraPeople();
            bool peopleRenderable=peopleInspect.Length>0&&peopleInspect.All(p=>!p.OwnerActive||(p.InstanceActive&&p.Renderable&&p.NullBones==0&&p.LodCount>=3));
            bool canteen=bindings.TryGetValue("building.Canteen.Default.Ready",out int canteens)&&canteens>0;
            var industrialBuildings=new[]{BuildingKind.Refinery,BuildingKind.PartsPlant,BuildingKind.FurnitureFactory,BuildingKind.LoggingCamp};
            bool industry=industrialBuildings.All(kind=>bindings.ContainsKey($"building.{kind}.Default.Ready"));
            bool previewProfile=host.Settings.Quality==GraphicsPreset.High&&host.AppliedGraphicsPreset==GraphicsPreset.Ultra;
            host.Ui.CurrentPanel.GetComponentsInChildren<Button>().Single(button=>button.name==host.L.Text("display.keep")).onClick.Invoke();
            bool accepted=host.Settings.Quality==GraphicsPreset.Ultra&&host.ActiveUltraPilot&&world.UltraVisualCount==visuals;
            host.StartPlayerBenchmark();
            bool benchmark=host.ActiveBenchmark!=null&&host.World!=world&&host.ActiveBenchmark.Report.Preset==GraphicsPreset.Ultra;
            if(benchmark)host.ClosePlayerBenchmark();
            benchmark&=host.World==world&&world.UltraVisualCount==visuals;
            host.Ui.Close();
            yield return new WaitForSecondsRealtime(.25f);
            var plant=host.State.Buildings.FirstOrDefault(building=>building.Kind==BuildingKind.Sawmill&&building.Stage==Stage.Ready);
            if(plant!=null)
            {
                host.CameraController.Target=world.Position(plant.Origin);
                host.CameraController.Distance=21;
                host.CameraController.Snap();
                yield return Shot(output,"sawmill");
            }
            if(bridge!=null)
            {
                AimBridge();
                yield return new WaitForSecondsRealtime(.35f);
                yield return Shot(output,"bridge-and-water");
            }
            var scenery=world.UltraSceneryAtCamera();
            host.SelectGraphicsPreset(GraphicsPreset.High);
            bool leaving=host.Settings.Quality==GraphicsPreset.Ultra&&host.AppliedGraphicsPreset==GraphicsPreset.High;
            host.ConfirmGraphics();
            bool returned=host.Settings.Quality==GraphicsPreset.High&&QualitySettings.renderPipeline==high&&world.UltraVisualCount==0;
            yield return Preview(host);
            double deadline=Time.realtimeSinceStartupAsDouble+20;
            while(host.GraphicsChanging&&Time.realtimeSinceStartupAsDouble<deadline)yield return null;
            bool timeout=host.Settings.Quality==GraphicsPreset.High&&QualitySettings.renderPipeline==high&&
                host.GraphicsPresetFailure=="settings.graphicsTimeout"&&world.UltraVisualCount==0;
            bool stable=host.World==world&&host.Simulation==sim&&hash==CanonicalStateWriter.Hex(sim.ComputeLogicalHash())&&
                configuration.Music==host.Settings.Music&&configuration.VSync==host.Settings.VSync&&
                configuration.Width==host.Settings.Width&&configuration.Height==host.Settings.Height;
            host.Ui.ShowSettingsTab(GameUi.GraphicsTab);
            yield return Preview(host);
            bool reselected=host.GraphicsPreview&&appearances.Length>0&&
                appearances.SequenceEqual(world.UltraWorkerAppearances());
            if(host.GraphicsPreview)host.ConfirmGraphics();
            host.Ui.Close();
            string slot="ultra-audit";
            host.Save(slot);
            while(host.IoBusy)yield return null;
            host.Load(slot);
            while(host.IoBusy)yield return null;
            var reloaded=host.World.UltraWorkerAppearances();
            bool restored=host.World!=world&&host.ActiveUltraPilot&&
                hash==CanonicalStateWriter.Hex(host.Simulation.ComputeLogicalHash())&&appearances.SequenceEqual(reloaded);
            var resources=host.World.UltraCargoResources();
            var naturalStock=host.Simulation.Capture().State;
            var stocked=host.Simulation.Capture().State;
            var warehouses=stocked.Buildings.Where(building=>building.Kind==BuildingKind.Warehouse&&building.Stage==Stage.Ready).ToArray();
            var stores=new Dictionary<Resource,Building>();
            var stockBefore=host.World.UltraBoundVisuals();
            var emptyInventories=stocked.Lots.Select(lot=>lot.InventoryId).ToHashSet();
            var workers=stocked.Workers.Where(worker=>!emptyInventories.Contains(worker.InventoryId)&&
                appearances.Any(appearance=>appearance.Key==worker.Id)).Take(resources.Length).ToArray();
            var carriers=stocked.Freight.Carriers.Where(carrier=>!emptyInventories.Contains(carrier.InventoryId))
                .Take(resources.Length).ToArray();
            if(workers.Length!=resources.Length||carriers.Length!=resources.Length)
                throw new InvalidOperationException("The cargo fixture requires empty worker and vehicle inventories");
            // Exercise presentation snapshots separately from the saved logical scenario.
            for(int index=0;index<resources.Length;index++)
            {
                var resource=resources[index];
                var store=warehouses.First(building=>!stocked.Lots.Any(lot=>lot.InventoryId==building.InventoryId&&lot.Resource==resource));
                stores.Add(resource,store);
                foreach(long inventory in new[]{store.InventoryId,workers[index].InventoryId,carriers[index].InventoryId})
                    stocked.Lots.Add(new Lot{Id=stocked.NextId++,InventoryId=inventory,Resource=resource,Quantity=1});
            }
            var constructionSites=stocked.Buildings.Where(building=>building.Kind==BuildingKind.Residence&&building.Stage==Stage.Ready).Take(2).ToArray();
            constructionSites[0].Stage=Stage.Site;
            constructionSites[1].Stage=Stage.Frame;
            var yard=warehouses.First().Access;
            bool CellOccupied(CellPos p)
            {
                if(!stocked.InBounds(p))return true;
                var surf=stocked.Cells[stocked.Index(p)].Surface;
                if(surf==Surface.Water||surf==Surface.Mountain)return true;
                foreach(var b in stocked.Buildings)
                    if(b.Stage!=Stage.Cancelled&&Mathf.Abs(b.Origin.X-p.X)<=4&&Mathf.Abs(b.Origin.Y-p.Y)<=4)return true;
                return stocked.Roads.Any(r=>Mathf.Abs(r.A.X-p.X)<=2&&Mathf.Abs(r.A.Y-p.Y)<=2);
            }
            var freeOrigin=yard;
            for(int r=4;r<=26;r++)
            {
                bool found=false;
                for(int dx=-r;dx<=r&&!found;dx++)for(int dy=-r;dy<=r&&!found;dy++)
                {
                    var c=new CellPos(yard.X+dx,yard.Y+dy);
                    bool patch=true;
                    for(int px=-1;px<=3&&patch;px++)for(int py=-1;py<=3&&patch;py++)
                        if(CellOccupied(new CellPos(c.X+px,c.Y+py)))patch=false;
                    if(patch){freeOrigin=c;found=true;}
                }
                if(found)break;
            }
            var bus=new Vehicle{Id=stocked.NextId++,Kind=VehicleKind.Bus,Status=VehicleStatus.Idle};
            bus.Motion.Cell=yard;
            stocked.Vehicles.Add(bus);
            var machine=new Vehicle{Id=stocked.NextId++,Kind=VehicleKind.Machine,Status=VehicleStatus.Idle};
            machine.Motion.Cell=new CellPos(freeOrigin.X,freeOrigin.Y);
            stocked.Vehicles.Add(machine);
            var soloTruck=new Vehicle{Id=stocked.NextId++,Kind=VehicleKind.Truck,Status=VehicleStatus.Idle,Assigned=false};
            soloTruck.Motion.Cell=new CellPos(freeOrigin.X+1,freeOrigin.Y);
            stocked.Vehicles.Add(soloTruck);
            stocked.Buildings.Add(new Building{Id=stocked.NextId++,Kind=BuildingKind.RecoveryCache,
                Stage=Stage.Ready,Origin=new CellPos(freeOrigin.X,freeOrigin.Y+1),Access=yard});
            stocked.Buildings.Add(new Building{Id=stocked.NextId++,Kind=BuildingKind.Gate,
                Stage=Stage.Ready,Origin=new CellPos(freeOrigin.X+1,freeOrigin.Y+2),Access=yard});
            var cancelledSite=new Building{Id=stocked.NextId++,Kind=BuildingKind.Warehouse,
                Stage=Stage.Ready,Origin=new CellPos(freeOrigin.X+3,freeOrigin.Y+2),Access=new CellPos(freeOrigin.X+3,freeOrigin.Y+2),InventoryId=stocked.NextId++};
            stocked.Buildings.Add(cancelledSite);
            long trackWorksId=stocked.NextId++;
            var twA=new CellPos(freeOrigin.X,freeOrigin.Y+2);var twB=new CellPos(freeOrigin.X+1,freeOrigin.Y+2);
            stocked.Freight.Links.Add(new FreightLink{Id=trackWorksId,Mode=TransportMode.Rail,A=twA,B=twB,Length=4000});
            stocked.Buildings.Add(new Building{Id=trackWorksId,Kind=BuildingKind.TrackWorks,Stage=Stage.Frame,Origin=twA,RoadEnd=twB,Access=twA});
            var jCenter=new CellPos(freeOrigin.X+2,freeOrigin.Y+1);
            stocked.Freight.Links.Add(new FreightLink{Id=stocked.NextId++,Mode=TransportMode.Road,A=new CellPos(freeOrigin.X+1,freeOrigin.Y+1),B=jCenter,Length=4000});
            stocked.Freight.Links.Add(new FreightLink{Id=stocked.NextId++,Mode=TransportMode.Road,A=jCenter,B=new CellPos(freeOrigin.X+3,freeOrigin.Y+1),Length=4000,Closing=true});
            stocked.Freight.Links.Add(new FreightLink{Id=stocked.NextId++,Mode=TransportMode.Road,A=jCenter,B=new CellPos(freeOrigin.X+2,freeOrigin.Y),Length=4000});
            stocked.Freight.Carriers.Add(new FreightCarrier{Id=stocked.NextId++,Class=FreightClass.DumpTruck,Arrived=true,
                Cell=new CellPos(freeOrigin.X+1,freeOrigin.Y+1),Facing=new CellPos(1,0),InventoryId=stocked.NextId++});
            stocked.GraphVersion++;
            var propWorkers=stocked.Workers.Where(w=>appearances.Any(a=>a.Key==w.Id)).Take(3).ToArray();
            if(propWorkers.Length>=3)
            {
                propWorkers[0].Task=WorkerTask.Build;propWorkers[0].Motion.Cell=freeOrigin;
                propWorkers[1].Task=WorkerTask.Produce;propWorkers[1].Motion.Cell=new CellPos(freeOrigin.X+1,freeOrigin.Y);
                propWorkers[2].Task=WorkerTask.Deliver;propWorkers[2].Motion.Cell=new CellPos(freeOrigin.X,freeOrigin.Y+1);
            }
            Resource[] sampledDeposits={Resource.IronOre,Resource.Coal,Resource.CrudeOil,Resource.Timber};
            foreach(var deposit in stocked.Industry.Deposits)
                if(sampledDeposits.Contains(deposit.Resource))deposit.Revealed=true;
            host.World.Present(stocked,true);
            var stockWithProbe=host.World.UltraBoundVisuals();
            host.CameraController.Target=host.World.Position(stores[Resource.Timber].Access);
            host.CameraController.Distance=22;
            host.CameraController.Snap();
            yield return Shot(output,"timber-stock");
            var mobileCargo=host.World.UltraMobileCargoCounts();
            host.CameraController.Target=host.World.Position(yard);
            host.CameraController.Distance=28;
            host.CameraController.Snap();
            yield return Shot(output,"transport-and-recovery");
            host.CameraController.Target=host.World.Position(jCenter);
            host.CameraController.Distance=24;
            host.CameraController.Snap();
            yield return Shot(output,"network-and-vehicles");
            host.CameraController.Target=host.World.Position(freeOrigin);
            host.CameraController.Distance=14;
            host.CameraController.Snap();
            yield return Shot(output,"workers-and-props");
            var station=stocked.Buildings.FirstOrDefault(b=>b.Kind==BuildingKind.FreightStation&&b.Stage==Stage.Ready);
            if(station!=null)
            {
                host.CameraController.Target=host.World.Position(station.Origin);
                host.CameraController.Distance=26;
                host.CameraController.Snap();
                yield return Shot(output,"station-depot");
            }
            var timberDeposit=stocked.Industry.Deposits.FirstOrDefault(d=>d.Resource==Resource.Timber);
            int whBefore=Count(stockWithProbe,"building.Warehouse.Default.Ready");
            cancelledSite.Stage=Stage.Cancelled;
            if(timberDeposit!=null)
            {
                var cover=stocked.Buildings.FirstOrDefault(b=>b.Stage!=Stage.Cancelled&&b.Origin.Equals(timberDeposit.Origin));
                if(cover!=null)cover.Stage=Stage.Cancelled;
            }
            host.World.Present(stocked,true);
            int whAfter=Count(host.World.UltraBoundVisuals(),"building.Warehouse.Default.Ready");
            if(whAfter!=whBefore-1)throw new InvalidOperationException("Cancelled building leak in Ultra");
            if(timberDeposit!=null)
            {
                host.CameraController.Target=host.World.Position(new CellPos(timberDeposit.Origin.X+1,timberDeposit.Origin.Y+1));
                host.CameraController.Distance=24;
                host.CameraController.Snap();
                yield return Shot(output,"timber-deposit");
            }
            var oreDeposit=stocked.Industry.Deposits.FirstOrDefault(deposit=>deposit.Resource==Resource.IronOre);
            if(oreDeposit!=null)
            {
                host.CameraController.Target=host.World.Position(new CellPos(oreDeposit.Origin.X+1,oreDeposit.Origin.Y+1));
                host.CameraController.Distance=32;
                host.CameraController.Snap();
                yield return new WaitForSecondsRealtime(.30f);
                yield return Shot(output,"iron-deposit");
                foreach(var instance in host.World.UltraSceneryAtCamera())
                    scenery[instance.Key]=Math.Max(instance.Value,scenery.TryGetValue(instance.Key,out int previous)?previous:0);
            }
            host.World.Present(naturalStock,true);
            var stockRestored=host.World.UltraBoundVisuals();
            int Count(Dictionary<string,int> state,string id)=>state.TryGetValue(id,out int count)?count:0;
            var stockProbe=resources.Select(resource=>$"cargo.{resource}.Stored.Visible").ToDictionary(id=>id,id=>new
            {
                before=Count(stockBefore,id), added=Count(stockWithProbe,id), restored=Count(stockRestored,id)
            },StringComparer.Ordinal);
            bool storedCargo=resources.Length>=5&&stockProbe.Values.All(probe=>probe.added==probe.before+1&&probe.restored==probe.before)&&
                hash==CanonicalStateWriter.Hex(host.Simulation.ComputeLogicalHash());
            bool transportedCargo=resources.Length>=5&&resources.All(resource=>
                mobileCargo.ContainsKey($"cargo.{resource}.Carried.Visible")&&mobileCargo.ContainsKey($"cargo.{resource}.InVehicle.Visible"));
            bool stageModels=stockWithProbe.ContainsKey("stage.Foundation.Default.Visible")&&
                stockWithProbe.ContainsKey("stage.SteelFrame.Default.Visible");
            string[] foregroundKeys={"vehicle.Bus.Body.Visible","vehicle.Machine.Body.Visible",
                "building.RecoveryCache.Default.Ready","building.Gate.Default.Ready"};
            var foregroundProbe=foregroundKeys.ToDictionary(id=>id,id=>new
            {
                before=Count(stockBefore,id), added=Count(stockWithProbe,id), restored=Count(stockRestored,id)
            },StringComparer.Ordinal);
            bool foreground=foregroundProbe.Values.All(probe=>probe.added==probe.before+1&&probe.restored==probe.before);
            var depositProbe=sampledDeposits.Select(resource=>$"deposit.{resource}.Default.Visible").ToDictionary(id=>id,id=>new
            {
                before=Count(stockBefore,id), shown=Count(stockWithProbe,id), restored=Count(stockRestored,id)
            },StringComparer.Ordinal);
            bool deposits=depositProbe.Values.All(probe=>probe.shown>0&&probe.shown>=probe.before&&probe.restored==probe.before);
            string[] networkKeys={"building.FreightStation.Default.Ready","network.TrackSurface.Default.Visible",
                "network.BridgeSide.Default.Visible","network.BridgeAbutment.Default.Visible",
                "network.RoadSurface.Default.Visible","freight.Train.Bed.Visible","freight.Truck.Bed.Visible",
                "building.ChemicalPlant.Default.Ready"};
            bool network=networkKeys.All(bindings.ContainsKey);
            string[] extendedKeys={"freight.DumpTruck.Bed.Visible",
                "prefab.Wheel.Road.Visible","prefab.Wheel.Rail.Visible","network.SidingMarker.Default.Visible",
                "network.ClosingLink.Default.Visible","network.RoadJunction.Default.Visible",
                "building.TrackWorks.Default.Ready"};
            bool extendedM4=extendedKeys.All(stockWithProbe.ContainsKey);
            if(bridge!=null)
            {
                AimBridge();
                var times=new (string Name,int Hour,int Minute)[]{("env-dawn",5,30),("env-day",14,0),("env-dusk",18,15),("env-night",22,30)};
                foreach(var t in times)
                {
                    var cal=CalendarMetadata.FromStart(new DateTimeOffset(2026,11,29,t.Hour,t.Minute,0,TimeSpan.Zero),CalendarOrigin.TestClock);
                    cal.StartUtcUnixSeconds-=CalendarMetadata.SecondsPerTick*sim.CurrentTick;
                    host.SetCalendarForDiagnostics(cal);
                    yield return null;
                    yield return Shot(output,t.Name);
                }
                host.SetCalendarForDiagnostics(midday);
                host.Settings.Weather=true;
                host.Settings.Animations=0;
                host.ApplySettings(false);
                foreach(var w in new[]{WeatherKind.Rain,WeatherKind.Snow,WeatherKind.Storm})
                {
                    host.Weather.DiagnosticFrame=new WeatherFrame(w,1f);
                    yield return new WaitForSecondsRealtime(.25f);
                    yield return Shot(output,"env-"+w.ToString().ToLowerInvariant());
                }
                host.Weather.DiagnosticFrame=null;
                host.Settings.Weather=false;
                host.ApplySettings(false);
                host.CameraController.Target=host.World.Position(new CellPos(3,3));
                host.CameraController.Distance=46;
                host.CameraController.Snap();
                yield return Shot(output,"env-exterior");
                AimBridge();
                yield return Shot(output,"compare-ultra");
                foreach(var p in new[]{GraphicsPreset.High,GraphicsPreset.Medium,GraphicsPreset.Low})
                {
                    host.Settings.Quality=p;
                    host.ApplySettings(false);
                    yield return null;
                    yield return Shot(output,"compare-"+p.ToString().ToLowerInvariant());
                }
                host.SelectGraphicsPreset(GraphicsPreset.Ultra);
                double rDeadline=Time.realtimeSinceStartupAsDouble+45;
                while(host.GraphicsChanging&&!host.GraphicsPreview&&Time.realtimeSinceStartupAsDouble<rDeadline)yield return null;
                if(host.GraphicsPreview)host.ConfirmGraphics();
                host.Ui.Close();
            }
            var construction=new ScenarioDriver(PresetCatalog.Get("m0-test-v2"),20261101,"win");
            for(int step=0;step<65;step++)construction.Step();
            host.InstallSimulation(construction.Simulation);
            host.SetSpeed(0);
            var expBindings=host.World.UltraBoundVisuals();
            bool expeditionVehiclesOk=expBindings.ContainsKey("vehicle.Truck.Body.Visible")&&
                expBindings.ContainsKey("vehicle.Machine.Body.Visible")&&
                host.World.VerifyUltraTargetReady(out _);
            bool placement=CheckPlacement(host);
            Building bunkhouse=null;
            while(construction.Simulation.CurrentTick<6500&&bunkhouse==null)
            {
                for(int step=0;step<120;step++)construction.Step();
                bunkhouse=construction.Simulation.Capture().State.Buildings.Find(building=>
                    building.Kind==BuildingKind.Bunkhouse&&building.Stage==Stage.Ready);
                yield return null;
            }
            host.InstallSimulation(construction.Simulation);
            host.SetSpeed(0);
            var m0Bindings=host.World.UltraBoundVisuals();
            bool accommodation=bunkhouse!=null&&m0Bindings.ContainsKey("building.Bunkhouse.Default.Ready");
            m0Bindings.TryGetValue("vehicle.Truck.Body.Visible",out int m0TruckCount);
            bool extended=extendedM4&&m0TruckCount>0;
            if(accommodation)
            {
                host.CameraController.Target=host.World.Position(bunkhouse.Origin);
                host.CameraController.Distance=24;
                host.CameraController.Yaw=host.World.InitialYaw-30;
                host.CameraController.Snap();
                yield return Shot(output,"bunkhouse");
            }
            bool passed=interrupted&&menuCancelled&&menuDioramaOk&&targetVerified&&peopleRenderable&&expeditionVehiclesOk&&
                previewProfile&&accepted&&benchmark&&leaving&&returned&&timeout&&stable&&
                reselected&&restored&&placement&&accommodation&&storedCargo&&transportedCargo&&stageModels&&foreground&&
                network&&extended&&deposits&&resources.Length==12&&canteen&&industry&&visuals>0;
            File.WriteAllText(Path.Combine(output,"ultra-graphics.json"),SystemJson.Write(new
            {
                passed,build=host.Content.BuildId,catalogVersion=host.CurrentCatalogVersion,
                interrupted,menuCancelled,menuDioramaOk,menuDiorama=menuDiorama.Select(d=>new{d.Index,d.Kind,plot=$"{d.Plot.X},{d.Plot.Y}",d.ExpectedVisualId,d.BoundVisualId,d.Active,d.Renderable}).ToArray(),
                expeditionVehiclesOk,targetVerified,targetFailure,peopleRenderable,peopleInspectCount=peopleInspect.Length,
                previewProfile,accepted,benchmark,leaving,returned,timeout,stable,
                reselected,restored,placement,accommodation,storedCargo,stockProbe,transportedCargo,mobileCargo,stageModels,
                foreground,foregroundProbe,network,networkKeys,extended,extendedKeys,m0TruckCount,stockWithProbe,deposits,depositProbe,canteen,canteens,industry,
                workerAppearances=appearances.Length,distinctWorkerVisuals=appearances.Select(a=>a.Value).Distinct(StringComparer.Ordinal).Count(),visuals,bindings,scenery,hash,
                api=SystemInfo.graphicsDeviceType.ToString(),width=Screen.width,height=Screen.height
            }));
            Application.Quit(passed?0:1);
        }

        private static bool CheckPlacement(GameHost host)
        {
            var preview=host.World.BuildingPreview;
            var occupied=host.State.Buildings.First(building=>building.Kind==BuildingKind.Camp).Origin;
            var positions=Enumerable.Range(9,16).SelectMany(x=>Enumerable.Range(12,13).Select(y=>new CellPos(x,y)));
            var directions=new[]{new CellPos(0,-1),new CellPos(1,0),new CellPos(0,1),new CellPos(-1,0)};
            bool IsUltra()=>preview.Visible&&preview.Model.Find("Ultra silhouette")!=null;
            bool passed=true;
            for(int rotation=0;rotation<directions.Length;rotation++)
            {
                var direction=directions[rotation];
                Reason Allowed(CellPos position)=>PlacementValidator.Building(host.State,host.Config,BuildingKind.Warehouse,
                    position,rotation,new CellPos(position.X+direction.X,position.Y+direction.Y));
                var vacant=positions.FirstOrDefault(position=>Allowed(position)==Reason.None);
                preview.Show(vacant,BuildingKind.Warehouse,rotation,true);
                passed&=vacant.X!=0&&IsUltra();
                preview.Show(occupied,BuildingKind.Warehouse,rotation,false);
                passed&=Allowed(occupied)!=Reason.None&&IsUltra();
            }
            preview.Hide();
            return passed;
        }

        private static IEnumerator Shot(string output,string file)
        {
            yield return null;
            var camera=Camera.main;
            if(camera==null)throw new InvalidOperationException("Main camera unavailable for "+file);
            int width=Mathf.Max(1280,Screen.width),height=Mathf.Max(720,Screen.height);
            var canvasStates=new List<(Canvas Canvas,RenderMode Mode,Camera WorldCam,float Plane,CanvasScaler Scaler,CanvasScaler.ScaleMode ScaleMode,float ScaleFactor)>();
            foreach(var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                var scaler=canvas.GetComponent<CanvasScaler>();
                canvasStates.Add((canvas,canvas.renderMode,canvas.worldCamera,canvas.planeDistance,scaler,
                    scaler!=null?scaler.uiScaleMode:CanvasScaler.ScaleMode.ScaleWithScreenSize,scaler!=null?scaler.scaleFactor:1));
                canvas.renderMode=RenderMode.ScreenSpaceCamera;
                canvas.worldCamera=camera;
                canvas.planeDistance=.5f;
                if(scaler!=null){scaler.uiScaleMode=CanvasScaler.ScaleMode.ConstantPixelSize;scaler.scaleFactor=height/720f;}
            }
            Canvas.ForceUpdateCanvases();
            var rt=new RenderTexture(width,height,24,RenderTextureFormat.ARGB32);
            rt.Create();
            var prevTarget=camera.targetTexture;
            float prevAspect=camera.aspect;
            var prevActive=RenderTexture.active;
            Texture2D pixels=null;
            try
            {
                camera.targetTexture=rt;
                camera.aspect=(float)width/height;
                camera.Render();
                RenderTexture.active=rt;
                pixels=new Texture2D(width,height,TextureFormat.RGBA32,false);
                pixels.ReadPixels(new Rect(0,0,width,height),0,0);
                pixels.Apply();
                var data=pixels.GetPixels32();
                int minLum=255,maxLum=0;
                int stride=Mathf.Max(1,data.Length/512);
                for(int i=0;i<data.Length;i+=stride)
                {
                    int lum=(data[i].r*77+data[i].g*150+data[i].b*29)>>8;
                    if(lum<minLum)minLum=lum;
                    if(lum>maxLum)maxLum=lum;
                }
                if(maxLum<4||maxLum-minLum<4)throw new InvalidOperationException("Blank Ultra screenshot: "+file);
                string dest=Path.Combine(output,file+".png");
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.WriteAllBytes(dest,pixels.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active=prevActive;
                camera.targetTexture=prevTarget;
                camera.aspect=prevAspect;
                foreach(var s in canvasStates)
                {
                    if(s.Canvas==null)continue;
                    s.Canvas.renderMode=s.Mode;
                    s.Canvas.worldCamera=s.WorldCam;
                    s.Canvas.planeDistance=s.Plane;
                    if(s.Scaler!=null){s.Scaler.uiScaleMode=s.ScaleMode;s.Scaler.scaleFactor=s.ScaleFactor;}
                }
                if(pixels!=null)Destroy(pixels);
                rt.Release();
                Destroy(rt);
            }
            yield return null;
        }
    }
}
#endif
