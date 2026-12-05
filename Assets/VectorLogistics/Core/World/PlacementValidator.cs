using System;
using System.Collections.Generic;
using System.Linq;
namespace VectorLogistics.Core
{
    public static class PlacementValidator
    {
        public static List<CellPos> Footprint(GameConfig config,BuildingKind kind,CellPos origin,int rotation)
        {
            if(kind==BuildingKind.FreightStation)return FreightStationLayout.Footprint(origin,rotation);
            var def=config.Definition(kind); var list=new List<CellPos>();
            for(int y=0;y<def.Height;y++) for(int x=0;x<def.Width;x++)
            {
                int dx=x,dy=y;
                for(int i=0;i<rotation;i++) { int old=dx; dx=-dy; dy=old; }
                list.Add(new CellPos(origin.X+dx,origin.Y+dy));
            }
            return list;
        }
        public static bool Occupied(GameState s,GameConfig config,CellPos p,bool road=false)
        {
            return s.Buildings.Any(b=>b.Stage!=Stage.Cancelled && !FreightRules.IsLinear(b.Kind) && b.Kind!=BuildingKind.Gate && b.Kind!=BuildingKind.RecoveryCache &&
                !(road && b.Kind==BuildingKind.FreightStation && FreightStationLayout.Apron(b.Origin,b.Rotation,p)) && Footprint(config,b.Kind,b.Origin,b.Rotation).Contains(p));
        }
        public static Reason Building(GameState s,GameConfig config,BuildingKind kind,CellPos origin,int rotation,CellPos access)
        {
            if(!(IndustryRules.CanBuild(config,kind) || kind==BuildingKind.FreightStation && s.Freight!=null) || rotation<0 || rotation>(kind==BuildingKind.FreightStation?7:3) || !s.InBounds(origin) || !s.InBounds(access)) return Reason.InvalidPlacement;
            var footprint=Footprint(config,kind,origin,rotation);
            if(EventRules.Active(s.Events?.Fire)&&(EventRules.ClosedCell(s,access)||footprint.Any(p=>EventRules.ClosedCell(s,p))))return Reason.EventFire;
            if(s.Industry==null && (kind==BuildingKind.FreightStation||s.Town!=null&&kind!=BuildingKind.Mine) && footprint.Contains(s.DepositAnchor))return Reason.InvalidPlacement;
            var recipe=IndustryRules.Recipe(config,kind);
            bool extraction=recipe!=null && recipe.Inputs.Length==0;
            if(extraction && IndustryWorld.Deposit(s,config,kind,origin,access,rotation)==null)return Reason.SurveyRequired;
            if(!extraction && footprint.Any(p=>IndustryWorld.Reserved(s.Industry,p,true)) ||
                IndustryWorld.Reserved(s.Industry,access,false))return Reason.InvalidPlacement;
            foreach(var p in footprint)
            {
                if(!s.InBounds(p)) return Reason.InvalidPlacement;
                if(s.Workers.Any(w=>w.Motion.Cell.Equals(p)||(w.Motion.Progress>0 && w.Motion.Path.Count>0 && w.Motion.Path[0].Equals(p))) || s.Vehicles.Any(v=>v.Motion.Cell.Equals(p)||(v.Motion.Progress>0 && v.Motion.Path.Count>0 && v.Motion.Path[0].Equals(p))) || (s.ExpeditionState!=4 && p.Y==16 && p.X<=8))return Reason.InvalidPlacement;
                var cell=s.Cells[s.Index(p)];
                bool apron=kind==BuildingKind.FreightStation && FreightStationLayout.Apron(origin,rotation,p);
                if(cell.Surface==Surface.Water || cell.Surface==Surface.Mountain || Math.Abs(cell.HeightDm-s.Cells[s.Index(origin)].HeightDm)>(kind==BuildingKind.FreightStation?3:TownRules.IsBuilding(kind)&&config.Town!=null?config.Town.FoundationSlopeDm:0) ||
                    Occupied(s,config,p) || !apron && s.Roads.Any(r=>r.A.Equals(p)||r.B.Equals(p)) || s.Buildings.Any(b=>b.Stage!=Stage.Cancelled && b.Kind!=BuildingKind.Road && b.Access.Equals(p)) || !apron && s.Buildings.Any(b=>b.Kind==BuildingKind.Road && b.Stage!=Stage.Cancelled && (b.Origin.Equals(p)||b.RoadEnd.Equals(p)))) return Reason.InvalidPlacement;
            }
            if(s.Freight!=null && s.Freight.Links.Any(l=>Footprint(config,kind,origin,rotation).Any(p=>FreightGraph.OnSegment(l.A,l.B,p))))return Reason.InvalidPlacement;
            if(footprint.Contains(access) || !footprint.Any(p=>CellPos.Distance(p,access)==1) || Occupied(s,config,access) || s.Cells[s.Index(access)].Surface==Surface.Water) return Reason.InvalidPlacement;
            if(s.Industry==null && kind==BuildingKind.Mine && !footprint.Contains(s.DepositAnchor)) return Reason.InvalidPlacement;
            if(WalkerPathfinder.Find(s,config,access,new CellPos(8,16))==null) return Reason.NoPath;
            return Reason.None;
        }
        public static Reason Road(GameState s,GameConfig config,CellPos a,CellPos b)
        {
            if(!s.InBounds(a)||!s.InBounds(b)||CellPos.Distance(a,b)!=1) return Reason.InvalidPlacement;
            if(EventRules.ClosedLink(s,a,b))return Reason.EventFire;
            return RoadGeometry(s,config,a,b);
        }
        internal static Reason RoadGeometry(GameState s,GameConfig config,CellPos a,CellPos b)
        {
            if(!s.InBounds(a)||!s.InBounds(b)||CellPos.Distance(a,b)!=1) return Reason.InvalidPlacement;
            if(IndustryWorld.Reserved(s.Industry,a,false)||IndustryWorld.Reserved(s.Industry,b,false))return Reason.InvalidPlacement;
            if(s.Freight!=null && s.Freight.Links.Any(x=>x.Bridge && (FreightSurface.Interior(x,a)||FreightSurface.Interior(x,b))))return Reason.InvalidPlacement;
            if(s.Freight!=null && s.Freight.Links.Any(x=>x.Mode==TransportMode.Rail &&
                (FreightGraph.OnSegment(x.A,x.B,a) || FreightGraph.OnSegment(x.A,x.B,b))))return Reason.InvalidPlacement;
            if(s.Cells[s.Index(a)].Surface==Surface.Water || s.Cells[s.Index(b)].Surface==Surface.Water || Occupied(s,config,a,true)||Occupied(s,config,b,true)) return Reason.InvalidPlacement;
            return Math.Abs(s.Cells[s.Index(a)].HeightDm-s.Cells[s.Index(b)].HeightDm)>10?Reason.SlopeExceeded:Reason.None;
        }
    }
}
