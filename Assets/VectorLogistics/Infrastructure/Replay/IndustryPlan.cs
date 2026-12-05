using System;
using System.Collections.Generic;
using System.Linq;
using VectorLogistics.Core;

namespace VectorLogistics.Infrastructure
{
    public sealed class IndustryPlan
    {
        public static readonly CellPos Gate = new CellPos(0,16);
        public static readonly CellPos Camp = new CellPos(8,16);
        public readonly List<GameCommand> Sites = new List<GameCommand>();
        public readonly List<GameCommand> Roads = new List<GameCommand>();
        public readonly List<GameCommand> Network = new List<GameCommand>();
        public static readonly CellPos RailLoader = new CellPos(30,29), RailReceiver = new CellPos(15,29);
        private readonly HashSet<(CellPos,CellPos)> edges = new HashSet<(CellPos,CellPos)>();

        public static IndustryPlan Starter(GameConfig config, Resource product)
        {
            var plan = new IndustryPlan();
            int houses = (int)FixedMath.Ceil(config.Town.TargetResidents,config.Definition(BuildingKind.Residence).Beds);
            for (int i=0;i<houses;i++) plan.Build(BuildingKind.Residence,2+i*4,12,2+i*4,15);
            plan.Build(BuildingKind.Bunkhouse,15,12,15,14);
            plan.Build(BuildingKind.Bunkhouse,18,12,18,14);
            plan.Build(BuildingKind.Canteen,1,20,1,19);
            plan.Build(BuildingKind.Shop,4,20,4,19);
            plan.Build(BuildingKind.Clinic,11,20,11,19);
            var final = config.Industry.Recipes.Single(r=>r.Output==product);
            var intermediate = config.Industry.Recipes.Single(r=>r.Output==final.Inputs[0].Resource);
            plan.Build(intermediate.Building.Kind,35,19,35,18);
            plan.Build(final.Building.Kind,39,19,39,18);
            plan.Build(final.Building.Kind,39,24,39,23);
            plan.Polyline(Gate,new CellPos(39,16));
            plan.Polyline(new CellPos(6,16),new CellPos(6,19),new CellPos(1,19));
            plan.Polyline(new CellPos(11,16),new CellPos(11,19));
            plan.Polyline(new CellPos(35,16),new CellPos(35,18));
            plan.Polyline(new CellPos(39,16),new CellPos(39,18));
            plan.Polyline(new CellPos(38,16),new CellPos(38,23),new CellPos(39,23));
            return plan;
        }

        public void AddDeposit(GameConfig config, IndustryDeposit deposit)
        {
            var recipe = config.Industry.Recipes.Single(r=>r.Output==deposit.Resource);
            Sites.Add(new GameCommand { Kind=CommandKind.PlaceBuilding,Building=recipe.Building.Kind,
                Origin=deposit.Origin,Access=deposit.Access });
            int x=deposit.Access.X,y=deposit.Access.Y;
            if (y<32) Polyline(Gate,new CellPos(x,16),deposit.Access);
            else Polyline(Gate,new CellPos(16,16),new CellPos(16,63),new CellPos(x,63),deposit.Access);
        }

        public void AddRailLeg()
        {
            foreach(var origin in new[]{RailLoader,RailReceiver})
            {
                var access=new CellPos(origin.X,origin.Y-1);
                Network.Add(new GameCommand { Kind=CommandKind.Freight,Origin=origin,Access=access,
                    Cells={new CellPos(origin.X,origin.Y+1)},Freight=new FreightCommand{Kind=FreightCommandKind.Station} });
            }
            Track(new[]{new CellPos(30,30),new CellPos(30,31),new CellPos(30,32)});
            Track(Enumerable.Range(15,16).Select(x=>new CellPos(x,32)));
            Track(new[]{new CellPos(15,30),new CellPos(15,31),new CellPos(15,32)});
            Polyline(new CellPos(34,16),new CellPos(34,28),new CellPos(30,28));
            Polyline(new CellPos(15,16),new CellPos(15,28));

            void Track(IEnumerable<CellPos> cells)=>Network.Add(new GameCommand{
                Kind=CommandKind.Freight,Cells=cells.ToList(),
                Freight=new FreightCommand{Kind=FreightCommandKind.Track,Mode=TransportMode.Rail}
            });
        }

        private void Build(BuildingKind kind,int x,int y,int accessX,int accessY) =>
            Sites.Add(new GameCommand { Kind=CommandKind.PlaceBuilding,Building=kind,
                Origin=new CellPos(x,y),Access=new CellPos(accessX,accessY) });

        private void Polyline(params CellPos[] points)
        {
            var run = new List<CellPos>();
            void Flush()
            {
                if(run.Count>1) Roads.Add(new GameCommand { Kind=CommandKind.PlaceRoadPolyline,Cells=new List<CellPos>(run) });
                run.Clear();
            }
            for(int i=1;i<points.Length;i++)
            {
                var from=points[i-1];
                var to=points[i];
                while(!from.Equals(to))
                {
                    var next=new CellPos(from.X+Math.Sign(to.X-from.X),from.Y+Math.Sign(to.Y-from.Y));
                    var key=from.CompareTo(next)<0?(from,next):(next,from);
                    if(edges.Add(key))
                    {
                        if(run.Count==0)run.Add(from);
                        run.Add(next);
                    }
                    else Flush();
                    from=next;
                }
            }
            Flush();
        }
    }
}
