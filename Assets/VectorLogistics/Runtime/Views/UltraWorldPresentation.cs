using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using VectorLogistics.Core;

namespace VectorLogistics.Runtime
{
    public sealed partial class WorldView
    {
        internal int UltraVisualCount=>ultraViews.Count;
        internal int MenuDioramaCount=>menuDiorama.Count;
        internal int UltraMenuDioramaCount=>menuDiorama.Count(entry=>entry.Prop!=null&&ultraViews.ContainsKey(entry.Prop));
        internal string[] RenderableUltraHarborModels()=>menuHarborModels
            .Where(entry=>ultraViews.TryGetValue(entry.Owner,out var view)&&view.IsRenderable())
            .Select(entry=>entry.VisualId).ToArray();
        internal string UltraLastBindingError { get; private set; }
#if UNITY_EDITOR || VL_INTERNAL_BUILD
        internal static Func<string,bool> DiagnosticFailBinding;
#endif
        internal Dictionary<string,int> UltraBoundVisuals()=>ultraViews.Values
            .GroupBy(view=>view.Visual.VisualId).ToDictionary(group=>group.Key,group=>group.Count(),StringComparer.Ordinal);
        internal KeyValuePair<long,string>[] UltraWorkerAppearances()=>PresentationWorkers()
            .Where(worker=>entities.TryGetValue(worker.Id,out var obj)&&ultraViews.ContainsKey(obj))
            .Select(worker=>new KeyValuePair<long,string>(worker.Id,ultraViews[entities[worker.Id]].Visual.VisualId))
            .OrderBy(appearance=>appearance.Key).ToArray();
        internal Dictionary<string,int> UltraSceneryAtCamera()=>ultraSceneryCounts
            .ToDictionary(item=>content.Models[item.Key].name,item=>item.Value,StringComparer.Ordinal);
        internal string TakeUltraBindingError()
        {
            string error=UltraLastBindingError;
            UltraLastBindingError=null;
            return error;
        }
        internal readonly struct MenuDioramaDiagnostic
        {
            public readonly int Index,Kind;
            public readonly CellPos Plot;
            public readonly string ExpectedVisualId,BoundVisualId;
            public readonly bool Active,Renderable;
            public MenuDioramaDiagnostic(int index,int kind,CellPos plot,string expected,string bound,bool active,bool renderable)
            {Index=index;Kind=kind;Plot=plot;ExpectedVisualId=expected;BoundVisualId=bound;Active=active;Renderable=renderable;}
        }
        internal readonly struct UltraPersonDiagnostic
        {
            public readonly long Id;
            public readonly string Source,Presence,Task,ExpectedVisualId,ActualVisualId,RootBone;
            public readonly bool OwnerActive,InstanceActive,Renderable;
            public readonly int LodCount,NullBones,RendererCount;
            public readonly Vector3 BoundsSize;
            public UltraPersonDiagnostic(long id,string source,string presence,string task,string expected,string actual,
                bool ownerActive,bool instanceActive,bool renderable,int lodCount,int nullBones,int rendererCount,Vector3 boundsSize,string rootBone)
            {Id=id;Source=source;Presence=presence;Task=task;ExpectedVisualId=expected;ActualVisualId=actual;OwnerActive=ownerActive;InstanceActive=instanceActive;Renderable=renderable;LodCount=lodCount;NullBones=nullBones;RendererCount=rendererCount;BoundsSize=boundsSize;RootBone=rootBone;}
        }
        internal MenuDioramaDiagnostic[] InspectMenuDiorama()
        {
            var list=new MenuDioramaDiagnostic[menuDiorama.Count];
            for(int i=0;i<menuDiorama.Count;i++)
            {
                var entry=menuDiorama[i];
                UltraView view=null;
                bool bound=entry.Prop!=null&&ultraViews.TryGetValue(entry.Prop,out view);
                list[i]=new MenuDioramaDiagnostic(i,entry.Kind,entry.Plot,entry.VisualId,bound?view.Visual.VisualId:null,
                    entry.Prop!=null&&entry.Prop.activeInHierarchy,bound&&view.IsRenderable());
            }
            return list;
        }
        internal UltraPersonDiagnostic[] InspectUltraPeople()
        {
            var results=new List<UltraPersonDiagnostic>();
            var metadata=state?.Town?.People?.ToDictionary(p=>p.WorkerId);
            foreach(var worker in PresentationWorkers())
            {
                string presence=metadata!=null&&metadata.TryGetValue(worker.Id,out var mp)?mp.Presence.ToString():"Employed";
                results.Add(DescribePerson(worker.Id,"PresentationWorkers",presence,worker.Task.ToString()));
            }
            foreach(long proxyId in townProxyIds)
                results.Add(DescribePerson(proxyId,"townProxyIds","PassengerProxy","Proxy"));
            return results.ToArray();
        }
        private UltraPersonDiagnostic DescribePerson(long id,string source,string presence,string task)
        {
            bool hasOwner=entities.TryGetValue(id,out var obj)&&obj!=null;
            bool ownerActive=hasOwner&&obj.activeSelf;
            string expected=ultraPeople.Length>0?WorkerAppearance(state.Seed,id,ultraPeople).VisualId:null;
            if(hasOwner&&ultraViews.TryGetValue(obj,out var view))
            {
                view.DescribeHumanoid(out bool instanceActive,out int lodCount,out int nullBones,out int rendererCount,out Vector3 boundsSize,out string rootBone);
                return new UltraPersonDiagnostic(id,source,presence,task,expected,view.Visual.VisualId,ownerActive,
                    instanceActive,view.IsRenderable(),lodCount,nullBones,rendererCount,boundsSize,rootBone);
            }
            return new UltraPersonDiagnostic(id,source,presence,task,expected,null,ownerActive,false,false,0,0,0,Vector3.zero,null);
        }
        internal bool VerifyUltraTargetReady(out string failure)
        {
            if(ultraCatalog==null){failure="Ultra catalog missing";return false;}
            if(!ultraCatalog.HasRequiredVisuals(out string missing)){failure="Missing required Ultra visual: "+missing;return false;}
            if(wildlife!=null&&!wildlife.Ready){failure="Wildlife rigs not ready";return false;}
            for(int i=0;i<menuDiorama.Count;i++)
            {
                var entry=menuDiorama[i];
                if(entry.Prop==null||!ultraViews.TryGetValue(entry.Prop,out var view)||
                    view.Visual.VisualId!=entry.VisualId||!view.IsRenderable())
                {
                    failure=$"Menu diorama {entry.Plot} ({entry.VisualId}) not ready";
                    return false;
                }
            }
            foreach(var entry in menuHarborModels)
                if(ultraCatalog.TryGet(entry.VisualId,out _)&&
                    (!ultraViews.TryGetValue(entry.Owner,out var view)||!view.IsRenderable()))
                {
                    failure=$"Menu harbor ({entry.VisualId}) not ready";
                    return false;
                }
            if(state!=null)
            {
                if(state.ExpeditionState!=4&&state.Tick>=50)
                {
                    if(!VerifyVehicleReady(state.StarterReservedIds[16],VehicleKind.Truck,out failure)||
                        !VerifyVehicleReady(state.StarterReservedIds[18],VehicleKind.Machine,out failure))return false;
                }
                foreach(var vehicle in state.Vehicles)
                {
                    if(state.Freight!=null&&vehicle.Kind==VehicleKind.Truck)continue;
                    if(!VerifyVehicleReady(vehicle.Id,vehicle.Kind,out failure))return false;
                }
                foreach(var road in state.Roads)
                {
                    if(entities.TryGetValue(road.Id,out var roadObj)&&roadObj!=null&&roadObj.activeSelf&&seen.Contains(road.Id))
                    {
                        if(!ultraViews.TryGetValue(roadObj,out var rv)||!rv.IsRenderable())
                        {
                            failure=$"Road {road.Id} Ultra view not renderable";
                            return false;
                        }
                    }
                }
                foreach(var building in state.Buildings)
                {
                    if(building.Stage==Stage.Cancelled)continue;
                    if(building.Kind==BuildingKind.Road&&building.Stage!=Stage.Ready)continue;
                    GameObject bObj=null;
                    if(!entities.TryGetValue(building.Id,out bObj))
                    {
                        if(!(building.Kind==BuildingKind.FreightStation||building.Kind==BuildingKind.TrackWorks)||
                            !freightObjects.TryGetValue(building.Id,out var fm))continue;
                        bObj=fm.Root;
                    }
                    if(bObj==null||!bObj.activeSelf)continue;
                    if(!ultraViews.TryGetValue(bObj,out var bv)||!bv.IsRenderable())
                    {
                        failure=$"Building {building.Id} ({building.Kind}.{building.Stage}) Ultra view not renderable";
                        return false;
                    }
                }
                if(state.Freight!=null)
                {
                    foreach(var link in state.Freight.Links)
                    {
                        if(link.Closing||!freightObjects.TryGetValue(link.Id,out var lv)||lv.Root==null||
                            freightBuildings.TryGetValue(link.Id,out var site)&&site.Stage!=Stage.Ready)continue;
                        if(!ultraViews.TryGetValue(lv.Root,out var lView)||!lView.IsRenderable())
                        {
                            failure=$"Freight link {link.Id} ({link.Mode}) Ultra view not renderable";
                            return false;
                        }
                    }
                }
                foreach(var worker in PresentationWorkers())
                {
                    if(!entities.TryGetValue(worker.Id,out var obj)||!obj.activeSelf)continue;
                    if(!ultraViews.TryGetValue(obj,out var view)||!view.Visual.Humanoid||!view.IsRenderable())
                    {
                        failure=$"Worker {worker.Id} Ultra view not renderable";
                        return false;
                    }
                }
                foreach(long id in townProxyIds)
                {
                    if(!entities.TryGetValue(id,out var obj)||!obj.activeSelf)continue;
                    if(!ultraViews.TryGetValue(obj,out var view)||!view.Visual.Humanoid||!view.IsRenderable())
                    {
                        failure=$"Town passenger proxy {id} Ultra view not renderable";
                        return false;
                    }
                }
                if(state.Freight!=null)
                {
                    foreach(var carrier in state.Freight.Carriers)
                    {
                        if(!freightObjects.TryGetValue(carrier.Id,out var view)||view.Root==null)continue;
                        if(!ultraViews.TryGetValue(view.Root,out var cab)||!cab.IsRenderable())
                        {
                            failure=$"Freight carrier {carrier.Id} cab not ready";
                            return false;
                        }
                    }
                }
            }
            if(!string.IsNullOrEmpty(UltraLastBindingError))
            {
                failure=UltraLastBindingError;
                return false;
            }
            failure=null;
            return true;
        }
        private bool VerifyVehicleReady(long id,VehicleKind kind,out string failure)
        {
            if(entities.TryGetValue(id,out var root)&&root!=null&&root.activeSelf&&seen.Contains(id))
            {
                string key=$"vehicle.{kind}.Body.Visible";
                if(!ultraViews.TryGetValue(root,out var view)||view.Visual.VisualId!=key||!view.IsRenderable())
                {
                    failure=$"Vehicle {id} ({key}) not ready";
                    return false;
                }
            }
            failure=null;
            return true;
        }
        private UltraCatalog ultraCatalog;
        private readonly Dictionary<GameObject,UltraView> ultraViews=new Dictionary<GameObject,UltraView>();
        private readonly HashSet<GameObject> ultraSeen=new HashSet<GameObject>();
        private readonly List<GameObject> ultraRemoved=new List<GameObject>();
        private readonly Dictionary<string,GameObject> ultraAuxObjects=new Dictionary<string,GameObject>(StringComparer.Ordinal);
        private readonly HashSet<string> ultraAuxSeen=new HashSet<string>(StringComparer.Ordinal);
        private readonly List<string> ultraAuxRemoved=new List<string>();
        private UltraVisual[] ultraPeople=Array.Empty<UltraVisual>();
        private UltraVisual ultraHammerProp,ultraWrenchProp,ultraSatchelProp,ultraRoadWheel,ultraRailWheel,ultraBridgePier;
        private readonly Dictionary<Resource,UltraVisual> ultraStoredCargo=new Dictionary<Resource,UltraVisual>();
        private readonly Dictionary<MeshRenderer,UltraCargoView> ultraMobileCargo=new Dictionary<MeshRenderer,UltraCargoView>();
        private readonly HashSet<MeshRenderer> ultraCargoSeen=new HashSet<MeshRenderer>();
        private readonly List<MeshRenderer> ultraCargoRemoved=new List<MeshRenderer>();
        private readonly Dictionary<int,SceneryVisual> ultraScenery=new Dictionary<int,SceneryVisual>();
        private readonly Dictionary<int,int> ultraSceneryCounts=new Dictionary<int,int>();
        private InstancePart[][] ultraRoadLevels=Array.Empty<InstancePart[]>();
        private int ultraOldWaterQueue;
        private enum UltraReplacement { Whole, Footprint, VehicleBody, GateBooth, FreightCab, BridgeSides, BridgeStructure, BridgeAbutments, MeshOnly, RoadSurface, TrackSurface, RoadLink, Wheel }

