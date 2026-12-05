using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using VectorLogistics.Core;
using Motion = VectorLogistics.Core.Motion;
namespace VectorLogistics.Runtime
{
    public sealed class EntityIdentity : MonoBehaviour {public long Id;}
    public sealed partial class WorldView : MonoBehaviour
    {
        private M0Content content;
        private PresentationTraffic traffic;public bool ManualPresentation;public int SimulationSpeed=1;
        private readonly List<Bounds> nearbyScenerySolids=new List<Bounds>();
        private PresentationTraffic.Box[] nearbySceneryLocal;private Matrix4x4 nearbySceneryFrame;private long nextSolidTick;
        public IReadOnlyList<Bounds> ScenerySolids=>nearbyScenerySolids;
        public PresentationTraffic Traffic=>traffic;
        private GameState state;private GameConfig presentationConfig;private long lastPresentedTick=-1;
        private readonly Dictionary<long,GameObject> entities=new Dictionary<long,GameObject>();
        private readonly Dictionary<long,WorldObjectAnimation> animations=new Dictionary<long,WorldObjectAnimation>();
        public bool ReducedMotion;
        public IReadOnlyDictionary<long,WorldObjectAnimation> Animations=>animations;
        private readonly Dictionary<long,string> models=new Dictionary<long,string>();
        private readonly Dictionary<long,Vector3> positions=new Dictionary<long,Vector3>();
        private readonly Dictionary<long,Vector3> stockPropPositions=new Dictionary<long,Vector3>();
        private string stockPropGeometry;
        private readonly Dictionary<long,List<Lot>> viewLots=new Dictionary<long,List<Lot>>();
        private readonly Stack<List<Lot>> recycledLotLists=new Stack<List<Lot>>();
        private IEnumerable<Lot> ViewLots(long inventory)=>state.Town==null?state.Lots.Where(l=>l.InventoryId==inventory):
            viewLots.TryGetValue(inventory,out var lots)?(IEnumerable<Lot>)lots:Enumerable.Empty<Lot>();
        private long StockMarkerId(long building,Resource resource)=>-(building*state.Resources.Length+(int)resource);
        public readonly Dictionary<string,double> PresentationTimings=new Dictionary<string,double>();
        private static long ViewStamp()=>System.Diagnostics.Stopwatch.GetTimestamp();
        private long ViewMeasure(string name,long start)
        {
            long now=ViewStamp();if(state.Town!=null){PresentationTimings.TryGetValue(name,out double prior);PresentationTimings[name]=prior+(now-start)*1000.0/System.Diagnostics.Stopwatch.Frequency;}return now;
        }
        private sealed class VehiclePose {public long ParkedAt;public int Bay=-1;public bool Staged,Road;public Vector3 Direction=Vector3.forward;}
        private readonly Dictionary<long,VehiclePose> vehiclePoses=new Dictionary<long,VehiclePose>();
        private readonly List<Mesh> meshes=new List<Mesh>();
        private readonly List<Material> createdMaterials=new List<Material>();
        private Material terrainMaterial,waterMaterial;
        private float[] townCornerHeights;
        private float waterTime;
        private static readonly int WaterTimeId=Shader.PropertyToID("_VLWaterTime");
        private readonly Dictionary<int,List<Matrix4x4>> scenery=new Dictionary<int,List<Matrix4x4>>();
        private sealed class SceneryTile
        {
            public Bounds Bounds;
            public readonly Dictionary<int,List<Matrix4x4>> Models=new Dictionary<int,List<Matrix4x4>>();
        }
        private readonly Dictionary<CellPos,SceneryTile> sceneryTiles=new Dictionary<CellPos,SceneryTile>();
        private readonly Dictionary<CellPos,SceneryTile> exteriorSceneryTiles=new Dictionary<CellPos,SceneryTile>();

        private IEnumerable<KeyValuePair<int,List<Matrix4x4>>> SceneryGroups(Func<Bounds,bool> visible)
        {
            if(state.Industry==null)
            {
                foreach(var group in scenery)yield return group;
                yield break;
            }
            foreach(var tile in sceneryTiles.Values)
                if(visible(tile.Bounds))foreach(var group in tile.Models)yield return group;
        }
        private sealed class SceneryBucket{public readonly Matrix4x4[] Matrices=new Matrix4x4[1023];public int Count;}
        private readonly Dictionary<int,SceneryBucket> visibleScenery=new Dictionary<int,SceneryBucket>();
        private readonly Dictionary<long,Reason> statusReasons=new Dictionary<long,Reason>();private readonly Dictionary<long,long> statusTicks=new Dictionary<long,long>();private int statusCursor;private readonly Matrix4x4[] drawBuffer=new Matrix4x4[1023];
        private readonly Dictionary<long,SpriteRenderer> statuses=new Dictionary<long,SpriteRenderer>();
        private readonly Dictionary<long,Transform> constructionBars=new Dictionary<long,Transform>();private static Sprite barSprite;
        private Camera viewCamera;private float nextScenery;public bool LowProfile,Paused;
        private readonly HashSet<CellPos> menuPlots=new HashSet<CellPos>();
        private readonly HashSet<CellPos> occupiedScenery=new HashSet<CellPos>();
        private readonly List<long> seen=new List<long>();
        private GameObject preview,routePreview;private LineRenderer roadPreview;private Material routeMaterial;
        private sealed class Batch{public Mesh Mesh;public Material Material;public int Submesh;public readonly List<Matrix4x4> Matrices=new List<Matrix4x4>();}
        private readonly Dictionary<(int,int,int),Batch> batches=new Dictionary<(int,int,int),Batch>();
        private HighDetail highDetail;
        private bool highProfile,qualityInitialized;
        private const float HighDistanceSquared=55*55;
        private readonly Dictionary<GameObject,MeshFilter[]> directHighFilters=new Dictionary<GameObject,MeshFilter[]>();
        private readonly List<GameObject> menuScenery=new List<GameObject>();
        private sealed class MenuDioramaEntry { internal GameObject Prop; internal string VisualId; internal int Kind; internal CellPos Plot; }
        private readonly List<MenuDioramaEntry> menuDiorama=new List<MenuDioramaEntry>();
        private readonly List<(GameObject Owner,string VisualId,Bounds Envelope)> menuHarborModels=new();
        private readonly Dictionary<int,MeshRenderer[]> rendererCache=new Dictionary<int,MeshRenderer[]>();
        private sealed class InstancePart
        {
            public Transform Node;public MeshFilter Filter;public Mesh Mesh;public Material Material;public Batch[] Batches;public bool Cargo,Animated;public int Level;public Matrix4x4 Relative;
        }
        private sealed class InstanceRig {public InstancePart[] Parts;public VisualGeometry Geometry;public bool Frozen,Static,HasLods,HasLevel2;}
        private readonly Plane[] townRenderPlanes=new Plane[6];private bool townRenderCulling;
        private readonly Dictionary<int,InstanceRig> townInstanceRigs=new Dictionary<int,InstanceRig>();
        private sealed class StaticShape {public Matrix4x4 Matrix,Frame;public Bounds[] Bounds;public PresentationTraffic.Box[] Local;}
        private readonly Dictionary<(int,Bounds[]),StaticShape> townStaticShapes=new Dictionary<(int,Bounds[]),StaticShape>();
        private readonly Dictionary<long,Bounds> townPlots=new Dictionary<long,Bounds>();private string townPlotSignature;
        private List<Bounds> townPropReservations;
        private static bool UseWorldInstancing => SystemInfo.graphicsDeviceType != GraphicsDeviceType.OpenGLES3;

        private void DrawWorldBatch(Mesh mesh,int submesh,Material material,Matrix4x4[] matrices,int count)
        {
            if(UseWorldInstancing)
            {
                Graphics.DrawMeshInstanced(mesh,submesh,material,matrices,count,null,ShadowCastingMode.Off,true,gameObject.layer);
                return;
            }
            // Some GLES drivers cannot link the instanced variants within their vertex uniform limit.
            if(material.enableInstancing)material.enableInstancing=false;
            for(int index=0;index<count;index++)
                Graphics.DrawMesh(mesh,matrices[index],material,gameObject.layer,null,submesh,null,ShadowCastingMode.Off,true);
        }

