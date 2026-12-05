using System.Collections.Generic;
using System.Linq;
using VectorLogistics.Core;
namespace VectorLogistics.Infrastructure
{
    public static class ScenarioCommands
    {
        public static readonly uint[] Seeds={0,1,2,42,1337,65535,20261101,2147483647,2147483648,4294967295};
        public static List<GameCommand> Setup(bool nominal=false)
        {
            var list=new List<GameCommand>{new GameCommand{Kind=CommandKind.OrderGoods,Goods=new List<GoodsLine>{
                new GoodsLine{Resource=Resource.Boards,Quantity=nominal?400:40},new GoodsLine{Resource=Resource.Steel,Quantity=24},new GoodsLine{Resource=Resource.Coal,Quantity=nominal?1000:40}}}};
            foreach(var point in new[]{new[]{1,10,17},new[]{2,10,21},new[]{3,24,17},new[]{4,18,17}})
                list.Add(new GameCommand{Kind=CommandKind.PlaceBuilding,Building=(BuildingKind)point[0],Origin=new CellPos(point[1],point[2]),Access=new CellPos(point[1],point[2]-1)});
            list.Add(new GameCommand{Kind=CommandKind.PlaceRoadPolyline,Cells=Enumerable.Range(0,25).Select(x=>new CellPos(x,16)).ToList()});
            if(nominal)list.Add(new GameCommand{Kind=CommandKind.OrderTruck,Quantity=4});return list;
        }
        public static Route CanonicalRoute(GameState state)
        {
            var route=new Route{Name="route.steel"};
            Add(route,state,BuildingKind.Gate,Op(OperationKind.Load,Resource.Coal,5,false,50));
            Add(route,state,BuildingKind.Steelworks,Op(OperationKind.Unload,Resource.Coal,10));
            Add(route,state,BuildingKind.Mine,Op(OperationKind.Load,Resource.IronOre,10));
            Add(route,state,BuildingKind.Steelworks,Op(OperationKind.Unload,Resource.IronOre,10),Op(OperationKind.Load,Resource.Steel,5,true));
            Add(route,state,BuildingKind.Warehouse,Op(OperationKind.Unload,Resource.Steel,10,true));
            Add(route,state,BuildingKind.Warehouse,Op(OperationKind.Load,Resource.Steel,5,true,50));
            Add(route,state,BuildingKind.Gate,Op(OperationKind.Unload,Resource.Steel,10,true));return route;
        }
        public static RouteOperation Op(OperationKind kind,Resource resource,int quantity=10,bool own=false,int timeout=250)
        {return new RouteOperation{Kind=kind,Resource=resource,Quantity=quantity,OwnOnly=own,Timeout=timeout};}
        private static void Add(Route route,GameState state,BuildingKind kind,params RouteOperation[] operations)
        {route.Stops.Add(new RouteStop{BuildingId=state.Buildings.Single(x=>x.Kind==kind).Id,Operations=operations.ToList()});}
        public static List<GameCommand> Insolvency()
        {
            var list=new List<GameCommand>{new GameCommand{Kind=CommandKind.OrderTruck,Quantity=4}};
            void Goods(Resource resource,long quantity){list.Add(new GameCommand{Kind=CommandKind.OrderGoods,Goods=new List<GoodsLine>{new GoodsLine{Resource=resource,Quantity=quantity}}});}
            Goods(Resource.Coal,180);for(int i=0;i<5;i++)Goods(Resource.Coal,1);Goods(Resource.Boards,17);Goods(Resource.Coal,1);Goods(Resource.Boards,2);Goods(Resource.Boards,40);return list;
        }
        public static List<CellPos[]> RoadWorkBatches()
        {
            var edges=new List<CellPos[]>();for(int x=0;x<30;x++)edges.Add(new[]{new CellPos(x,14),new CellPos(x+1,14)});
            for(int x=0;x<30;x++)edges.Add(new[]{new CellPos(x,24),new CellPos(x+1,24)});
            for(int y=14;y<24;y++)edges.Add(new[]{new CellPos(30,y),new CellPos(30,y+1)});return edges;
        }
    }
    public sealed class ReplayDto
    {
        public int SchemaVersion=1;
        public string Scenario="win",PresetId="m0-test-v2",ConfigHash="";
        public uint Seed=20261101;
        public long FinalTick;
        public List<GameCommand> Commands=new List<GameCommand>();
        public List<HashSample> Hashes=new List<HashSample>();
        [VersionedExtension] public IndustryReplayContract Industry;
    }
    public sealed class IndustryReplayContract
    {
        public string RulesVersion=IndustryRules.Version;
        public int GeneratorVersion=4;
        public IndustryDifficulty Difficulty;
        public Resource Product;
        public int Quantity;
    }
    public sealed class HashSample {public long Tick;public string Hash="";}
}