        private sealed class SceneryVisual
        {
            internal (Mesh Mesh,Material[] Materials,Matrix4x4 Local)[][] Levels;
            internal bool Plant;
        }

        internal void SetUltraCatalog(UltraCatalog catalog)
        {
            if(ultraCatalog==catalog)return;
            if(ultraCatalog!=null)wildlife?.ReleaseViews();
            UltraLastBindingError=null;
            ClearUltraViews();
            foreach(var part in ultraRoadLevels.SelectMany(level=>level))
                foreach(var batch in part.Batches)
                    batches.Remove((batch.Mesh.GetInstanceID(),batch.Material.GetInstanceID(),batch.Submesh));
            ultraRoadLevels=Array.Empty<InstancePart[]>();
            foreach(var cargo in ultraMobileCargo.Values)cargo.Release();
            ultraMobileCargo.Clear();
            if(waterMaterial!=null)
            {
                if(ultraCatalog==null&&catalog!=null)ultraOldWaterQueue=waterMaterial.renderQueue;
                CoreUtils.SetKeyword(waterMaterial,"_ULTRA_WATER",catalog!=null);
                waterMaterial.renderQueue=catalog==null?ultraOldWaterQueue:(int)RenderQueue.Transparent-25;
            }
            if(terrainMaterial!=null)CoreUtils.SetKeyword(terrainMaterial,"_ULTRA_SURFACE",catalog!=null);
            ultraCatalog=catalog;
            BuildingPreview?.SetUltraCatalog(catalog);
            ultraPeople=catalog?.Visuals.Where(visual=>visual.Humanoid)
                .OrderBy(visual=>visual.VisualId,StringComparer.Ordinal).ToArray()??Array.Empty<UltraVisual>();
            ultraHammerProp=catalog!=null&&catalog.TryGet("person.Prop.Hammer.Visible",out var hammerProp)?hammerProp:null;
            ultraWrenchProp=catalog!=null&&catalog.TryGet("person.Prop.Wrench.Visible",out var wrenchProp)?wrenchProp:null;
            ultraSatchelProp=catalog!=null&&catalog.TryGet("person.Prop.Satchel.Visible",out var satchelProp)?satchelProp:null;
            ultraRoadWheel=catalog!=null&&catalog.TryGet("prefab.Wheel.Road.Visible",out var roadWheel)?roadWheel:null;
            ultraRailWheel=catalog!=null&&catalog.TryGet("prefab.Wheel.Rail.Visible",out var railWheel)?railWheel:null;
            ultraBridgePier=catalog!=null&&catalog.TryGet("network.BridgePier.Default.Visible",out var bridgePier)?bridgePier:null;
            ultraScenery.Clear();
            ultraSceneryCounts.Clear();
            ultraStoredCargo.Clear();
            if(catalog!=null)
            {
                if(catalog.TryGet("network.RoadSurface.Default.Visible",out var road))
                    ultraRoadLevels=road.Prefab.GetComponent<LODGroup>().GetLODs().Select(level=>level.renderers.Select(renderer=>
                    {
                        var part=new InstancePart{Material=renderer.sharedMaterial,Relative=renderer.transform.localToWorldMatrix};
                        CachePartBatches(part,renderer.GetComponent<MeshFilter>().sharedMesh);
                        return part;
                    }).ToArray()).ToArray();
                foreach(Resource resource in Enum.GetValues(typeof(Resource)))
                    if(catalog.TryGet($"cargo.{resource}.Stored.Visible",out var cargo))
                        ultraStoredCargo.Add(resource,cargo);
                foreach(int modelId in treeModels.Concat(Enumerable.Range(21,14)).Distinct())
                {
                    var medium=content.Models[modelId];
                    if(!catalog.TryGet($"prefab.{medium.name}.Default.Visible",out var ultra)&&
                        !((medium.name=="RockB"||medium.name=="RockC")&&catalog.TryGet("prefab.RockA.Default.Visible",out ultra)))continue;
                    var box=medium.GetComponent<VisualGeometry>().Body.size;
                    var model=ultra.Prefab.GetComponent<UltraEnvelope>().Size;
                    float scale=Mathf.Min(box.x/model.x,box.y/model.y,box.z/model.z);
                    var transform=Matrix4x4.Scale(Vector3.one*scale);
                    var levels=ultra.Prefab.GetComponent<LODGroup>().GetLODs();
                    ultraScenery[modelId]=new SceneryVisual
                    {
                        Levels=levels.Select(lod=>lod.renderers.Select(renderer=>
                            (renderer.GetComponent<MeshFilter>().sharedMesh,renderer.sharedMaterials,
                             transform*renderer.transform.localToWorldMatrix)).ToArray()).ToArray(),
                        Plant=treeModels.Contains(modelId)||(modelId>=27&&modelId<=33)
                    };
                }
                RefreshUltraViews();
            }
        }

