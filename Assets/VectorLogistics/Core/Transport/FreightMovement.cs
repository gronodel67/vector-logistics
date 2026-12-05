using System;
using System.Collections.Generic;
using System.Linq;

namespace VectorLogistics.Core
{
    public sealed partial class Simulation
    {
        private void AdvanceFreight()
        {
            AdoptStarterTruck();
            var carriers = s.Freight.Carriers.OrderBy(x => x.Id).ToArray();
            foreach (var carrier in carriers)
            {
                if (!carrier.Arrived)
                {
                    if (s.Tick < carrier.DueTick) continue;
                    if (carrier.Class == FreightClass.Train)
                    {
                        if(!NetworkGraph.SafeBerth(carrier.Cell)){SetFreightReason(carrier,Reason.BerthTooShort,carrier.HomeStation);continue;}
                        var blocker=carriers.FirstOrDefault(x=>x.Class==FreightClass.Train && x.Arrived &&
                            (x.TraversedLink!=0 || x.Cell.Equals(carrier.Cell)));
                        if(blocker!=null){SetFreightReason(carrier,Reason.WaitingLane,carrier.HomeStation,blocker.Id);continue;}
                    }
                    else
                    {
                        // An order waiting outside the map can yield to a vehicle
                        // already committed to the gate's last service bay.
                        bool keepGateBay=s.Industry!=null &&
                            carriers.Count(v=>v.RoadBerth==Gate.Id)>=FreightRules.RoadBays-1;
                        if(keepGateBay || !ParkRoad(carrier,Gate.Id))
                        {
                            SetFreightReason(carrier,Reason.WaitingLane,Gate.Id);
                            continue;
                        }
                    }
                    SetFreightReason(carrier,Reason.None);
                    carrier.Arrived = true;
                    Event("FreightArrived", carrier.Id);
                }
                if (carrier.TraversedLink != 0) MoveFreight(carrier);
            }

            var departures = new List<(FreightCarrier Carrier, CellPos Goal)>();
            foreach (var carrier in carriers.Where(x => x.Arrived && x.TraversedLink == 0))
            {
                if (carrier.ReservationId != 0) continue;
                var route = s.Freight.Routes.FirstOrDefault(x => x.Id == carrier.RequestedRouteId);
                if (carrier.RouteId != carrier.RequestedRouteId || route != null && carrier.Revision != route.Revision)
                {
                    carrier.RouteId = carrier.RequestedRouteId;
                    carrier.Revision = route?.Revision ?? 0;
                    carrier.Stop = 0;
                    carrier.Path.Clear();
                    carrier.PathIndex = 0;
                    ResetFreightVisit(carrier);
                }
                if (route == null || !route.Enabled)
                {
                    carrier.Path.Clear();
                    carrier.PathIndex = 0;
                    SetFreightReason(carrier, Reason.None);
                    continue;
                }

                var destination = Building(route.Stops[carrier.Stop].BuildingId);
                var goal = FreightAccess(destination, route.Mode);
                if (carrier.Cell.Equals(goal))
                {
                    if (carrier.Class != FreightClass.Train && !ParkRoad(carrier, destination.Id))
                    {
                        SetFreightReason(carrier, Reason.WaitingLane, destination.Id);
                        continue;
                    }
                    carrier.Visiting = true;
                    continue;
                }
                if (carrier.Visiting) ResetFreightVisit(carrier);
                if (carrier.RequestedTick == 0) carrier.RequestedTick = s.Tick;
                departures.Add((carrier, goal));
            }

            var ordered = departures.OrderBy(x => x.Carrier.RequestedTick).ThenBy(x => x.Carrier.Id).ToArray();
            var rail = ordered.Where(x => x.Carrier.Class == FreightClass.Train).ToArray();
            AdmitRail(rail, carriers);
            var road = ordered.Where(x => x.Carrier.Class != FreightClass.Train).ToArray();
            foreach (var move in road) AdmitRoad(move.Carrier, move.Goal, carriers);
            if(s.Town!=null)ReleaseTownRoadBaySwaps(road);
            ReleaseRoadCycles(road, carriers);

            ProcessFreightCargo(carriers);
            if (s.Freight.Links.RemoveAll(x => x.Closing && !FreightUsesLink(x.Id)) > 0) s.GraphVersion++;
        }

        private void AdoptStarterTruck()
        {
                        if (s.ExpeditionState != 4) return;
            var truck = s.Vehicles.First(x => x.Kind == VehicleKind.Truck);
            if (s.Freight.Carriers.Any(x => x.Id == truck.Id)) return;
            s.Freight.Carriers.Add(new FreightCarrier { Id = truck.Id, Class = FreightClass.Truck, Cell = truck.Motion.Cell,
                InventoryId = truck.InventoryId, Arrived = true, HomeStation = Camp.Id, RoadBerth = Camp.Id, RoadBay = 0 });
        }

