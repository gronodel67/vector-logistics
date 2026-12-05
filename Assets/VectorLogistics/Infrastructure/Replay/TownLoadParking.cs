using System;
using System.Collections.Generic;
using System.Linq;
using VectorLogistics.Core;

namespace VectorLogistics.Infrastructure
{
    // The fixture and presentation share exact integer parking geometry.
    // Game placement commands do not depend on these presentation reservations.
    public static class TownLoadParking
    {
        private struct Rect
        {
            public int X0,Y0,X1,Y1;
            public bool Hits(Rect b)=>X0<b.X1&&X1>b.X0&&Y0<b.Y1&&Y1>b.Y0;
        }
        private sealed class Layout {public CellPos Out,Side;public int Row;}
        public sealed class Pose {public CellPos Outward,Side;public int RowMillimeters;}
        public sealed class Plan
        {
            public readonly HashSet<CellPos> Cells=new HashSet<CellPos>();
            public readonly HashSet<long> Missing=new HashSet<long>();
            public readonly Dictionary<long,Pose> Layouts=new Dictionary<long,Pose>();
            public bool Blocks(GameConfig cfg,BuildingKind kind,CellPos origin,int rotation=0)=>PlacementValidator.Footprint(cfg,kind,origin,rotation).Any(Cells.Contains);
        }
        private static Rect Plot(GameConfig cfg,Building b)
        {
            var cells=b.Kind==BuildingKind.FreightStation?new List<CellPos>{b.Origin}:PlacementValidator.Footprint(cfg,b.Kind,b.Origin,b.Rotation);
            return new Rect{X0=cells.Min(c=>c.X)*4000-1850,X1=cells.Max(c=>c.X)*4000+1850,Y0=cells.Min(c=>c.Y)*4000-1850,Y1=cells.Max(c=>c.Y)*4000+1850};
        }
        private static Rect Bay(Building b,Layout l,int slot,bool approach=false)
        {
            int x=b.Access.X*4000+l.Side.X*(5000+2250*slot)+l.Out.X*(l.Row-100);
            int y=b.Access.Y*4000+l.Side.Y*(5000+2250*slot)+l.Out.Y*(l.Row-100);
            int hx=l.Out.X==0?1090:1850,hy=l.Out.X==0?1850:1090;
            var result=new Rect{X0=x-hx,X1=x+hx,Y0=y-hy,Y1=y+hy};
            if(approach){int dx=-l.Out.X*4000,dy=-l.Out.Y*4000;result.X0+=Math.Min(0,dx);result.X1+=Math.Max(0,dx);result.Y0+=Math.Min(0,dy);result.Y1+=Math.Max(0,dy);}return result;
        }
        private static CellPos Outward(GameConfig cfg,Building b)
        {
            if(b.Kind==BuildingKind.Gate)return new CellPos(0,-1);
            var cells=PlacementValidator.Footprint(cfg,b.Kind,b.Origin,b.Rotation);int x=b.Access.X*cells.Count-cells.Sum(c=>c.X),y=b.Access.Y*cells.Count-cells.Sum(c=>c.Y);
            return Math.Abs(x)>Math.Abs(y)?new CellPos(Math.Sign(x),0):new CellPos(0,Math.Sign(y));
        }
        public static Plan Create(GameState s,GameConfig cfg,IEnumerable<long> additional=null)
        {
            var all=s.Buildings.Where(b=>b.Stage!=Stage.Cancelled&&!FreightRules.IsLinear(b.Kind)&&b.Kind!=BuildingKind.RecoveryCache).OrderBy(b=>b.Id).ToArray();
            var needed=new HashSet<long>(s.Freight.Routes.SelectMany(r=>r.Stops).Select(stop=>stop.BuildingId));
            foreach(var c in s.Freight.Carriers){needed.Add(c.RoadBerth);needed.Add(c.HomeStation);}foreach(var b in all.Where(b=>b.Kind==BuildingKind.Gate||b.Kind==BuildingKind.FreightStation))needed.Add(b.Id);
            if(additional!=null)needed.UnionWith(additional);
            var sites=all.Where(b=>needed.Contains(b.Id)).ToArray();var structures=all.Where(b=>b.Kind!=BuildingKind.Gate).Select(b=>Plot(cfg,b)).ToArray();var occupied=new List<Rect>();var plan=new Plan();
            // Match the existing presentation RailCorridor in integer millimetres.
            // This changes parking selection, never rail sensors or logical paths.
            var railAreas=new List<Rect>();var railGraph=new FreightGraph(s);
            foreach(var link in s.Freight.Links.Where(l=>l.Mode==TransportMode.Rail&&!s.Buildings.Any(b=>b.Id==l.Id&&b.Stage!=Stage.Ready)))
            {
                bool horizontal=link.A.Y==link.B.Y;
                railAreas.Add(new Rect{X0=Math.Min(link.A.X,link.B.X)*4000-(horizontal?100:1200),X1=Math.Max(link.A.X,link.B.X)*4000+(horizontal?100:1200),Y0=Math.Min(link.A.Y,link.B.Y)*4000-(horizontal?1200:100),Y1=Math.Max(link.A.Y,link.B.Y)*4000+(horizontal?1200:100)});
                foreach(var node in new[]{link.A,link.B})
                {
                    var neighbours=railGraph.At(TransportMode.Rail,node);
                    if(neighbours.Count>1&&neighbours.Any(l=>l.A.X!=l.B.X)!=neighbours.All(l=>l.A.X!=l.B.X))
                        railAreas.Add(new Rect{X0=node.X*4000-1800,X1=node.X*4000+1800,Y0=node.Y*4000-1800,Y1=node.Y*4000+1800});
                }
            }
            void Reserve(Building site,Layout layout)
            {
                plan.Layouts[site.Id]=new Pose{Outward=layout.Out,Side=layout.Side,RowMillimeters=layout.Row};
                for(int slot=0;slot<FreightRules.RoadBays;slot++)
                {
                    var area=Bay(site,layout,slot,true);occupied.Add(area);
                    for(int y=(int)Math.Floor(area.Y0/4000.0)-1;y<=(int)Math.Ceiling(area.Y1/4000.0)+1;y++)for(int x=(int)Math.Floor(area.X0/4000.0)-1;x<=(int)Math.Ceiling(area.X1/4000.0)+1;x++)
                        if(s.InBounds(new CellPos(x,y))&&area.Hits(new Rect{X0=x*4000-1850,X1=x*4000+1850,Y0=y*4000-1850,Y1=y*4000+1850}))plan.Cells.Add(new CellPos(x,y));
                }
            }
            foreach(var station in sites.Where(b=>b.Kind==BuildingKind.FreightStation))
            {var d=new CellPos(Math.Sign(station.Access.X-station.Origin.X),Math.Sign(station.Access.Y-station.Origin.Y));var side=new CellPos(d.Y,-d.X);if(station.Rotation>=4)side=new CellPos(-side.X,-side.Y);Reserve(station,new Layout{Out=d,Side=side,Row=3600});}
            foreach(var site in sites.Where(b=>b.Kind!=BuildingKind.FreightStation))
            {
                var outward=Outward(cfg,site);var side=new CellPos(outward.Y,-outward.X);
                if(site.Kind==BuildingKind.Gate)side=new CellPos(-side.X,-side.Y);
                Layout selected=null;
                foreach(int row in new[]{8000,12000,16000,20000,24000,28000,32000,4000})
                {
                    foreach(int sign in new[]{1,-1})
                    {
                        var candidate=new Layout{Out=outward,Side=new CellPos(side.X*sign,side.Y*sign),Row=row};bool valid=true;
                        for(int slot=0;slot<FreightRules.RoadBays&&valid;slot++)
                        {
                            var bay=Bay(site,candidate,slot,true);var cell=new CellPos((int)Math.Round((bay.X0+bay.X1)/8000.0),(int)Math.Round((bay.Y0+bay.Y1)/8000.0));
                            valid=s.InBounds(cell)&&s.Cells[s.Index(cell)].Surface!=Surface.Water&&s.Cells[s.Index(cell)].Surface!=Surface.Mountain&&!structures.Any(b=>b.Hits(bay))&&!occupied.Any(b=>b.Hits(bay))&&!railAreas.Any(b=>b.Hits(bay));
                        }
                        if(valid){selected=candidate;break;}
                    }
                    if(selected!=null)break;
                }
                if(selected==null){plan.Missing.Add(site.Id);continue;}Reserve(site,selected);
            }
            return plan;
        }
    }
}