        private bool DrawUltraScenery(int key,SceneryBucket bucket,float motion)
        {
            int modelId=key/3;
            if(!ultraScenery.TryGetValue(modelId,out var visual))return false;
            ultraSceneryCounts.TryGetValue(modelId,out int instances);
            ultraSceneryCounts[modelId]=instances+bucket.Count;
            var meshes=visual.Levels[key%3];
            float wind=Shader.GetGlobalVector("_VLWeather").z;
            float time=Time.unscaledTime;
            foreach(var item in meshes)
            {
                for(int index=0;index<bucket.Count;index++)
                {
                    var matrix=bucket.Matrices[index];
                    if(visual.Plant)
                    {
                        float wave=Mathf.Sin(time*1.3f+matrix.m03*.049f+matrix.m23*.078f)*motion*(.24f+wind*1.1f);
                        matrix*=Matrix4x4.Rotate(Quaternion.Euler(wave,0,wave*.5f));
                    }
                    drawBuffer[index]=matrix*item.Local;
                }
                for(int submesh=0;submesh<item.Mesh.subMeshCount;submesh++)
                    DrawWorldBatch(item.Mesh,submesh,item.Materials[submesh],drawBuffer,bucket.Count);
            }
            return true;
        }

        private void ClearUltraViews()
        {
            foreach(var view in ultraViews.Values)view.Release();
            ultraViews.Clear();
            foreach(var aux in ultraAuxObjects.Values)if(aux!=null){aux.SetActive(false);Destroy(aux);}
            ultraAuxObjects.Clear();
        }

