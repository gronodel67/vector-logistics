using System;
using System.Collections.Generic;
using System.Linq;

namespace VectorLogistics.Core
{
    public static partial class InvariantChecker
    {
        private static void ValidateFreight(GameConfig config, GameState s, List<long> ids)
        {
            var net = s.Freight;
            Require(s.Route.Id == 0 && s.Vehicles.All(x => !x.Assigned) && s.Orders.All(x => x.Kind != OrderKind.Truck), "legacy route in M1");
            Require(net.Links.Count <= FreightRules.LinkLimit && net.Routes.Count <= FreightRules.RouteLimit &&
                net.Sidings.Count <= 64 && net.Carriers.Count(x => x.Class == FreightClass.Train) <= FreightRules.TrainLimit &&
                net.Carriers.Count(x => x.Class != FreightClass.Train) <= FreightRules.RoadLimit, "freight limits");
            var construction = s.Buildings.Where(x => FreightRules.IsLinkSite(x.Kind)).ToDictionary(x => x.Id);
            foreach (var link in net.Links)
            {
                Require(s.InBounds(link.A) && s.InBounds(link.B) && !IndustryWorld.Reserved(s.Industry,link.A,link.Mode==TransportMode.Rail) && !IndustryWorld.Reserved(s.Industry,link.B,link.Mode==TransportMode.Rail) && Enum.IsDefined(typeof(TransportMode), link.Mode), "link endpoints");
                int distance = CellPos.Distance(link.A, link.B);
                Require(link.Length == distance * 4000 && (link.Bridge ? distance >= 2 && distance <= FreightRules.MaxBridgeSpan &&
                    (link.A.X == link.B.X || link.A.Y == link.B.Y) : distance == 1 && link.Mode == TransportMode.Rail), "link shape");
                var a = s.Cells[s.Index(link.A)];
                var b = s.Cells[s.Index(link.B)];
                Require(a.Surface != Surface.Water && b.Surface != Surface.Water && a.Surface != Surface.Mountain && b.Surface != Surface.Mountain &&
                    link.Slope == Math.Abs(a.HeightDm - b.HeightDm) && link.Slope <= distance * (link.Mode == TransportMode.Rail ? 5 : 10), "link ground");
                if(link.Bridge)
                {
                    bool water=false;
                    for(int i=1;i<distance;i++)
                    {
                        var point=new CellPos(link.A.X+i*Math.Sign(link.B.X-link.A.X),link.A.Y+i*Math.Sign(link.B.Y-link.A.Y));
                        Require(!IndustryWorld.Reserved(s.Industry,point,true),"reserved bridge approach");
                        var cell=s.Cells[s.Index(point)];
                        water|=cell.Surface==Surface.Water;
                        Require(!PlacementValidator.Occupied(s,config,new CellPos(link.A.X+i*Math.Sign(link.B.X-link.A.X),link.A.Y+i*Math.Sign(link.B.Y-link.A.Y))) && cell.Surface!=Surface.Mountain && cell.HeightDm<=(a.HeightDm*(distance-i)+b.HeightDm*i)/distance,"bridge deck clearance");
                    }
                    Require(water,"bridge over water");
                }
                if (construction.TryGetValue(link.Id, out var site))
                {
                    var kind = link.Bridge ? (BuildingKind)((int)BuildingKind.BridgeTwo + distance - 2) : BuildingKind.TrackWorks;
                    Require(site.Kind == kind && site.Origin.Equals(link.A) && site.RoadEnd.Equals(link.B) &&
                        site.Stage != Stage.Ready && !link.Closing, "link construction");
                }
                else ids.Add(link.Id);
            }
            Require(net.Links.Select(x => (x.Mode, MinCell(x.A, x.B), MinCell(x.A, x.B).Equals(x.A) ? x.B : x.A)).Distinct().Count() == net.Links.Count &&
                construction.Values.All(x => net.Links.Any(l => l.Id == x.Id)), "link identity");
            ids.AddRange(net.Routes.Select(x => x.Id));
            var graph = new FreightGraph(s);
            foreach(var bridge in net.Links.Where(x=>x.Bridge && x.Mode==TransportMode.Rail && !construction.ContainsKey(x.Id)))
                foreach(var end in new[]{bridge.A,bridge.B})
                    Require(graph.At(TransportMode.Rail,end).Where(x=>x.Id!=bridge.Id).All(x=>Simulation.SafeRailJoin(bridge.A,bridge.B,x.A,x.B)),"straight bridge approach");
            var stations = s.Buildings.Where(x => x.Kind == BuildingKind.FreightStation && x.Stage != Stage.Cancelled).ToArray();
            var berths = net.Sidings.Concat(stations.Select(x => x.RoadEnd)).ToArray();
            Require(berths.All(s.InBounds) && berths.Distinct().Count() == berths.Length, "rail berths");
            foreach (var station in stations)
            {
                Require(!IndustryWorld.Reserved(s.Industry,station.RoadEnd,true) && CellPos.Distance(station.RoadEnd, station.Origin) == 1 && !station.Access.Equals(station.RoadEnd) &&
                    s.Cells[s.Index(station.RoadEnd)].Surface != Surface.Water &&
                    s.Inventories.Any(x => x.Id == station.InventoryId && x.OwnerId == station.Id &&
                        x.Capacity == (station.Stage == Stage.Ready ? FreightRules.StationCapacity : 128)), "station");
                Require(CellPos.Distance(station.Access,station.Origin)==1 && station.Rotation%4==FreightStationLayout.Rotation(station.Origin,station.Access),"station orientation");
                foreach(var p in FreightStationLayout.Footprint(station.Origin,station.Rotation))
                    Require(s.InBounds(p) && s.Cells[s.Index(p)].Surface!=Surface.Water && s.Cells[s.Index(p)].Surface!=Surface.Mountain &&
                        Math.Abs(s.Cells[s.Index(p)].HeightDm-s.Cells[s.Index(station.Origin)].HeightDm)<=3 &&
                        !s.Buildings.Any(b=>b.Id!=station.Id && b.Stage!=Stage.Cancelled && b.Kind!=BuildingKind.Gate && b.Kind!=BuildingKind.RecoveryCache &&
                            !FreightRules.IsLinear(b.Kind) && PlacementValidator.Footprint(config,b.Kind,b.Origin,b.Rotation).Contains(p)) &&
                        !net.Links.Any(l=>FreightGraph.OnSegment(l.A,l.B,p)),"station yard "+station.Origin.X+","+station.Origin.Y+" cell "+p.X+","+p.Y);
            }
            foreach (var route in net.Routes)
            {
                Require(Simulation.ValidFreightRoute(route,s.Industry!=null),"freight route definition");
                Require(route.Name.Length <= 64 && route.Revision > 0 && route.Priority >= 0 && route.Priority <= 9 &&
                    route.Stops.Count >= 2 && route.Stops.Count <= FreightRules.MaxStops, "freight route");
                foreach (var stop in route.Stops)
                {
                    Require(s.Buildings.Any(x => x.Id == stop.BuildingId && (!route.Enabled || x.Stage == Stage.Ready) &&
                        (route.Mode != TransportMode.Rail || x.Kind == BuildingKind.FreightStation)) &&
                        stop.Operations.Count > 0 && stop.Operations.Count <= FreightRules.MaxOperations, "freight stop");
                    Require(stop.Operations.All(x => TownRules.ResourceAllowed(s,x.Resource) && x.Quantity >= 1 && x.Quantity <= 24 && x.Percent >= 0 && x.Percent <= 100 &&
                        x.Timeout >= 1 && x.Timeout <= 600 && (!x.OwnOnly || s.Industry!=null || x.Resource == Resource.Steel)), "freight operation");
                }
                Require(route.Mode != TransportMode.Rail || route.Stops.SelectMany(x => x.Operations).Select(x => x.Resource).Distinct().Count() == 1, "train resource");
            }

            int activeTrains = 0;
            var reservedRoadCells = new HashSet<CellPos>();
            var reservedRailCells = new HashSet<CellPos>();
            var roadBays = new HashSet<(long, int)>();
            var servicing = new HashSet<long>();
            foreach (var carrier in net.Carriers)
            {
                if (carrier.Id != s.StarterReservedIds[16])
                {
                    ids.Add(carrier.Id);
                    Require(carrier.DueTick >= config.TruckDelay && carrier.DueTick <= config.DeadlineTicks + config.TruckDelay &&
                        s.Ledger.Count(x => x.SourceId == carrier.Id && x.Kind == 7 && x.Delta == -FreightRules.Price(carrier.Class)) == 1, "freight purchase");
                }
                else Require(carrier.Class == FreightClass.Truck && carrier.Arrived && carrier.InventoryId == s.StarterReservedIds[17], "starter freight");
                Require(System.Enum.IsDefined(typeof(FreightClass),carrier.Class) && System.Enum.IsDefined(typeof(Reason),carrier.Reason) &&
                    (carrier.BlockingId==0 || net.Carriers.Any(x=>x.Id==carrier.BlockingId) || s.Vehicles.Any(x=>x.Id==carrier.BlockingId)),"freight wait reference");
                Require(s.InBounds(carrier.Cell) && Math.Abs((long)carrier.Facing.X) + Math.Abs((long)carrier.Facing.Y) <= 1 &&
                    carrier.PathIndex >= 0 && (carrier.Path.Count == 0 ? carrier.PathIndex == 0 : carrier.PathIndex < carrier.Path.Count) &&
                    carrier.PathVersion >= 0 && carrier.PathVersion <= s.GraphVersion && carrier.Steps >= 0 && carrier.Deliveries >= 0 && carrier.BridgeCrossings>=0 && carrier.BridgeCrossings<=carrier.Steps &&
                    carrier.RequestedTick >= 0 && carrier.RequestedTick <= s.Tick &&
                    carrier.WaitTicks >= 0 && carrier.WaitTicks <= 600 && carrier.Goal >= -1 && carrier.Goal <= 24 &&
                    carrier.Transferred >= 0 && carrier.Transferred <= Math.Max(0, carrier.Goal), "freight carrier state");
                Require(s.Inventories.Any(x => x.Id == carrier.InventoryId && x.OwnerId == carrier.Id &&
                    x.Location.Equals(carrier.Cell) && x.Capacity == FreightRules.Capacity(carrier.Class)), "freight carrier stock");
                var home = s.Buildings.FirstOrDefault(x => x.Id == carrier.HomeStation);
                var mode = FreightRules.Mode(carrier.Class);
                Require(home != null && home.Stage == Stage.Ready && (mode != TransportMode.Rail || home.Kind == BuildingKind.FreightStation), "freight home");
                var route = net.Routes.FirstOrDefault(x => x.Id == carrier.RouteId);
                Require((carrier.RouteId == 0 ? carrier.Revision == 0 : route != null && carrier.Revision > 0 && carrier.Revision <= route.Revision) &&
                    (carrier.RequestedRouteId == 0 || net.Routes.Any(x => x.Id == carrier.RequestedRouteId && x.Mode == mode)), "freight assignment");
                if (route != null && carrier.Revision == route.Revision)
                    Require(route.Mode == mode && carrier.Stop >= 0 && carrier.Stop < route.Stops.Count &&
                        carrier.Operation >= 0 && carrier.Operation < route.Stops[carrier.Stop].Operations.Count, "freight visit");
                if (carrier.ReservationId != 0)
                {
                    var reservation = s.Reservations.SingleOrDefault(x => x.Id == carrier.ReservationId && x.OwnerId == carrier.Id);
                    Require(carrier.Visiting && carrier.TraversedLink == 0 && reservation != null && reservation.Quantity <= FreightRules.Quantum &&
                        carrier.ServiceTicks >= 0 && carrier.ServiceTicks < config.ServiceTicksPerUnit * reservation.Quantity, "freight reservation");
                    var lot = s.Lots.Single(x => x.Id == reservation.LotId);
                    var siteInventory = reservation.DestinationInventoryId == carrier.InventoryId ? lot.InventoryId : reservation.DestinationInventoryId;
                    Require((reservation.DestinationInventoryId == carrier.InventoryId) != (lot.InventoryId == carrier.InventoryId) &&
                        s.Buildings.Any(x => x.InventoryId == siteInventory && x.Stage == Stage.Ready) && servicing.Add(siteInventory), "freight service ownership");
                }
                else Require(carrier.ServiceTicks == 0 && !s.Reservations.Any(x => x.OwnerId == carrier.Id), "orphan freight reservation");
                if (carrier.RoadBerth != 0)
                {
                    Require(mode == TransportMode.Road && carrier.TraversedLink == 0 && carrier.RoadBay >= 0 &&
                        carrier.RoadBay < FreightRules.RoadBays && roadBays.Add((carrier.RoadBerth, carrier.RoadBay)) &&
                        s.Buildings.Any(x => x.Id == carrier.RoadBerth && x.Access.Equals(carrier.Cell)), "road berth");
                }
                else Require(carrier.RoadBay == -1, "unassigned road bay");
                if (carrier.TraversedLink != 0)
                {
                    var link = graph.Link(carrier.TraversedLink);
                    Require(carrier.Arrived && !carrier.Visiting && link != null && link.Mode == mode &&
                        (link.A.Equals(carrier.Cell) || link.B.Equals(carrier.Cell)) &&
                        carrier.Progress >= 0 && carrier.Progress < link.Length &&
                        carrier.Path.Count > 0 && carrier.Path[carrier.PathIndex] == link.Id, "freight permit");
                    if (mode == TransportMode.Rail)
                    {
                        activeTrains++;
                        var cell = carrier.Cell;
                        foreach (long id in carrier.Path.Skip(carrier.PathIndex))
                        {
                            var segment = graph.Link(id);
                            Require(segment != null && segment.Mode == mode && (segment.A.Equals(cell) || segment.B.Equals(cell)), "rail maneuver");
                            cell = segment.Other(cell);
                        }
                        Require(berths.Contains(cell) && graph.SafeBerth(cell) && reservedRailCells.Add(cell), "reserved rail berth");
                        if (carrier.TailLink != 0)
                        {
                            var tail = graph.Link(carrier.TailLink);
                            Require(carrier.Progress < FreightRules.TrainTail && tail != null && tail.Mode == mode &&
                                (tail.A.Equals(carrier.Cell) || tail.B.Equals(carrier.Cell)), "rail tail permit");
                        }
                    }
                    else Require(carrier.TailLink == 0 && reservedRoadCells.Add(link.Other(carrier.Cell)), "road exit permit");
                }
                else
                {
                    Require(carrier.Progress == 0 && carrier.TailLink == 0, "stationary freight progress");
                    if (carrier.Arrived && mode == TransportMode.Rail)
                        Require(graph.SafeBerth(carrier.Cell) && berths.Contains(carrier.Cell) && reservedRailCells.Add(carrier.Cell), "occupied rail berth");
                    if (carrier.Arrived && mode == TransportMode.Road && carrier.RoadBerth == 0)
                        Require(reservedRoadCells.Add(carrier.Cell), "occupied road node");
                }
            }
            Require(activeTrains <= 1, "conflicting rail permits");
            var maneuver=net.Carriers.FirstOrDefault(x=>x.Class==FreightClass.Train && x.TraversedLink!=0);
            if(maneuver!=null && maneuver.PathIndex<2)
            {
                var origin=maneuver.Cell;
                if(maneuver.PathIndex==1)
                {
                    var first=graph.Link(maneuver.Path[0]);
                    Require(first!=null,"protected rail origin");
                    origin=first.Other(origin);
                }
                Require(!net.Carriers.Any(x=>x.Id!=maneuver.Id && x.Arrived && x.Class==FreightClass.Train && x.Cell.Equals(origin)),"occupied rail departure");
            }
            Require(net.Demand.Select(x => (x.RouteId, x.BuildingId, x.Resource, x.OwnOnly)).Distinct().Count() == net.Demand.Count &&
                net.Demand.All(x => x.Since > 0 && x.Since <= s.Tick && net.Routes.Any(r => r.Id == x.RouteId &&
                    r.Stops.Any(stop => stop.BuildingId == x.BuildingId && stop.Operations.Any(op =>
                        op.Kind == OperationKind.Load && op.Resource == x.Resource && op.OwnOnly == x.OwnOnly)))), "freight demand history");
        }

        private static CellPos MinCell(CellPos a, CellPos b) => a.CompareTo(b) < 0 ? a : b;
    }
}
