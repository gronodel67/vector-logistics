using System;
using System.Collections.Generic;
using System.Linq;

namespace VectorLogistics.Core
{
    public sealed partial class Simulation
    {
        private sealed class FreightTransfer
        {
            public FreightCarrier Carrier;
            public FreightRoute Route;
            public Building Site;
            public FreightOperation Operation;
            public long Destination;
            public long Since;
        }

        private void ProcessFreightCargo(FreightCarrier[] carriers)
        {
            var service = new HashSet<long>();
            var requests = new List<FreightTransfer>();
            foreach (var carrier in carriers.Where(x => x.Visiting))
            {
                if (carrier.ReservationId != 0)
                {
                    FinishFreightTransfer(carrier, service);
                    continue;
                }
                var route = s.Freight.Routes.First(x => x.Id == carrier.RouteId);
                if (!route.Enabled) continue;
                var stop = route.Stops[carrier.Stop];
                var site = Building(stop.BuildingId);
                if (EventRules.ClosedSite(s,config,site)) { SetFreightReason(carrier,Reason.EventFire,site.Id); continue; }
                var op = stop.Operations[carrier.Operation];
                bool load = op.Kind == OperationKind.Load;
                long source = load ? site.InventoryId : carrier.InventoryId;
                long destination = load ? carrier.InventoryId : site.InventoryId;
                var lot = Available(source, op.Resource, op.OwnOnly, load ? null : site);
                if (carrier.Goal < 0)
                {
                    if (load)
                    {
                        int available = (int)s.Lots.Where(x => x.InventoryId == source && x.Resource == op.Resource &&
                            (!op.OwnOnly || IndustryRules.Own(s,x))).Sum(x => x.Quantity - Reserved(x.Id));
                        carrier.Goal = FreightRules.LoadGoal(op, (int)s.Lots.Where(x=>x.InventoryId==carrier.InventoryId && x.Resource==op.Resource && (!op.OwnOnly || IndustryRules.Own(s,x))).Sum(x=>x.Quantity),
                            (int)Free(destination, op.Resource), available);
                    }
                    else carrier.Goal = (int)Math.Min(op.Quantity, s.Lots.Where(x => x.InventoryId == source &&
                        x.Resource == op.Resource && (!op.OwnOnly || IndustryRules.Own(s,x))).Sum(x => x.Quantity));
                }
                if (load && (carrier.Goal > carrier.Transferred || op.Wait == FreightWait.Immediate && Free(destination, op.Resource) > 0))
                    FreightDemandFor(route.Id, site.Id, op);
                if (!load && s.Industry!=null && lot==null && carrier.Transferred<carrier.Goal &&
                    Available(source,op.Resource,op.OwnOnly)!=null)
                {
                    SetFreightReason(carrier,Reason.InvalidOrigin,site.Id);
                    continue;
                }
                if (carrier.Transferred >= carrier.Goal || lot == null && (!load || op.Wait == FreightWait.Immediate))
                {
                    AdvanceFreightOperation(carrier, route);
                    continue;
                }
                var demand = load ? FreightDemandFor(route.Id, site.Id, op) : null;
                if (lot == null)
                {
                    SetFreightReason(carrier, Reason.WaitingCargo, site.Id);
                    if (++carrier.WaitTicks >= op.Timeout) AdvanceFreightOperation(carrier, route);
                    continue;
                }
                if (Free(destination, op.Resource) == 0)
                {
                    SetFreightReason(carrier, Reason.DestinationFull, site.Id);
                    continue;
                }
                SetFreightReason(carrier, Reason.Queued, site.Id);
                if (carrier.RequestedTick == 0) carrier.RequestedTick = s.Tick;
                requests.Add(new FreightTransfer { Carrier = carrier, Route = route, Site = site, Operation = op,
                    Destination = destination, Since = demand?.Since ?? carrier.RequestedTick });
            }

            foreach (var request in requests
                .OrderBy(x => s.Tick - x.Since >= FreightRules.AgingTicks ? 0 : 1)
                .ThenByDescending(x => s.Tick - x.Since >= FreightRules.AgingTicks ? 0 : x.Route.Priority)
                .ThenBy(x => s.Tick - x.Since >= FreightRules.AgingTicks ? x.Since : x.Carrier.RequestedTick)
                .ThenBy(x => x.Route.Id).ThenBy(x => x.Carrier.Id))
            {
                if (service.Contains(request.Site.Id)) continue;
                var carrier = request.Carrier;
                var op = request.Operation;
                bool load = op.Kind == OperationKind.Load;
                var lot = Available(load ? request.Site.InventoryId : carrier.InventoryId, op.Resource, op.OwnOnly,load ? null : request.Site);
                if (lot == null) continue;
                long amount = Math.Min(FreightRules.Quantum, Math.Min(carrier.Goal - carrier.Transferred,
                    Math.Min(lot.Quantity - Reserved(lot.Id), Free(request.Destination, op.Resource))));
                if (amount <= 0) continue;
                var reservation = Reserve(carrier.Id, lot, request.Destination, amount);
                carrier.ReservationId = reservation.Id;
                carrier.ServiceTicks = 0;
                service.Add(request.Site.Id);
                SetFreightReason(carrier, Reason.Servicing, request.Site.Id);
                if (load)
                    s.Freight.Demand.RemoveAll(x => x.RouteId == request.Route.Id && x.BuildingId == request.Site.Id &&
                        x.Resource == op.Resource && x.OwnOnly == op.OwnOnly);
            }
        }

