using System;
using System.Collections.Generic;
using System.Linq;
using VectorLogistics.Core;

namespace VectorLogistics.Infrastructure
{
    // A prebuilt engineering fixture with physical stocks and recirculating cargo.
    public static partial class FreightLoadScenario
    {
        public const int Ticks = 18000;
        public const string Version = "m1-load-v2";
        public const uint Seed = 20261101;

        public static Simulation Create(uint seed=Seed)
        {
            var config = PresetCatalog.Get("m1-load-v1");
            var simulation = new Simulation(config, seed);
            simulation.Enqueue(new GameCommand { Kind = CommandKind.OrderGoods, Sequence = 1, TargetTick = 131,
                Goods = { new GoodsLine { Resource = Resource.Coal, Quantity = 900 } } });
            while (simulation.CurrentTick < 310) simulation.Step();
            var state = simulation.Capture().State;
            var supply = state.Lots.Single(x => x.Resource == Resource.Coal);
            var starter = state.Freight.Carriers.Single();
            var columns=new[]{4,11,16,21,26,31};
            var north = new Building[columns.Length];
            var south = new Building[columns.Length];
            for (int i = 0; i < columns.Length; i++)
            {
                int x = columns[i];
                north[i] = Station(state, new CellPos(x, 12), new CellPos(x, 13), new CellPos(x + 1, 12));
                int southY=i==1?22:i==4?21:20;
                south[i] = Station(state, new CellPos(x, southY), new CellPos(x, southY-1), new CellPos(x + 1, southY));
                for(int y=13;y<southY-1;y++)Link(state,new CellPos(x,y),new CellPos(x,y+1),false);
                SeedStock(state, supply, north[i], 50);
                SeedStock(state, supply, south[i], 50);
            }
            for (int x = 1; x < 31; x++) Link(state, new CellPos(x, 16), new CellPos(x + 1, 16), false);
            for (int i = 0; i < columns.Length; i++)
            {
                var destination=south[(i+1)%columns.Length];
                var route = Route(state, TransportMode.Road, north[i], destination, "Road " + (i + 1));
                for (int bay = 0; bay < FreightRules.RoadBays*2; bay++)
                {
                    var home=bay<FreightRules.RoadBays?north[i]:destination;
                    var carrier = i == 0 && bay == 0 ? starter : Purchase(state,
                        i % 2 == 0 ? FreightClass.Truck : FreightClass.DumpTruck, home, home.Access);
                    carrier.Cell = home.Access;
                    state.Inventories.Single(x => x.Id == carrier.InventoryId).Location = carrier.Cell;
                    carrier.RoadBerth = home.Id;
                    carrier.RoadBay = bay%FreightRules.RoadBays;
                    carrier.RequestedRouteId = carrier.RouteId = route.Id;
                    carrier.Revision=route.Revision;
                    carrier.Stop=bay<FreightRules.RoadBays?0:1;
                }
            }
            var rail = new Building[5];
            for (int i = 0; i < rail.Length; i++)
            {
                int x = 2 + i * 6;
                rail[i] = Station(state, new CellPos(x, 25), new CellPos(x, 26), new CellPos(x, 24));
                Link(state, new CellPos(x, 22), new CellPos(x, 23), true);
                Link(state, new CellPos(x, 23), rail[i].RoadEnd, true);
                SeedStock(state, supply, rail[i], 48);
            }
            var trunk=new List<CellPos>();
            for(int x=2;x<=29;x++)
            {
                if(x==11)continue;
                trunk.Add(new CellPos(x,22));
                if(x==10){trunk.Add(new CellPos(10,23));trunk.Add(new CellPos(11,23));trunk.Add(new CellPos(12,23));}
            }
            for(int i=1;i<trunk.Count;i++)Link(state,trunk[i-1],trunk[i],true);
            for(int i=0;i<6;i++)
            {
                int x=i<5?new[]{5,11,17,23,29}[i]:29;
                int direction=i<5?1:-1;
                int y=x==11?23:22;
                var end=new CellPos(x,y+direction*2);
                Link(state,new CellPos(x,y),new CellPos(x,y+direction),true);
                Link(state,new CellPos(x,y+direction),end,true);
                state.Freight.Sidings.Add(end);
            }
            for (int i = 0; i < 10; i++)
            {
                var home=rail[i%rail.Length];
                var route = Route(state, TransportMode.Rail, home, rail[(i+1)%rail.Length], "Rail " + (i + 1));
                var cell=i<rail.Length?home.RoadEnd:state.Freight.Sidings[i-rail.Length];
                Purchase(state, FreightClass.Train, home, cell).RequestedRouteId = route.Id;
            }
            AddLoadBridge(state,rail[4],state.Freight.Carriers.Last(x=>x.Class==FreightClass.Train));
            return Simulation.Restore(config, new LogicalSnapshot { State = state });
        }