        private void RefreshUltraViews()
        {
            if(ultraCatalog==null)return;
            ultraSeen.Clear();
            ultraAuxSeen.Clear();
            foreach(var prop in menuDiorama)
            {
                if(prop.Prop==null)continue;
                if(!ultraCatalog.TryGet(prop.VisualId,out var visual))
                {
                    UltraLastBindingError=$"AddMenuDiorama({prop.Plot}): missing {prop.VisualId}";
                    continue;
                }
                if(prop.Kind>=5)
                {
                    if(!TryResolveVehicleEnvelope(prop.Prop,out var envelope))
                    {
                        UltraLastBindingError=$"AddMenuDiorama({prop.Plot}): invalid vehicle bounds {prop.VisualId}";
                        continue;
                    }
                    BindUltra(prop.Prop,visual,envelope,UltraReplacement.VehicleBody);
                }
                else
                {
                    var body=prop.Prop.GetComponent<VisualGeometry>().Body;
                    BindUltra(prop.Prop,visual,body,UltraReplacement.Whole);
                }
            }
            foreach(var entry in menuHarborModels)
                if(ultraCatalog.TryGet(entry.VisualId,out var visual))
                    BindUltra(entry.Owner,visual,entry.Envelope,UltraReplacement.Footprint);
            ultraCatalog.TryGet("network.ClosingLink.Default.Visible",out var closingVisual);
            if(ultraCatalog.TryGet("network.RoadSurface.Default.Visible",out var roadSurface))
                foreach(var road in state.Roads)
                    if(entities.TryGetValue(road.Id,out var obj))
                    {
                        var body=obj.GetComponent<VisualGeometry>().Body;
                        if(body.size.y<=0)body.size=new Vector3(body.size.x,.08f,body.size.z);
                        BindUltra(obj,roadSurface,body,UltraReplacement.RoadSurface);
                        if(road.Closing&&closingVisual!=null)
                        {
                            var from=Position(road.A);var to=Position(road.B);
                            BindUltraAuxMarker($"closing-road-{road.Id}",closingVisual,(from+to)*.5f,
                                Quaternion.LookRotation((to-from).sqrMagnitude>.001f?(to-from).normalized:Vector3.forward),
                                new Bounds(new Vector3(0,.55f,0),new Vector3(2.8f,1.1f,.8f)));
                        }
                    }
            if(state.Industry==null)BindUltraDeposit(state.DepositId,Resource.IronOre);
            else foreach(var deposit in state.Industry.Deposits)
                if(deposit.Revealed)BindUltraDeposit(deposit.Id,deposit.Resource);
            foreach(var building in state.Buildings)
            {
                if(building.Stage==Stage.Cancelled)continue;
                if(building.InventoryId!=0)
                    foreach(var cargo in ultraStoredCargo)
                    {
                        long markerId=StockMarkerId(building.Id,cargo.Key);
                        if(seen.Contains(markerId)&&entities.TryGetValue(markerId,out var marker))
                            BindUltra(marker,cargo.Value,marker.GetComponent<VisualGeometry>().Body);
                    }
                bool station=building.Kind==BuildingKind.FreightStation;
                bool trackWorks=building.Kind==BuildingKind.TrackWorks;
                if(!entities.TryGetValue(building.Id,out var obj))
                {
                    if(!(station||trackWorks)||!freightObjects.TryGetValue(building.Id,out var model))continue;
                    obj=model.Root;
                }
                if(building.Kind==BuildingKind.Road&&building.Stage==Stage.Ready&&roadSurface!=null)
                {
                    var body=obj.GetComponent<VisualGeometry>().Body;
                    if(body.size.y<=0)body.size=new Vector3(body.size.x,.08f,body.size.z);
                    BindUltra(obj,roadSurface,body,UltraReplacement.RoadSurface);
                    continue;
                }
                UltraReplacement replacement=UltraReplacement.Whole;
                string lookupStage=trackWorks&&building.Stage==Stage.Frame?Stage.Ready.ToString():building.Stage.ToString();
                if(!ultraCatalog.TryGet($"building.{building.Kind}.Default.{lookupStage}",out var visual))
                {
                    if(building.Stage>=Stage.Ready||building.Kind==BuildingKind.Road||
                        !ultraCatalog.TryGet(building.Stage==Stage.Site?"stage.Foundation.Default.Visible":"stage.SteelFrame.Default.Visible",out visual))continue;
                    replacement=UltraReplacement.Footprint;
                }
                var geometry=obj.GetComponent<VisualGeometry>();
                float stationHeight=building.Stage==Stage.Site?.28f:2.6f;
                var envelope=station?(building.Stage==Stage.Ready?new Bounds(new Vector3(0,.20f+1.0f,0),new Vector3(3.84f,2.0f,3.0f)):
                    new Bounds(new Vector3(0,.20f+stationHeight*.5f,0),new Vector3(3.7f,stationHeight,3.45f))):
                    trackWorks?new Bounds(new Vector3(0,1.2f,0),new Vector3(3.6f,2.4f,3.6f)):geometry.Body;
                if(station&&building.Stage==Stage.Ready)replacement=UltraReplacement.Footprint;
                if(building.Kind==BuildingKind.Gate&&building.Stage==Stage.Ready)
                {
                    replacement=UltraReplacement.GateBooth;
                    envelope=new Bounds(new Vector3(-1.7f,1.42f,4.2f),new Vector3(3.1f,2.84f,3.3f));
                }
                var binding=BindUltra(obj,visual,envelope,replacement);
                if(station&&binding.Supplement==null)
                    binding.Supplement=freightArt.Attach(obj.transform,"Ultra station apron",
                        freightArt.Station(0,false,building.Rotation>=4,apronOnly:true)).gameObject;
                if(replacement==UltraReplacement.GateBooth&&binding.Supplement==null)
                {
                    EnsureFreightArt();
                    binding.Supplement=freightArt.Attach(obj.transform,"Ultra gate posts",freightArt.GatePosts()).gameObject;
                }
                binding.Operating=building.Stage==Stage.Ready&&
                    (building.JobId!=0||state.Industry?.Batches.Exists(batch=>batch.BuildingId==building.Id&&batch.CompletedTick==0)==true)
                    &&EventRules.RepairSite(state,building.Id)==null;
            }

            if(state.ExpeditionState!=4 && state.Tick>=50)
            {
                BindUltraVehicle(state.StarterReservedIds[16],VehicleKind.Truck,false,"StarterExpedition");
                BindUltraVehicle(state.StarterReservedIds[18],VehicleKind.Machine,false,"StarterExpedition");
            }
            foreach(var vehicle in state.Vehicles)
            {
                if(state.Freight!=null && vehicle.Kind==VehicleKind.Truck)continue;
                bool operating=vehicle.Kind==VehicleKind.Machine&&state.Workers.Any(w=>w.Task==WorkerTask.Build&&w.TargetId==vehicle.TargetId);
                BindUltraVehicle(vehicle.Id,vehicle.Kind,operating,"state.Vehicles");
            }

            if(ultraPeople.Length!=0)
            {
                foreach(var worker in PresentationWorkers())
                    BindUltraPerson(worker.Id,worker.Task==WorkerTask.Build||worker.Task==WorkerTask.Produce,worker.Task);
                foreach(long id in townProxyIds)BindUltraPerson(id,false,WorkerTask.Idle);
            }

            if(state.Freight!=null)
            {
                if(ultraCatalog.TryGet("network.SidingMarker.Default.Visible",out var sidingVisual))
                    foreach(var pair in sidingObjects)
                        if(pair.Value!=null)
                            BindUltra(pair.Value,sidingVisual,new Bounds(new Vector3(0,.65f,0),new Vector3(.65f,1.3f,.65f)));
                foreach(var carrier in state.Freight.Carriers)
                {
                    if(!freightObjects.TryGetValue(carrier.Id,out var view)||view.Wheels==null)continue;
                    bool rail=carrier.Class==FreightClass.Train;
                    string cabKey=rail?"Train":"Truck";
                    string bedKey=rail?"Train":carrier.Class==FreightClass.DumpTruck?"DumpTruck":"Truck";
                    if(ultraCatalog.TryGet($"freight.{cabKey}.Cab.Visible",out var cab))
                        BindUltra(view.Root,cab,view.Root.GetComponent<VisualGeometry>().Body,UltraReplacement.FreightCab);
                    if(ultraCatalog.TryGet($"freight.{bedKey}.Bed.Visible",out var bed))
                    {
                        var part=rail?view.Bed:view.Bed.Find("Cargo body");
                        if(part!=null&&part.TryGetComponent<MeshFilter>(out var filter)&&filter.sharedMesh!=null)
                            BindUltra(part.gameObject,bed,filter.sharedMesh.bounds,UltraReplacement.MeshOnly);
                    }
                    var wheelVisual=rail?ultraRailWheel:ultraRoadWheel;
                    if(wheelVisual!=null)
                        foreach(var wheel in view.Wheels)
                            if(wheel!=null&&wheel.TryGetComponent<MeshFilter>(out var wf)&&wf.sharedMesh!=null)
                                BindUltra(wheel.gameObject,wheelVisual,wf.sharedMesh.bounds,UltraReplacement.Wheel);
                }
                if(ultraCatalog.TryGet("network.TrackSurface.Default.Visible",out var trackSurface))
                    foreach(var link in state.Freight.Links)
                    {
                        if(link.Bridge||link.Mode!=TransportMode.Rail||link.Closing||
                            freightBuildings.TryGetValue(link.Id,out var site)&&site.Stage!=Stage.Ready||
                            !freightObjects.TryGetValue(link.Id,out var track))continue;
                        var box=new Bounds(new Vector3(0,.0625f,0),new Vector3(1.85f,.40f,link.Length*.001f));
                        BindUltra(track.Root,trackSurface,box,UltraReplacement.TrackSurface).SetRouteHighlight(track.LinkHighlighted);
                    }
                if(roadSurface!=null)
                    foreach(var link in state.Freight.Links)
                    {
                        if(link.Bridge||link.Mode!=TransportMode.Road||link.Closing||
                            freightBuildings.TryGetValue(link.Id,out var site)&&site.Stage!=Stage.Ready||
                            !freightObjects.TryGetValue(link.Id,out var roadLink))continue;
                        var box=new Bounds(new Vector3(0,.04f,0),new Vector3(4.6f,.08f,link.Length*.001f));
                        BindUltra(roadLink.Root,roadSurface,box,UltraReplacement.RoadLink);
                    }
                if(closingVisual!=null)
                    foreach(var link in state.Freight.Links)
                    {
                        if(!link.Closing||freightBuildings.TryGetValue(link.Id,out var site)&&site.Stage==Stage.Cancelled)continue;
                        var from=Position(link.A);var to=Position(link.B);
                        var dir=to-from;var fwd=dir.sqrMagnitude>.001f?dir.normalized:Vector3.forward;
                        var rot=Quaternion.LookRotation(fwd);
                        var b=new Bounds(new Vector3(0,.55f,0),new Vector3(link.Mode==TransportMode.Rail?2.1f:3.6f,1.1f,.8f));
                        BindUltraAuxMarker($"closing-link-{link.Id}-a",closingVisual,from+fwd*1.1f+Vector3.up*.04f,rot,b);
                        BindUltraAuxMarker($"closing-link-{link.Id}-b",closingVisual,to-fwd*1.1f+Vector3.up*.04f,rot,b);
                    }
                if(ultraCatalog.TryGet("network.RoadJunction.Default.Visible",out var junctionVisual))
                {
                    var nodeDirs=new Dictionary<CellPos,List<Vector2>>();
                    void AddNode(CellPos cell,CellPos other)
                    {
                        if(!nodeDirs.TryGetValue(cell,out var list))nodeDirs.Add(cell,list=new List<Vector2>());
                        var d=new Vector2(other.X-cell.X,other.Y-cell.Y);
                        if(d.sqrMagnitude>.001f)list.Add(d.normalized);
                    }
                    foreach(var r in state.Roads){AddNode(r.A,r.B);AddNode(r.B,r.A);}
                    foreach(var l in state.Freight.Links)
                        if(l.Mode==TransportMode.Road&&!l.Bridge&&(!freightBuildings.TryGetValue(l.Id,out var s)||s.Stage==Stage.Ready))
                        {AddNode(l.A,l.B);AddNode(l.B,l.A);}
                    foreach(var pair in nodeDirs)
                    {
                        var dirs=pair.Value;
                        bool junction=dirs.Count>=3||dirs.Count==2&&Vector2.Dot(dirs[0],dirs[1])>-.8f;
                        if(!junction)continue;
                        var p=Position(pair.Key);
                        p.y=GroundHeight(p)+.046f;
                        BindUltraAuxMarker($"junction-{pair.Key.X}-{pair.Key.Y}",junctionVisual,p,transform.rotation,
                            new Bounds(new Vector3(0,.02f,0),new Vector3(4.02f,.04f,4.02f)),UltraReplacement.Footprint);
                    }
                }
                if(ultraCatalog.TryGet("network.BridgeSide.Default.Visible",out var panel))
                {
                    ultraCatalog.TryGet("network.BridgeAbutment.Default.Visible",out var abutment);
                    foreach(var link in state.Freight.Links)
                    {
                        if(!link.Bridge||!freightObjects.TryGetValue(link.Id,out var bridge)||
                            freightBuildings.TryGetValue(link.Id,out var site)&&site.Stage!=Stage.Ready)continue;
                        float width=link.Mode==TransportMode.Rail?2.1f:4.8f;
                        var bounds=new Bounds(Vector3.zero,new Vector3(width,1,link.Length*.001f));
                        var view=BindUltra(bridge.Root,panel,bounds,
                            abutment==null?UltraReplacement.BridgeSides:UltraReplacement.BridgeStructure);
                        if(abutment==null)continue;
                        if(view.Supplement==null)
                            view.Supplement=freightArt.Attach(bridge.Root.transform,"Ultra bridge deck",
                                freightArt.Link(link.Length/1000,true,link.Mode==TransportMode.Rail,(int)Stage.Ready,link.Closing,false,ultraStructure:true)).gameObject;
                        var support=BindUltra(view.Supplement,abutment,bounds,UltraReplacement.BridgeAbutments,ultraBridgePier);
                        support.SetRouteHighlight(bridge.LinkHighlighted);
                        view.SetRouteHighlight(bridge.LinkHighlighted);
                    }
                }
            }

            ultraAuxRemoved.Clear();
            foreach(var pair in ultraAuxObjects)
                if(!ultraAuxSeen.Contains(pair.Key)){if(pair.Value!=null){pair.Value.SetActive(false);Destroy(pair.Value);}ultraAuxRemoved.Add(pair.Key);}
            foreach(var key in ultraAuxRemoved)ultraAuxObjects.Remove(key);

            ultraRemoved.Clear();
            foreach(var pair in ultraViews)
                if(!ultraSeen.Contains(pair.Key)){pair.Value.Release();ultraRemoved.Add(pair.Key);}
            foreach(var obj in ultraRemoved)ultraViews.Remove(obj);
        }

        private void BindUltraDeposit(long id,Resource resource)
        {
            if(entities.TryGetValue(id,out var obj)&&seen.Contains(id)&&
                ultraCatalog.TryGet($"deposit.{resource}.Default.Visible",out var visual))
                BindUltra(obj,visual,obj.GetComponent<VisualGeometry>().Body,UltraReplacement.Footprint);
        }

        private void BindUltraPerson(long id,bool active,WorkerTask task)
        {
            if(!entities.TryGetValue(id,out var obj)||!obj.activeSelf)return;
            var visual=ultraViews.TryGetValue(obj,out var retained)?retained.Visual:WorkerAppearance(state.Seed,id,ultraPeople);
            var binding=BindUltra(obj,visual,obj.GetComponent<VisualGeometry>().Body);
            binding.PersonMotion=animations[id];
            binding.Operating=active;
            binding.SetWorkerProp(task,ultraHammerProp,ultraWrenchProp,ultraSatchelProp);
        }

        private void BindUltraAuxMarker(string key,UltraVisual visual,Vector3 position,Quaternion rotation,Bounds envelope,
            UltraReplacement replacement=UltraReplacement.Whole)
        {
            ultraAuxSeen.Add(key);
            if(!ultraAuxObjects.TryGetValue(key,out var obj)||obj==null)
            {
                obj=new GameObject("Ultra Aux "+key);
                obj.transform.SetParent(transform,false);
                ultraAuxObjects[key]=obj;
            }
            obj.transform.SetPositionAndRotation(position,rotation);
            obj.transform.localScale=Vector3.one;
            BindUltra(obj,visual,envelope,replacement);
        }