        private bool ParkRoad(FreightCarrier carrier, long building)
        {
            if (carrier.RoadBerth == building) return true;
            for (int i = 0; i < FreightRules.RoadBays; i++)
            {
                if (s.Freight.Carriers.Any(x => x.RoadBerth == building && x.RoadBay == i)) continue;
                carrier.RoadBerth = building;
                carrier.RoadBay = i;
                return true;
            }
            return false;
        }

        private static void ResetFreightVisit(FreightCarrier carrier)
        {
            carrier.Visiting = false;
            carrier.Operation = 0;
            carrier.Goal = -1;
            carrier.Transferred = carrier.WaitTicks = 0;
            carrier.RequestedTick = 0;
        }

        private static void SetFreightReason(FreightCarrier carrier, Reason reason, long entity = 0, long blocker = 0)
        {
            carrier.Reason = reason;
            carrier.BlockerEntity = entity;
            carrier.BlockingId = blocker;
        }

        private CellPos EndOfFreightPath(FreightCarrier carrier)
        {
            var end = carrier.Cell;
            for (int i = carrier.PathIndex; i < carrier.Path.Count; i++)
                end = NetworkGraph.Link(carrier.Path[i]).Other(end);
            return end;
        }

        private void MoveFreight(FreightCarrier carrier)
        {
            var link = NetworkGraph.Link(carrier.TraversedLink);
            var exit = link.Other(carrier.Cell);
            int speed = FreightRules.Speed(carrier.Class);
            if (carrier.Class != FreightClass.Train)
            {
                int load = s.Freight.Carriers.Count(x => x.Arrived && x.Class != FreightClass.Train && x.Id != carrier.Id &&
                    (x.TraversedLink == link.Id || x.TraversedLink == 0 && x.RoadBerth == 0 &&
                        (x.Cell.Equals(link.A) || x.Cell.Equals(link.B)) || x.TraversedLink != 0 &&
                        CellPos.Distance(x.Cell, exit) <= 1));
                speed = Math.Max(speed / 2, speed * 4 / (4 + load));
            }
            carrier.Progress = Math.Min(link.Length, carrier.Progress + speed);
            if (carrier.Progress >= FreightRules.TrainTail) carrier.TailLink = 0;
            if (carrier.Progress != link.Length) return;
            if (carrier.Class == FreightClass.Train) carrier.TailLink = link.Id;
            int facingSign = carrier.Class == FreightClass.Train && carrier.TrainReversed ? -1 : 1;
            carrier.Facing = new CellPos(facingSign*Math.Sign(exit.X - carrier.Cell.X), facingSign*Math.Sign(exit.Y - carrier.Cell.Y));
            carrier.Cell = exit;
            carrier.Progress = 0;
            carrier.Steps++;
            if(link.Bridge)carrier.BridgeCrossings++;
            carrier.PathIndex++;
            Inventory(carrier.InventoryId).Location = exit;
            if (carrier.Class == FreightClass.Train && carrier.PathIndex < carrier.Path.Count)
            {
                carrier.TraversedLink = carrier.Path[carrier.PathIndex];
                return;
            }
            carrier.TraversedLink = 0;
            carrier.TailLink = 0;
            if (carrier.PathIndex == carrier.Path.Count)
            {
                carrier.Path.Clear();
                carrier.PathIndex = 0;
            }
        }

        private Reason MissingFreightPath(TransportMode mode, CellPos from, CellPos to) =>
            EventRules.Active(s.Events?.Fire) && NetworkGraph.Find(mode,from,to,true)!=null ? Reason.EventFire : Reason.NoPath;

        private void AdmitRoad(FreightCarrier carrier, CellPos goal, FreightCarrier[] carriers)
        {
            if (carrier.PathVersion != s.GraphVersion || carrier.Path.Count == 0)
            {
                var path = NetworkGraph.Find(TransportMode.Road, carrier.Cell, goal);
                carrier.Path = path ?? new List<long>();
                carrier.PathVersion = s.GraphVersion;
                carrier.PathIndex = 0;
            }
            if (carrier.Path.Count == 0) { SetFreightReason(carrier, MissingFreightPath(TransportMode.Road,carrier.Cell,goal)); return; }
            var link = NetworkGraph.Link(carrier.Path[carrier.PathIndex]);
            var exit = link.Other(carrier.Cell);
            var peer = carriers.FirstOrDefault(x => x.Id != carrier.Id && x.Arrived && x.Class != FreightClass.Train &&
                (x.TraversedLink != 0 && NetworkGraph.Link(x.TraversedLink).Other(x.Cell).Equals(exit) ||
                    x.RoadBerth == 0 && x.Cell.Equals(exit)));
            var service = s.Vehicles.FirstOrDefault(x => x.Kind == VehicleKind.Bus && x.OrderId != 0 &&
                (x.Motion.Cell.Equals(exit) && !(s.Town!=null&&x.Motion.Path.Count>0&&x.Motion.Path[0].Equals(carrier.Cell)) || x.EdgeId != 0 && x.Motion.Path[0].Equals(exit)));
            if (peer != null || service != null)
            {
                SetFreightReason(carrier, Reason.WaitingLane, link.Id, peer?.Id ?? service.Id);
                return;
            }
            if (exit.Equals(goal))
            {
                var route = s.Freight.Routes.Single(x => x.Id == carrier.RouteId);
                long destination = route.Stops[carrier.Stop].BuildingId;
                if (!RoadBayAvailable(carrier, destination, carriers))
                {
                    SetFreightReason(carrier, Reason.WaitingLane, destination);
                    return;
                }
            }
            StartRoad(carrier, link.Id);
        }

