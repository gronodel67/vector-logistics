using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace VectorLogistics.Core
{
    public sealed partial class Simulation
    {
        internal static bool ValidFreightPayload(GameCommand command)
        {
            var request = command.Freight;
            if (request == null) return command.Kind != CommandKind.Freight;
            return command.Kind == CommandKind.Freight &&
                Enum.IsDefined(typeof(FreightCommandKind), request.Kind) && Enum.IsDefined(typeof(FreightClass), request.Class) &&
                Enum.IsDefined(typeof(TransportMode), request.Mode) && request.RouteId >= 0 &&
                request.Route != null && request.Route.Name != null && request.Route.Name.Length <= 64 &&
                Encoding.UTF8.GetByteCount(request.Route.Name) <= 256 &&
                request.Route.Stops != null && request.Route.Stops.Count <= FreightRules.MaxStops &&
                request.Route.Stops.All(x => x != null && x.Operations != null && x.Operations.Count <= FreightRules.MaxOperations &&
                    x.Operations.All(y => y != null));
        }

        public Reason PreviewFreight(GameCommand command, out long cost, out long boards, out long steel, out long work)
        {
            cost = boards = steel = work = 0;
            if (s.Freight == null || !ValidFreightPayload(command) || command.Freight == null) return Reason.InvalidCommand;
            var request = command.Freight;
            if (request.Kind == FreightCommandKind.Route) return CheckFreightRoute(request.Route);
            if (request.Kind == FreightCommandKind.Station)
            {
                var check = CheckFreightStation(command,out _);
                if (check != Reason.None) return check;
                var definition = config.Definition(BuildingKind.FreightStation);
                cost = definition.Fee; boards = definition.Boards; steel = definition.Steel; work = definition.Work;
                return CanPay(cost) ? Reason.None : Reason.InsufficientCash;
            }
            var result = PlanFreightLinks(command, out var links);
            foreach (var link in links)
            {
                var definition = config.Definition(LinkKind(link));
                cost += definition.Fee; boards += definition.Boards; steel += definition.Steel; work += definition.Work;
            }
            return result != Reason.None ? result : CanPay(cost) ? Reason.None : Reason.InsufficientCash;
        }

        private Reason CheckFreightStation(GameCommand command,out int rotation)
        {
            rotation=FreightStationLayout.Rotation(command.Origin,command.Access);
            if (command.Cells.Count != 1 || s.Buildings.Count(x => x.Stage != Stage.Cancelled) >= TownRules.BuildingLimit(config))
                return Reason.InvalidPlacement;
            var rail = command.Cells[0];
            if (s.Buildings.Any(x => x.Stage != Stage.Cancelled && x.Access.Equals(command.Access))) return Reason.InvalidPlacement;
            if(NetworkGraph.At(TransportMode.Rail,rail).Count>0 && !NetworkGraph.SafeBerth(rail))return Reason.BerthTooShort;
            if (!s.InBounds(rail) || CellPos.Distance(rail, command.Origin) != 1 || rail.Equals(command.Access) ||
                IndustryWorld.Reserved(s.Industry,rail,true) || PlacementValidator.Occupied(s, config, rail) || s.Cells[s.Index(rail)].Surface == Surface.Water ||
                s.Cells[s.Index(rail)].Surface == Surface.Mountain || RailBerths().Contains(rail) ||
                s.Buildings.Any(x => x.Kind == BuildingKind.FreightStation && x.Stage < Stage.Ready && x.RoadEnd.Equals(rail)))
                return Reason.InvalidPlacement;
            if(EventRules.ClosedCell(s,rail))return Reason.EventFire;
            var reason=PlacementValidator.Building(s,config,BuildingKind.FreightStation,command.Origin,rotation,command.Access);
            if(reason==Reason.None)return reason;
            rotation+=4;
            var mirrored=PlacementValidator.Building(s,config,BuildingKind.FreightStation,command.Origin,rotation,command.Access);
            return mirrored==Reason.None?Reason.None:reason;
        }

        public List<CellPos> PreviewFreightFootprint(GameCommand command)
        {
            if(command?.Freight?.Kind!=FreightCommandKind.Station || s.Freight==null)return new List<CellPos>();
            CheckFreightStation(command,out int rotation);
            return FreightStationLayout.Footprint(command.Origin,rotation);
        }

        private static BuildingKind LinkKind(FreightLink link) => link.Bridge
            ? (BuildingKind)((int)BuildingKind.BridgeTwo + link.Length / 4000 - 2) : BuildingKind.TrackWorks;

        private Reason PlanFreightLinks(GameCommand command, out List<FreightLink> plan)
        {
            plan = new List<FreightLink>();
            var request = command.Freight;
            bool bridge = request.Kind == FreightCommandKind.Bridge;
            if ((!bridge && request.Kind != FreightCommandKind.Track) || (!bridge && request.Mode != TransportMode.Rail) ||
                command.Cells.Count < 2 || command.Cells.Count > 64 || bridge && command.Cells.Count != 2)
                return Reason.InvalidPlacement;
            for (int i = 1; i < command.Cells.Count; i++)
            {
                var a = command.Cells[i - 1];
                var b = command.Cells[i];
                if (!s.InBounds(a) || !s.InBounds(b)) return Reason.InvalidPlacement;
                if (EventRules.ClosedLink(s,a,b)) return Reason.EventFire;
                int span = CellPos.Distance(a, b);
                if (bridge ? span < 2 || span > FreightRules.MaxBridgeSpan || a.X != b.X && a.Y != b.Y : span != 1) return Reason.InvalidPlacement;
                if(IndustryWorld.Reserved(s.Industry,a,request.Mode==TransportMode.Rail) ||
                    IndustryWorld.Reserved(s.Industry,b,request.Mode==TransportMode.Rail))return Reason.InvalidPlacement;
                var aCell = s.Cells[s.Index(a)];
                var bCell = s.Cells[s.Index(b)];
                if (aCell.Surface == Surface.Water || bCell.Surface == Surface.Water ||
                    aCell.Surface == Surface.Mountain || bCell.Surface == Surface.Mountain ||
                    PlacementValidator.Occupied(s, config, a) || PlacementValidator.Occupied(s, config, b)) return Reason.InvalidPlacement;
                if(request.Mode==TransportMode.Rail && (s.Roads.Any(x=>FreightGraph.OnSegment(a,b,x.A) || FreightGraph.OnSegment(a,b,x.B)) ||
                    s.Buildings.Any(x=>x.Kind==BuildingKind.Road && x.Stage!=Stage.Cancelled &&
                    (FreightGraph.OnSegment(a,b,x.Origin) || FreightGraph.OnSegment(a,b,x.RoadEnd)))))return Reason.InvalidPlacement;
                int rise = Math.Abs(aCell.HeightDm - bCell.HeightDm);
                if (rise > span * (request.Mode == TransportMode.Rail ? 5 : 10)) return Reason.SlopeExceeded;
                if(bridge)
                {
                    bool water=false;
                    for(int n=1;n<span;n++)
                    {
                        var point=new CellPos(a.X+Math.Sign(b.X-a.X)*n,a.Y+Math.Sign(b.Y-a.Y)*n);
                        var cell=s.Cells[s.Index(point)];
                        int deck=(aCell.HeightDm*(span-n)+bCell.HeightDm*n)/span;
                        water|=cell.Surface==Surface.Water;
                        if(cell.Surface==Surface.Mountain || cell.HeightDm>deck || IndustryWorld.Reserved(s.Industry,point,true) || PlacementValidator.Occupied(s,config,point))return Reason.InvalidPlacement;
                    }
                    if(!water)return Reason.InvalidPlacement;
                }
                if (plan.Concat(s.Freight.Links).Any(x => LinksConflict(x, a, b, bridge, request.Mode)))
                    return Reason.InvalidPlacement;
                if (request.Mode == TransportMode.Rail && RailBerths().Any(berth =>
                    NetworkGraph.SafeBerth(berth) && (TouchesBerth(berth, a) || TouchesBerth(berth, b))))
                    return Reason.NoPassingSiding;
                if (WalkerPathfinder.Find(s, config, a, Camp.Access) == null) return Reason.NoPath;
                plan.Add(new FreightLink { A = a, B = b, Bridge = bridge, Mode = request.Mode, Length = span * 4000, Slope = rise });
            }
            if (s.Freight.Links.Count + plan.Count > FreightRules.LinkLimit || s.Buildings.Count(x => x.Stage != Stage.Cancelled) + plan.Count > TownRules.BuildingLimit(config))
                return Reason.InvalidPlacement;
            return Reason.None;
        }

        private bool TouchesBerth(CellPos berth, CellPos cell) =>
            berth.Equals(cell) || NetworkGraph.At(TransportMode.Rail, berth)[0].Other(berth).Equals(cell);

        private static bool LinksConflict(FreightLink old, CellPos a, CellPos b, bool bridge, TransportMode mode)
        {
            if(old.Mode!=mode && (FreightGraph.OnSegment(old.A,old.B,a) || FreightGraph.OnSegment(old.A,old.B,b) ||
                FreightGraph.OnSegment(a,b,old.A) || FreightGraph.OnSegment(a,b,old.B)))return true;
            if(old.Mode==TransportMode.Rail && mode==TransportMode.Rail && (old.Bridge || bridge))
            {
                if(!SafeRailJoin(old.A,old.B,a,b) || !SafeRailJoin(a,b,old.A,old.B))return true;
            }
            if(old.Bridge && (FreightSurface.Interior(old,a) || FreightSurface.Interior(old,b)))return true;
            if(bridge && ((FreightGraph.OnSegment(a,b,old.A) && !a.Equals(old.A) && !b.Equals(old.A)) ||
                (FreightGraph.OnSegment(a,b,old.B) && !a.Equals(old.B) && !b.Equals(old.B))))return true;
            if (old.Mode == mode && (old.A.Equals(a) && old.B.Equals(b) || old.A.Equals(b) && old.B.Equals(a))) return true;
            if (!old.Bridge || !bridge) return false;
            int length = CellPos.Distance(a, b);
            for (int i = 1; i < length; i++)
                if (FreightGraph.OnSegment(old.A, old.B, new CellPos(a.X + i * Math.Sign(b.X - a.X), a.Y + i * Math.Sign(b.Y - a.Y)))) return true;
            return false;
        }

        internal static bool SafeRailJoin(CellPos a,CellPos b,CellPos c,CellPos d)
        {
            CellPos shared,other,inside;
            if(a.Equals(c)||a.Equals(d)){shared=a;inside=b;other=a.Equals(c)?d:c;}
            else if(b.Equals(c)||b.Equals(d)){shared=b;inside=a;other=b.Equals(c)?d:c;}
            else return true;
            int x=inside.X-shared.X,y=inside.Y-shared.Y,ox=other.X-shared.X,oy=other.Y-shared.Y;
            return x*oy-y*ox==0 && x*ox+y*oy<0;
        }

        internal static bool ValidFreightRoute(FreightRoute route,bool industry=false)
        {
            if (route.Name == null || route.Name.Length > 64 || !Enum.IsDefined(typeof(TransportMode), route.Mode) || route.Priority < 0 || route.Priority > 9 ||
                route.Id < 0 || route.Revision < 0 || route.Stops.Count < 2) return false;
            var resources = new HashSet<Resource>();
            foreach (var stop in route.Stops)
            {
                if (stop.Operations.Count == 0) return false;
                foreach (var op in stop.Operations)
                {
                    if (!Enum.IsDefined(typeof(OperationKind), op.Kind) || !Enum.IsDefined(typeof(Resource), op.Resource) ||
                        !Enum.IsDefined(typeof(FreightWait), op.Wait) || op.Quantity < 1 || op.Quantity > 24 || op.Percent < 0 ||
                        op.Percent > 100 || op.Timeout < 1 || op.Timeout > 600 || op.OwnOnly && !industry && op.Resource != Resource.Steel) return false;
                    resources.Add(op.Resource);
                }
            }
            return route.Mode != TransportMode.Rail || resources.Count == 1;
        }

        public Reason CheckFreightRoute(FreightRoute route) => CheckFreightRoute(route, out _);

        public Reason CheckFreightRoute(FreightRoute route, out int failedStop)
        {
            failedStop = 0;
            if (s.Freight == null || route == null || route.Stops == null || route.Stops.Count > FreightRules.MaxStops ||
                route.Stops.Any(x => x == null || x.Operations == null || x.Operations.Count > FreightRules.MaxOperations || x.Operations.Any(op => op == null)) || !ValidFreightRoute(route,s.Industry!=null) || route.Stops.SelectMany(x=>x.Operations).Any(op=>!TownRules.ResourceAllowed(s,op.Resource))) return Reason.InvalidCommand;
            var facilities = new List<Building>();
            foreach (var stop in route.Stops)
            {
                failedStop = facilities.Count;
                var site = Building(stop.BuildingId);
                if (site == null || site.Kind == BuildingKind.RecoveryCache || TownRules.IsHousing(site.Kind) && site.Kind!=BuildingKind.Camp ||
                    FreightRules.IsLinear(site.Kind) || route.Mode == TransportMode.Rail && site.Kind != BuildingKind.FreightStation)
                    return Reason.InvalidPlacement;
                if (site.Stage != Stage.Ready) return Reason.FreightUnderConstruction;
                if (route.Mode == TransportMode.Rail && !NetworkGraph.SafeBerth(site.RoadEnd)) return Reason.BerthTooShort;
                facilities.Add(site);
            }
            for (int i = 0; i < facilities.Count; i++)
            {
                failedStop = i;
                var from = FreightAccess(facilities[i], route.Mode);
                var to = FreightAccess(facilities[(i + 1) % facilities.Count], route.Mode);
                if (NetworkGraph.Find(route.Mode, from, to) == null) return Reason.NoPath;
            }
            return Reason.None;
        }

        private Reason ApplyFreight(GameCommand command, CommandReceipt receipt)
        {
            if (s.Freight == null) return Reason.InvalidCommand;
            var request = command.Freight;
            switch (request.Kind)
            {
                case FreightCommandKind.Track:
                case FreightCommandKind.Bridge:
                {
                    var check = PlanFreightLinks(command, out var plan);
                    if (check != Reason.None) return check;
                    long fee = plan.Sum(x => config.Definition(LinkKind(x)).Fee);
                    if (!CanPay(fee)) return CashRejected(receipt, fee);
                    foreach (var link in plan)
                    {
                        var site = NewFreightSite(LinkKind(link), link.A, link.A, link.B, receipt);
                        link.Id = site.Id;
                        s.Freight.Links.Add(link);
                    }
                    return Reason.None;
                }
                case FreightCommandKind.Station:
                {
                    var check = CheckFreightStation(command,out int rotation);
                    if (check != Reason.None) return check;
                    long cost = config.Definition(BuildingKind.FreightStation).Fee;
                    if (!CanPay(cost)) return CashRejected(receipt, cost);
                    var station=NewFreightSite(BuildingKind.FreightStation, command.Origin, command.Access, command.Cells[0], receipt);
                    station.Rotation=rotation;
                    return Reason.None;
                }
                case FreightCommandKind.Siding:
                    if (s.Freight.Sidings.Count >= 64 || !NetworkGraph.SafeBerth(command.Origin) || RailBerths().Contains(command.Origin))
                        return Reason.BerthTooShort;
                    s.Freight.Sidings.Add(command.Origin);
                    s.Freight.Sidings.Sort();
                    return Reason.None;
                case FreightCommandKind.CloseLink:
                    return CloseFreightLink(command.EntityId);
                case FreightCommandKind.Route:
                    return ReplaceFreightRoute(command, receipt);
                case FreightCommandKind.Assign:
                    return AssignFreight(command.EntityId, request.RouteId);
                case FreightCommandKind.Order:
                    return OrderFreight(command, receipt);
                default:
                    return Reason.InvalidCommand;
            }
        }

        private Building NewFreightSite(BuildingKind kind, CellPos origin, CellPos access, CellPos end, CommandReceipt receipt)
        {
            var site = new Building { Id = Id(), Kind = kind, Origin = origin, Access = access, RoadEnd = end };
            Debit(config.Definition(kind).Fee, 2, site.Id);
            site.InventoryId = CreateInventory(site.Id, 128, access).Id;
            s.Buildings.Add(site);
            receipt.CreatedIds.Add(site.Id);
            return site;
        }

        private Reason CloseFreightLink(long id)
        {
            var link = s.Freight.Links.FirstOrDefault(x => x.Id == id);
            if (link == null || link.Closing || Building(id) != null) return Reason.InvalidPlacement;
            if (link.Mode == TransportMode.Rail && s.Freight.Carriers.Any(x => x.Class == FreightClass.Train &&
                (TouchesProtectedBerth(x.Cell, link) || x.Path.Count > 0 && TouchesProtectedBerth(EndOfFreightPath(x), link))))
                return Reason.NoPassingSiding;
            link.Closing = true;
            s.GraphVersion++;
            return Reason.None;
        }

        private bool TouchesProtectedBerth(CellPos berth, FreightLink link)
        {
            if (!NetworkGraph.SafeBerth(berth)) return false;
            return TouchesBerth(berth, link.A) || TouchesBerth(berth, link.B);
        }

        private Reason ReplaceFreightRoute(GameCommand command, CommandReceipt receipt)
        {
            var draft = command.Freight.Route;
            var prior = s.Freight.Routes.FirstOrDefault(x => x.Id == draft.Id);
            if (draft.Id != 0 && prior == null || command.ExpectedRevision != (prior?.Revision ?? 0)) return Reason.StaleRouteRevision;
            if (prior == null && s.Freight.Routes.Count >= FreightRules.RouteLimit) return Reason.RouteLimit;
            if (!ValidFreightRoute(draft,s.Industry!=null)) return Reason.InvalidCommand;
            var check = CheckFreightRoute(draft);
            if (check != Reason.None && (draft.Enabled || check != Reason.NoPath && check != Reason.BerthTooShort)) return check;
            if (prior != null && s.Freight.Carriers.Any(x => (x.RouteId == prior.Id || x.RequestedRouteId == prior.Id) && !CompatibleRoute(x, draft)))
                return Reason.FreightIncompatible;
            var route = CanonicalStateWriter.Clone(draft);
            route.Id = prior?.Id ?? Id();
            route.Revision = (prior?.Revision ?? 0) + 1;
            if (prior != null) s.Freight.Routes.Remove(prior);
            s.Freight.Routes.Add(route);
            s.Freight.Demand.RemoveAll(x => x.RouteId == route.Id && !route.Stops.Any(stop => stop.BuildingId == x.BuildingId &&
                stop.Operations.Any(op => op.Kind == OperationKind.Load && op.Resource == x.Resource && op.OwnOnly == x.OwnOnly)));
            receipt.CreatedIds.Add(route.Id);
            return Reason.None;
        }

        private bool CompatibleRoute(FreightCarrier carrier, FreightRoute route)
        {
            if (FreightRules.Mode(carrier.Class) != route.Mode) return false;
            var resources = route.Stops.SelectMany(x => x.Operations).Select(x => x.Resource).Distinct().ToArray();
            return resources.All(x => FreightRules.Compatible(carrier.Class, x)) &&
                (carrier.Class != FreightClass.Train || s.Lots.Where(x => x.InventoryId == carrier.InventoryId).All(x => resources.Contains(x.Resource)) &&
                    !s.Reservations.Any(r => r.DestinationInventoryId == carrier.InventoryId && !resources.Contains(r.Resource)));
        }

        private Reason AssignFreight(long id, long routeId)
        {
            var carrier = s.Freight.Carriers.FirstOrDefault(x => x.Id == id && x.Arrived);
            var route = s.Freight.Routes.FirstOrDefault(x => x.Id == routeId);
            if (carrier == null || routeId != 0 && route == null) return Reason.InvalidCommand;
            if (route != null && !CompatibleRoute(carrier, route)) return Reason.FreightIncompatible;
            if (route != null && route.Enabled)
            {
                var check = CheckFreightRoute(route);
                if (check != Reason.None) return check;
                if (NetworkGraph.Find(route.Mode, carrier.Cell, FreightAccess(Building(route.Stops[0].BuildingId), route.Mode)) == null)
                    return Reason.NoPath;
            }
            carrier.RequestedRouteId = routeId;
            return Reason.None;
        }

        private Reason OrderFreight(GameCommand command, CommandReceipt receipt)
        {
            var kind = command.Freight.Class;
            var mode = FreightRules.Mode(kind);
            int pendingStarter = mode == TransportMode.Road && s.ExpeditionState != 4 ? 1 : 0;
            if (pendingStarter + s.Freight.Carriers.Count(x => FreightRules.Mode(x.Class) == mode) >=
                (mode == TransportMode.Rail ? FreightRules.TrainLimit : FreightRules.RoadLimit)) return Reason.VehicleLimit;
            var home = mode == TransportMode.Rail ? Building(command.EntityId) : Gate;
            if (home == null || home.Stage != Stage.Ready || mode == TransportMode.Rail && home.Kind != BuildingKind.FreightStation)
                return Reason.InvalidPlacement;
            var cell = FreightAccess(home, mode);
            if (mode == TransportMode.Rail)
            {
                if (!NetworkGraph.SafeBerth(cell)) return Reason.BerthTooShort;
                var peers = s.Freight.Carriers.Where(x => x.Class == FreightClass.Train && NetworkGraph.Find(mode, x.Cell, cell) != null).ToArray();
                if (peers.Length > 0 && (!s.Freight.Sidings.Any(x => NetworkGraph.SafeBerth(x) && NetworkGraph.Find(mode, x, cell) != null) ||
                    RailBerths().Count(x => NetworkGraph.SafeBerth(x) && NetworkGraph.Find(mode, x, cell) != null) <= peers.Length + 1))
                    return Reason.NoPassingSiding;
            }
            int cost = FreightRules.Price(kind);
            if (!CanPay(cost)) return CashRejected(receipt, cost);
            var carrier = new FreightCarrier { Id = Id(), Class = kind, HomeStation = home.Id, Cell = cell, DueTick = s.Tick + config.TruckDelay };
            carrier.InventoryId = CreateInventory(carrier.Id, FreightRules.Capacity(kind), cell).Id;
            Debit(cost, 7, carrier.Id);
            s.Freight.Carriers.Add(carrier);
            receipt.CreatedIds.Add(carrier.Id);
            return Reason.None;
        }
    }
}