        private static Building Station(GameState s, CellPos origin, CellPos road, CellPos rail)
        {
            int rotation=FreightStationLayout.Rotation(origin,road);
            bool Clear(int candidate)=>FreightStationLayout.Footprint(origin,candidate).All(p=>!p.Equals(s.DepositAnchor) && Dry(s,p) && Rise(s,p,origin)<=3 &&
                !PlacementValidator.Occupied(s,PresetCatalog.Get("m1-load-v1"),p) && (FreightStationLayout.Apron(origin,candidate,p) || !s.Roads.Any(r=>r.A.Equals(p)||r.B.Equals(p))) &&
                !s.Freight.Links.Any(l=>FreightGraph.OnSegment(l.A,l.B,p)));
            if(origin.Y==12)rotation+=4;
            if(!Clear(rotation))rotation=rotation>=4?rotation-4:rotation+4;
            if(!Clear(rotation))throw new InvalidOperationException("M1 fixture station yard is blocked at "+origin.X+","+origin.Y);
            var b = new Building { Id = s.NextId++, Kind = BuildingKind.FreightStation, Stage = Stage.Ready, Rotation=rotation,
                Origin = origin, Access = road, RoadEnd = rail, ReadyTick = s.Tick, Work = FreightRules.Definition(BuildingKind.FreightStation).Work };
            b.InventoryId = Inventory(s, b.Id, FreightRules.StationCapacity, road).Id;
            s.Buildings.Add(b);
            return b;
        }

        private static Inventory Inventory(GameState s, long owner, int capacity, CellPos position)
        {
            var inv = new Inventory { Id = s.NextId++, OwnerId = owner, Capacity = capacity, Location = position };
            s.Inventories.Add(inv);
            return inv;
        }

        private static void SeedStock(GameState s, Lot lot, Building b, int amount)
        {
            var reservation = new Reservation { Id = s.NextId++, OwnerId = b.Id, LotId = lot.Id,
                DestinationInventoryId = b.InventoryId, Resource = Resource.Coal, Quantity = amount };
            s.Reservations.Add(reservation);
            StockTransactions.CommitTransfer(s, reservation, () => s.NextId++);
        }

        private static void Link(GameState s, CellPos a, CellPos b, bool rail)
        {
            if (rail) s.Freight.Links.Add(new FreightLink { Id = s.NextId++, A = a, B = b, Length = 4000, Slope=Math.Abs(s.Cells[FixedMath.Index(a)].HeightDm-s.Cells[FixedMath.Index(b)].HeightDm), Mode = TransportMode.Rail });
            else s.Roads.Add(new RoadEdge { Id = s.NextId++, A = a, B = b });
            s.GraphVersion++;
        }

        private static FreightCarrier Purchase(GameState s, FreightClass kind, Building home, CellPos cell)
        {
            var carrier = new FreightCarrier { Id = s.NextId++, Class = kind, Cell = cell, HomeStation = home.Id, Arrived = true, DueTick = 300 };
            carrier.InventoryId = Inventory(s, carrier.Id, FreightRules.Capacity(kind), cell).Id;
            int price = FreightRules.Price(kind);
            s.Ledger.Add(new LedgerEntry { Id = s.NextId++, Tick = s.Tick, SourceId = carrier.Id,
                Delta = -price, Kind = 7, Before = s.Cash, After = s.Cash - price });
            s.Cash -= price;
            s.Freight.Carriers.Add(carrier);
            return carrier;
        }

        private static FreightRoute Route(GameState s, TransportMode mode, Building a, Building b, string name)
        {
            var route = new FreightRoute { Id = s.NextId++, Revision = 1, Name = name, Mode = mode, Enabled = true };
            route.Stops.Add(new FreightStop { BuildingId = a.Id, Operations = { Cargo(OperationKind.Load) } });
            route.Stops.Add(new FreightStop { BuildingId = b.Id, Operations = { Cargo(OperationKind.Unload), Cargo(OperationKind.Load) } });
            route.Stops.Add(new FreightStop { BuildingId = a.Id, Operations = { Cargo(OperationKind.Unload) } });
            s.Freight.Routes.Add(route);
            return route;
        }

        private static FreightOperation Cargo(OperationKind kind) => new FreightOperation
            { Kind = kind, Resource = Resource.Coal, Wait = FreightWait.Immediate, Quantity = 8 };

        public static bool CanDeliver(GameState s, FreightCarrier carrier)
        {
            var route = s.Freight.Routes.Single(x => x.Id == carrier.RouteId);
            var stop = route.Stops[carrier.Stop];
            var site = s.Buildings.Single(x => x.Id == stop.BuildingId);
            var op = stop.Operations[carrier.Operation];
            long source = op.Kind == OperationKind.Load ? site.InventoryId : carrier.InventoryId;
            long destination = op.Kind == OperationKind.Load ? carrier.InventoryId : site.InventoryId;
            var inv = s.Inventories.Single(x => x.Id == destination);
            return inv.Capacity > s.Lots.Where(x => x.InventoryId == destination).Sum(x => x.Quantity) +
                s.Reservations.Where(x => x.DestinationInventoryId == destination).Sum(x => x.Quantity) &&
                s.Lots.Any(x => x.InventoryId == source && x.Resource == op.Resource &&
                    x.Quantity > s.Reservations.Where(r => r.LotId == x.Id).Sum(r => r.Quantity));
        }
    }
}