        private void BindUltraVehicle(long id,VehicleKind kind,bool operating,string sourcePath)
        {
            if(!entities.TryGetValue(id,out var root)||!seen.Contains(id))return;
            string key=$"vehicle.{kind}.Body.Visible";
            if(!ultraCatalog.TryGet(key,out var visual))
            {
                UltraLastBindingError=$"{sourcePath}: missing {key}";
                return;
            }
            UltraView existing;
            if(ultraViews.TryGetValue(root,out existing)&&existing.Visual==visual)
            {
                ultraSeen.Add(root);
            }
            else
            {
                if(!TryResolveVehicleEnvelope(root,out var envelope))
                {
                    UltraLastBindingError=$"{sourcePath}: missing vehicle bounds {key}";
                    return;
                }
                existing=BindUltra(root,visual,envelope,UltraReplacement.VehicleBody);
            }
            if(existing!=null)
            {
                existing.PersonMotion=animations.TryGetValue(id,out var anim)?anim:null;
                existing.Operating=operating;
            }
        }

        private static bool TryResolveVehicleEnvelope(GameObject root,out Bounds envelope)
        {
            if(root.TryGetComponent<MeshFilter>(out var body)&&body.sharedMesh!=null)
            {
                envelope=body.sharedMesh.bounds;
                return true;
            }
            bool has=false;
            envelope=default;
            var toRoot=root.transform.worldToLocalMatrix;
            foreach(var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if(filter.sharedMesh==null||filter.name=="Cargo"||filter.name.StartsWith("LOD",StringComparison.Ordinal))continue;
                var local=toRoot*filter.transform.localToWorldMatrix;
                var meshBounds=filter.sharedMesh.bounds;
                var center=meshBounds.center;
                var extents=meshBounds.extents;
                for(int sx=-1;sx<=1;sx+=2)for(int sy=-1;sy<=1;sy+=2)for(int sz=-1;sz<=1;sz+=2)
                {
                    var pt=local.MultiplyPoint3x4(center+Vector3.Scale(extents,new Vector3(sx,sy,sz)));
                    if(!has){envelope=new Bounds(pt,Vector3.zero);has=true;}
                    else envelope.Encapsulate(pt);
                }
            }
            if(has)return true;
            if(root.TryGetComponent<VisualGeometry>(out var geometry)&&geometry.Body.size.sqrMagnitude>0)
            {
                envelope=geometry.Body;
                return true;
            }
            return false;
        }

        private UltraView BindUltra(GameObject owner,UltraVisual visual,Bounds envelope,
            UltraReplacement replacement=UltraReplacement.Whole,UltraVisual supplementVisual=null)
        {
#if UNITY_EDITOR || VL_INTERNAL_BUILD
            if(DiagnosticFailBinding!=null&&DiagnosticFailBinding(visual.VisualId))
            {
                UltraLastBindingError="Diagnostic binding failure: "+visual.VisualId;
                throw new InvalidOperationException(UltraLastBindingError);
            }
#endif
            ultraSeen.Add(owner);
            if(ultraViews.TryGetValue(owner,out var active)&&active.Visual==visual)return active;
            active?.Release();
            var view=new UltraView(owner,visual,envelope,transform,replacement,supplementVisual);
            ultraViews[owner]=view;
            return view;
        }

        private static UltraVisual WorkerAppearance(uint seed,long id,UltraVisual[] choices)
        {
            unchecked
            {
                const ulong prime=1099511628211UL;
                ulong identity=((14695981039346656037UL^seed)*prime^(ulong)id)*prime;
                UltraVisual appearance=choices[0];
                ulong highest=0;
                foreach(var candidate in choices)
                {
                    ulong hash=identity;
                    foreach(char value in candidate.VisualId)hash=(hash^value)*prime;
                    hash^=hash>>33;
                    hash*=0xff51afd7ed558ccdUL;
                    hash^=hash>>33;
                    if(hash<=highest)continue;
                    highest=hash;
                    appearance=candidate;
                }
                return appearance;
            }
        }

        private void StepUltraViews(float delta)
        {
            ultraSceneryCounts.Clear();
            foreach(var view in ultraViews.Values)
            {
                if(view.IsRoad)view.BatchRoad(ultraRoadLevels,viewCamera,townRenderCulling?townRenderPlanes:null);
                else view.Sync(Paused?0:delta,viewCamera);
            }
            if(ultraStoredCargo.Count!=0)StepUltraCargo();
        }

        internal Dictionary<string,int> UltraMobileCargoCounts()=>ultraMobileCargo.Values
            .GroupBy(cargo=>cargo.Context).ToDictionary(group=>group.Key,group=>group.Count(),StringComparer.Ordinal);
        internal Resource[] UltraCargoResources()=>ultraStoredCargo.Keys.OrderBy(resource=>resource).ToArray();

        private void StepUltraCargo()
        {
            ultraCargoSeen.Clear();
            foreach(var pose in animations.Values)
            {
                var cargo=pose.Cargo;
                if(cargo==null)continue;
                BindUltraCargo(cargo.Renderer,cargo.ShownResource,pose.IsPerson);
                BindUltraCargo(cargo.DepartingBoards,Resource.Boards,false);
            }
            foreach(var freight in freightObjects.Values)
                BindUltraCargo(freight.Cargo,freight.CargoResource,false);
            ultraCargoRemoved.Clear();
            foreach(var item in ultraMobileCargo)
                if(!ultraCargoSeen.Contains(item.Key)){item.Value.Release();ultraCargoRemoved.Add(item.Key);}
            foreach(var source in ultraCargoRemoved)ultraMobileCargo.Remove(source);
        }

        private void BindUltraCargo(MeshRenderer source,Resource? resource,bool carried)
        {
            if(source==null||!source.enabled||!source.gameObject.activeInHierarchy||
                !resource.HasValue||!ultraStoredCargo.TryGetValue(resource.Value,out var visual))return;
            ultraCargoSeen.Add(source);
            if(ultraMobileCargo.TryGetValue(source,out var existing)&&existing.Visual==visual)
            {
                existing.Fit();
                return;
            }
            existing?.Release();
            string context=carried?"Carried":"InVehicle";
            ultraMobileCargo[source]=new UltraCargoView(source,visual,$"cargo.{resource.Value}.{context}.Visible");
        }

        private sealed class UltraCargoView
        {
            internal UltraVisual Visual { get; }
            internal string Context { get; }
            private readonly MeshRenderer original;
            private readonly MeshFilter filter;
            private readonly GameObject instance;
            private readonly Vector3 size;
            private readonly bool originalHidden;
            private Mesh fitted;

            internal UltraCargoView(MeshRenderer original,UltraVisual visual,string context)
            {
                this.original=original;
                Visual=visual;
                Context=context;
                originalHidden=original.forceRenderingOff;
                filter=original.GetComponent<MeshFilter>();
                instance=Instantiate(visual.Prefab,original.transform,false);
                instance.name="Ultra "+context;
                size=visual.Prefab.GetComponent<UltraEnvelope>().Size;
                original.forceRenderingOff=true;
                Fit();
            }

            internal void Fit()
            {
                var mesh=filter.sharedMesh;
                if(mesh==null||mesh==fitted)return;
                fitted=mesh;
                var box=mesh.bounds;
                float scale=Mathf.Min(box.size.x/size.x,box.size.y/size.y,box.size.z/size.z);
                instance.transform.localPosition=new Vector3(box.center.x,box.min.y,box.center.z);
                instance.transform.localScale=Vector3.one*scale;
            }

            internal void Release()
            {
                if(original!=null)original.forceRenderingOff=originalHidden;
                if(instance==null)return;
                instance.SetActive(false);
                Destroy(instance);
            }
        }

        private sealed class UltraView
        {
            internal readonly UltraVisual Visual;
            internal WorldObjectAnimation PersonMotion;
            internal bool Operating;
            internal GameObject Supplement;
            private readonly GameObject owner,instance;
            private readonly Vector3 localAnchor,localScale;
            internal readonly bool IsRoad;
            private readonly VisualGeometry roadGeometry;
            private readonly Bounds roadEnvelope;
            private readonly MeshRenderer[] highlightedParts;
            private bool? highlight;
            private readonly List<(Renderer Renderer,bool Forced,bool Enabled)> originals=new List<(Renderer,bool,bool)>();
            private readonly LODGroup gateLevels;
            private readonly bool gateLevelsEnabled;
            private readonly HumanRig rig;
            private readonly Transform[] mechanisms,wheels;
            private readonly Renderer[] headlights;
            private readonly Transform pumpBeam,pumpCrank,pumpPitman,excTurret,excBoom,excStick,excBucket;
            private readonly Quaternion pumpBeamRest,pumpCrankRest,pumpPitmanRest,excTurretRest,excBoomRest,excStickRest,excBucketRest;
            private readonly Vector3 pumpAxis,excSlewAxis,excPitchAxis;
            private readonly MaterialPropertyBlock headlightProperties;
            private float activity,travel,phase,work,carry,elapsed,wheelAngle,pumpPhase,nightLevel=-1;
            private Vector3 previousPosition;
            private bool positioned;

