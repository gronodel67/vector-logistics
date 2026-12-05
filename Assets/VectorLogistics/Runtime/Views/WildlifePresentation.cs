using System;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using VectorLogistics.Core;

namespace VectorLogistics.Runtime
{
    public sealed partial class WorldView
    {
        private WildlifePresentation wildlife;
        internal WildlifePresentation Wildlife=>wildlife;
        internal PresentationTraffic.Box? WildlifePreview {get;private set;}

        private void UpdateWildlifePreview(CellPos cell,BuildingKind kind,int rotation,bool valid)
        {
            WildlifePreview=null;
            if(wildlife==null||!valid||!state.InBounds(cell))return;
            var definition=presentationConfig.Definition(kind);
            if(definition==null)return;
            float yaw=-rotation*90;
            var center=Quaternion.Euler(0,yaw,0)*new Vector3((definition.Width-1)*2,0,(definition.Height-1)*2);
            WildlifePreview=new PresentationTraffic.Box{Center=new Vector2(cell.X*4+center.x,cell.Y*4+center.z),
                Half=new Vector2(definition.Width*2,definition.Height*2),Yaw=yaw,Bottom=-100,Top=500};
        }

        internal void EnableWildlife()
        {
#if UNITY_EDITOR || VL_INTERNAL_BUILD
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"--m0-no-wildlife")>=0)return;
#endif
            if(SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null&&viewCamera!=null)
            {
                wildlife=new WildlifePresentation(this,viewCamera);
                wildlife.Initialize(state);
            }
        }

        internal void ApplyWildlifeQuality(GraphicsPreset quality)
        {
            if(wildlife!=null)wildlife.SetQuality(quality,ultraCatalog);
        }

        internal bool WildlifeGround(Vector2 point,out float height)
        {
            var cell=new CellPos(Mathf.RoundToInt(point.x*.25f),Mathf.RoundToInt(point.y*.25f));
            height=GroundHeight(LocalPoint(new Vector3(point.x,0,point.y)));
            if(!state.InBounds(cell)||EventRules.ClosedCell(state,cell))return false;
            var surface=state.Cells[state.Index(cell)].Surface;
            return (surface==Surface.Ground||surface==Surface.Forest)&&height>.1f;
        }

        internal void WildlifeScenery(Action<PresentationTraffic.Box> add)
        {
            foreach(var group in SceneryGroups(_=>true))
            {
                bool tree=group.Key==11||group.Key>=19&&group.Key<=23;
                if(!tree&&(group.Key<24||group.Key>26))continue;
                var geometry=content.Models[group.Key].GetComponent<VisualGeometry>();
                foreach(var matrix in group.Value)
                {
                    var source=geometry.Body;
                    var center=matrix.MultiplyPoint3x4(source.center);
                    var extents=source.extents;
                    var x=matrix.MultiplyVector(new Vector3(extents.x,0,0));
                    var y=matrix.MultiplyVector(new Vector3(0,extents.y,0));
                    var z=matrix.MultiplyVector(new Vector3(0,0,extents.z));
                    var extent=new Vector3(Mathf.Abs(x.x)+Mathf.Abs(y.x)+Mathf.Abs(z.x),
                        Mathf.Abs(x.y)+Mathf.Abs(y.y)+Mathf.Abs(z.y),Mathf.Abs(x.z)+Mathf.Abs(y.z)+Mathf.Abs(z.z));
                    add(traffic.ToLocalSolid(new Bounds(center,extent*2)));
                }
            }
        }
    }

    internal sealed class WildlifePresentation
    {
        private const float StepLimit=.05f,SiteRadius=4.5f;
        private static readonly ProfilerMarker FrameMarker=new ProfilerMarker("VectorLogistics.Wildlife");
        private static readonly float[] Detours={0,45,-45,90,-90,135,-135,180};
        private enum Mode { Rest,Forage,Walk,Trot,Turn,Alert,Takeoff,Flight,Glide,Land }
        private sealed class Animal
        {
            internal bool Crow,Active,Leaving,HasGoal,HasDetour;
            internal Vector3 Position,Goal,Detour,Home;
            internal float Yaw,Age,Phase,Retry,Wait,Speed,Frame;
            internal Mode Mode;
            internal WildlifeRig Rig;
            internal long SoundEntity;
            internal uint SoundRandom;
            internal float NextCall,NextHoof,NextGraze,NextAlert;
            internal bool TakeoffSound;
            internal SfxId Sound;
            internal string SoundMarker;
            internal Vector3 SoundPosition;
        }

        private readonly WorldView world;
        private readonly Camera camera;
        private readonly CameraController cameraController;
        private readonly Animal[] animals=new Animal[12];
        private readonly List<Vector2> sites=new List<Vector2>();
        private readonly Dictionary<Vector2Int,List<PresentationTraffic.Box>> scenery=new Dictionary<Vector2Int,List<PresentationTraffic.Box>>();
        private readonly Dictionary<Vector2Int,List<PresentationTraffic.Box>> accesses=new Dictionary<Vector2Int,List<PresentationTraffic.Box>>();
        private readonly Plane[] frustum=new Plane[6];
        private readonly GameObject[] prefabs=new GameObject[2];
        private uint random;
        private uint soundSeed;
        private long soundLife;
        private float soundTime,nextCrowCall;
        private int birdLimit,deerLimit,next,geometrySignature;
        private bool hasSignature;
        private float refresh;
        internal int Spawned,Reached,Detoured,Blocked,Removed,Checked,Exited,Intersections;
        internal int ActiveCrows { get;private set; }
        internal int ActiveDeer { get;private set; }
        internal int Peak { get;private set; }
        internal int HabitatCount=>sites.Count;
        internal int ClipMaskCrow,ClipMaskDeer;

#if UNITY_EDITOR || VL_INTERNAL_BUILD
        private readonly bool measure=Array.IndexOf(Environment.GetCommandLineArgs(),"--m0-wildlife-profile")>=0;
        internal long ProfileTicks {get;private set;}
        internal long ProfileAllocated {get;private set;}

        internal object[] Sample()
        {
            var sample=new List<object>();
            foreach(var animal in animals)
                if(animal.Active)sample.Add(new{animal.Crow,
                    position=new[]{animal.Position.x,animal.Position.y,animal.Position.z},animal.Yaw,
                    mode=animal.Mode.ToString(),animal.Phase,animal.HasGoal,animal.Leaving,animal.Wait,
                    visible=Visible(animal.Position)});
            return sample.ToArray();
        }

        internal bool Locate(bool crow,out Vector3 position)
        {
            foreach(var animal in animals)
                if(animal.Active&&animal.Crow==crow)
                {position=world.LocalPoint(animal.Position);return true;}
            position=default;return false;
        }

        internal object GeometryForAudit(bool crow)
        {
            var prefab=prefabs[crow?0:1];
            var rig=prefab.GetComponent<WildlifeRig>();
            var lods=prefab.GetComponent<LODGroup>().GetLODs();
            var rows=new List<object>();
            foreach(var lod in lods)
            {
                var skins=new List<object>();
                foreach(var renderer in lod.renderers)
                {
                    var skin=(SkinnedMeshRenderer)renderer;
                    var mesh=skin.sharedMesh;
                    ulong triangles=0;
                    for(int i=0;i<mesh.subMeshCount;i++)triangles+=mesh.GetIndexCount(i)/3;
                    var scale=skin.transform.lossyScale;
                    var bounds=skin.localBounds.size;
                    skins.Add(new{triangles,materials=skin.sharedMaterials.Length,scale=new[]{scale.x,scale.y,scale.z},
                        bounds=new[]{bounds.x,bounds.y,bounds.z},bones=skin.bones.Length,root=skin.rootBone.name,
                        texture=skin.sharedMaterial.GetTexture("_BaseMap") is Texture texture?new[]{texture.width,texture.height}:null});
                }
                rows.Add(new{threshold=lod.screenRelativeTransitionHeight,skins});
            }
            return new{crow,prefab=prefab.name,generic=!rig.Animator.avatar.isHuman,rootMotion=rig.Animator.applyRootMotion,
                clips=Array.ConvertAll(rig.Clips,clip=>new{name=WildlifeRig.ClipName(clip.name),seconds=clip.length}),lods=rows};
        }

        internal object SkinningForAudit(bool crow,out bool passed)
        {
            var prefab=prefabs[crow?0:1];
            var rig=UnityEngine.Object.Instantiate(prefab,world.transform).GetComponent<WildlifeRig>();
            rig.transform.localPosition=new Vector3(-1000,0,-1000);
            var lods=rig.GetComponent<LODGroup>().GetLODs();
            var mesh=new Mesh();
            var clips=new List<object>();
            passed=true;
            try
            {
                for(int clip=0;clip<rig.Clips.Length;clip++)
                {
                    var rows=new List<object>();
                    for(int lod=0;lod<lods.Length;lod++)
                    foreach(var renderer in lods[lod].renderers)
                    {
                        var skin=(SkinnedMeshRenderer)renderer;
                        var scale=skin.transform.lossyScale;
                        bool coversPose=true;
                        float minY=float.PositiveInfinity,maxY=float.NegativeInfinity,maxMovement=0,rootMovement=0;
                        var poseMin=Vector3.one*float.PositiveInfinity;
                        var poseMax=Vector3.one*float.NegativeInfinity;
                        Vector3[] first=null;
                        Vector3 root=Vector3.zero;
                        for(int sample=0;sample<=8;sample++)
                        {
                            rig.Pose(clip,sample/8f,.2f);
                            skin.BakeMesh(mesh,false);
                            var envelope=skin.bounds;
                            envelope.Expand(.002f);
                            var vertices=mesh.vertices;
                            if(first==null){first=vertices;root=skin.rootBone.position;}
                            rootMovement=Mathf.Max(rootMovement,Vector3.Distance(root,skin.rootBone.position));
                            for(int i=0;i<vertices.Length;i++)
                            {
                                var vertex=vertices[i];
                                var worldVertex=skin.transform.TransformPoint(vertex);
                                coversPose&=envelope.Contains(worldVertex);
                                poseMin=Vector3.Min(poseMin,vertex);
                                poseMax=Vector3.Max(poseMax,vertex);
                                maxMovement=Mathf.Max(maxMovement,Vector3.Distance(first[i],vertex));
                                var y=rig.transform.InverseTransformPoint(worldVertex).y;
                                minY=Mathf.Min(minY,y);maxY=Mathf.Max(maxY,y);
                            }
                        }
                        bool unitScale=(scale-Vector3.one).sqrMagnitude<.000001f;
                        bool valid=first.Length>0&&coversPose&&unitScale&&rootMovement<.005f&&maxMovement>.001f;
                        passed&=valid;
                        rows.Add(new{lod,vertices=first.Length,coversPose,unitScale,rootMovement,maxMovement,minY,maxY,
                            poseMin=new[]{poseMin.x,poseMin.y,poseMin.z},poseMax=new[]{poseMax.x,poseMax.y,poseMax.z},valid});
                    }
                    clips.Add(new{clip=WildlifeRig.ClipName(rig.Clips[clip].name),lods=rows});
                }
            }
            finally
            {
                rig.gameObject.SetActive(false);
                rig.Release();
                UnityEngine.Object.Destroy(rig.gameObject);
                UnityEngine.Object.Destroy(mesh);
            }
            return new{crow,prefab=prefab.name,passed,samplesPerClip=9,clips};
        }

        internal static bool PositiveControl()
        {
            var index=new Dictionary<Vector2Int,List<PresentationTraffic.Box>>();
            var obstacle=new PresentationTraffic.Box{Center=new Vector2(9,8),Half=new Vector2(1,2),Yaw=20,Top=2};
            Index(index,obstacle);
            var animal=new PresentationTraffic.Box{Center=new Vector2(10,9),Half=new Vector2(.2f,.62f),Yaw=65,Top=1};
            bool overlapping=Hits(index,animal,0);
            animal.Center+=Vector2.one*5;
            return overlapping&&!Hits(index,animal,0);
        }

        internal bool StartDetourFixture(bool alert=false)
        {
            fixtureObstacle=null;
            foreach(var animal in animals)Deactivate(animal);
            var deer=animals[8];
            foreach(var site in sites)
            {
                var start=new Vector3(site.x,0,site.y);
                start.y=Ground(start);
                foreach(float yaw in new[]{0f,90f,180f,270f})
                {
                    var direction=Quaternion.Euler(0,yaw,0)*Vector3.forward;
                    var goal=start+direction*4.5f;
                    goal.y=Ground(goal);
                    if(!Traverse(deer,start,yaw,goal,yaw,true,true))continue;
                    deer.Active=true;deer.Position=deer.Home=start;deer.Yaw=yaw;
                    var obstruction=start+direction*1.9f;
                    fixtureObstacle=new PresentationTraffic.Box{Center=Flat(obstruction),Half=new Vector2(.19f,.24f),
                        Bottom=-100,Top=500,Yaw=yaw+20};
                    if(Traverse(deer,start,yaw,goal,yaw,true,true)||!TryDetour(deer,yaw,false,goal))
                    {
                        fixtureObstacle=null;
                        Deactivate(deer);
                        continue;
                    }
                    deer.Goal=goal;deer.HasGoal=deer.HasDetour=!alert;
                    deer.Retry=1f;deer.Age=deer.Phase=0;deer.Mode=Mode.Rest;
                    BeginSoundLife(deer);
                    return true;
                }
            }
            return false;
        }

        internal bool RunSuddenObstacleFixture(GameState snapshot)
        {
            foreach(var animal in animals)
            {
                if(!animal.Active)continue;
                var cell=new CellPos(Mathf.RoundToInt(animal.Position.x*.25f),Mathf.RoundToInt(animal.Position.z*.25f));
                var terrain=snapshot.Cells[snapshot.Index(cell)];
                var changed=terrain;
                changed.Surface=Surface.Water;
                snapshot.Cells[snapshot.Index(cell)]=changed;
                int removed=Removed;
                fixtureObstacle=null;
                try
                {
                    Step(StepLimit,false,0);
                    Step(.2f,false,0);
                    foreach(var nextAnimal in animals)
                        if(nextAnimal.Active&&Mathf.RoundToInt(nextAnimal.Position.x*.25f)==cell.X&&
                            Mathf.RoundToInt(nextAnimal.Position.z*.25f)==cell.Y)return false;
                    return Removed==removed+1;
                }
                finally{snapshot.Cells[snapshot.Index(cell)]=terrain;}
            }
            return false;
        }

        internal bool RunMotionSettingFixture()
        {
            foreach(var animal in animals)
            {
                if(!animal.Active)continue;
                var at=animal.Position;
                Step(StepLimit,false,1);
                if(!animal.Active||animal.Position!=at)return false;
                Step(StepLimit,false,2);
                var phase=animal.Phase;
                Step(StepLimit,false,2);
                return animal.Active&&animal.Position==at&&animal.Phase==phase&&animal.Mode==Mode.Rest;
            }
            return false;
        }
#endif
        private PresentationTraffic.Box? fixtureObstacle;

        internal WildlifePresentation(WorldView world,Camera camera)
        {
            this.world=world;this.camera=camera;cameraController=camera.GetComponent<CameraController>();
            for(int i=0;i<animals.Length;i++)animals[i]=new Animal{Crow=i<8};
        }

        internal void Initialize(GameState snapshot)
        {
            random=(snapshot.Seed^0x9e3779b9u)|1u;
            soundSeed=snapshot.Seed^0x852d4a19u;
            world.WildlifeScenery(box=>Index(scenery,box));
            RefreshGeometry(snapshot);
            int stride=3;
            for(int z=2;z<snapshot.WorldSize-2;z+=stride)
            for(int x=2;x<snapshot.WorldSize-2;x+=stride)
            {
                var cell=new CellPos(x,z);
                if(snapshot.Cells[snapshot.Index(cell)].Surface!=Surface.Ground)continue;
                bool forest=false;
                for(int dz=-2;dz<=2&&!forest;dz++)
                for(int dx=-2;dx<=2&&!forest;dx++)
                    forest=snapshot.Cells[snapshot.Index(new CellPos(x+dx,z+dz))].Surface==Surface.Forest;
                if(forest)sites.Add(new Vector2(x*4+(Roll()-.5f)*2,z*4+(Roll()-.5f)*2));
            }
        }

        private static void Index(Dictionary<Vector2Int,List<PresentationTraffic.Box>> index,PresentationTraffic.Box box)
        {
            float radius=box.Half.magnitude;
            for(int x=Bin(box.Center.x-radius);x<=Bin(box.Center.x+radius);x++)
            for(int y=Bin(box.Center.y-radius);y<=Bin(box.Center.y+radius);y++)
            {
                var key=new Vector2Int(x,y);
                if(!index.TryGetValue(key,out var items))index.Add(key,items=new List<PresentationTraffic.Box>());
                items.Add(box);
            }
        }

        internal void RefreshGeometry(GameState snapshot)
        {
            int signature=snapshot.GraphVersion.GetHashCode();
            unchecked
            {
                foreach(var building in snapshot.Buildings)
                    signature=signature*31+building.Access.GetHashCode()+(int)building.Stage*17+building.Id.GetHashCode();
            }
            if(hasSignature&&signature==geometrySignature)return;
            geometrySignature=signature;hasSignature=true;
            foreach(var items in accesses.Values)items.Clear();
            foreach(var building in snapshot.Buildings)
            {
                if(building.Stage==Stage.Cancelled)continue;
                float margin=building.Kind==BuildingKind.Camp||building.Kind==BuildingKind.Gate?14:2;
                Index(accesses,new PresentationTraffic.Box{
                    Center=new Vector2(building.Access.X*4,building.Access.Y*4),Half=Vector2.one*margin,
                    Bottom=-100,Top=500});
            }
        }

        internal void SetQuality(GraphicsPreset quality,UltraCatalog catalog)
        {
            birdLimit=quality==GraphicsPreset.Low?4:quality==GraphicsPreset.Ultra?8:6;
            deerLimit=birdLimit/2;
            var crow=Resolve(WildlifeRig.Crow,"Crow");
            var deer=Resolve(WildlifeRig.Deer,"RoeDeer");
            if(crow==prefabs[0]&&deer==prefabs[1])return;
            DiscardSounds();
            ReleaseViews();
            prefabs[0]=crow;prefabs[1]=deer;
            foreach(var animal in animals)
                if(animal.Active)Show(animal,0);

            GameObject Resolve(string id,string species)
            {
                if(quality!=GraphicsPreset.Ultra)return Resources.Load<GameObject>("Wildlife/"+species+"-"+quality+"-View");
                if(catalog!=null&&catalog.TryGet(id,out var visual)&&IsReady(visual.Prefab,id))return visual.Prefab;
                throw new InvalidOperationException("Wildlife prefab unavailable: "+id);
            }
        }

        internal void ReleaseViews()
        {
            prefabs[0]=prefabs[1]=null;
            foreach(var animal in animals)
            {
                if(animal.Rig!=null)
                {
                    animal.Rig.gameObject.SetActive(false);
                    animal.Rig.Release();
                    UnityEngine.Object.Destroy(animal.Rig.gameObject);
                    animal.Rig=null;
                }
            }
        }

        internal bool Ready=>IsReady(prefabs[0],WildlifeRig.Crow)&&IsReady(prefabs[1],WildlifeRig.Deer);

        private static bool IsReady(GameObject prefab,string id)=>prefab!=null&&
            prefab.TryGetComponent<WildlifeRig>(out var rig)&&rig.IsReady(id);

        private static Vector2 Flat(Vector3 p)=>new Vector2(p.x,p.z);
        private static int Bin(float value)=>Mathf.FloorToInt(value*.125f);
        private float Roll()
        {
            random^=random<<13;random^=random>>17;random^=random<<5;
            return (random&0xffffff)/16777216f;
        }

        private bool Visible(Vector3 at)
        {
            return GeometryUtility.TestPlanesAABB(frustum,new Bounds(world.LocalPoint(at),Vector3.one*2));
        }

        private static float Heading(Vector3 delta)=>Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg;

        private static Vector2 HalfSize(Animal animal,bool grounded,bool wingsOpening=false)=>animal.Crow
            ?new Vector2(grounded&&!wingsOpening&&animal.Mode!=Mode.Takeoff&&animal.Mode!=Mode.Land?.31f:.51f,.45f)
            :new Vector2(.25f,.79f);

        private bool Free(Animal animal,Vector3 position,float yaw,bool grounded,float setback,bool predict,float padding,bool wingsOpening=false)
        {
            Checked++;
            var at=Flat(position);
            var half=HalfSize(animal,grounded,wingsOpening)+Vector2.one*padding;
            var box=new PresentationTraffic.Box{Center=at,Half=half,Yaw=yaw,
                Bottom=position.y-(grounded?.08f:3.55f),Top=position.y+(animal.Crow?.62f:1.20f)+padding};
            if(grounded)
            {
                if(!world.WildlifeGround(at,out float height))return false;
                var right=box.Right*half.x;var forward=box.Forward*half.y;
                for(int i=0;i<4;i++)
                {
                    var foot=at+((i&1)==0?right:-right)+((i&2)==0?forward:-forward);
                    if(!world.WildlifeGround(foot,out float support)||Mathf.Abs(support-height)>.30f)return false;
                }
                if(Hits(accesses,box,Mathf.Max(0,setback-2)))return false;
                if(predict&&world.WildlifePreview is PresentationTraffic.Box ghost&&box.Overlaps(ghost,1.25f))return false;
            }
            if(fixtureObstacle.HasValue&&box.Overlaps(fixtureObstacle.Value,.04f)||
                Hits(scenery,box,.04f)||world.Traffic.WildlifeBlocked(box,grounded,setback,predict))return false;
            foreach(var other in animals)
            {
                if(!other.Active||other==animal||Mathf.Abs(other.Position.y-position.y)>1.1f)continue;
                float spacing=animal.Crow&&other.Crow?1.4f:1.5f;
                if((Flat(other.Position)-at).sqrMagnitude<(spacing+padding)*(spacing+padding))return false;
            }
            return true;
        }

        private static bool Hits(Dictionary<Vector2Int,List<PresentationTraffic.Box>> index,PresentationTraffic.Box box,float margin)
        {
            float radius=box.Half.magnitude+margin;
            for(int x=Bin(box.Center.x-radius);x<=Bin(box.Center.x+radius);x++)
            for(int y=Bin(box.Center.y-radius);y<=Bin(box.Center.y+radius);y++)
                if(index.TryGetValue(new Vector2Int(x,y),out var items))
                    foreach(var item in items)if(box.Overlaps(item,margin))return true;
            return false;
        }

        private float Ground(Vector3 local)=>world.GroundHeight(world.LocalPoint(local));

        private bool Traverse(Animal animal,Vector3 from,float yaw,Vector3 to,float endYaw,bool ground,bool predict)
        {
            float length=Vector3.Distance(from,to);
            float angular=Mathf.Abs(Mathf.DeltaAngle(yaw,endYaw));
            int steps=Mathf.Max(1,Mathf.CeilToInt(Mathf.Max(length/.40f,angular/12)));
            float pad=(length+angular*Mathf.Deg2Rad*HalfSize(animal,ground).magnitude)/(2*steps);
            float lastHeight=from.y;
            for(int i=0;i<=steps;i++)
            {
                float t=(float)i/steps;
                var pos=Vector3.Lerp(from,to,t);
                if(ground)
                {
                    pos.y=Ground(pos);
                    if(Mathf.Abs(pos.y-lastHeight)>.27f)return false;
                    lastHeight=pos.y;
                }
                if(!Free(animal,pos,Mathf.LerpAngle(yaw,endYaw,t),ground,0,predict,pad))return false;
            }
            return true;
        }

        internal void Step(float delta,bool paused,int motion)
        {
            if(paused){DiscardSounds();return;}
            if(delta<=0||prefabs[0]==null||prefabs[1]==null)return;
#if UNITY_EDITOR || VL_INTERNAL_BUILD
            long start=measure?System.Diagnostics.Stopwatch.GetTimestamp():0;
            long allocated=measure?GC.GetAllocatedBytesForCurrentThread():0;
#endif
            using(FrameMarker.Auto())
            {
                GeometryUtility.CalculateFrustumPlanes(camera,frustum);
                float dt=Mathf.Min(delta,.20f);
                refresh-=dt;
                if(refresh<=0)
                {
                    refresh=.15f;
                    if(!fixtureObstacle.HasValue)UpdatePool(motion);
                }
                int steps=Mathf.CeilToInt(dt/StepLimit);
                float slice=dt/steps;
                float frameStart=soundTime;
                foreach(var animal in animals)
                {
                    for(int step=0;step<steps&&animal.Active;step++)
                    {
                        soundTime=frameStart+(step+1)*slice;
                        var mode=animal.Mode;
                        float phase=animal.Phase;
                        var position=animal.Position;
                        Advance(animal,slice,motion);
                        if(animal.Active)CaptureSound(animal,mode,phase,position,motion);
                    }
                    if(animal.Active)Show(animal,dt);
                }
                soundTime=frameStart+dt;
            }
#if UNITY_EDITOR || VL_INTERNAL_BUILD
            if(measure)
            {
                ProfileAllocated+=GC.GetAllocatedBytesForCurrentThread()-allocated;
                ProfileTicks+=System.Diagnostics.Stopwatch.GetTimestamp()-start;
            }
#endif
        }

        private void UpdatePool(int motion)
        {
            var focus=Flat(world.transform.InverseTransformPoint(cameraController.Target));
            float range=Mathf.Clamp(cameraController.Distance*1.1f,38,190);
            int crows=0,deer=0;
            foreach(var animal in animals)
            {
                if(!animal.Active)continue;
                int count=animal.Crow?++crows:++deer;
                int cap=animal.Crow?(motion>0?Mathf.Max(2,birdLimit-2):birdLimit):
                    (motion>0?Mathf.Max(1,deerLimit-1):deerLimit);
                bool distant=(Flat(animal.Position)-focus).sqrMagnitude>(range+40)*(range+40);
                if((distant||count>cap)&&!Visible(animal.Position)){Deactivate(animal);Exited++;continue;}
                if(count>cap)animal.Leaving=true;
            }
            ActiveCrows=0;ActiveDeer=0;
            foreach(var animal in animals)if(animal.Active){if(animal.Crow)ActiveCrows++;else ActiveDeer++;}
            for(int attempt=0;attempt<2;attempt++)
            {
                bool crow=(next++&1)==0;
                int limit=crow?birdLimit:deerLimit;
                if(motion>0)limit=Mathf.Max(crow?2:1,limit-(crow?2:1));
                if((crow?ActiveCrows:ActiveDeer)>=limit)continue;
                TrySpawn(crow,focus,range,limit,motion);
            }
            Peak=Mathf.Max(Peak,ActiveCrows+ActiveDeer);
        }

        private void TrySpawn(bool crow,Vector2 focus,float range,int limit,int motion)
        {
            int site=-1;
            Vector3 chosen=default;
            float best=range*range;
            // The habitat list is fixed; evaluate a rotating small batch per update.
            if(sites.Count==0)return;
            int start=(int)(Roll()*sites.Count);
            Animal first=null;
            foreach(var animal in animals)
                if(animal.Crow==crow&&!animal.Active){first=animal;break;}
            if(first==null)return;
            for(int probe=0;probe<Mathf.Min(28,sites.Count);probe++)
            {
                int index=(start+probe)%sites.Count;
                var p=sites[index];
                float distance=(p-focus).sqrMagnitude;
                if(distance>=best)continue;
                var at=new Vector3(p.x,0,p.y);at.y=Ground(at);
                if(Visible(at)||!Free(first,at,0,true,8,true,0))continue;
                chosen=at;best=distance;site=index;
            }
            if(site<0)return;
            int count=crow?Mathf.Min(motion==0?4:2,limit-ActiveCrows):Mathf.Min(2,limit-ActiveDeer);
            int spawned=0;
            foreach(var animal in animals)
            {
                if(animal.Active||animal.Crow!=crow)continue;
                var at=chosen+new Vector3(spawned%2*1.7f,0,spawned/2*1.8f);
                at.y=Ground(at);
                float yaw=Roll()*360;
                if(Visible(at)||!Free(animal,at,yaw,true,8,true,0))break;
                animal.Active=true;animal.Position=animal.Home=at;animal.Yaw=yaw;
                animal.Retry=1+Roll()*2;animal.Leaving=animal.HasGoal=animal.HasDetour=false;
                animal.Age=animal.Phase=0;animal.Mode=Mode.Rest;
                BeginSoundLife(animal);
                Spawned++;spawned++;
                if(crow)ActiveCrows++;else ActiveDeer++;
                if(spawned==count)break;
            }
        }

        private static void SetMode(Animal animal,Mode mode)
        {
            if(animal.Mode==mode)return;
            animal.Mode=mode;animal.Age=animal.Phase=0;
        }

        private void BeginSoundLife(Animal animal)
        {
            animal.SoundEntity=long.MinValue+(++soundLife);
            animal.SoundRandom=(soundSeed^unchecked((uint)soundLife*0x9e3779b9u))|1u;
            animal.NextCall=soundTime+CallInterval(animal);
            animal.NextHoof=animal.NextGraze=animal.NextAlert=soundTime;
            animal.TakeoffSound=false;
            animal.Sound=SfxId.None;
        }

        private static float CallInterval(Animal animal)
        {
            uint value=animal.SoundRandom;
            value^=value<<13;value^=value>>17;value^=value<<5;
            animal.SoundRandom=value;
            return 12+13*(value&0xffffff)/16777216f;
        }

        private void CaptureSound(Animal animal,Mode before,float phase,Vector3 position,int motion)
        {
            var mode=animal.Mode;
            if(mode!=before)phase=0;
            if(animal.Crow)
            {
                if(mode==Mode.Takeoff&&before!=Mode.Takeoff)animal.TakeoffSound=false;
                if(before==Mode.Takeoff&&mode==Mode.Takeoff&&!animal.TakeoffSound&&
                    animal.Phase>=.18f&&animal.Position.y>position.y+.01f)
                {
                    animal.TakeoffSound=true;
                    SetSound(animal,SfxId.wildlife_crow_takeoff,"takeoff");
                }
                else if(before==Mode.Land&&mode==Mode.Forage&&position.y>animal.Position.y+.001f)
                    SetSound(animal,SfxId.wildlife_crow_land,"touchdown");
                else if(soundTime>=animal.NextCall&&mode is Mode.Rest or Mode.Flight or Mode.Glide)
                {
                    animal.NextCall=soundTime+CallInterval(animal);
                    SetSound(animal,SfxId.wildlife_crow_call,mode==Mode.Rest?"ground-idle":"steady-flight");
                }
                return;
            }
            if(motion==2)return;
            if((mode is Mode.Walk or Mode.Trot)&&soundTime>=animal.NextHoof&&
                (animal.Position-position).sqrMagnitude>.000001f&&
                CrossedMarker(phase,animal.Phase,mode==Mode.Walk?.25f:.5f,0))
            {
                animal.NextHoof=soundTime+(mode==Mode.Walk?.35f:.25f);
                SetSound(animal,SfxId.wildlife_deer_hoof,mode==Mode.Walk?"walk-contact":"trot-contact");
            }
            else if(mode==Mode.Forage&&soundTime>=animal.NextGraze&&CrossedMarker(phase,animal.Phase,1,.35f))
            {
                animal.NextGraze=soundTime+5;
                SetSound(animal,SfxId.wildlife_deer_graze,"graze");
            }
            else if(mode==Mode.Alert&&soundTime>=animal.NextAlert&&phase<.12f&&animal.Phase>=.12f)
            {
                animal.NextAlert=soundTime+12;
                SetSound(animal,SfxId.wildlife_deer_alert,"alert");
            }
        }

        private static bool CrossedMarker(float before,float after,float interval,float offset) =>
            Mathf.FloorToInt((before-offset)/interval)<Mathf.FloorToInt((after-offset)/interval);

        private void SetSound(Animal animal,SfxId id,string marker)
        {
            if(!Visible(animal.Position))return;
            animal.Sound=id;
            animal.SoundMarker=marker;
            animal.SoundPosition=world.LocalPoint(animal.Position);
        }

        internal void DiscardSounds()
        {
            foreach(var animal in animals)animal.Sound=SfxId.None;
        }

        internal void PlaySounds(AudioPresenter audio)
        {
            foreach(var animal in animals)
                if(animal.Active&&animal.SoundEntity!=0&&Visible(animal.Position))
                    audio.TrackWildlife(animal.SoundEntity,world.LocalPoint(animal.Position));
            while(true)
            {
                Animal nearest=null;
                float score=0;
                foreach(var animal in animals)
                {
                    var id=animal.Sound;
                    if(!animal.Active||id==SfxId.None||id==SfxId.wildlife_crow_call&&soundTime<nextCrowCall||
                        !Visible(animal.Position))continue;
                    float candidate=audio.WildlifeScore(id,animal.SoundPosition);
                    if(candidate<=score)continue;
                    nearest=animal;score=candidate;
                }
                if(nearest==null)break;
                var sound=nearest.Sound;
                nearest.Sound=SfxId.None;
                if(audio.PlayWildlife(sound,nearest.SoundEntity,nearest.SoundPosition,nearest.SoundMarker)&&
                    sound==SfxId.wildlife_crow_call)nextCrowCall=soundTime+6;
            }
            audio.FadeWildlifeVoices(false);
            DiscardSounds();
        }

        private void Advance(Animal animal,float dt,int motion)
        {
            animal.Age+=dt;animal.Retry-=dt;
            var at=animal.Position;
            bool ground=animal.Mode!=Mode.Flight&&animal.Mode!=Mode.Glide&&animal.Mode!=Mode.Takeoff&&animal.Mode!=Mode.Land;
            if(animal.Leaving&&!Visible(at)){Deactivate(animal);Exited++;return;}
            if(ground&&!Free(animal,at,animal.Yaw,true,0,false,0))
            {
                Intersections++;
                Deactivate(animal);Removed++;return;
            }
            if(!ground)
            {
                Fly(animal,dt,motion);
                return;
            }
            if(motion==2&&!animal.Leaving){animal.HasGoal=animal.HasDetour=false;SetMode(animal,Mode.Rest);return;}
            bool warning=!Free(animal,at,animal.Yaw,true,0,true,0);
            if(!animal.HasGoal&&animal.Retry<=0)
            {
                animal.Retry=.6f+Roll()*.5f;
                if(animal.Crow&&motion==0&&(warning||animal.Age>2.0f)&&TryTakeoff(animal))return;
                if(animal.Leaving||warning||animal.Age>2.5f)
                    PlanGround(animal,warning);
                else if(animal.Age>1.3f)SetMode(animal,Mode.Forage);
            }
            if(!animal.HasGoal)
            {
                if(warning&&animal.Mode!=Mode.Alert){SetMode(animal,Mode.Alert);Blocked++;}
                animal.Phase+=dt*.48f;
                return;
            }
            var target=animal.HasDetour?animal.Detour:animal.Goal;
            var delta=target-at;delta.y=0;
            if(delta.sqrMagnitude<.045f)
            {
                if(animal.HasDetour)animal.HasDetour=false;
                else
                {
                    animal.HasGoal=false;Reached++;animal.Speed=0;
                    animal.Retry=1.5f+Roll()*2;SetMode(animal,Mode.Forage);
                }
                return;
            }
            float direction=Heading(delta);
            float yaw=Mathf.MoveTowardsAngle(animal.Yaw,direction,135*dt);
            float angle=Mathf.Abs(Mathf.DeltaAngle(yaw,direction));
            if(animal.Crow)animal.Speed=.7f;
            else animal.Speed=Mathf.MoveTowards(animal.Speed,warning?2.45f:Mathf.Clamp(delta.magnitude*2,.8f,1.25f),dt*3);
            var move=angle>32?Vector3.zero:Vector3.ClampMagnitude(delta,animal.Speed*dt);
            if(Traverse(animal,at,animal.Yaw,at+move,yaw,true,!warning))
            {
                animal.Position=at+move;animal.Position.y=Ground(animal.Position);animal.Yaw=yaw;
                SetMode(animal,move.sqrMagnitude==0?Mode.Turn:animal.Speed>1.4f?Mode.Trot:Mode.Walk);
                animal.Phase+=dt*(move.sqrMagnitude==0?1:animal.Speed/.92f);
                animal.Wait=0;
            }
            else
            {
                if(animal.Wait==0)Blocked++;
                animal.Wait+=dt;
                SetMode(animal,Mode.Alert);
                animal.Phase=Mathf.Min(1,animal.Phase+dt*.75f);
                if(animal.Retry<=0)
                {
                    animal.Retry=.25f;
                    animal.HasDetour=TryDetour(animal,direction,warning);
                    if(!animal.HasDetour&&animal.Wait>1.5f){animal.HasGoal=false;animal.Wait=0;}
                }
            }
        }

        private void PlanGround(Animal animal,bool warning)
        {
            var home=animal.Leaving?animal.Position:animal.Home;
            for(int ring=0;ring<2;ring++)
            for(int i=0;i<Detours.Length;i++)
            {
                float heading=(animal.Yaw+Detours[i])*Mathf.Deg2Rad;
                float radius=animal.Leaving?12:SiteRadius/(ring+1);
                var goal=home+new Vector3(Mathf.Sin(heading)*radius,0,Mathf.Cos(heading)*radius);
                if((Flat(goal)-Flat(animal.Position)).sqrMagnitude<1)continue;
                goal.y=Ground(goal);
                float yaw=Heading(goal-animal.Position);
                if(!Free(animal,goal,yaw,true,0,true,0))continue;
                if(!Traverse(animal,animal.Position,animal.Yaw,goal,yaw,true,!warning))
                {
                    if(ring>0||i>2||!TryDetour(animal,yaw,warning,goal))continue;
                    animal.HasDetour=true;
                }
                animal.Goal=goal;animal.HasGoal=true;
                if(warning)Detoured++;
                return;
            }
        }

        private bool TryDetour(Animal animal,float direction,bool warning,Vector3? destination=null)
        {
            for(int i=1;i<Detours.Length;i++)
            {
                float angle=direction+Detours[i],radians=angle*Mathf.Deg2Rad;
                var target=animal.Position+new Vector3(Mathf.Sin(radians)*2.5f,0,Mathf.Cos(radians)*2.5f);
                target.y=Ground(target);
                if(!Traverse(animal,animal.Position,animal.Yaw,target,angle,true,!warning))continue;
                if(destination.HasValue&&!Traverse(animal,target,angle,destination.Value,Heading(destination.Value-target),true,true))continue;
                animal.Detour=target;Detoured++;
                return true;
            }
            return false;
        }

        private bool TryTakeoff(Animal animal)
        {
            var at=animal.Position;
            // The first meters share the checked clearing with the landing approach.
            for(int i=1;i<=5;i++)
            {
                var up=at+Vector3.up*i;
                if(!Free(animal,up,animal.Yaw,i<3,0,true,.2f,true))return false;
            }
            animal.Home=at;
            animal.Goal=at+Vector3.up*5;
            SetMode(animal,Mode.Takeoff);
            return true;
        }

        private void Fly(Animal animal,float dt,int motion)
        {
            var at=animal.Position;
            if(animal.Mode==Mode.Takeoff)
            {
                var nextPosition=Vector3.MoveTowards(at,animal.Goal,5.5f*dt);
                if(Free(animal,nextPosition,animal.Yaw,nextPosition.y-Ground(nextPosition)<3,0,true,.2f))
                    animal.Position=nextPosition;
                animal.Phase=Mathf.Clamp01(animal.Age*1.1f);
                if((animal.Position-animal.Goal).sqrMagnitude<.01f)SetMode(animal,Mode.Flight);
                return;
            }
            if(animal.Mode==Mode.Land)
            {
                var nextPosition=Vector3.MoveTowards(at,animal.Home,5.2f*dt);
                if(!Free(animal,nextPosition,animal.Yaw,nextPosition.y-animal.Home.y<3,0,true,.2f))
                {SetMode(animal,Mode.Flight);return;}
                animal.Position=nextPosition;animal.Phase=Mathf.Clamp01(animal.Age);
                if((animal.Position-animal.Home).sqrMagnitude<.01f)
                {
                    animal.Position=animal.Home;animal.HasGoal=false;
                    animal.Retry=2.2f;SetMode(animal,Mode.Forage);Reached++;
                }
                return;
            }
            var toward=animal.Home-at;toward.y=0;
            bool landing=motion==2||animal.Age>9;
            if(landing&&toward.sqrMagnitude<.06f&&Free(animal,animal.Home,animal.Yaw,true,0,true,0))
            {SetMode(animal,Mode.Land);return;}
            float direction=landing?Heading(toward):animal.Yaw+dt*35;
            for(int i=0;i<Detours.Length;i++)
            {
                float yaw=Mathf.MoveTowardsAngle(animal.Yaw,direction+Detours[i],100*dt);
                float angle=yaw*Mathf.Deg2Rad;
                float speed=motion>0?5.4f:6.4f;
                var heading=new Vector3(Mathf.Sin(angle),0,Mathf.Cos(angle));
                if(landing&&i==0)
                    speed=Mathf.Min(toward.magnitude/dt,speed*Mathf.Clamp01(1-Mathf.Abs(Mathf.DeltaAngle(yaw,direction))/45));
                var point=at+heading*dt*speed;
                point.y=Mathf.MoveTowards(at.y,Ground(point)+(landing?5.2f:8+Mathf.Sin(animal.Age*.55f)*2),dt*4);
                if(!Traverse(animal,at,animal.Yaw,point,yaw,false,true))continue;
                animal.Position=point;animal.Yaw=yaw;
                animal.Phase+=dt*(animal.Mode==Mode.Glide?.48f:1.7f);
                if(!landing&&animal.Mode==Mode.Flight&&animal.Age>2.7f)animal.Mode=Mode.Glide;
                if(i>0)Detoured++;
                return;
            }
            Blocked++;
        }

        private void Show(Animal animal,float delta)
        {
            if(animal.Rig==null)
                animal.Rig=UnityEngine.Object.Instantiate(prefabs[animal.Crow?0:1],world.transform).GetComponent<WildlifeRig>();
            animal.Rig.transform.SetLocalPositionAndRotation(animal.Position,Quaternion.Euler(0,animal.Yaw,0));
            if(!animal.Rig.gameObject.activeSelf)animal.Rig.gameObject.SetActive(true);
            int clip=animal.Crow?CrowClip(animal.Mode):DeerClip(animal.Mode);
            if(animal.Crow)ClipMaskCrow|=1<<clip;else ClipMaskDeer|=1<<clip;
            animal.Frame+=delta;
            if(delta==0||animal.Frame>=.034f||Visible(animal.Position))
            {
                bool transition=animal.Mode==Mode.Takeoff||animal.Mode==Mode.Land||animal.Mode==Mode.Alert;
                float phase=transition?Mathf.Clamp01(animal.Phase):Mathf.Repeat(animal.Phase,1);
                animal.Rig.Pose(clip,phase,animal.Frame);
                animal.Frame=0;
            }
        }

        private static int CrowClip(Mode mode)=>mode switch
        {
            Mode.Forage=>1,Mode.Flight=>2,Mode.Glide=>3,Mode.Takeoff=>4,Mode.Land=>5,_=>0
        };

        private static int DeerClip(Mode mode)=>mode switch
        {
            Mode.Forage=>1,Mode.Walk=>2,Mode.Trot=>3,Mode.Alert=>4,Mode.Turn=>5,_=>0
        };

        private static void Deactivate(Animal animal)
        {
            animal.Active=false;animal.HasGoal=false;animal.HasDetour=false;animal.Wait=animal.Frame=0;
            animal.Sound=SfxId.None;
            if(animal.Rig!=null)animal.Rig.gameObject.SetActive(false);
        }
    }
}