        private void CachePartBatches(InstancePart part,Mesh mesh)
        {
            part.Mesh=mesh;if(mesh==null){part.Batches=Array.Empty<Batch>();return;}
            var list=new List<Batch>();
            for(int sub=0;sub<mesh.subMeshCount;sub++)
            {
                if(mesh.GetIndexCount(sub)==0)continue;var key=(mesh.GetInstanceID(),part.Material.GetInstanceID(),sub);
                if(!batches.TryGetValue(key,out var batch)){batch=new Batch{Mesh=mesh,Material=part.Material,Submesh=sub};batches.Add(key,batch);}list.Add(batch);
            }
            part.Batches=list.ToArray();
        }
        private void InstanceTown(GameObject obj,bool coarse)
        {
            int instance=obj.GetInstanceID();
            if(!townInstanceRigs.TryGetValue(instance,out var rig))
            {
                var parts=new List<InstancePart>();var lod=obj.GetComponent<LODGroup>();if(lod!=null)lod.enabled=false;
                foreach(var renderer in obj.GetComponentsInChildren<MeshRenderer>(true))
                {
                    renderer.enabled=false;var filter=renderer.GetComponent<MeshFilter>();if(filter==null)continue;
                    var part=new InstancePart{Node=renderer.transform,Filter=filter,Material=renderer.sharedMaterial,Level=renderer.name.StartsWith("LOD")&&renderer.name.Length>3&&char.IsDigit(renderer.name[3])?renderer.name[3]-'0':0,Cargo=renderer.name=="Cargo",Animated=renderer.name.EndsWith("Fan")||renderer.name.EndsWith("Pulley")};
                    part.Material.enableInstancing=UseWorldInstancing;
                    CachePartBatches(part,filter.sharedMesh);parts.Add(part);
                }
                var geometry=obj.GetComponent<VisualGeometry>();rig=new InstanceRig{Parts=parts.ToArray(),Geometry=geometry,Static=!geometry.ModelName.StartsWith("Worker"),HasLods=parts.Any(p=>p.Level>0),HasLevel2=parts.Any(p=>p.Level==2)};townInstanceRigs.Add(instance,rig);
            }
            bool frozen=coarse||rig.Static;var root=obj.transform.localToWorldMatrix;
            if(frozen&&!rig.Frozen){var inverse=root.inverse;foreach(var part in rig.Parts)part.Relative=inverse*part.Node.localToWorldMatrix;}rig.Frozen=frozen;
            if(townRenderCulling&&!GeometryUtility.TestPlanesAABB(townRenderPlanes,rig.Geometry.WorldBox(rig.Geometry.Body)))return;
            int level=LowProfile||coarse?1:0;
            if(!LowProfile&&!coarse&&rig.Static&&viewCamera!=null){float squared=(obj.transform.position-viewCamera.transform.position).sqrMagnitude;if(rig.HasLevel2&&squared>210*210)level=2;else if(squared>85*85)level=1;}
            bool closeHigh=highProfile&&level==0&&viewCamera!=null&&
                (obj.transform.position-viewCamera.transform.position).sqrMagnitude<HighDistanceSquared;
            foreach(var part in rig.Parts)
            {
                if(rig.HasLods&&part.Level!=level&&!part.Cargo)continue;
                if(part.Cargo&&!part.Node.gameObject.activeInHierarchy)continue;
                if(part.Level==0||part.Cargo)
                {
                    var mesh=part.Filter.sharedMesh;
                    if(closeHigh)mesh=highDetail.Select(mesh);
                    if(mesh!=part.Mesh)CachePartBatches(part,mesh);
                }
                var matrix=frozen&&!part.Cargo&&!part.Animated?root*part.Relative:part.Node.localToWorldMatrix;
                foreach(var batch in part.Batches)batch.Matrices.Add(matrix);
            }
        }
        private readonly Dictionary<int,Batch> sceneryDraws=new Dictionary<int,Batch>();
        private void ForgetInstance(GameObject obj)
        {
            int instance=obj.GetInstanceID();rendererCache.Remove(instance);townInstanceRigs.Remove(instance);
            if(directHighFilters.TryGetValue(obj,out var filters))
            {
                ForgetDirectMeshes(filters);
                directHighFilters.Remove(obj);
            }
            foreach(var key in townStaticShapes.Keys.Where(k=>k.Item1==instance).ToArray())townStaticShapes.Remove(key);
        }
        private void Instance(GameObject obj,bool coarse=false)
        {
            if(state.Town!=null){InstanceTown(obj,coarse);return;}
            int instance=obj.GetInstanceID();if(!rendererCache.TryGetValue(instance,out var renderers)){renderers=obj.GetComponentsInChildren<MeshRenderer>(true);rendererCache[instance]=renderers;}
            foreach(var renderer in renderers)
            {
                renderer.enabled=false;if(!renderer.gameObject.activeInHierarchy)continue;
                if(renderer.name.StartsWith("LOD")){if(!(LowProfile||coarse)||!renderer.name.StartsWith("LOD1_"))continue;}
                else if((LowProfile||coarse)&&renderer.name!="Cargo")continue;
                var filter=renderer.GetComponent<MeshFilter>();if(filter==null)continue;
                var mesh=filter.sharedMesh;
                if(highProfile&&!LowProfile&&!coarse&&viewCamera!=null&&
                    (obj.transform.position-viewCamera.transform.position).sqrMagnitude<HighDistanceSquared)
                    mesh=highDetail.Select(mesh);
                for(int sub=0;sub<mesh.subMeshCount;sub++)
                {
                    if(mesh.GetIndexCount(sub)==0)continue;var mat=renderer.sharedMaterial;var key=(mesh.GetInstanceID(),mat.GetInstanceID(),sub);
                    if(!batches.TryGetValue(key,out var batch)){batch=new Batch{Mesh=mesh,Material=mat,Submesh=sub};batches.Add(key,batch);}batch.Matrices.Add(renderer.transform.localToWorldMatrix);
                }
            }
        }
        private void Cargo(long id,long inventory,bool snap)
        {
            if(!animations.TryGetValue(id,out var rig)||rig.Cargo==null)return;
            Lot first=null;foreach(var lot in ViewLots(inventory))if(first==null||lot.Id<first.Id)first=lot;
            long quantity=0;if(first!=null)foreach(var lot in ViewLots(inventory))if(lot.Resource==first.Resource)quantity+=lot.Quantity;
            int model=first==null?10:first.Resource==Resource.IronOre?15:first.Resource==Resource.Coal?16:first.Resource==Resource.Steel?17:18;
            rig.Cargo.SetTarget(first==null?null:content.Models[model].GetComponent<MeshFilter>().sharedMesh,quantity,snap,first?.Resource);
        }
        private Material previewMaterial;
        public BuildingPreviewView BuildingPreview {get;private set;}
        public WorldBoundaryView Boundary {get;private set;}
        public void Initialize(M0Content data,GameState snapshot,GameConfig config=null)
        {
            content=data;state=snapshot;transform.SetPositionAndRotation(WorldFrame.Offset(state.Seed,state.WorldSize),WorldFrame.Rotation(state.Seed));presentationConfig=config??PresetCatalog.Get(snapshot.PresetId);viewCamera=Camera.main;traffic=new PresentationTraffic(transform,GroundHeight,Walkable,p=>Walkable(p) && !renderedBridges.Any(b=>b.Mode==TransportMode.Rail && FreightSurface.Interior(b,new CellPos(Mathf.RoundToInt(p.x/4),Mathf.RoundToInt(p.y/4)))),WalkHint,state.Freight==null?null:(Func<Vector2,Vector2,Vector2>)WalkHeightRange,state.WorldSize){ContinuousActorReservations=state.Town!=null};
            terrainMaterial=new Material(content.TerrainMaterial);
            createdMaterials.Add(terrainMaterial);
            waterMaterial=new Material(content.Palette[6]);
            createdMaterials.Add(waterMaterial);
            if(state.Freight!=null)
            {
                int side=state.WorldSize+1;
                townCornerHeights=new float[side*side];
                for(int y=0;y<side;y++)for(int x=0;x<side;x++)townCornerHeights[y*side+x]=CornerHeightRaw(x,y);
            }
            CreateTerrain();CreateForest();
            if(state.Industry!=null)CreateSectorOverlay();
            preview=GameObject.CreatePrimitive(PrimitiveType.Cube);preview.name="Placement preview";preview.transform.SetParent(transform,false);Destroy(preview.GetComponent<Collider>());
            previewMaterial=new Material(content.BoundaryMaterial);previewMaterial.color=new Color(0.96f,0.7f,0.25f);createdMaterials.Add(previewMaterial);preview.GetComponent<Renderer>().sharedMaterial=previewMaterial;preview.SetActive(false);
            roadPreview=new GameObject("Road polyline preview",typeof(LineRenderer)).GetComponent<LineRenderer>();roadPreview.transform.SetParent(transform,false);roadPreview.sharedMaterial=previewMaterial;roadPreview.widthMultiplier=3.4f;roadPreview.generateLightingData=true;roadPreview.shadowCastingMode=ShadowCastingMode.Off;roadPreview.enabled=false;
            routeMaterial=new Material(content.BoundaryMaterial);routeMaterial.color=new Color32(66,191,193,255);createdMaterials.Add(routeMaterial);
            BuildingPreview=new GameObject("Building placement preview").AddComponent<BuildingPreviewView>();BuildingPreview.transform.SetParent(transform,false);BuildingPreview.Initialize(data,this,presentationConfig);
            Boundary=new GameObject("World boundary").AddComponent<WorldBoundaryView>();Boundary.transform.SetParent(transform,false);
            Boundary.Initialize(this,data.PerimeterMaterial,presentationConfig,snapshot.Buildings.FirstOrDefault(b=>b.Kind==BuildingKind.Gate)?.Access);
            Present(snapshot,true);
        }
        public void AddMenuDiorama()
        {
            // Presentation-only preview; never added to the simulation or persistence.
            int[] kinds={1,2,4,3,5,6};
            CellPos[] plots={new CellPos(9,21),new CellPos(14,21),new CellPos(18,17),new CellPos(25,18),new CellPos(12,16),new CellPos(11,24)};
            string[] ultraIds={"building.Warehouse.Default.Ready","building.Bunkhouse.Default.Ready","building.Steelworks.Default.Ready","building.Mine.Default.Ready","vehicle.Truck.Body.Visible","vehicle.Machine.Body.Visible"};
            for(int i=0;i<kinds.Length;i++)
            {
                var prop=Instantiate(content.Models[kinds[i]],transform);
                prop.name="Menu scenery";
                menuScenery.Add(prop);
                menuDiorama.Add(new MenuDioramaEntry{Prop=prop,VisualId=ultraIds[i],Kind=kinds[i],Plot=plots[i]});
                var lod=prop.GetComponent<LODGroup>();
                if(lod!=null)lod.ForceLOD(0);
                prop.transform.position=Position(plots[i]);
                prop.transform.rotation=transform.rotation;
                for(int dy=-1;dy<=3;dy++)for(int dx=-1;dx<=3;dx++)menuPlots.Add(new CellPos(plots[i].X+dx,plots[i].Y+dy));
                foreach(var collider in prop.GetComponentsInChildren<Collider>())Destroy(collider);
            }
            if(ultraCatalog!=null)RefreshUltraViews();
        }