            internal UltraView(GameObject owner,UltraVisual visual,Bounds envelope,Transform parent,
                UltraReplacement replacement,UltraVisual supplementVisual=null)
            {
                this.owner=owner;
                Visual=visual;
                bool span=replacement==UltraReplacement.BridgeSides||replacement==UltraReplacement.BridgeStructure;
                bool supports=replacement==UltraReplacement.BridgeAbutments;
                bool track=replacement==UltraReplacement.TrackSurface;
                bool roadLink=replacement==UltraReplacement.RoadLink;
                bool wheel=replacement==UltraReplacement.Wheel;
                IsRoad=replacement==UltraReplacement.RoadSurface;
                if(IsRoad)
                {
                    roadGeometry=owner.GetComponent<VisualGeometry>();
                    roadEnvelope=envelope;
                }
                else
                {
                    instance=span?MakeBridgeSides(visual.Prefab,envelope,parent):
                        supports?MakeBridgeSupports(visual.Prefab,envelope,parent,supplementVisual):
                        track?MakeTrack(visual.Prefab,envelope,parent):
                        roadLink?MakeRoadLink(visual.Prefab,envelope,parent):
                        wheel?MakeWheel(owner,visual.Prefab,envelope,parent,visual.VisualId.IndexOf("Rail",StringComparison.Ordinal)>=0):
                        Instantiate(visual.Prefab,parent);
                    instance.name="Ultra "+visual.VisualId;
                }
                var authored=visual.Prefab.GetComponent<UltraEnvelope>();
                Vector3 size=authored.Size;
                float factor=visual.Humanoid?envelope.size.y/size.y:
                    Mathf.Min(envelope.size.x/size.x,envelope.size.y/size.y,envelope.size.z/size.z);

                localAnchor=span||supports||track||roadLink||wheel||visual.Humanoid?Vector3.zero:new Vector3(envelope.center.x,envelope.min.y,envelope.center.z);
                localScale=span||supports||track||roadLink||wheel?Vector3.one:IsRoad?new Vector3(envelope.size.z/size.x,envelope.size.y/size.y,envelope.size.x/size.z):replacement==UltraReplacement.Footprint
                    ?new Vector3(envelope.size.x/size.x,envelope.size.y/size.y,envelope.size.z/size.z)
                    :Vector3.one*factor;
                highlightedParts=track||span||supports?instance.GetComponentsInChildren<MeshRenderer>():Array.Empty<MeshRenderer>();
                var meshes=replacement==UltraReplacement.BridgeSides||supports?Array.Empty<MeshRenderer>():owner.GetComponentsInChildren<MeshRenderer>(true);
                try
                {
                    rig=visual.Humanoid?new HumanRig(instance.GetComponentInChildren<Animator>(),instance.transform):null;
                    if(rig!=null&&!rig.IsValid())throw new InvalidOperationException("Invalid Ultra humanoid rig: "+visual.VisualId);
                    if(!IsRoad)
                    {
                        var allNodes=instance.GetComponentsInChildren<Transform>(true);
                        mechanisms=allNodes.Where(node=>node.name.StartsWith("UltraRotor",StringComparison.Ordinal)).ToArray();
                        wheels=allNodes.Where(node=>node.name.StartsWith("UltraWheel",StringComparison.Ordinal)).ToArray();
                        headlights=allNodes.Where(node=>node.name.StartsWith("UltraHeadlight",StringComparison.Ordinal))
                            .SelectMany(node=>node.GetComponentsInChildren<Renderer>(true)).Distinct().ToArray();
                        if(headlights.Length>0)headlightProperties=new MaterialPropertyBlock();
                        pumpBeam=FindPart(allNodes,"UltraPumpBeam",out pumpBeamRest);
                        pumpCrank=FindPart(allNodes,"UltraPumpCrank",out pumpCrankRest);
                        pumpPitman=FindPart(allNodes,"UltraPumpPitman",out pumpPitmanRest);
                        excTurret=FindPart(allNodes,"UltraExcavatorTurret",out excTurretRest);
                        excBoom=FindPart(allNodes,"UltraExcavatorBoom",out excBoomRest);
                        excStick=FindPart(allNodes,"UltraExcavatorStick",out excStickRest);
                        excBucket=FindPart(allNodes,"UltraExcavatorBucket",out excBucketRest);
                        pumpAxis=instance.transform.forward;
                        excSlewAxis=instance.transform.up;
                        excPitchAxis=instance.transform.right;
                        Sync(0,null);
                    }
                    else
                    {
                        mechanisms=Array.Empty<Transform>();
                        wheels=Array.Empty<Transform>();
                        headlights=Array.Empty<Renderer>();
                    }

                    bool gate=replacement==UltraReplacement.GateBooth;
                    if(gate&&owner.TryGetComponent<LODGroup>(out var levels))
                    {
                        gateLevels=levels;
                        gateLevelsEnabled=gateLevels.enabled;
                        gateLevels.enabled=true;
                    }
                    foreach(var renderer in meshes)
                    {
                        if(replacement==UltraReplacement.FreightCab&&renderer.name!="Cab and chassis"&&renderer.name!="Distant cab")continue;
                        if(replacement==UltraReplacement.VehicleBody&&renderer.name=="Cargo")continue;
                        if(replacement==UltraReplacement.MeshOnly&&renderer.gameObject!=owner)continue;
                        if(wheel&&renderer.gameObject!=owner)continue;
                        originals.Add((renderer,renderer.forceRenderingOff,renderer.enabled));
                        if(gate&&renderer.name.EndsWith("Barrier",StringComparison.Ordinal))
                        {
                            renderer.enabled=true;
                            renderer.forceRenderingOff=false;
                        }
                        else if(renderer.name=="Cargo"&&visual.Humanoid)renderer.enabled=true;
                        else renderer.forceRenderingOff=true;
                    }
                }
                catch
                {
                    Release();
                    throw;
                }
            }

            internal bool IsRenderable()
            {
                if(IsRoad)return owner!=null&&owner.activeInHierarchy;
                if(instance==null||!instance.activeInHierarchy||owner!=null&&!owner.activeInHierarchy)return false;
                if(Visual.Humanoid)
                {
                    if(rig==null||!rig.IsValid())return false;
                    var skinned=instance.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                    if(skinned.Length==0)return false;
                    foreach(var s in skinned)
                        if(s==null||!s.enabled||!s.gameObject.activeInHierarchy||s.sharedMesh==null||
                            s.rootBone==null||s.bones==null||s.bones.Length==0||s.bones.Any(b=>b==null)||
                            s.sharedMaterials==null||s.sharedMaterials.Length==0||s.sharedMaterials.Any(m=>m==null))
                            return false;
                    return true;
                }
                foreach(var r in instance.GetComponentsInChildren<Renderer>(false))
                {
                    if(r==null||!r.enabled)continue;
                    if(r.sharedMaterials==null||r.sharedMaterials.Length==0||r.sharedMaterials.Any(m=>m==null))continue;
                    if(r is SkinnedMeshRenderer s&&s.sharedMesh!=null)return true;
                    if(r is MeshRenderer&&r.TryGetComponent<MeshFilter>(out var f)&&f.sharedMesh!=null)return true;
                }
                return false;
            }

            internal void DescribeHumanoid(out bool instanceActive,out int lodCount,out int nullBones,out int rendererCount,out Vector3 boundsSize,out string rootBone)
            {
                instanceActive=instance!=null&&instance.activeInHierarchy;
                var lod=instance!=null?instance.GetComponent<LODGroup>():null;
                lodCount=lod!=null?lod.lodCount:0;
                var skinned=instance!=null?instance.GetComponentsInChildren<SkinnedMeshRenderer>(true):Array.Empty<SkinnedMeshRenderer>();
                rendererCount=skinned.Length;
                nullBones=0;
                boundsSize=Vector3.zero;
                rootBone=null;
                foreach(var s in skinned)
                {
                    if(s==null)continue;
                    if(s.rootBone!=null&&rootBone==null)rootBone=s.rootBone.name;
                    if(s.bones!=null)foreach(var b in s.bones)if(b==null)nullBones++;
                    boundsSize=Vector3.Max(boundsSize,s.bounds.size);
                }
            }

            private static Transform FindPart(Transform[] nodes,string name,out Quaternion rest)
            {
                foreach(var node in nodes)if(node.name==name){rest=node.localRotation;return node;}
                rest=Quaternion.identity;
                return null;
            }

            internal void SetWorkerProp(WorkerTask task,UltraVisual hammer,UltraVisual wrench,UltraVisual satchel)
            {
                rig?.SetProp(task,hammer,wrench,satchel);
            }

