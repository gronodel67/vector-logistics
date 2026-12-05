using System;
using System.Collections.Generic;
using System.Linq;
namespace VectorLogistics.Core
{
    public sealed partial class Simulation
    {
        private RouteOperation Operation(Vehicle v) {return s.Route.Stops[v.StopIndex].Operations[v.OperationIndex];}
        private Lot CargoCandidate(Vehicle v,Building facility,RouteOperation op)
        {return Available(op.Kind==OperationKind.Load?facility.InventoryId:v.InventoryId,op.Resource,op.OwnOnly);}
        private void NextOperation(Vehicle truck)
        {
            truck.OperationIndex++;truck.EffectiveTarget=-1;truck.Transferred=0;truck.WaitTicks=0;truck.ServiceTicks=0;truck.ReservationId=0;
            if(truck.OperationIndex<s.Route.Stops[truck.StopIndex].Operations.Count)return;
            truck.StopIndex=(truck.StopIndex+1)%s.Route.Stops.Count;ResetVisit(truck);
        }
        private void ProcessCargo()
        {
            var permits=new HashSet<long>();
            var chosen=new Dictionary<long,long>();
            foreach(var group in s.Vehicles.Where(x=>x.Kind==VehicleKind.Truck && x.Assigned && x.ParkedAt!=0 && !IsDeparting(x)).GroupBy(x=>x.ParkedAt))
            {
                var facility=Building(group.Key);if(facility==null)continue;
                var active=group.Where(x=>x.ReservationId!=0).OrderBy(x=>x.FirstWaitingTick).ThenBy(x=>x.Id).FirstOrDefault();
                if(active!=null){chosen[group.Key]=active.Id;continue;}
                foreach(var truck in group.OrderBy(x=>x.FirstWaitingTick).ThenBy(x=>x.Id))
                {
                    if(truck.RouteRevision!=s.Route.Revision)continue;
                    var operation=Operation(truck);long destination=operation.Kind==OperationKind.Load?truck.InventoryId:facility.InventoryId;
                    if(truck.EffectiveTarget==0 || (truck.EffectiveTarget>0&&truck.Transferred>=truck.EffectiveTarget))continue;
                    if(CargoCandidate(truck,facility,operation)!=null && Free(destination,operation.Resource)>0){chosen[group.Key]=truck.Id;break;}
                }
            }
            foreach(var v in s.Vehicles.Where(x=>x.Kind==VehicleKind.Truck && x.Assigned && x.ParkedAt!=0 && !IsDeparting(x)).OrderBy(x=>x.FirstWaitingTick).ThenBy(x=>x.Id).ToArray())
            {
                if(!s.Route.Enabled && v.ReservationId==0)continue;
                var facility=Building(v.ParkedAt);if(facility==null||facility.Stage!=Stage.Ready){v.Status=VehicleStatus.WaitingNoPath;continue;}
                if(v.RouteRevision!=s.Route.Revision && v.ReservationId==0){ResetVisit(v,true);continue;}
                if(v.ReservationId!=0)
                {
                    if(permits.Contains(facility.Id))continue;permits.Add(facility.Id);
                    v.ServiceTicks++;
                    if(v.ServiceTicks<config.ServiceTicksPerUnit){v.Status=VehicleStatus.Servicing;continue;}
                    var reservation=s.Reservations.Single(x=>x.Id==v.ReservationId);var moved=CommitTransfer(reservation);
                    if(reservation.DestinationInventoryId!=v.InventoryId && facility.Kind==BuildingKind.Gate && moved.Origin==Origin.OwnProduced && moved.Resource==Resource.Steel)Sell(moved,moved.Quantity);
                    v.ReservationId=0;v.ServiceTicks=0;v.Transferred++;Event("CargoTransferred",v.Id);
                    if(v.RouteRevision!=s.Route.Revision){ResetVisit(v,true);continue;}
                    if(v.Transferred>=v.EffectiveTarget)NextOperation(v);
                    continue;
                }
                var op=Operation(v);
                if(v.EffectiveTarget<0)
                {
                    v.EffectiveTarget=op.Kind==OperationKind.Load?(int)Math.Min(op.Quantity,Free(v.InventoryId,op.Resource)):(int)Math.Min(op.Quantity,s.Lots.Where(x=>x.InventoryId==v.InventoryId && x.Resource==op.Resource && (!op.OwnOnly||x.Origin==Origin.OwnProduced)).Sum(x=>x.Quantity));
                    if(op.Kind==OperationKind.Load && op.Wait==WaitMode.Immediate)v.EffectiveTarget=(int)Math.Min(v.EffectiveTarget,s.Lots.Where(x=>x.InventoryId==facility.InventoryId && x.Resource==op.Resource && (!op.OwnOnly||x.Origin==Origin.OwnProduced)).Sum(x=>x.Quantity-Reserved(x.Id)));
                    v.Transferred=0;v.WaitTicks=0;
                }
                if(v.Transferred>=v.EffectiveTarget){NextOperation(v);continue;}
                var lot=CargoCandidate(v,facility,op);long destination=op.Kind==OperationKind.Load?v.InventoryId:facility.InventoryId;
                if(lot==null)
                {
                    if(op.Kind==OperationKind.Unload || op.Wait==WaitMode.Immediate){NextOperation(v);continue;}
                    v.Status=VehicleStatus.WaitingCargo;
                    if(!chosen.ContainsKey(facility.Id)||chosen[facility.Id]==v.Id)v.WaitTicks++;
                    if(v.WaitTicks>=op.Timeout)NextOperation(v);continue;
                }
                if(Free(destination,op.Resource)<1){v.Status=VehicleStatus.WaitingDestinationFull;continue;}
                if(chosen.TryGetValue(facility.Id,out var eligible) && eligible!=v.Id){v.Status=VehicleStatus.QueuedForService;continue;}
                if(permits.Contains(facility.Id)){v.Status=VehicleStatus.QueuedForService;continue;}
                permits.Add(facility.Id);
                var reserved=Reserve(v.Id,lot,destination,1);if(reserved==null)continue;
                v.ReservationId=reserved.Id;v.ServiceTicks=1;v.Status=VehicleStatus.Servicing;
            }
        }
    }
}