        internal bool AddMenuHarbor(out Vector3 focus, out float yaw)
        {
            int edge=state.WorldSize,width=0,best=0,end=0,side=0;
            for(int bank=0;bank<4;bank++)
            {
                width=0;
                for(int i=1;i<edge;i++)
                {
                    float height=bank switch{0=>CornerHeight(i,0),1=>CornerHeight(edge,i),
                        2=>CornerHeight(edge-i,edge),_=>CornerHeight(0,edge-i)};
                    width=height<WaterLandscape.Level-.12f?width+1:0;
                    if(width>best){best=width;end=i;side=bank;}
                }
            }
            focus=InitialFocus;
            yaw=InitialYaw-35;
            if(best<2)return false;
            float along=(end-(best-1)*.5f)*4-2;
            var origin=side switch{0=>new Vector3(along,0,0),1=>new Vector3(edge*4-4,0,along),
                2=>new Vector3(edge*4-4-along,0,edge*4-4),_=>new Vector3(0,0,edge*4-4-along)};
            float angle=-90f*side;
            var heading=Quaternion.Euler(0,angle,0);
            EnsureFreightArt();
            float shore=best*2+2;
            var harbor=freightArt.Attach(transform,"Menu harbor",freightArt.Mesh("Harbor quay and cargo",part=>
            {
                var concrete=FreightArt.Finish.Concrete;
                var steel=FreightArt.Finish.Steel;
                part.Box(concrete,shore+6,1.4f,1,16,2.4f,57);
                part.Box(steel,shore-2,2.65f,1,1,.28f,57);
                foreach(float z in new[]{-16f,-6f,4f,14f})
                {
                    part.Box(FreightArt.Finish.Rubber,shore-2,.98f,z,1.1f,1.25f,1.7f);
                    part.Box(steel,shore-1.6f,2.9f,z,.55f,.5f,.55f);
                }
                for(int i=0;i<6;i++)
                {
                    float x=shore+4+i%2*4,z=-17+i/2*7;
                    var paint=i%3==0?FreightArt.Finish.Enamel:i%3==1?FreightArt.Finish.Rust:FreightArt.Finish.Paint;
                    part.Box(paint,x,3.8f,z,2.8f,2.3f,6.3f);
                    if(i%2==0)part.Box(FreightArt.Finish.Zinc,x,5.9f,z,2.6f,1.8f,6.3f);
                }
            }));
            harbor.transform.localPosition=origin;
            harbor.transform.localRotation=heading;

            // The Ultra crane's feet are offset from the center of its cantilever.
            AddHarborModel(harbor.transform,"Harbor crane",UltraCatalog.HarborCrane,part=>
            {
                var yellow=FreightArt.Finish.Safety;
                foreach(float z in new[]{2f,11f})
                {
                    part.Box(yellow,shore+1.5f,9.1f,z,1.35f,13,1.15f);
                    part.Box(yellow,shore+9,9.1f,z,1.35f,13,1.15f);
                    part.Box(yellow,shore-3.5f,15.7f,z,27,1.1f,1.1f);
                    part.Beam(yellow,new Vector3(shore+2,15.8f,z),new Vector3(shore-15,18.3f,z),.7f,.7f);
                }
                part.Box(yellow,shore-16.5f,15.7f,6.5f,1.1f,1.1f,10f);
                part.Box(FreightArt.Finish.Glass,shore+.7f,13.3f,11,2.6f,2.45f,2.4f);
                part.Box(FreightArt.Finish.Slate,shore-8,11.3f,6.5f,.15f,8.5f,.15f);
                part.Box(yellow,shore-8,7.1f,6.5f,2.25f,.55f,1.15f);
            },ultraOffsetX:10f);
            AddHarborModel(harbor.transform,"Harbor freighter",UltraCatalog.HarborVessel,part=>
            {
                part.Box(FreightArt.Finish.Rust,0,1.05f,-12,6.6f,1.35f,21);
                part.Box(FreightArt.Finish.Slate,0,1.92f,-12,6.65f,1.25f,21);
                part.Box(FreightArt.Finish.Slate,0,1.76f,-.5f,4.4f,.95f,3.4f);
                part.Box(FreightArt.Finish.Ivory,0,3.7f,-19,4.75f,2.8f,4.5f);
                part.Box(FreightArt.Finish.Glass,0,4.4f,-16.71f,4.45f,.72f,.08f);
                part.Box(FreightArt.Finish.Zinc,0,6.2f,-20,.2f,2.4f,.2f);
                part.Box(FreightArt.Finish.Enamel,0,3.3f,-9,4.8f,1.8f,9.4f);
            });
            if(ultraCatalog!=null)RefreshUltraViews();
            focus=LocalPoint(origin+heading*new Vector3(-23,2,8));
            yaw=InitialYaw+angle-39;
            return true;
        }

