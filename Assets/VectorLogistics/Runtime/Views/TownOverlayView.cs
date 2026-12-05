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
        private GameObject townLinks;private readonly Dictionary<Color,Material> townLinksMaterials=new Dictionary<Color,Material>();
        private long townLinksSelection,townLinksTick=-1;
        public bool TownLinksEnabled {get;private set;}
        public void SetTownLinks(bool enabled,long selected)
        {TownLinksEnabled=enabled;townLinksSelection=selected;townLinksTick=-1;UpdateTownLinks();}
        public void SelectTownLinks(long selected)
        {if(townLinksSelection==selected)return;townLinksSelection=selected;townLinksTick=-1;UpdateTownLinks();}
        private void TownLine(string name,IEnumerable<Vector3> points,Color color,float width=.16f)
        {
            var line=new GameObject(name,typeof(LineRenderer)).GetComponent<LineRenderer>();line.transform.SetParent(townLinks.transform,false);
            // WorldOverlay uses the material tint, rather than vertex colours.
            // Share one material per semantic colour across the entire layer.
            if(!townLinksMaterials.TryGetValue(color,out var material)){material=new Material(routeMaterial);material.color=color;townLinksMaterials[color]=material;createdMaterials.Add(material);}
            line.sharedMaterial=material;line.widthMultiplier=width;line.startColor=line.endColor=color;line.shadowCastingMode=ShadowCastingMode.Off;
            line.positionCount=points.Count();line.SetPositions(points.ToArray());
        }
        private Vector3 LinkPoint(CellPos p)=>Position(p)+Vector3.up*.28f;
        private void TownEntry(Building house,bool full,bool occupied)
        {
            var p=LinkPoint(house.Access);var points=new List<Vector3>();int sides=occupied&&full?12:4;
            for(int i=0;i<=sides;i++){float a=i*Mathf.PI*2/sides+(occupied?0:Mathf.PI*.25f);points.Add(p+Offset(new Vector3(Mathf.Sin(a),0,Mathf.Cos(a)))*(occupied?.7f:.5f));}
            TownLine("Housing entry "+house.Id,points,!occupied?UiTheme.Muted:full?UiTheme.Accent:UiTheme.Coral,.19f);
        }
        public List<CellPos> TownAccessPath(CellPos from,CellPos to,out long cost)
        {
            var path=WalkerPathfinder.Find(state,presentationConfig,from,to);cost=0;if(path==null)return null;
            var deck=FreightSurface.Deck(state,false);var previous=from;
            foreach(var p in path){int a=deck.TryGetValue(previous,out int first)?first:state.Cells[state.Index(previous)].HeightDm;int b=deck.TryGetValue(p,out int second)?second:state.Cells[state.Index(p)].HeightDm;cost+=4000+Math.Abs(a-b)*100;previous=p;}return path;
        }
        private void TownPath(string name,CellPos from,CellPos to,Color color,bool service=false)
        {
            var path=TownAccessPath(from,to,out long cost);
            if(path!=null&&(!service||cost<=presentationConfig.Town.ServiceDistance))
                TownLine(name,new[]{from}.Concat(path).Select(LinkPoint),color);
            else
            {
                var p=LinkPoint(to);var a=Offset(new Vector3(.65f,0,.65f));var b=Offset(new Vector3(.65f,0,-.65f));
                TownLine("Broken "+name,new[]{p-a,p+a},UiTheme.Coral,.23f);TownLine("Broken cross "+name,new[]{p-b,p+b},UiTheme.Coral,.23f);
            }
        }
        private void UpdateTownLinks()
        {
            if(!TownLinksEnabled||state?.Town==null){if(townLinks!=null){Destroy(townLinks);townLinks=null;}return;}
            if(townLinksTick==state.Tick/30)return;townLinksTick=state.Tick/30;if(townLinks!=null)Destroy(townLinks);
            townLinks=new GameObject("Town access overlay");townLinks.transform.SetParent(transform,false);
            foreach(var house in state.Buildings.Where(b=>b.Stage==Stage.Ready&&TownRules.IsHousing(b.Kind)))
            {var h=state.Town.Houses.FirstOrDefault(x=>x.HouseId==house.Id);bool occupied=h?.ResidentSlots.Count>0||state.Workers.Any(w=>w.HousingId==house.Id&&state.Town.People.Any(p=>p.WorkerId==w.Id&&p.PlacedTick>0));TownEntry(house,h!=null&&h.Coverage.All(c=>c>=800),occupied);}
            var worker=state.Workers.FirstOrDefault(w=>w.Id==townLinksSelection);
            var building=state.Buildings.FirstOrDefault(b=>b.Id==townLinksSelection);
            if(worker!=null)
            {
                var home=state.Buildings.FirstOrDefault(b=>b.Id==worker.HousingId);if(home!=null)TownPath("Home path",worker.Motion.Cell,home.Access,UiTheme.Accent);
                var person=state.Town.People.First(p=>p.WorkerId==worker.Id);var job=state.Buildings.FirstOrDefault(b=>b.Id==(person.WorkplaceId!=0?person.WorkplaceId:worker.TargetId));
                if(job!=null)TownPath("Work path",worker.Motion.Cell,job.Access,UiTheme.Text);
                return;
            }
            if(building==null)return;
            if(TownRules.IsHousing(building.Kind))
            {
                foreach(var kind in new[]{BuildingKind.Canteen,BuildingKind.Shop,BuildingKind.Clinic})
                {
                    Building nearest=null;long best=long.MaxValue;
                    foreach(var provider in state.Buildings.Where(b=>b.Stage==Stage.Ready&&b.Kind==kind))
                    {if(TownAccessPath(building.Access,provider.Access,out long cost)!=null&&cost<best){nearest=provider;best=cost;}}
                    if(nearest==null)nearest=state.Buildings.Where(b=>b.Kind==kind&&b.Stage==Stage.Ready).OrderBy(b=>CellPos.Distance(b.Access,building.Access)).FirstOrDefault();
                    if(nearest!=null)TownPath(kind+" access",building.Access,nearest.Access,UiTheme.Accent,true);
                }
            }
            if(TownRules.ServiceIndex(building.Kind)>=0)
            {
                foreach(var home in state.Buildings.Where(b=>b.Stage==Stage.Ready&&TownRules.IsHousing(b.Kind)).OrderBy(b=>CellPos.Distance(b.Access,building.Access)).Take(12))
                    TownPath("Service access "+home.Id,building.Access,home.Access,UiTheme.Accent,true);
            }
        }
    }
}