            internal void BatchRoad(InstancePart[][] levels,Camera camera,Plane[] planes)
            {
                if(owner==null||!owner.activeInHierarchy)return;
                if(planes!=null&&!GeometryUtility.TestPlanesAABB(planes,roadGeometry.WorldBox(roadEnvelope)))return;
                var source=owner.transform;
                float squared=camera==null?0:(camera.transform.position-source.position).sqrMagnitude;
                int level=squared>210*210?2:squared>85*85?1:0;
                var scale=source.lossyScale;
                var placement=Matrix4x4.TRS(source.TransformPoint(localAnchor),source.rotation*Quaternion.Euler(0,90,0),
                    Vector3.Scale(localScale,new Vector3(scale.z,scale.y,scale.x)));
                foreach(var part in levels[Math.Min(level,levels.Length-1)])
                {
                    var matrix=placement*part.Relative;
                    foreach(var batch in part.Batches)batch.Matrices.Add(matrix);
                }
            }

            private static GameObject MakeTrack(GameObject module,Bounds envelope,Transform parent)
            {
                var root=new GameObject("Ultra track modules");
                root.transform.SetParent(parent,false);
                var size=module.GetComponent<UltraEnvelope>().Size;
                int count=Mathf.Max(1,Mathf.RoundToInt(envelope.size.z/4));
                float length=envelope.size.z/count;
                for(int index=0;index<count;index++)
                {
                    var part=Instantiate(module,root.transform);
                    part.transform.localPosition=new Vector3(0,envelope.min.y,(index+.5f)*length-envelope.extents.z);
                    part.transform.localScale=new Vector3(envelope.size.x/size.x,envelope.size.y/size.y,length/size.z);
                }
                return root;
            }

            internal void SetRouteHighlight(bool active)
            {
                if(highlight==active)return;
                highlight=active;
                var properties=new MaterialPropertyBlock();
                properties.SetColor("_BaseColor",active?new Color(.44f,.93f,.86f):Color.white);
                foreach(var renderer in highlightedParts)renderer.SetPropertyBlock(properties);
                if(Supplement!=null&&Supplement.TryGetComponent<MeshRenderer>(out var deck))deck.SetPropertyBlock(properties);
            }

            private static GameObject MakeRoadLink(GameObject module,Bounds envelope,Transform parent)
            {
                var root=new GameObject("Ultra road link modules");
                root.transform.SetParent(parent,false);
                var size=module.GetComponent<UltraEnvelope>().Size;
                int count=Mathf.Max(1,Mathf.RoundToInt(envelope.size.z/4));
                float length=envelope.size.z/count;
                for(int index=0;index<count;index++)
                {
                    var part=Instantiate(module,root.transform);
                    part.transform.localPosition=new Vector3(0,0,(index+.5f)*length-envelope.extents.z);
                    part.transform.localRotation=Quaternion.Euler(0,90,0);
                    part.transform.localScale=new Vector3(length/size.x,envelope.size.y/size.y,envelope.size.x/size.z);
                }
                return root;
            }

            private static GameObject MakeWheel(GameObject owner,GameObject module,Bounds envelope,Transform parent,bool rail)
            {
                var root=new GameObject("Ultra wheel pivot");
                root.transform.SetParent(parent,false);
                var size=module.GetComponent<UltraEnvelope>().Size;
                float diameter=Mathf.Max(.2f,envelope.size.y);
                float widthScale=envelope.size.x>0?envelope.size.x/size.x:diameter/size.y;
                float radialScale=diameter/Mathf.Max(.01f,Mathf.Max(size.y,size.z));
                var part=Instantiate(module,root.transform);
                part.transform.localPosition=new Vector3(0,-diameter*.5f,0);
                part.transform.localRotation=rail&&owner.transform.localPosition.x<0?Quaternion.Euler(0,180,0):Quaternion.identity;
                part.transform.localScale=new Vector3(widthScale,radialScale,radialScale);
                return root;
            }

            private static GameObject MakeBridgeSupports(GameObject module,Bounds envelope,Transform parent,UltraVisual pier)
            {
                var root=new GameObject("Ultra bridge supports");
                root.transform.SetParent(parent,false);
                var size=module.GetComponent<UltraEnvelope>().Size;
                for(int bank=-1;bank<=1;bank+=2)
                {
                    var end=Instantiate(module,root.transform);
                    end.transform.localPosition=new Vector3(0,-1.35f,bank*(envelope.extents.z-.28f));
                    end.transform.localRotation=bank>0?Quaternion.Euler(0,180,0):Quaternion.identity;
                    end.transform.localScale=new Vector3((envelope.size.x+.3f)/size.x,1.4f/size.y,.66f/size.z);
                }
                if(pier!=null&&envelope.size.z>4.5f)
                {
                    var pierSize=pier.Prefab.GetComponent<UltraEnvelope>().Size;
                    int spans=Mathf.Max(1,Mathf.RoundToInt(envelope.size.z/4));
                    float pitch=envelope.size.z/spans;
                    var pierScale=new Vector3(Mathf.Min(1.5f,envelope.size.x*.45f)/pierSize.x,1.65f/pierSize.y,1.0f/pierSize.z);
                    for(int i=1;i<spans;i++)
                    {
                        var pillar=Instantiate(pier.Prefab,root.transform);
                        pillar.transform.localPosition=new Vector3(0,-1.55f,i*pitch-envelope.extents.z);
                        pillar.transform.localScale=pierScale;
                    }
                }
                return root;
            }

            private static GameObject MakeBridgeSides(GameObject module,Bounds envelope,Transform parent)
            {
                var root=new GameObject("Bridge side modules");
                root.transform.SetParent(parent,false);
                Vector3 model=module.GetComponent<UltraEnvelope>().Size;
                int segments=Mathf.Max(1,Mathf.RoundToInt(envelope.size.z/4));
                float pitch=envelope.size.z/segments;
                bool longX=model.x>model.z;
                var rotation=longX?Quaternion.Euler(0,90,0):Quaternion.identity;
                var size=new Vector3(longX?pitch/model.x:.14f/model.x,.92f/model.y,longX?.14f/model.z:pitch/model.z);
                for(int section=0;section<segments;section++)
                    for(int side=-1;side<=1;side+=2)
                    {
                        var item=Instantiate(module,root.transform);
                        item.transform.localPosition=new Vector3(side*(envelope.extents.x-.11f),-.57f,
                            (section+.5f)*pitch-envelope.extents.z);
                        item.transform.localRotation=rotation;
                        item.transform.localScale=size;
                    }
                return root;
            }

            internal void Sync(float delta,Camera camera)
            {
                if(owner==null||!owner.activeInHierarchy)
                {
                    instance.SetActive(false);
                    return;
                }
                if(!instance.activeSelf)instance.SetActive(true);
                var source=owner.transform;
                instance.transform.SetPositionAndRotation(source.TransformPoint(localAnchor),source.rotation);
                instance.transform.localScale=Vector3.Scale(localScale,source.lossyScale);
                if(headlights.Length>0)
                {
                    float night=Shader.GetGlobalFloat("_VLNight");
                    if(Mathf.Abs(night-nightLevel)>.05f)
                    {
                        nightLevel=night;
                        headlightProperties.SetColor("_EmissionColor",night>.25f?new Color(1.9f,1.5f,.85f)*Mathf.Clamp01((night-.25f)/.45f):Color.black);
                        foreach(var hl in headlights)if(hl!=null)
                        {
                            hl.sharedMaterial?.EnableKeyword("_EMISSION");
                            hl.SetPropertyBlock(headlightProperties);
                        }
                    }
                }
                if(rig!=null)
                {
                    var displacement=source.position-previousPosition;
                    float distance=positioned?new Vector2(displacement.x,displacement.z).magnitude:0;
                    positioned=true;
                    previousPosition=source.position;
                    if(delta>0)
                    {
                        travel=Mathf.MoveTowards(travel,distance>.0006f&&distance<3?1:0,delta*7);
                        phase=Mathf.Repeat(phase+Mathf.Min(distance*5.32f,delta*17),Mathf.PI*2);
                        elapsed=Mathf.Repeat(elapsed+delta,120);
                        work=Mathf.MoveTowards(work,Operating?1:0,delta*3);
                        carry=Mathf.MoveTowards(carry,PersonMotion?.Cargo?.Visible==true?1:0,delta*4);
                    }
                    if(camera==null||(camera.transform.position-source.position).sqrMagnitude<90*90||
                        (Time.frameCount+owner.GetInstanceID())%5==0)
                        rig.Pose(phase,travel,work,carry,elapsed);
                }
                else if(wheels.Length>0)
                {
                    var displacement=source.position-previousPosition;
                    float signedDist=positioned?Vector3.Dot(new Vector3(displacement.x,0,displacement.z),source.forward):0;
                    positioned=true;
                    previousPosition=source.position;
                    if(delta>0&&Mathf.Abs(signedDist)<3)
                    {
                        wheelAngle=Mathf.Repeat(wheelAngle+signedDist/.30f*Mathf.Rad2Deg,360);
                        foreach(var w in wheels)if(w!=null)w.localRotation=Quaternion.Euler(wheelAngle,0,0);
                    }
                }
                if(delta<=0)return;
                activity=Mathf.MoveTowards(activity,Operating?1:0,delta*2.5f);
                foreach(var rotor in mechanisms)rotor.Rotate(Vector3.forward,delta*220*activity,Space.Self);
                if(activity>.001f)
                {
                    pumpPhase=Mathf.Repeat(pumpPhase+delta*2.1f*activity,Mathf.PI*2);
                    if(pumpBeam!=null)pumpBeam.localRotation=Quaternion.AngleAxis(Mathf.Sin(pumpPhase)*14f,pumpBeam.parent.InverseTransformDirection(pumpAxis))*pumpBeamRest;
                    if(pumpCrank!=null)pumpCrank.localRotation=Quaternion.AngleAxis(-pumpPhase*Mathf.Rad2Deg,pumpCrank.parent.InverseTransformDirection(pumpAxis))*pumpCrankRest;
                    if(pumpPitman!=null)pumpPitman.localRotation=Quaternion.AngleAxis(Mathf.Cos(pumpPhase)*7f,pumpPitman.parent.InverseTransformDirection(pumpAxis))*pumpPitmanRest;
                    if(excTurret!=null||excBoom!=null)
                    {
                        float dig=pumpPhase;
                        if(excTurret!=null)excTurret.localRotation=Quaternion.AngleAxis(Mathf.Sin(dig*.5f)*16f,excTurret.parent.InverseTransformDirection(excSlewAxis))*excTurretRest;
                        if(excBoom!=null)excBoom.localRotation=Quaternion.AngleAxis((-4f+Mathf.Sin(dig)*8f),excBoom.parent.InverseTransformDirection(excPitchAxis))*excBoomRest;
                        if(excStick!=null)excStick.localRotation=Quaternion.AngleAxis((6f-Mathf.Cos(dig)*12f),excStick.parent.InverseTransformDirection(excPitchAxis))*excStickRest;
                        if(excBucket!=null)excBucket.localRotation=Quaternion.AngleAxis((-10f+Mathf.Sin(dig+.7f)*18f),excBucket.parent.InverseTransformDirection(excPitchAxis))*excBucketRest;
                    }
                }
            }