        private FreightDemand FreightDemandFor(long route, long site, FreightOperation op)
        {
            var demand = s.Freight.Demand.FirstOrDefault(x => x.RouteId == route && x.BuildingId == site &&
                x.Resource == op.Resource && x.OwnOnly == op.OwnOnly);
            if (demand != null) return demand;
            demand = new FreightDemand { RouteId = route, BuildingId = site, Resource = op.Resource, OwnOnly = op.OwnOnly, Since = s.Tick };
            s.Freight.Demand.Add(demand);
            return demand;
        }

        private void FinishFreightTransfer(FreightCarrier carrier, HashSet<long> service)
        {
            // The route may have been replaced while the transfer was active.
            // The saved reservation remains the authority until the quantum commits.
            var reservation = s.Reservations.Single(x => x.Id == carrier.ReservationId);
            var lot = s.Lots.Single(x => x.Id == reservation.LotId);
            bool load = reservation.DestinationInventoryId == carrier.InventoryId;
            var site = s.Buildings.Single(x => x.InventoryId == (load ? lot.InventoryId : reservation.DestinationInventoryId));
            service.Add(site.Id);
            if (EventRules.ClosedSite(s,config,site))
            {
                var requested=s.Freight.Routes.FirstOrDefault(r=>r.Id==carrier.RequestedRouteId);
                if(requested==null||!requested.Enabled||requested.Id!=carrier.RouteId||requested.Revision!=carrier.Revision)
                {
                    Release(carrier.ReservationId);
                    carrier.ReservationId=0;
                    carrier.ServiceTicks=0;
                    ResetFreightVisit(carrier);
                }
                SetFreightReason(carrier,Reason.EventFire,site.Id);
                return;
            }
            if (carrier.Reason==Reason.EventFire) SetFreightReason(carrier,Reason.Servicing,site.Id);
            if (++carrier.ServiceTicks < config.ServiceTicksPerUnit * reservation.Quantity) return;
            long fromInventory=lot.InventoryId;
            int quantity = (int)reservation.Quantity;
            var moved = CommitTransfer(reservation);
            if (!load && site.Kind == BuildingKind.Gate && CanSell(config,s,moved))
                Sell(moved, moved.Quantity);
            carrier.ReservationId = 0;
            carrier.ServiceTicks = 0;
            carrier.Transferred += quantity;
            if (!load) carrier.Deliveries++;
            Event("CargoTransferred", carrier.Id);
            events[events.Count-1].Transfer=new FreightTransferEvent { FromInventory=fromInventory, ToInventory=reservation.DestinationInventoryId,
                LotId=moved.Id,ParentId=moved.ParentId,ProductionId=moved.ProductionId,SourceEventId=moved.SourceEventId,
                Resource=moved.Resource,Origin=moved.Origin,Quantity=quantity };
        }

        private static void AdvanceFreightOperation(FreightCarrier carrier, FreightRoute route)
        {
            int next = carrier.Operation + 1;
            if (next == route.Stops[carrier.Stop].Operations.Count)
            {
                carrier.Stop = (carrier.Stop + 1) % route.Stops.Count;
                ResetFreightVisit(carrier);
            }
            else
            {
                carrier.Operation = next;
                carrier.Goal = -1;
                carrier.Transferred = carrier.WaitTicks = 0;
                carrier.RequestedTick = 0;
            }
            SetFreightReason(carrier, Reason.None);
        }
    }
}