        private static void StartRoad(FreightCarrier carrier, long linkId)
        {
            carrier.TraversedLink = linkId;
            carrier.RequestedTick = 0;
            carrier.RoadBerth = 0;
            carrier.RoadBay = -1;
            SetFreightReason(carrier, Reason.None);
        }

        private bool RoadBayAvailable(FreightCarrier carrier, long destination, FreightCarrier[] carriers)
        {
            int held = carriers.Count(x => x.RoadBerth == destination);
            if (held >= FreightRules.RoadBays) return false;
            if (held < FreightRules.RoadBays - 1) return true;
            var route = s.Freight.Routes.Single(x => x.Id == carrier.RouteId);
            var operation = route.Stops[carrier.Stop].Operations[0];
            if (operation.Kind == OperationKind.Load) return true;
            // Keep the final bay available to a loader when queued unloaders
            // cannot make space. A departing carrier still owns its current bay.
            var site = Building(destination);
            return Free(site.InventoryId, operation.Resource) > 0 ||
                carriers.Any(x => x.RoadBerth == destination && x.Reason != Reason.DestinationFull);
        }

        private void ReleaseRoadCycles((FreightCarrier Carrier, CellPos Goal)[] moves, FreightCarrier[] carriers)
        {
            var waiting = moves.Where(x => x.Carrier.TraversedLink == 0 && x.Carrier.BlockingId != 0 &&
                x.Carrier.Path.Count > x.Carrier.PathIndex).ToDictionary(x => x.Carrier.Id);
            if (waiting.Count < 2) return;
            foreach (var start in moves)
            {
                if (!waiting.TryGetValue(start.Carrier.Id, out var cursor)) continue;
                var chain = new List<(FreightCarrier Carrier, long Link)>();
                var seen = new HashSet<long>();
                while (seen.Add(cursor.Carrier.Id))
                {
                    var carrier = cursor.Carrier;
                    var link = NetworkGraph.Link(carrier.Path[carrier.PathIndex]);
                    var exit = link.Other(carrier.Cell);
                    if (!waiting.TryGetValue(carrier.BlockingId, out var blocker) || blocker.Carrier.RoadBerth != 0 ||
                        !blocker.Carrier.Cell.Equals(exit) || blocker.Carrier.TraversedLink != 0) break;
                    if (exit.Equals(cursor.Goal))
                    {
                        var route = s.Freight.Routes.Single(x => x.Id == carrier.RouteId);
                        if (!RoadBayAvailable(carrier, route.Stops[carrier.Stop].BuildingId, carriers)) break;
                    }
                    chain.Add((carrier, link.Id));
                    if (blocker.Carrier.Id == start.Carrier.Id && chain.Count > 1)
                    {
                        // Everyone releases a source and reserves a distinct exit.
                        // The two directions of a road keep their own lanes.
                        foreach (var leg in chain)
                        {
                            StartRoad(leg.Carrier, leg.Link);
                            waiting.Remove(leg.Carrier.Id);
                        }
                        break;
                    }
                    cursor = blocker;
                }
            }
        }
        private void ReleaseTownRoadBaySwaps((FreightCarrier Carrier,CellPos Goal)[] moves)
        {
            // Въезд на заполненную стоянку и выезд по встречной полосе освобождают места атомарно.
            foreach(var incoming in moves)
            {
                var a=incoming.Carrier;
                if(a.RoadBerth!=0||a.TraversedLink!=0||a.BlockingId!=0||a.PathIndex>=a.Path.Count)continue;
                var link=NetworkGraph.Link(a.Path[a.PathIndex]);if(!link.Other(a.Cell).Equals(incoming.Goal))continue;
                var route=s.Freight.Routes.Single(r=>r.Id==a.RouteId);long site=route.Stops[a.Stop].BuildingId;
                if(a.Reason!=Reason.WaitingLane||a.BlockerEntity!=site)continue;
                var outgoing=moves.FirstOrDefault(m=>m.Carrier.TraversedLink==0&&m.Carrier.RoadBerth==site&&m.Carrier.BlockingId==a.Id&&m.Carrier.PathIndex<m.Carrier.Path.Count&&m.Carrier.Path[m.Carrier.PathIndex]==link.Id);
                if(outgoing.Carrier==null)continue;
                StartRoad(outgoing.Carrier,link.Id);StartRoad(a,link.Id);Event("RoadBaySwap",site);
            }
        }