        private void AddHarborModel(Transform harbor,string name,string visualId,Action<FreightArt.Form> build,float ultraOffsetX=0f)
        {
            var mesh=freightArt.Mesh(name,build);
            var owner=freightArt.Attach(harbor,name,mesh).gameObject;
            var envelope=mesh.bounds;
            envelope.center+=Vector3.right*ultraOffsetX;
            menuHarborModels.Add((owner,visualId,envelope));
        }
        // No additional interactive entities are created by the menu presentation.
        public void SetLow(bool low)=>SetQuality(low,false);
        public void SetQuality(bool low,bool high)
        {
            if(qualityInitialized&&LowProfile==low&&highProfile==high)return;
            qualityInitialized=true;
            if(high && highDetail==null)highDetail=new HighDetail();
            if(!high&&highProfile)RestoreDirectMeshes();
            highProfile=high;
            nextDirectHighUpdate=0;
            bool changedLow=LowProfile!=low;
            LowProfile=low;
            if(terrainMaterial!=null)CoreUtils.SetKeyword(terrainMaterial,"_GROUND_RELIEF",!low);
            if(waterMaterial!=null)CoreUtils.SetKeyword(waterMaterial,"_WATER_DETAIL",!low);
            Boundary?.SetLow(low);
            if(changedLow)SetFreightQuality(low);
            foreach(var obj in entities.Values){var lod=obj.GetComponent<LODGroup>();if(lod!=null&&lod.enabled)lod.ForceLOD(low?1:-1);}
            nextScenery=0;
        }
        public CellPos CellAt(Vector3 world){var p=transform.InverseTransformPoint(world);return new CellPos(Mathf.RoundToInt(p.x/4),Mathf.RoundToInt(p.z/4));}
        public bool InBounds(CellPos point)=>state.InBounds(point);
        public Vector3 LocalPoint(Vector3 p)=>transform.TransformPoint(p);
        private Vector3 Offset(Vector3 p)=>transform.TransformVector(p);
        public float GroundHeight(Vector3 world)
        {
            var p=transform.InverseTransformPoint(world);
            foreach(var bridge in renderedBridges)
            {
                var bankA=new Vector2(bridge.A.X*4,bridge.A.Y*4);var bankB=new Vector2(bridge.B.X*4,bridge.B.Y*4);
                var point=new Vector2(p.x,p.z);var axis=bankB-bankA;
                float t=Vector2.Dot(point-bankA,axis)/axis.sqrMagnitude;
                if(t<0 || t>1 || Vector2.Distance(point,bankA+axis*t)>(bridge.Mode==TransportMode.Rail?1.05f:2.4f))continue;
                return Mathf.Lerp(state.Cells[state.Index(bridge.A)].HeightDm,state.Cells[state.Index(bridge.B)].HeightDm,t)*.1f+.13f;
            }
            float x=(p.x+2)/4,z=(p.z+2)/4;int ix=Mathf.FloorToInt(x),iz=Mathf.FloorToInt(z);float dx=x-ix,dz=z-iz;
            float a=CornerHeight(ix,iz),b=CornerHeight(ix+1,iz),c=CornerHeight(ix,iz+1),d=CornerHeight(ix+1,iz+1);
            // Exactly the two triangles built by CreateTerrain, including saddle-shaped cells.
            return dz>=dx?a*(1-dz)+c*(dz-dx)+d*dx:a*(1-dx)+d*dz+b*(dx-dz);
        }
        private Vector2 WalkHeightRange(Vector2 minimum,Vector2 maximum)
        {
            float low=float.PositiveInfinity,high=float.NegativeInfinity;
            // GroundHeight is linear inside each of these terrain triangles.
            // Its extrema therefore occur at their vertices, also at the edge
            // cells that contain the requested rectangle's boundary.
            int x0=Mathf.FloorToInt((minimum.x+2)/4),x1=Mathf.CeilToInt((maximum.x+2)/4);
            int z0=Mathf.FloorToInt((minimum.y+2)/4),z1=Mathf.CeilToInt((maximum.y+2)/4);
            for(int z=z0;z<=z1;z++)for(int x=x0;x<=x1;x++)
            {float height=CornerHeight(x,z);low=Mathf.Min(low,height);high=Mathf.Max(high,height);}
            foreach(var bridge in renderedBridges)
            {
                var a=new Vector2(bridge.A.X*4,bridge.A.Y*4);var b=new Vector2(bridge.B.X*4,bridge.B.Y*4);
                float width=bridge.Mode==TransportMode.Rail?1.05f:2.4f;
                var lower=Vector2.Min(a,b)-Vector2.one*width;var upper=Vector2.Max(a,b)+Vector2.one*width;
                if(upper.x<minimum.x||lower.x>maximum.x||upper.y<minimum.y||lower.y>maximum.y)continue;
                float first=state.Cells[state.Index(bridge.A)].HeightDm*.1f+.13f,last=state.Cells[state.Index(bridge.B)].HeightDm*.1f+.13f;
                low=Mathf.Min(low,Mathf.Min(first,last));high=Mathf.Max(high,Mathf.Max(first,last));
            }
            return new Vector2(low,high);
        }
        public Vector3 InitialFocus=>LocalPoint(new Vector3(48,2,72));
        internal bool TryAudioPose(long id,out Vector3 position,out float phase,out float cargo,out float tip)
        {
            if(freightObjects.TryGetValue(id,out var model)&&model.Root!=null)
            {
                position=model.Root.transform.position;
                phase=0;
                cargo=model.LastRoadCargo;
                tip=model.Bed==null?0:Quaternion.Angle(Quaternion.identity,model.Bed.localRotation);
                return true;
            }
            if(entities.TryGetValue(id,out var entity)&&entity!=null&&entity.activeInHierarchy)
            {
                position=entity.transform.position;
                animations.TryGetValue(id,out var animation);
                phase=animation?.TravelPhase??0;
                cargo=animation?.Cargo?.Fill??0;
                tip=0;
                return true;
            }
            position=default;phase=cargo=tip=0;
            return false;
        }
        public float InitialYaw=>WorldGenerator.QuarterTurns(state.Seed)*90;
        public Vector3 Position(CellPos p) {return LocalPoint(new Vector3(p.X*4,renderedDeck.TryGetValue(p,out int deckHeight)?deckHeight*.1f:state.InBounds(p)?state.Cells[state.Index(p)].HeightDm*0.1f:0,p.Y*4));}
        private Vector3 MotionPosition(Motion motion,bool road)
        {
            Vector3 p=Position(motion.Cell);if(motion.Path.Count==0)return p;
            Vector3 next=Position(motion.Path[0]);float length=road?4000:4000+Mathf.Abs(next.y-p.y)*1000;
            p=Vector3.Lerp(p,next,(float)motion.Progress/length);
            if(road){Vector3 direction=(next-Position(motion.Cell)).normalized;p+=new Vector3(direction.z,0,-direction.x).normalized*1.1f;}return p;
        }
        private GameObject View(long id,int model,Vector3 p,Quaternion rotation,string variant="",bool snap=false)
        {
            seen.Add(id);string key=model+variant;
            if(!entities.TryGetValue(id,out var obj)||models[id]!=key)
            {
                if(obj!=null){ForgetInstance(obj);obj.SetActive(false);Destroy(obj);}obj=Instantiate(content.Models[model],transform);obj.name="Entity "+id;obj.AddComponent<EntityIdentity>().Id=id;
                entities[id]=obj;models[id]=key;var lod=obj.GetComponent<LODGroup>();if(lod!=null){lod.ForceLOD(LowProfile?1:-1);if(model==7||model==35||model==9)lod.enabled=false;}snap=true;
                animations[id]=new WorldObjectAnimation(obj,content.Models[model].name,id,content.ActivityMaterial,model==5?(Func<Vector3,float>)GroundHeight:null);
            }
            positions[id]=p;if(snap){obj.transform.position=p;animations[id].ResetPosition();}obj.transform.rotation=rotation;return obj;
        }
        public void Present(GameState snapshot,bool snap=false)
        {
            if(!snap&&!ReferenceEquals(state,snapshot))WalkerPathfinder.ReuseTownSnapshotPaths(state,snapshot,presentationConfig);
            state=snapshot;if(!snap&&lastPresentedTick==state.Tick)return;lastPresentedTick=state.Tick;seen.Clear();PrepareTownPassengers(snap);
            IndexViewLots();
            PrepareWorkerShelters(snap);
            if(state.ExpeditionState!=4 && state.Tick>=50)
            {
                float x=state.ExpeditionProgress/1000f;float y=2;
                View(state.StarterReservedIds[16],5,LocalPoint(new Vector3(x,y,63.15f)),transform.rotation*Quaternion.Euler(0,90,0),"expedition",snap).transform.localScale=Vector3.one;
                View(state.StarterReservedIds[18],6,LocalPoint(new Vector3(x-5.3f,y,62.8f)),transform.rotation*Quaternion.Euler(0,90,0),"expedition",snap);
            }
            if(state.Industry==null)PresentDeposit(state.DepositId,state.DepositAnchor,Resource.IronOre,snap);
            else foreach(var deposit in state.Industry.Deposits.Where(d=>d.Revealed))
                PresentDeposit(deposit.Id,new CellPos(deposit.Origin.X+1,deposit.Origin.Y+1),deposit.Resource,snap);
            foreach(var b in state.Buildings.Where(x=>x.Stage!=Stage.Cancelled && x.Kind<BuildingKind.FreightStation))
            {
                int model=b.Kind==BuildingKind.Gate?14:b.Kind==BuildingKind.RecoveryCache?10:b.Kind==BuildingKind.Road?9:b.Stage==Stage.Site?12:b.Stage==Stage.Frame?13:(int)b.Kind;
                bool specific=b.Stage<Stage.Ready&&(int)b.Kind>=1&&(int)b.Kind<=4;
                if(specific)model=36+((int)b.Kind-1)*2+(b.Stage==Stage.Frame?1:0);
                var obj=View(b.Id,model,Position(b.Origin),transform.rotation*Quaternion.Euler(0,-b.Rotation*90,0),b.Stage.ToString(),snap);
                animations[b.Id].SetActivity(b.Stage==Stage.Ready&&b.JobId!=0);
                if(b.Kind==BuildingKind.Road){var direction=Position(b.RoadEnd)-Position(b.Origin);positions[b.Id]=(Position(b.RoadEnd)+Position(b.Origin))*.5f;obj.transform.position=positions[b.Id];obj.transform.rotation=Quaternion.FromToRotation(Vector3.right,direction.normalized);obj.transform.localScale=new Vector3(direction.magnitude/4,1,1);}
                else if(b.Stage<Stage.Ready&&!specific){var def=presentationConfig.Definition(b.Kind);obj.transform.localScale=new Vector3(def.Width,1,def.Height);positions[b.Id]+=obj.transform.rotation*new Vector3((def.Width-1)*2,0,(def.Height-1)*2);if(snap)obj.transform.position=positions[b.Id];}
                if(state.Town!=null&&b.Kind>=BuildingKind.Warehouse&&b.Kind<=BuildingKind.Steelworks)
                {var fit=obj.GetComponent<VisualGeometry>().Body;fit.Encapsulate(content.Models[(int)b.Kind].GetComponent<VisualGeometry>().Body);positions[b.Id]=TownArt.FitLegacyLot(obj.transform,presentationConfig,b.Kind,fit,Position(b.Origin),transform.rotation*Quaternion.Euler(0,-b.Rotation*90,0));}
            }
            foreach(var building in state.Buildings.Where(x=>x.InventoryId!=0 && x.Stage!=Stage.Cancelled))foreach(var group in ViewLots(building.InventoryId).GroupBy(x=>x.Resource))
            {
                int resource=(int)group.Key,model=group.Key==Resource.IronOre?15:group.Key==Resource.Coal?16:group.Key==Resource.Steel?17:18;
                var marker=View(StockMarkerId(building.Id,group.Key),model,Position(building.Access)+Offset((state.Industry==null?new Vector3((resource-1.5f)*1.5f,0.1f,-2.5f):new Vector3((resource%3-1)*1.15f,.1f,-2.5f-resource/3*.8f))),transform.rotation,"stock",snap);marker.GetComponent<EntityIdentity>().Id=building.Id;
            }
            foreach(var road in state.Roads)
            {
                var direction=Position(road.B)-Position(road.A);var obj=View(road.Id,9,(Position(road.A)+Position(road.B))*0.5f,Quaternion.FromToRotation(Vector3.right,direction.normalized),"",snap);
                obj.transform.localScale=new Vector3(direction.magnitude/4,road.Closing?0.7f:1,1);
            }
            foreach(var vehicle in state.Vehicles.Where(x=>state.Freight==null || x.Kind!=VehicleKind.Truck))
            {
                int model=vehicle.Kind==VehicleKind.Truck?5:vehicle.Kind==VehicleKind.Machine?6:8;
                bool fresh=!vehiclePoses.TryGetValue(vehicle.Id,out var pose);if(fresh){pose=new VehiclePose();vehiclePoses.Add(vehicle.Id,pose);}
                bool road=vehicle.Kind!=VehicleKind.Machine,staged=vehicle.Kind==VehicleKind.Truck&&!vehicle.Assigned || vehicle.Kind==VehicleKind.Bus&&vehicle.OrderId==0&&vehicle.Status==VehicleStatus.Idle;
                bool parked=vehicle.ParkedAt!=0,offLane=parked||staged;
                if(vehicle.Motion.Path.Count>0){var direction=Position(vehicle.Motion.Path[0])-Position(vehicle.Motion.Cell);if(direction.sqrMagnitude>0.0001f)pose.Direction=direction.normalized;}
                bool transition=fresh||pose.ParkedAt!=vehicle.ParkedAt||pose.Bay!=vehicle.BaySlot||pose.Staged!=staged;
                Vector3 p=offLane?Position(vehicle.Motion.Cell):MotionPosition(vehicle.Motion,road);
                if(road&&!offLane&&vehicle.Motion.Path.Count==0)p+=new Vector3(pose.Direction.z,0,-pose.Direction.x).normalized*1.1f;
                if(vehicle.Kind==VehicleKind.Truck && !vehicle.Assigned){int staging=state.Vehicles.Where(v=>v.Kind==VehicleKind.Truck && !v.Assigned && v.Motion.Cell.Equals(vehicle.Motion.Cell)).OrderBy(v=>v.Id).TakeWhile(v=>v.Id!=vehicle.Id).Count();p+=Offset(new Vector3((staging-2)*2.2f,0,-6f));}
                if(vehicle.Kind==VehicleKind.Bus&&staged)p+=Offset(new Vector3(0,0,-12));
                if(vehicle.ParkedAt!=0)p+=Offset(new Vector3((vehicle.BaySlot-2)*2.2f,0,-6f));
                Quaternion rotation=offLane?transform.rotation:Quaternion.LookRotation(pose.Direction);
                EnqueueTownBus(vehicle,ref p,ref rotation,snap);
                var obj=View(vehicle.Id,model,p,rotation,"",snap||transition&&(state.Town==null||vehicle.Kind!=VehicleKind.Bus));pose.ParkedAt=vehicle.ParkedAt;pose.Bay=vehicle.BaySlot;pose.Staged=staged;pose.Road=road;
                obj.transform.localScale=Vector3.one;
                Cargo(vehicle.Id,vehicle.InventoryId,snap);
                animations[vehicle.Id].SetActivity(vehicle.Kind==VehicleKind.Machine&&state.Workers.Any(w=>w.Task==WorkerTask.Build&&w.TargetId==vehicle.TargetId),vehicle.Status==VehicleStatus.Servicing);
            }
            foreach(var worker in PresentationWorkers())
            {
                Vector3 p=MotionPosition(worker.Motion,false);
                p=TownPersonPosition(worker,FreightWorkPosition(worker,p));
                Quaternion rotation=worker.Motion.Path.Count==0?transform.rotation:Quaternion.LookRotation(Position(worker.Motion.Path[0])-Position(worker.Motion.Cell));
                if(ApplyWorkerShelter(worker,rotation,ref p))continue;
                var obj=View(worker.Id,state.Town!=null?(worker.Profession==Profession.Industrial?35:7):worker.Id%3==0?35:7,p,rotation,"",snap);Cargo(worker.Id,worker.InventoryId,snap);
                obj.SetActive(true);
                DecorateTownProfession(worker,obj);
                if(TownPersonSpawning(worker.Id)){positions[worker.Id]=FreightWorkPosition(worker,MotionPosition(worker.Motion,false));townSpawnedPeople.Add(worker.Id);}
                animations[worker.Id].SetActivity(worker.Task==WorkerTask.Build||worker.Task==WorkerTask.Produce);
            }
            PruneWorkerShelters();
            PresentTown(snap);PresentTownGroups(snap);
            foreach(var id in entities.Keys.Where(x=>!seen.Contains(x)).ToArray()){ForgetInstance(entities[id]);entities[id].SetActive(false);Destroy(entities[id]);entities.Remove(id);animations.Remove(id);models.Remove(id);positions.Remove(id);vehiclePoses.Remove(id);stockPropPositions.Remove(id);townPlots.Remove(id);}
            UpdateFireOutline();PresentFreight(snap);SyncTraffic(snap);wildlife?.RefreshGeometry(state);if(snap)foreach(var rig in animations.Values)rig.ResetPosition();UpdateStatuses();
            if(ultraCatalog!=null)RefreshUltraViews();
        }
        private bool Walkable(Vector2 p)
        {
            int x=Mathf.RoundToInt(p.x/4),y=Mathf.RoundToInt(p.y/4);if(x<0||y<0||x>=state.WorldSize||y>=state.WorldSize)return p.x>=-8&&p.y>=-8&&p.x<=state.WorldSize*4+4&&p.y<=state.WorldSize*4+4;
            return state.Cells[y*state.WorldSize+x].Surface!=Surface.Water || renderedDeck.ContainsKey(new CellPos(x,y));
        }
        private Vector2? WalkHint(Vector2 from,Vector2 target)
        {
            var start=new CellPos(Mathf.RoundToInt(from.x/4),Mathf.RoundToInt(from.y/4));
            var end=new CellPos(Mathf.RoundToInt(target.x/4),Mathf.RoundToInt(target.y/4));
            var path=WalkerPathfinder.Find(state,presentationConfig,start,end);
            if(path==null||path.Count==0)return null;
            // Follow the first straight leg around water or onto a valid deck.
            var first=path[0];var hint=first;
            for(int i=1;i<Math.Min(3,path.Count);i++)
            {
                if((path[i].X-start.X)*(first.Y-start.Y)!=(path[i].Y-start.Y)*(first.X-start.X))break;
                hint=path[i];
            }
            return new Vector2(hint.X*4,hint.Y*4);
        }
        private static bool Actor(VisualGeometry g)=>g.ModelName=="Truck"||g.ModelName=="ConstructionMachine"||g.ModelName=="RecruitmentBus"||g.ModelName.StartsWith("Worker");
        private void ReserveSolids(VisualGeometry geometry,Bounds[] solids,Bounds? plot,long owner,bool reservation)
        {
            Bounds[] transformed=null;PresentationTraffic.Box[] localShapes=null;
            if(state.Town!=null)
            {
                var key=(geometry.gameObject.GetInstanceID(),solids);var matrix=geometry.transform.localToWorldMatrix;var frame=transform.worldToLocalMatrix;
                if(!townStaticShapes.TryGetValue(key,out var shape)||!shape.Matrix.Equals(matrix)||!shape.Frame.Equals(frame))
                {
                    shape=new StaticShape{Matrix=matrix,Frame=frame,Bounds=solids.Select(geometry.WorldBox).ToArray()};shape.Local=shape.Bounds.Select(traffic.ToLocalSolid).ToArray();townStaticShapes[key]=shape;
                }
                transformed=shape.Bounds;localShapes=shape.Local;
            }
            for(int i=0;i<solids.Length;i++)
            {
                var box=transformed==null?geometry.WorldBox(solids[i]):transformed[i];
                // The plot already contains these components; duplicate obstacles
                // multiply pedestrian corner searches without adding protection.
                if(plot.HasValue&&plot.Value.Contains(box.min)&&plot.Value.Contains(box.max))continue;
                if(localShapes==null)traffic.Solid(box,owner,reservation);else traffic.SolidLocal(localShapes[i],owner,reservation);
            }
        }
        private void SyncTraffic(bool snap)
        {
            long stamp=ViewStamp();
            string geometryKey=state.Town==null?null:state.GraphVersion+"|"+freightParkingSignature+"|"+string.Join(";",state.Buildings.Select(b=>b.Id+":"+(int)b.Kind+":"+(int)b.Stage+":"+b.Origin.X+":"+b.Origin.Y+":"+b.Rotation+":"+b.Access.X+":"+b.Access.Y));
            bool keepRoadGeometry=state.Industry!=null&&!snap&&geometryKey==townPlotSignature;
            if(state.Town!=null&&geometryKey!=townPlotSignature){townPlots.Clear();townPropReservations=FreightPropReservations();townPlotSignature=geometryKey;}
            traffic.Begin(keepRoadGeometry);FreightSolids(keepRoadGeometry);
            if(!keepRoadGeometry)
            {
                foreach(var road in state.Roads)traffic.Road(Position(road.A),Position(road.B));
                foreach(var road in state.Buildings.Where(b=>b.Kind==BuildingKind.Road&&b.Stage!=Stage.Cancelled))traffic.Road(Position(road.Origin),Position(road.RoadEnd));
            }
            foreach(var pair in entities.Where(p=>p.Key>0))
            {
                var g=pair.Value.GetComponent<VisualGeometry>();if(g==null||Actor(g)||g.ModelName=="Road")continue;
                Bounds? reservedPlot=null;
                var building=FreightBuilding(pair.Key);
                if(building!=null&&building.Kind!=BuildingKind.Road&&building.Kind!=BuildingKind.Gate&&building.Kind!=BuildingKind.RecoveryCache)
                {
                    if(state.Town==null||!townPlots.TryGetValue(building.Id,out var bounds))
                    {
                        var footprint=PlacementValidator.Footprint(presentationConfig,building.Kind,building.Origin,building.Rotation);bounds=new Bounds(Position(footprint[0]),Vector3.zero);foreach(var cell in footprint)bounds.Encapsulate(Position(cell));bounds.Expand(new Vector3(state.Freight==null?4:3.7f,20,state.Freight==null?4:3.7f));bounds.center+=Vector3.up*10;if(state.Town!=null)townPlots[building.Id]=bounds;
                    }
                    reservedPlot=bounds;traffic.Solid(bounds,building.Id,true);
                }
                // Reserve the finished exterior from the site stage onward. Railings and
                // steps can extend beyond the footprint; their appearance must not trap
                // a worker who was already waiting safely beside the unfinished model.
                // An occupied virtual plot allows egress; retain its real interior
                // components until it is vacant so this cannot waive an actual wall.
                var actualPlot=state.Freight==null && reservedPlot.HasValue&&traffic.Vacant(reservedPlot.Value)?reservedPlot:null;
                ReserveSolids(g,g.Solids,actualPlot,pair.Key,false);
                if(building!=null&&building.Stage<Stage.Ready&&(int)building.Kind>=1&&(int)building.Kind<=4)
                    ReserveSolids(g,content.Models[(int)building.Kind].GetComponent<VisualGeometry>().Solids,state.Freight==null?reservedPlot:null,pair.Key,true);
            }
            stamp=ViewMeasure("Sync.solids",stamp);var freightPropReservations=state.Town==null?FreightPropReservations():townPropReservations;
            string propGeometryKey=geometryKey;
            bool revalidate=state.Town==null||propGeometryKey!=stockPropGeometry;stockPropGeometry=propGeometryKey;
            foreach(var pair in entities.Where(p=>p.Key<0).OrderBy(p=>p.Key))
            {
                var marker=pair.Value;long owner=marker.GetComponent<EntityIdentity>().Id;var b=FreightBuilding(owner);if(b==null)continue;
                var def=b.Kind==BuildingKind.Gate||b.Kind==BuildingKind.RecoveryCache?null:presentationConfig.Definition(b.Kind);
                Vector3 center=Position(b.Origin)+(def==null?Vector3.zero:transform.rotation*Quaternion.Euler(0,-b.Rotation*90,0)*new Vector3((def.Width-1)*2,0,(def.Height-1)*2));
                Vector3 outward=Position(b.Access)-center;outward.y=0;if(outward.sqrMagnitude<.1f)outward=Offset(Vector3.back);outward.Normalize();
                float extent=def==null?5:Mathf.Max(def.Width,def.Height)*2;var tangent=new Vector3(outward.z,0,-outward.x);var preferred=center-outward*(extent+1.5f)+tangent*(((-pair.Key)%4-1.5f)*1.5f);
                bool cachedPosition=stockPropPositions.TryGetValue(pair.Key,out var cached);if(state.Town!=null&&cachedPosition)preferred=cached;
                marker.transform.position=state.Town!=null&&cachedPosition&&!revalidate?cached:traffic.PlaceProp(marker,preferred,marker.transform.rotation,freightPropReservations);positions[pair.Key]=marker.transform.position;
                if(state.Town!=null)stockPropPositions[pair.Key]=marker.transform.position;
                var g=marker.GetComponent<VisualGeometry>();ReserveSolids(g,g.Solids,null,pair.Key,false);
            }
            stamp=ViewMeasure("Sync.props",stamp);if(state.Tick>=nextSolidTick||snap)
            {
                occupiedScenery.Clear();
                foreach(var building in state.Buildings)
                {
                    if(building.Stage==Stage.Cancelled)continue;
                    if(building.Kind!=BuildingKind.Gate&&building.Kind!=BuildingKind.RecoveryCache)
                        foreach(var cell in PlacementValidator.Footprint(presentationConfig,building.Kind,building.Origin,building.Rotation))
                            occupiedScenery.Add(cell);
                    occupiedScenery.Add(building.Access);
                }
                foreach(var edge in state.Roads){occupiedScenery.Add(edge.A);occupiedScenery.Add(edge.B);}
                nextSolidTick=state.Tick+5;nearbyScenerySolids.Clear();nearbySceneryLocal=null;var centers=entities.Values.Where(obj=>Actor(obj.GetComponent<VisualGeometry>())).Select(obj=>obj.transform.position).Concat(freightObjects.Values.Where(x=>x.Wheels!=null).Select(x=>x.Root.transform.position)).ToArray();
                var centerBins=new Dictionary<Vector2Int,List<Vector3>>();
                foreach(var center in centers){var key=new Vector2Int(Mathf.FloorToInt(center.x/16),Mathf.FloorToInt(center.z/16));if(!centerBins.TryGetValue(key,out var group)){group=new List<Vector3>();centerBins[key]=group;}group.Add(center);}
                bool NearActor(Vector3 at)
                {
                    for(int x=Mathf.FloorToInt((at.x-32)/16);x<=Mathf.FloorToInt((at.x+32)/16);x++)for(int z=Mathf.FloorToInt((at.z-32)/16);z<=Mathf.FloorToInt((at.z+32)/16);z++)
                        if(centerBins.TryGetValue(new Vector2Int(x,z),out var candidates))foreach(var center in candidates)if((center-at).sqrMagnitude<32*32)return true;
                    return false;
                }
                foreach(var group in SceneryGroups(tile=>centers.Any(at=>tile.SqrDistance(at)<32*32)))
                {
                    if(!(group.Key==11||group.Key>=19&&group.Key<=26||group.Key==33))continue;var geometry=content.Models[group.Key].GetComponent<VisualGeometry>();
                    foreach(var matrix in group.Value)
                    {
                        var at=new Vector3(matrix.m03,matrix.m13,matrix.m23);if(occupiedScenery.Contains(CellAt(at))||!NearActor(at)||FreightSceneryOverlap(matrix,geometry))continue;
                        foreach(var box in geometry.Solids)
                        {
                            var ex=matrix.MultiplyVector(new Vector3(box.extents.x,0,0));var ey=matrix.MultiplyVector(new Vector3(0,box.extents.y,0));var ez=matrix.MultiplyVector(new Vector3(0,0,box.extents.z));
                            var worldBox=new Bounds(matrix.MultiplyPoint3x4(box.center),new Vector3(Mathf.Abs(ex.x)+Mathf.Abs(ey.x)+Mathf.Abs(ez.x),Mathf.Abs(ex.y)+Mathf.Abs(ey.y)+Mathf.Abs(ez.y),Mathf.Abs(ex.z)+Mathf.Abs(ey.z)+Mathf.Abs(ez.z))*2);worldBox.Expand(.15f);nearbyScenerySolids.Add(worldBox);
                        }
                    }
                }
            }
            if(state.Town!=null)
            {
                var frame=transform.worldToLocalMatrix;
                if(nearbySceneryLocal==null||!nearbySceneryFrame.Equals(frame))
                {nearbySceneryLocal=nearbyScenerySolids.Select(traffic.ToLocalSolid).ToArray();nearbySceneryFrame=frame;}
                foreach(var box in nearbySceneryLocal)traffic.SolidLocal(box,0);
            }
            else foreach(var box in nearbyScenerySolids)traffic.Solid(box,0);
            stamp=ViewMeasure("Sync.scenery",stamp);foreach(var vehicle in state.Vehicles)
            {
                if(!entities.TryGetValue(vehicle.Id,out var obj))continue;bool standing=vehicle.Motion.Path.Count==0||vehicle.ParkedAt!=0||vehicle.Kind==VehicleKind.Truck&&!vehicle.Assigned;
                traffic.Bind(vehicle.Id,obj,positions[vehicle.Id],obj.transform.rotation,false,vehicle.Kind==VehicleKind.Machine,standing,(vehicle.Kind==VehicleKind.Truck?presentationConfig.TruckSpeed:vehicle.Kind==VehicleKind.Bus?presentationConfig.BusSpeed:presentationConfig.MachineSpeed)*.01f,pinnedRoute:state.Town!=null&&vehicle.Kind==VehicleKind.Bus,flexibleRoute:state.Town!=null&&vehicle.Kind==VehicleKind.Bus);
            }
            if(state.ExpeditionState!=4&&state.Tick>=50)foreach(int index in new[]{16,18}){long id=state.StarterReservedIds[index];if(entities.TryGetValue(id,out var obj))traffic.Bind(id,obj,positions[id],obj.transform.rotation,false,index==18,false,4);}
            foreach(var worker in PresentationWorkers())
                if(entities.TryGetValue(worker.Id,out var obj)&&obj.activeSelf)
                    traffic.Bind(worker.Id,obj,positions[worker.Id],obj.transform.rotation,true,false,worker.Motion.Path.Count==0,
                        presentationConfig.WorkerSpeed*.01f,coherentWalk:state.Freight!=null||ApproachingShelter(worker.Id),
                        preserveSpawn:townSpawnedPeople.Contains(worker.Id)||shelterDepartures.Contains(worker.Id),
                        compactQueue:TownPersonEnding(worker.Id)||ApproachingShelter(worker.Id),trackWalking:state.Town!=null&&worker.Motion.Path.Count>0);
            BindTownGroups();BindFreightTraffic();stamp=ViewMeasure("Sync.bind",stamp);traffic.End(snap);ViewMeasure("Sync.goals",stamp);
        }
        public void StepPresentation(float seconds)
        {
            long started=System.Diagnostics.Stopwatch.GetTimestamp();
            if(state.Town!=null&&state.Outcome!=Outcome.Running)traffic.AllowTerminalRoadYield=true;
            if(state.Town!=null){townAnimatedPeople.Clear();foreach(var pair in animations.Where(p=>p.Value.IsPerson).OrderBy(p=>viewCamera==null?0:(entities[p.Key].transform.position-viewCamera.transform.position).sqrMagnitude).ThenBy(p=>p.Key).Take(LowProfile?64:150))townAnimatedPeople.Add(pair.Key);}
            float decoration=UiTheme.MotionMode==2?0:ReducedMotion||UiTheme.MotionMode==1||UiTheme.SystemReduced ? .35f : 1;
            while(seconds>0){PresentationSubsteps++;float dt=Mathf.Min(state.Town==null?.02f:.05f,seconds);long stamp=ViewStamp();if(state.Freight!=null)RefreshFreightMovingSolids();AdvanceTownBusGoals();AdvanceFreightRoadGoals();stamp=ViewMeasure("Move.goals",stamp);traffic.Tick(dt,Paused,SimulationSpeed);stamp=ViewMeasure("Move.traffic",stamp);AnimateFreight(dt);if(state.Freight!=null)RefreshFreightMovingSolids();foreach(var pair in animations)if(state.Town==null||!pair.Value.IsPerson||townAnimatedPeople.Contains(pair.Key))pair.Value.Step(dt,SimulationSpeed,Paused,decoration,highProfile?highDetail:null);else pair.Value.StepCoarse(dt,Paused,decoration);ViewMeasure("Move.animation",stamp);seconds-=dt;}
            PresentationStepMs+=(System.Diagnostics.Stopwatch.GetTimestamp()-started)*1000.0/System.Diagnostics.Stopwatch.Frequency;
        }
        private void IndexViewLots()
        {
            foreach(var list in viewLots.Values)
            {
                list.Clear();
                recycledLotLists.Push(list);
            }
            viewLots.Clear();
            foreach(var lot in state.Lots)
            {
                if(!viewLots.TryGetValue(lot.InventoryId,out var list))
                {
                    list=recycledLotLists.Count==0?new List<Lot>():recycledLotLists.Pop();
                    viewLots.Add(lot.InventoryId,list);
                }
                list.Add(lot);
            }
        }
        public double PresentationStepMs {get;private set;}
        public long PresentationSubsteps {get;private set;}
        // A slow load/frame must not recursively turn its entire wall time into
        // thousands of catch-up moves. Every queued goal is retained.
        public void StepPresentationFrame(float seconds)
        {
            StepPresentation(state.Town==null?seconds:Mathf.Min(seconds,.1f));
            int motion=UiTheme.MotionMode==2?2:ReducedMotion||UiTheme.MotionMode==1||UiTheme.SystemReduced?1:0;
            wildlife?.Step(seconds,Paused||state.Outcome!=Outcome.Running,motion);
        }
        public bool VacantPlot(BuildingKind kind,CellPos origin,int rotation)
        {var cells=PlacementValidator.Footprint(presentationConfig,kind,origin,rotation);var bounds=new Bounds(Position(cells[0]),Vector3.zero);foreach(var p in cells)bounds.Encapsulate(Position(p));bounds.Expand(new Vector3(4,20,4));return traffic.Vacant(bounds);}
        public void Preview(CellPos p,BuildingKind kind,int rotation,bool valid,bool enabled)
        {
            UpdateWildlifePreview(p,kind,rotation,valid&&enabled);
            roadPreview.enabled=false;preview.SetActive(enabled&&kind==BuildingKind.Road&&state.InBounds(p));
            Boundary.SetEmphasis(enabled&&(p.X<2||p.Y<2||p.X>state.WorldSize-3||p.Y>state.WorldSize-3));
            if(!enabled||!state.InBounds(p)){BuildingPreview.Hide();return;}
            if(kind!=BuildingKind.Road){BuildingPreview.Show(p,kind,rotation,valid);return;}BuildingPreview.Hide();
            var def=presentationConfig.Definition(kind);Vector3 offset=transform.rotation*Quaternion.Euler(0,-rotation*90,0)*new Vector3((def.Width-1)*2,0,(def.Height-1)*2);
            preview.transform.position=Position(p)+offset+Vector3.up*0.25f;preview.transform.rotation=transform.rotation*Quaternion.Euler(0,-rotation*90,0);preview.transform.localScale=new Vector3(def.Width*4-0.2f,0.25f,def.Height*4-0.2f);
            previewMaterial.color=valid?UiTheme.Accent:UiTheme.Coral;
        }
        public void PreviewRoadLine(CellPos start,CellPos end)
        {var points=new List<Vector3>{Position(start)+Vector3.up*0.2f};while(!start.Equals(end)&&points.Count<2*state.WorldSize+2){if(start.X!=end.X)start.X+=Math.Sign(end.X-start.X);else start.Y+=Math.Sign(end.Y-start.Y);points.Add(Position(start)+Vector3.up*0.2f);}roadPreview.enabled=true;roadPreview.positionCount=points.Count;roadPreview.SetPositions(points.ToArray());}
        public void PreviewRoute(Route route)
        {
            if(routePreview!=null){routePreview.SetActive(false);Destroy(routePreview);}if(route==null||route.Stops.Count<2)return;
            routePreview=new GameObject("Route path preview");routePreview.transform.SetParent(transform,false);
            for(int i=0;i<route.Stops.Count;i++)
            {
                var from=state.Buildings.FirstOrDefault(x=>x.Id==route.Stops[i].BuildingId);var to=state.Buildings.FirstOrDefault(x=>x.Id==route.Stops[(i+1)%route.Stops.Count].BuildingId);if(from==null||to==null)continue;
                var path=RoadPathfinder.Find(state,from.Access,to.Access);if(path==null||path.Count==0)continue;
                var line=new GameObject("Leg "+i,typeof(LineRenderer)).GetComponent<LineRenderer>();line.transform.SetParent(routePreview.transform,false);line.sharedMaterial=routeMaterial;line.widthMultiplier=0.35f;line.generateLightingData=true;line.shadowCastingMode=ShadowCastingMode.Off;line.positionCount=path.Count+1;line.SetPositions(new[]{from.Access}.Concat(path).Select(p=>Position(p)+Vector3.up*0.3f).ToArray());
            }
        }
        private void Update()
        {
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return;
            UpdateDirectHighMeshes();
            float motion=UiTheme.MotionMode==2?0:ReducedMotion||UiTheme.MotionMode==1||UiTheme.SystemReduced?.25f:1;
            UpdateForestFire(motion);
            waterTime+=Time.unscaledDeltaTime*motion;
            Shader.SetGlobalFloat(WaterTimeId,waterTime);
            Shader.SetGlobalFloat("_VLWindTime",Time.unscaledTime);Shader.SetGlobalFloat("_VLWindStrength",motion);if(!ManualPresentation)StepPresentationFrame(Time.unscaledDeltaTime);SampleOneStatus();UpdateTownLinks();long instanceStamp=ViewStamp();foreach(var batch in batches.Values)batch.Matrices.Clear();townRenderCulling=state.Town!=null&&viewCamera!=null;if(townRenderCulling)GeometryUtility.CalculateFrustumPlanes(viewCamera,townRenderPlanes);
            foreach(var pair in entities)
            {
                if(!pair.Value.activeSelf)continue;
                if(!traffic.Contains(pair.Key))pair.Value.transform.position=positions[pair.Key];
                if(ultraCatalog!=null&&ultraViews.ContainsKey(pair.Value))continue;
                if(state.Town!=null&&!Actor(pair.Value.GetComponent<VisualGeometry>())){Instance(pair.Value);continue;}
                if(pair.Value.GetComponent<VisualGeometry>().ModelName=="Road"){Instance(pair.Value);continue;}
                if(pair.Value.GetComponent<VisualGeometry>().ModelName.StartsWith("Worker"))Instance(pair.Value,state.Town!=null&&!townAnimatedPeople.Contains(pair.Key));
            }
            if(ultraCatalog!=null)StepUltraViews(Time.unscaledDeltaTime);
            foreach(var batch in batches.Values)for(int start=0;start<batch.Matrices.Count;start+=drawBuffer.Length){int count=Math.Min(drawBuffer.Length,batch.Matrices.Count-start);batch.Matrices.CopyTo(start,drawBuffer,0,count);DrawWorldBatch(batch.Mesh,batch.Submesh,batch.Material,drawBuffer,count);}
            ViewMeasure("Render.instances",instanceStamp);

            if(Time.unscaledTime>=nextScenery)
            {
                nextScenery=Time.unscaledTime+.25f;occupiedScenery.Clear();occupiedScenery.UnionWith(menuPlots);IncludeFreightScenery();foreach(var b in state.Buildings.Where(b=>b.Stage!=Stage.Cancelled)){if(b.Kind!=BuildingKind.Gate&&b.Kind!=BuildingKind.RecoveryCache)foreach(var cell in PlacementValidator.Footprint(presentationConfig,b.Kind,b.Origin,b.Rotation))occupiedScenery.Add(cell);occupiedScenery.Add(b.Access);}foreach(var road in state.Roads){occupiedScenery.Add(road.A);occupiedScenery.Add(road.B);}foreach(var bucket in visibleScenery.Values)bucket.Count=0;float range=LowProfile?155:340;var cameraController=viewCamera==null?null:viewCamera.GetComponent<CameraController>();var center=cameraController==null?Vector3.zero:cameraController.Target;center.y=0;
                var planes=viewCamera==null?null:GeometryUtility.CalculateFrustumPlanes(viewCamera);
                bool VisibleTile(Bounds tile)
                {
                    var above=new Vector3(center.x,tile.center.y,center.z);
                    return tile.SqrDistance(above)<=range*range &&
                        (planes==null||GeometryUtility.TestPlanesAABB(planes,tile));
                }
                void DrawGroup(KeyValuePair<int,List<Matrix4x4>> group,bool exterior)
                {
                    bool ground=group.Key>=27&&group.Key<=34;float radius=ground?(LowProfile?32:58):range;
                    var freightSceneryGeometry=exterior||state.Freight==null?null:content.Models[group.Key].GetComponent<VisualGeometry>();
                    foreach(var matrix in group.Value)
                    {
                        var at=new Vector3(matrix.m03,matrix.m13,matrix.m23);
                        if((new Vector3(at.x,0,at.z)-center).sqrMagnitude>radius*radius)continue;
                        float extent=ground?1.4f:8;
                        if(planes!=null&&!GeometryUtility.TestPlanesAABB(planes,new Bounds(at+Vector3.up*extent*.5f,Vector3.one*extent)))continue;
                        if(!exterior&&(occupiedScenery.Contains(CellAt(at))||freightSceneryGeometry!=null&&FreightSceneryOverlap(matrix,freightSceneryGeometry)))continue;
                        float distance=viewCamera==null?200:Vector3.Distance(at,viewCamera.transform.position);
                        int level=LowProfile?1:ground?0:distance<85?0:distance<210?1:2;
                        var highBucket=visibleScenery[1000+group.Key];
                        if(highProfile&&level==0&&distance<(ground?26:50)&&highBucket.Count<(ground?40:50))
                        {
                            highBucket.Matrices[highBucket.Count++]=matrix;
                            continue;
                        }
                        var bucket=visibleScenery[group.Key*3+level];if(bucket.Count<(ground?(LowProfile?240:680):1023))bucket.Matrices[bucket.Count++]=matrix;
                    }
                }
                foreach(var group in SceneryGroups(VisibleTile))DrawGroup(group,false);
                foreach(var tile in exteriorSceneryTiles.Values)
                    if(VisibleTile(tile.Bounds))foreach(var group in tile.Models)DrawGroup(group,true);
            }
            foreach(var group in visibleScenery)
            {
                if(group.Value.Count==0||group.Key>=1000&&!highProfile)continue;
                if(ultraCatalog!=null&&DrawUltraScenery(group.Key,group.Value,motion))continue;
                bool close=group.Key>=1000;
                var draw=sceneryDraws[close?(group.Key-1000)*3:group.Key];
                var mesh=close?highDetail.Select(draw.Mesh):draw.Mesh;
                DrawWorldBatch(mesh,0,draw.Material,group.Value.Matrices,group.Value.Count);
            }
            if(viewCamera!=null)foreach(var icon in statuses.Values)if(icon!=null)icon.transform.rotation=viewCamera.transform.rotation;
        }
        private void SampleOneStatus()
        {
            // A blocker includes a path search. Sample at most one existing building per rendered
            // frame, and never recompute a result for the same logical tick. No simulation writes.
            int count=state.Buildings.Count;for(int i=0;i<count;i++){var b=state.Buildings[statusCursor++%count];if(b.Stage==Stage.Cancelled||b.Kind==BuildingKind.RecoveryCache)continue;if(statusTicks.TryGetValue(b.Id,out long tick)&&tick==state.Tick)continue;statusReasons[b.Id]=Simulation.Blocker(state,b,presentationConfig);statusTicks[b.Id]=state.Tick;UpdateStatuses();break;}
        }
        private void UpdateStatuses()
        {
            var active=new HashSet<long>();foreach(var b in state.Buildings.Where(x=>x.Stage!=Stage.Cancelled&&x.Kind!=BuildingKind.RecoveryCache))
            {
                active.Add(b.Id);if(!entities.TryGetValue(b.Id,out var entity))continue;
                if(!statuses.TryGetValue(b.Id,out var sprite)){var obj=new GameObject("Status "+b.Id,typeof(SpriteRenderer));obj.transform.SetParent(transform,false);sprite=obj.GetComponent<SpriteRenderer>();statuses[b.Id]=sprite;}
                if(!statusReasons.TryGetValue(b.Id,out var reason)){reason=Simulation.Blocker(state,b,presentationConfig);statusReasons[b.Id]=reason;statusTicks[b.Id]=state.Tick;}
                var icon=reason==Reason.InsufficientMaterials||reason==Reason.WaitingCargo?UiIcon.NoMaterials:reason==Reason.NoArrivedWorkers||reason==Reason.NoHousing?UiIcon.NoWorkers:b.Stage<Stage.Ready?UiIcon.Construction:reason==Reason.None?UiIcon.Working:UiIcon.Breakdown;
                sprite.sprite=IconLibrary.Get(icon);sprite.color=reason==Reason.None?UiTheme.Accent:UiTheme.Coral;
                var geometry=entity.GetComponent<VisualGeometry>();
                var statusBounds=TownRules.IsBuilding(b.Kind)||IndustryArt.HasModel(b.Kind)
                    ?geometry.WorldBox(geometry.Body):entity.GetComponent<Renderer>().bounds;
                sprite.transform.position=statusBounds.center+Vector3.up*(statusBounds.extents.y+1.3f);sprite.transform.localScale=Vector3.one*2.1f;
                sprite.enabled=viewCamera==null||(sprite.transform.position-viewCamera.transform.position).sqrMagnitude<(LowProfile?150*150:240*240);
                if(b.Stage<Stage.Ready)
                {
                    if(barSprite==null)barSprite=Sprite.Create(Texture2D.whiteTexture,new Rect(0,0,1,1),Vector2.one*.5f,1);
                    if(!constructionBars.TryGetValue(b.Id,out var bar)){bar=new GameObject("Construction progress").transform;bar.SetParent(sprite.transform,false);var track=new GameObject("Track",typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();track.transform.SetParent(bar,false);track.sprite=barSprite;track.color=UiTheme.Background;track.transform.localScale=new Vector3(1.6f,.16f,1);var fill=new GameObject("Fill",typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();fill.transform.SetParent(bar,false);fill.sprite=barSprite;fill.color=UiTheme.Accent;constructionBars[b.Id]=bar;}
                    bar.localPosition=new Vector3(0,-.7f,0);var fillTransform=bar.GetChild(1);float progress=Mathf.Clamp01((float)b.Work/Math.Max(1,presentationConfig.Definition(b.Kind).Work));fillTransform.localPosition=new Vector3((progress-1)*.8f,0,-.02f);fillTransform.localScale=new Vector3(1.6f*progress,.10f,1);
                }
                else if(constructionBars.TryGetValue(b.Id,out var finished)){Destroy(finished.gameObject);constructionBars.Remove(b.Id);}

            }
            foreach(var id in statuses.Keys.Where(x=>!active.Contains(x)).ToArray()){Destroy(statuses[id].gameObject);statuses.Remove(id);constructionBars.Remove(id);statusReasons.Remove(id);statusTicks.Remove(id);}
        }

        private static readonly int[] treeModels={11,20,24,19,25,26};

        private void AddScenery(int model,Vector3 position,uint hash,float scale,Dictionary<int,List<Matrix4x4>> models)
        {
            if(!sceneryDraws.ContainsKey(model*3))
            {
                var lods=content.Models[model].GetComponent<LODGroup>().GetLODs();
                for(int level=0;level<3;level++){var renderer=lods[level].renderers[0];sceneryDraws[model*3+level]=new Batch{Mesh=renderer.GetComponent<MeshFilter>().sharedMesh,Material=renderer.sharedMaterial};visibleScenery[model*3+level]=new SceneryBucket();}
                visibleScenery[1000+model]=new SceneryBucket();
            }
            if(!models.TryGetValue(model,out var list))models.Add(model,list=new List<Matrix4x4>());
            list.Add(Matrix4x4.TRS(position,transform.rotation*Quaternion.Euler(0,hash%360,0),Vector3.one*scale));
        }
        private static Dictionary<int,List<Matrix4x4>> SceneryTileModels(Dictionary<CellPos,SceneryTile> tiles,CellPos key,Vector3 position)
        {
            var bounds=new Bounds(position+Vector3.up*4f,Vector3.one*12f);
            if(!tiles.TryGetValue(key,out var tile))tiles.Add(key,tile=new SceneryTile{Bounds=bounds});
            else tile.Bounds.Encapsulate(bounds);
            return tile.Models;
        }
        private void CreateForest()
        {
            void Add(int model,CellPos p,uint hash,float scale,float jitter=1.4f)
            {
                var local=new Vector3(p.X*4+((int)(hash%101)-50)*jitter/50,0,p.Y*4+((int)((hash>>8)%101)-50)*jitter/50);
                var pos=LocalPoint(local);pos.y=GroundHeight(pos)-.03f;
                var models=state.Industry==null?scenery:SceneryTileModels(sceneryTiles,new CellPos(p.X/16,p.Y/16),pos);
                AddScenery(model,pos,hash,scale,models);
            }
            for(int y=0;y<state.WorldSize;y++)for(int x=0;x<state.WorldSize;x++)
            {
                var p=new CellPos(x,y);var cell=state.Cells[y*state.WorldSize+x];uint h=unchecked((uint)(x*374761393+y*668265263)^state.Seed);h^=h>>13;h=unchecked(h*1274126177);h^=h>>16;
                if(cell.Surface==Surface.Water || IndustryWorld.Reserved(state.Industry,p,true))continue;bool starter=x<=34&&y>=10&&y<=29;
                if(!starter&&(cell.Surface==Surface.Forest&&h%3!=0||cell.Surface==Surface.Ground&&h%100<5))
                {
                    int species=(int)((h>>10)%6);if(cell.HeightDm<18)species=5;Add(treeModels[species],p,h,.78f+(h%41)*.012f);
                }
                else if(cell.Surface==Surface.Mountain&&h%29==0||!starter&&cell.Surface==Surface.Ground&&h%181==0)Add(21+(int)(h%3),p,h,.7f+h%33*.025f);
                if(cell.HeightDm<=100&&h%100<72)
                {
                    int biome=(x/13+y/17+(int)(state.Seed%7))%5;
                    int species=cell.HeightDm<17?32:cell.Surface==Surface.Forest&&h%3==0?30:h%31==0?31:biome==0?28:h%9==0?29:27;
                    Add(species,p,h^91851u,.7f+h%37*.018f);
                    if(species==27||species==28)for(int tuft=1;tuft<(LowProfile?2:3);tuft++)Add(species,p,h^unchecked((uint)(91851+tuft*61573)),.8f+h%17*.018f,1.8f);
                    if(h%7==0)Add(33,p,h^184681u,.5f+h%17*.035f);
                    if(h%19==0)Add(34,p,h^38151u,.7f);
                }
            }
        }
        private Color TerrainTint(int x,int y)
        {
            float Colour(int gx,int gy){unchecked{uint h=(uint)(gx*374761393+gy*668265263)^state.Seed;h=(h^(h>>13))*1274126177;return (h%1000)/1000f;}}
            float fx=x/19f,fy=y/19f;int ix=Mathf.FloorToInt(fx),iy=Mathf.FloorToInt(fy);float blendX=Mathf.SmoothStep(0,1,fx-ix),blendY=Mathf.SmoothStep(0,1,fy-iy);
            float variation=Mathf.Lerp(Mathf.Lerp(Colour(ix,iy),Colour(ix+1,iy),blendX),Mathf.Lerp(Colour(ix,iy+1),Colour(ix+1,iy+1),blendX),blendY);
            Color grass=Color.Lerp(UiTheme.Hex("647E49"),UiTheme.Hex("9B955F"),variation);
            float forest=0;
            for(int dy=-1;dy<=0;dy++)for(int dx=-1;dx<=0;dx++)
            {
                int sx=Mathf.Clamp(x+dx,0,state.WorldSize-1),sy=Mathf.Clamp(y+dy,0,state.WorldSize-1);
                if(state.Cells[sy*state.WorldSize+sx].Surface==Surface.Forest)forest+=.10f;
            }
            return Color.Lerp(grass,UiTheme.Hex("476544"),forest);
        }
        private Vector3 TerrainNormal(int x,int z)
        {
            return new Vector3(CornerHeight(x-1,z)-CornerHeight(x+1,z),8,CornerHeight(x,z-1)-CornerHeight(x,z+1)).normalized;
        }

        private void CreateTerrain()
        {
            for(int cy=0;cy<state.WorldSize/16;cy++)for(int cx=0;cx<state.WorldSize/16;cx++)
            {
                var vertices=new List<Vector3>();var normals=new List<Vector3>();var colors=new List<Color>();var triangles=new List<int>();
                for(int y=0;y<=16;y++)for(int x=0;x<=16;x++)
                {
                    int gx=cx*16+x,gy=cy*16+y;float height=CornerHeight(gx,gy);Vector3 normal=TerrainNormal(gx,gy);
                    Color tint=TerrainTint(gx,gy);vertices.Add(new Vector3(gx*4-2,height,gy*4-2));normals.Add(normal);colors.Add(tint.linear);
                }
                for(int y=0;y<16;y++)for(int x=0;x<16;x++){int i=y*17+x;triangles.AddRange(new[]{i,i+17,i+18,i,i+18,i+1});}
                var mesh=new Mesh{name="Smooth terrain "+cx+","+cy};mesh.SetVertices(vertices);mesh.SetNormals(normals);mesh.SetColors(colors);mesh.SetTriangles(triangles,0);mesh.RecalculateBounds();meshes.Add(mesh);
                var chunk=new GameObject(mesh.name,typeof(MeshFilter),typeof(MeshRenderer),typeof(MeshCollider));chunk.transform.SetParent(transform,false);chunk.GetComponent<MeshFilter>().sharedMesh=mesh;chunk.GetComponent<MeshCollider>().sharedMesh=mesh;chunk.GetComponent<MeshRenderer>().sharedMaterial=terrainMaterial;
            }
            var landscape=new WaterLandscape(state.Seed,CornerHeight,state.WorldSize);
            landscape.Build((x,z)=>TerrainTint(x,z).linear,TerrainNormal,out var backdrop,out var water);
            AddLandscapeMesh(backdrop,terrainMaterial);
            AddLandscapeMesh(water,waterMaterial).shadowCastingMode=ShadowCastingMode.Off;
            var gate=state.Buildings.FirstOrDefault(b=>b.Kind==BuildingKind.Gate);
            foreach(var item in landscape.ExteriorScenery)
            {
                var p=item.position;
                if(gate!=null&&p.x<0&&Mathf.Abs(p.z-gate.Access.Y*4)<8)continue;
                uint hash=item.hash;
                bool rock=p.y>25||item.slope<.82f||hash%13==0;
                bool tree=!rock&&p.y>1.65f&&hash%4<=1;
                int model=rock?21+(int)(hash%3):tree?treeModels[(hash>>10)%6]:p.y<1.65f?32:hash%5==0?28:27;
                float scale=tree?.8f+hash%41*.012f:.7f+hash%33*.022f;
                var pos=LocalPoint(p-Vector3.up*.03f);
                var key=new CellPos(Mathf.FloorToInt(p.x/64),Mathf.FloorToInt(p.z/64));
                AddScenery(model,pos,hash,scale,SceneryTileModels(exteriorSceneryTiles,key,pos));
            }
        }
        private MeshRenderer AddLandscapeMesh(Mesh mesh,Material material)
        {
            meshes.Add(mesh);
            var obj=new GameObject(mesh.name,typeof(MeshFilter),typeof(MeshRenderer));
            obj.transform.SetParent(transform,false);
            obj.GetComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=obj.GetComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            return renderer;
        }
#if UNITY_EDITOR || VL_INTERNAL_BUILD
        internal (int trees,int grass,int rocks) ExteriorSceneryCounts()
        {
            int trees=0,grass=0,rocks=0;
            foreach(var tile in exteriorSceneryTiles.Values)
                foreach(var group in tile.Models)
                    if(group.Key>=27)grass+=group.Value.Count;
                    else if(group.Key>=21&&group.Key<=23)rocks+=group.Value.Count;
                    else trees+=group.Value.Count;
            return (trees,grass,rocks);
        }
#endif
        private float CornerHeight(int x,int y)
        {
            if(townCornerHeights!=null&&x>=0&&y>=0&&x<=state.WorldSize&&y<=state.WorldSize)return townCornerHeights[y*(state.WorldSize+1)+x];return CornerHeightRaw(x,y);
        }
        private float CornerHeightRaw(int x,int y)
        {
            float total=0;for(int dy=-1;dy<=0;dy++)for(int dx=-1;dx<=0;dx++){int sx=Mathf.Clamp(x+dx,0,state.WorldSize-1),sy=Mathf.Clamp(y+dy,0,state.WorldSize-1);total+=state.Cells[sy*state.WorldSize+sx].HeightDm*.1f;}return total*.25f;
        }
        private void OnDestroy(){ClearUltraViews();highDetail?.Dispose();freightArt?.Dispose();if(fireOutlineMesh!=null)Destroy(fireOutlineMesh);foreach(var mesh in meshes)Destroy(mesh);foreach(var mat in createdMaterials)Destroy(mat);}
    }
}
