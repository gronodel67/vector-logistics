using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using VectorLogistics.Core;

namespace VectorLogistics.Runtime
{
    public sealed class BuildingPreviewView : MonoBehaviour
    {
        private readonly Dictionary<BuildingKind,GameObject> ghosts=new Dictionary<BuildingKind,GameObject>();
        private readonly Dictionary<BuildingKind,List<CellPos>[]> footprints=new Dictionary<BuildingKind,List<CellPos>[]>();
        private readonly List<LineRenderer> lines=new List<LineRenderer>();
        private Material volume,lineMaterial;
        private M0Content content;private WorldView world;private GameConfig config;
        private UltraCatalog ultraCatalog;
        private FreightArt townArt;private GameObject active;private LineRenderer entrance,cross;
        private int footprintCount;
        private CellPos previous;private int previousRotation=-1;private BuildingKind previousKind;
        public bool Visible=>active!=null&&active.activeSelf;
        public Transform Model=>active==null?null:active.transform;
        internal void SetUltraCatalog(UltraCatalog catalog)
        {
            if(ultraCatalog==catalog)return;
            var old=ultraCatalog;
            ultraCatalog=catalog;
            bool wasVisible=Visible;
            foreach(var kind in ghosts.Keys.ToArray())
            {
                string id=$"building.{kind}.Default.Ready";
                if((catalog==null||!catalog.TryGet(id,out _))&&(old==null||!old.TryGet(id,out _)))continue;
                var ghost=ghosts[kind];
                ghost.SetActive(false);Destroy(ghost);ghosts.Remove(kind);
                if(active==ghost)active=null;
            }
            if(wasVisible&&active==null)Show(previous,previousKind,previousRotation,previousValid);
        }