            internal void Release()
            {
                if(Supplement!=null){Supplement.SetActive(false);Destroy(Supplement);}
                foreach(var item in originals)
                    if(item.Renderer!=null){item.Renderer.forceRenderingOff=item.Forced;item.Renderer.enabled=item.Enabled;}
                if(gateLevels!=null)gateLevels.enabled=gateLevelsEnabled;
                if(instance==null)return;
                instance.SetActive(false);
                Destroy(instance);
            }
        }

        private sealed class HumanRig
        {
            private readonly Transform root,hips,rightHand,leftFoot,rightFoot,leftToes,rightToes;
            private readonly Vector3 hipsRestLocal;
            private readonly float minRestFootLocalY;
            private readonly Joint[] legs,arms;
            private readonly Quaternion[] shoulderRest=new Quaternion[2];
            private GameObject propInstance;
            private string propVisualId;
            private readonly struct Joint
            {
                internal readonly Transform Bone;
                internal readonly Quaternion Rest;
                internal Joint(Transform bone){Bone=bone;Rest=bone.localRotation;}
                internal void Move(Vector3 worldAxis,float angle)
                {
                    Bone.localRotation=Quaternion.AngleAxis(angle,Bone.parent.InverseTransformDirection(worldAxis))*Rest;
                }
            }

            internal HumanRig(Animator animator,Transform root)
            {
                this.root=root;
                Joint At(HumanBodyBones bone)=>new Joint(animator.GetBoneTransform(bone));
                legs=new[]{At(HumanBodyBones.LeftUpperLeg),At(HumanBodyBones.LeftLowerLeg),
                    At(HumanBodyBones.RightUpperLeg),At(HumanBodyBones.RightLowerLeg)};
                arms=new[]{At(HumanBodyBones.LeftUpperArm),At(HumanBodyBones.LeftLowerArm),
                    At(HumanBodyBones.RightUpperArm),At(HumanBodyBones.RightLowerArm)};
                hips=animator.GetBoneTransform(HumanBodyBones.Hips);
                rightHand=animator.GetBoneTransform(HumanBodyBones.RightHand);
                leftFoot=animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                rightFoot=animator.GetBoneTransform(HumanBodyBones.RightFoot);
                leftToes=animator.GetBoneTransform(HumanBodyBones.LeftToes);
                rightToes=animator.GetBoneTransform(HumanBodyBones.RightToes);
                hipsRestLocal=hips!=null?hips.localPosition:Vector3.zero;
                minRestFootLocalY=MinFootY();
                for(int side=0;side<2;side++)
                {
                    int joint=side*2;
                    var upper=arms[joint].Bone;
                    var direction=Vector3.ProjectOnPlane(arms[joint+1].Bone.position-upper.position,root.forward);
                    float sign=Mathf.Sign(Vector3.Dot(direction,root.right));
                    var relaxed=-root.up+root.right*sign*.19f;
                    float fold=Vector3.SignedAngle(direction,relaxed,root.forward);
                    shoulderRest[side]=Quaternion.AngleAxis(fold,upper.parent.InverseTransformDirection(root.forward))*arms[joint].Rest;
                }
                animator.enabled=false;
            }

            internal bool IsValid()=>root!=null&&hips!=null&&rightHand!=null&&
                legs.All(l=>l.Bone!=null)&&arms.All(a=>a.Bone!=null);

            private float MinFootY()
            {
                float lowest=float.MaxValue;
                foreach(var foot in new[]{leftFoot,rightFoot,leftToes,rightToes})
                    if(foot!=null)lowest=Mathf.Min(lowest,root.InverseTransformPoint(foot.position).y);
                return lowest<float.MaxValue?lowest:0;
            }

            internal void SetProp(WorkerTask task,UltraVisual hammer,UltraVisual wrench,UltraVisual satchel)
            {
                UltraVisual chosen=null;
                bool hipProp=false;
                if(task==WorkerTask.Build)chosen=hammer;
                else if(task==WorkerTask.Produce||task==WorkerTask.Service)chosen=wrench;
                else if(task==WorkerTask.Deliver||task==WorkerTask.Pickup||task==WorkerTask.Settle||task==WorkerTask.ToDeparture){chosen=satchel;hipProp=true;}
                string wanted=chosen?.VisualId;
                if(wanted==propVisualId)return;
                propVisualId=wanted;
                if(propInstance!=null){propInstance.SetActive(false);Destroy(propInstance);propInstance=null;}
                Transform bone=hipProp?hips:rightHand;
                if(chosen==null||bone==null)return;
                propInstance=Instantiate(chosen.Prefab,bone,false);
                propInstance.name="Ultra "+chosen.VisualId;
                var env=propInstance.GetComponent<UltraEnvelope>().Size;
                float targetLen=hipProp?.18f:.22f;
                float boneScale=Mathf.Max(.0001f,bone.lossyScale.y);
                float unit=targetLen/Mathf.Max(.01f,Mathf.Max(env.x,Mathf.Max(env.y,env.z)))/boneScale;
                propInstance.transform.localScale=Vector3.one*unit;
                propInstance.transform.localPosition=hipProp?new Vector3(-.12f,-.02f,0)/boneScale:new Vector3(0,.03f,.02f)/boneScale;
                propInstance.transform.localRotation=hipProp?Quaternion.Euler(0,90,0):Quaternion.Euler(85,0,0);
            }

            internal void Pose(float phase,float travel,float work,float carry,float elapsed)
            {
                float swing=Mathf.Sin(phase);
                for(int side=0;side<2;side++)
                {
                    int joint=side*2;
                    float step=(side==0?swing:-swing)*travel;
                    legs[joint].Move(root.right,step*19);
                    legs[joint+1].Move(root.right,Mathf.Max(0,-step)*28);
                    var arm=arms[joint];
                    var parent=arm.Bone.parent;
                    float lift=Mathf.Lerp(-step*17,-24,carry);
                    lift=Mathf.Lerp(lift,-25+Mathf.Sin(elapsed*6.5f+side*.45f)*18,work*(1-carry));
                    arm.Bone.localRotation=Quaternion.AngleAxis(lift,parent.InverseTransformDirection(root.right))*shoulderRest[side];
                    arms[joint+1].Move(root.right,Mathf.Lerp(Mathf.Lerp(-10,-31,work),-65,carry));
                }
                if(hips!=null)
                {
                    hips.localPosition=hipsRestLocal;
                    float footDelta=minRestFootLocalY-MinFootY();
                    if(footDelta>.002f)
                        hips.localPosition=hipsRestLocal+hips.parent.InverseTransformDirection(root.up)*Mathf.Min(.15f,footDelta);
                }
                if(propInstance!=null&&propInstance.transform.parent==rightHand)
                    propInstance.SetActive(carry<.25f);
            }
        }
    }
}