        private void AdmitRail((FreightCarrier Carrier, CellPos Goal)[] moves, FreightCarrier[] carriers)
        {
            var active = carriers.FirstOrDefault(x => x.Class == FreightClass.Train && x.TraversedLink != 0);
            if (active != null)
            {
                foreach (var move in moves) SetFreightReason(move.Carrier, Reason.WaitingLane, active.TraversedLink, active.Id);
                return;
            }
            if (moves.Length == 0) return;
            var occupied = carriers.Where(x => x.Class == FreightClass.Train && x.Arrived).ToDictionary(x => x.Cell);
            foreach (var move in moves)
            {
                if (!NetworkGraph.SafeBerth(move.Goal))
                {
                    SetFreightReason(move.Carrier, Reason.BerthTooShort);
                    continue;
                }
                if (occupied.TryGetValue(move.Goal, out var blocker))
                {
                    SetFreightReason(move.Carrier, Reason.WaitingLane, 0, blocker.Id);
                    if(blocker.Visiting && blocker.ReservationId==0 &&
                        (blocker.Reason==Reason.DestinationFull || blocker.Reason==Reason.WaitingCargo) && ProductiveRailVisit(move.Carrier))
                    {
                        foreach(var spare in RailBerths().Where(x=>!occupied.ContainsKey(x) && NetworkGraph.SafeBerth(x)).OrderBy(x=>x))
                        {
                            if(!StartRail(blocker,spare))continue;
                            // Keep this visit's operation and progress while another
                            // train uses the platform to supply or clear the stock.
                            blocker.Visiting=false;
                            return;
                        }
                    }
                    continue;
                }
                if (StartRail(move.Carrier, move.Goal)) return;
            }

            // All berths are private dead ends. Move one member of a closed swap
            // into a spare berth to open its previous position for the next train.
            var waiting = moves.ToDictionary(x => x.Carrier.Id);
            foreach (var move in moves)
            {
                var cursor = move;
                var seen = new HashSet<long>();
                while (seen.Add(cursor.Carrier.Id) && occupied.TryGetValue(cursor.Goal, out var blocker) &&
                    waiting.TryGetValue(blocker.Id, out var next))
                {
                    if (next.Carrier.Id == move.Carrier.Id)
                    {
                        foreach (var spare in RailBerths().Where(x => !occupied.ContainsKey(x) && NetworkGraph.SafeBerth(x)).OrderBy(x => x))
                            if (StartRail(move.Carrier, spare)) return;
                        SetFreightReason(move.Carrier, Reason.NoPassingSiding);
                        break;
                    }
                    cursor = next;
                }
            }
        }

        private bool ProductiveRailVisit(FreightCarrier carrier)
        {
            var route=s.Freight.Routes.Single(x=>x.Id==carrier.RouteId);
            var stop=route.Stops[carrier.Stop];
            var site=Building(stop.BuildingId);
            foreach(var operation in stop.Operations)
            {
                bool load=operation.Kind==OperationKind.Load;
                long source=load?site.InventoryId:carrier.InventoryId;
                long destination=load?carrier.InventoryId:site.InventoryId;
                if(Available(source,operation.Resource,operation.OwnOnly)!=null && Free(destination,operation.Resource)>0)return true;
            }
            return false;
        }

        private bool StartRail(FreightCarrier carrier, CellPos goal)
        {
            var path = NetworkGraph.Find(TransportMode.Rail, carrier.Cell, goal);
            if (path == null || path.Count == 0)
            {
                SetFreightReason(carrier, MissingFreightPath(TransportMode.Rail,carrier.Cell,goal));
                return false;
            }
            var next = NetworkGraph.Link(path[0]).Other(carrier.Cell);
            var direction = new CellPos(Math.Sign(next.X-carrier.Cell.X),Math.Sign(next.Y-carrier.Cell.Y));
            if(carrier.Facing.Equals(default(CellPos)))carrier.Facing=new CellPos(-direction.X,-direction.Y);
            carrier.TrainReversed = carrier.Facing.X*direction.X + carrier.Facing.Y*direction.Y < 0;
            carrier.Path = path;
            carrier.PathVersion = s.GraphVersion;
            carrier.PathIndex = 0;
            carrier.TraversedLink = path[0];
            carrier.RequestedTick = 0;
            SetFreightReason(carrier, Reason.None);
            return true;
        }
    }
}