        private bool previousValid;
        public void Initialize(M0Content data,WorldView view,GameConfig definitions)
        {
            content=data;world=view;config=definitions;
            foreach(var kind in new[]{BuildingKind.Warehouse,BuildingKind.Bunkhouse,BuildingKind.Mine,BuildingKind.Steelworks}.Concat(config.Town==null?System.Array.Empty<BuildingKind>():new[]{BuildingKind.Residence,BuildingKind.Canteen,BuildingKind.Shop,BuildingKind.Clinic}).Concat(config.Industry==null?System.Array.Empty<BuildingKind>():config.Industry.Recipes.Select(r=>r.Building.Kind).Where(IndustryArt.HasModel)))
            {
                var rotations=new List<CellPos>[4];for(int r=0;r<4;r++)rotations[r]=PlacementValidator.Footprint(config,kind,new CellPos(),r);
                footprints.Add(kind,rotations);
            }
            volume=new Material(data.PreviewMaterial){name="Building silhouette instance"};
            lineMaterial=new Material(data.BoundaryMaterial){name="Placement outline instance"};
            entrance=Line("Access direction",.22f);cross=Line("Placement state symbol",.2f);
        }
        private LineRenderer Line(string name,float width)
        {
            var obj=new GameObject(name,typeof(LineRenderer));obj.transform.SetParent(transform,false);
            var line=obj.GetComponent<LineRenderer>();line.useWorldSpace=true;line.sharedMaterial=lineMaterial;line.widthMultiplier=width;
            line.shadowCastingMode=ShadowCastingMode.Off;line.receiveShadows=false;line.enabled=false;return line;
        }
        private GameObject Ghost(BuildingKind kind)
        {
            if(ghosts.TryGetValue(kind,out var cached))return cached;
            var root=new GameObject("Silhouette "+kind);root.transform.SetParent(transform,false);
            if(ultraCatalog!=null&&ultraCatalog.TryGet($"building.{kind}.Default.Ready",out var visual))
            {
                if(townArt==null)townArt=new FreightArt(content.WorldShader);
                var envelope=IndustryArt.HasModel(kind)?IndustryArt.Build(townArt,kind,Stage.Ready,true,out _).bounds:
                    TownRules.IsBuilding(kind)?TownArt.Build(townArt,kind,Stage.Ready,true,out _).bounds:
                    content.Models[(int)kind].GetComponent<VisualGeometry>().Body;
                Vector3 authoredSize=visual.Prefab.GetComponent<UltraEnvelope>().Size;
                float scale=Mathf.Min(envelope.size.x/authoredSize.x,envelope.size.y/authoredSize.y,envelope.size.z/authoredSize.z);
                Vector3 anchor=new Vector3(envelope.center.x,envelope.min.y,envelope.center.z);
                foreach(var renderer in visual.Prefab.GetComponent<LODGroup>().GetLODs()[0].renderers)
                {
                    var node=new GameObject("Ultra silhouette",typeof(MeshFilter),typeof(MeshRenderer));
                    node.transform.SetParent(root.transform,false);
                    node.transform.localPosition=anchor+renderer.transform.position*scale;
                    node.transform.localRotation=renderer.transform.rotation;
                    node.transform.localScale=renderer.transform.lossyScale*scale;
                    var mesh=renderer.GetComponent<MeshFilter>().sharedMesh;
                    node.GetComponent<MeshFilter>().sharedMesh=mesh;
                    var view=node.GetComponent<MeshRenderer>();
                    view.sharedMaterials=Enumerable.Repeat(volume,mesh.subMeshCount).ToArray();
                    view.shadowCastingMode=ShadowCastingMode.Off;
                    view.receiveShadows=false;
                }
                root.SetActive(false);ghosts.Add(kind,root);return root;
            }
            // Copy only render geometry from LOD0. No collider, entity ID, scripts, animation or audio.
            if(TownRules.IsBuilding(kind)||IndustryArt.HasModel(kind)){if(townArt==null)townArt=new FreightArt(content.WorldShader);var mesh=IndustryArt.HasModel(kind)?IndustryArt.Build(townArt,kind,Stage.Ready,true,out _):TownArt.Build(townArt,kind,Stage.Ready,true,out _);var node=new GameObject("Town silhouette",typeof(MeshFilter),typeof(MeshRenderer));node.transform.SetParent(root.transform,false);node.GetComponent<MeshFilter>().sharedMesh=mesh;node.GetComponent<MeshRenderer>().sharedMaterial=volume;root.SetActive(false);ghosts.Add(kind,root);return root;}
            var source=content.Models[(int)kind];
            foreach(var filter in source.GetComponentsInChildren<MeshFilter>(true))
            {
                if(filter.name.StartsWith("LOD")||filter.sharedMesh==null)continue;
                var node=new GameObject(filter.name,typeof(MeshFilter),typeof(MeshRenderer));node.transform.SetParent(root.transform,false);
                node.transform.localPosition=source.transform.InverseTransformPoint(filter.transform.position);
                node.transform.localRotation=Quaternion.Inverse(source.transform.rotation)*filter.transform.rotation;
                node.transform.localScale=filter.transform.lossyScale;
                node.GetComponent<MeshFilter>().sharedMesh=filter.sharedMesh;
                var renderer=node.GetComponent<MeshRenderer>();var mats=new Material[filter.sharedMesh.subMeshCount];for(int i=0;i<mats.Length;i++)mats[i]=volume;
                renderer.sharedMaterials=mats;renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
                renderer.lightProbeUsage=LightProbeUsage.Off;renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
            }
            root.SetActive(false);ghosts.Add(kind,root);return root;
        }
        public void Hide()
        {
            if(active!=null)active.SetActive(false);foreach(var line in lines)line.enabled=false;entrance.enabled=false;cross.enabled=false;
        }
        public void Show(CellPos cell,BuildingKind kind,int rotation,bool valid)
        {
            if(!world.InBounds(cell)||kind==BuildingKind.Road){Hide();return;}
            previousValid=valid;
            if(active!=null&&previousKind!=kind)active.SetActive(false);
            active=Ghost(kind);active.SetActive(true);active.transform.SetPositionAndRotation(world.Position(cell),world.transform.rotation*Quaternion.Euler(0,-rotation*90,0));
            if(config.Town!=null&&!TownRules.IsBuilding(kind)&&!IndustryArt.HasModel(kind))TownArt.FitLegacyLot(active.transform,config,kind,content.Models[(int)kind].GetComponent<VisualGeometry>().Body,world.Position(cell),world.transform.rotation*Quaternion.Euler(0,-rotation*90,0));
            var tint=valid?UiTheme.Accent:UiTheme.Coral;volume.color=new Color(tint.r,tint.g,tint.b,.3f);lineMaterial.color=new Color(tint.r,tint.g,tint.b,.94f);
            bool changed=!cell.Equals(previous)||rotation!=previousRotation||kind!=previousKind;
            if(changed)
            {
                var footprint=footprints[kind][rotation];footprintCount=footprint.Count;
                while(lines.Count<footprint.Count)lines.Add(Line("Footprint cell",.12f));
                for(int i=0;i<lines.Count;i++)
                {
                    var line=lines[i];line.enabled=i<footprint.Count;if(!line.enabled)continue;
                    line.loop=true;line.positionCount=4;var p=world.Position(new CellPos(cell.X+footprint[i].X,cell.Y+footprint[i].Y));
                    Vector3 Corner(float x,float z){var at=p+world.transform.TransformVector(new Vector3(x,0,z));at.y=Mathf.Max(.85f,world.GroundHeight(at))+.12f;return at;}
                    line.SetPosition(0,Corner(-1.9f,-1.9f));line.SetPosition(1,Corner(-1.9f,1.9f));line.SetPosition(2,Corner(1.9f,1.9f));line.SetPosition(3,Corner(1.9f,-1.9f));
                }
                var access=cell;int x=0,y=-1;for(int i=0;i<rotation;i++){int old=x;x=-y;y=old;}access=config.Industry!=null&&IndustryRules.Recipe(config,kind)?.Inputs.Length==0&&rotation==0?IndustryWorld.Access(cell):new CellPos(cell.X+x,cell.Y+y);
                var atAccess=world.Position(access)+Vector3.up*.22f;var forward=(world.Position(cell)-atAccess);forward.y=0;forward.Normalize();var right=new Vector3(forward.z,0,-forward.x);
                entrance.positionCount=5;entrance.SetPosition(0,atAccess-forward);entrance.SetPosition(1,atAccess+forward);entrance.SetPosition(2,atAccess+forward*.3f+right*.6f);entrance.SetPosition(3,atAccess+forward);entrance.SetPosition(4,atAccess+forward*.3f-right*.6f);
            }
            for(int i=0;i<lines.Count;i++)lines[i].enabled=i<footprintCount;
            entrance.enabled=true;cross.enabled=true;var center=active.transform.position+Vector3.up*.35f;
            var a=world.transform.TransformVector(new Vector3(.6f,0,.6f));var b=world.transform.TransformVector(new Vector3(.6f,0,-.6f));
            cross.positionCount=valid?3:5;cross.SetPosition(0,center-a);cross.SetPosition(1,valid?center-b*.3f:center+a);cross.SetPosition(2,valid?center+a:center);
            if(!valid){cross.SetPosition(3,center-b);cross.SetPosition(4,center+b);}
            previous=cell;previousRotation=rotation;previousKind=kind;
        }
        private void OnDestroy(){townArt?.Dispose();if(volume!=null)Destroy(volume);if(lineMaterial!=null)Destroy(lineMaterial);}
    }
}
