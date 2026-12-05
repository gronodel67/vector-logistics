using System;
using System.Collections.Generic;
using System.Linq;
namespace VectorLogistics.Core
{
    public sealed partial class Simulation
    {
        private static bool IsDeparting(Vehicle truck)=>truck.ParkedAt!=0 && (truck.Status==VehicleStatus.WaitingToDepart||truck.Status==VehicleStatus.WaitingNoPath);
        private void ResetVisit(Vehicle truck,bool resetRoute=false)
        {
            Release(truck.ReservationId);truck.ReservationId=0;truck.OperationIndex=0;truck.EffectiveTarget=-1;truck.Transferred=0;truck.WaitTicks=0;truck.ServiceTicks=0;
            truck.FirstWaitingTick=0;truck.Status=truck.ParkedAt!=0?VehicleStatus.WaitingToDepart:VehicleStatus.ToStop;
            if(resetRoute){truck.StopIndex=0;truck.RouteRevision=s.Route.Revision;truck.TargetId=0;truck.Motion.Path.Clear();}
        }
        private void MoveVehicles()
        {
            // An entry permit lasts for the entire approach, not just its first
            // tick. Edge/path state is saved, so ownership restores implicitly.
            var junctions=new HashSet<CellPos>(s.Vehicles.Where(x=>x.Kind!=VehicleKind.Machine && x.EdgeId!=0 && x.Motion.Path.Count>0).Select(x=>x.Motion.Path[0]));
            foreach(var v in s.Vehicles.Where(x=>x.Kind!=VehicleKind.Machine).OrderBy(x=>x.FirstWaitingTick==0?s.Tick:x.FirstWaitingTick).ThenBy(x=>x.Id).ToArray())
            {
                if(v.Kind==VehicleKind.Truck)
                {
                    if(v.EdgeId==0 && v.ReservationId==0 && v.Assigned && v.RouteRevision!=s.Route.Revision)ResetVisit(v,true);
                    if(!v.Assigned || s.Route.Id==0 || (!s.Route.Enabled && v.EdgeId==0)){if(!IsDeparting(v))v.Status=VehicleStatus.Idle;continue;}
                    if(v.ReservationId!=0 || v.ParkedAt!=0 && !IsDeparting(v))continue;
                    if(v.RouteRevision==s.Route.Revision)v.TargetId=s.Route.Stops[v.StopIndex].BuildingId;
                }
                else if(v.OrderId==0)continue;
                bool departing=IsDeparting(v);
                var destination=Building(v.TargetId);if(destination==null){v.Status=VehicleStatus.WaitingNoPath;continue;}
                if(v.EdgeId==0 && (v.Motion.Path.Count==0 || v.GraphVersion!=s.GraphVersion))
                {
                    v.Motion.Path.Clear();v.GraphVersion=s.GraphVersion;
                    if(!Send(v.Motion,destination.Access,true,v.Kind==VehicleKind.Bus?config.BusSpeed:config.TruckSpeed)){v.Status=VehicleStatus.WaitingNoPath;continue;}
                }
                if(v.Motion.Path.Count==0 && v.Motion.Cell.Equals(destination.Access))
                {
                    if(v.Kind==VehicleKind.Bus){ArriveBus(v);continue;}
                    if(v.ParkedAt!=destination.Id){if(s.Vehicles.Count(x=>x.Kind==VehicleKind.Truck && x.ParkedAt==destination.Id)>=5){v.Status=VehicleStatus.WaitingLane;continue;}v.BaySlot=Enumerable.Range(0,5).First(slot=>!s.Vehicles.Any(x=>x.ParkedAt==destination.Id && x.BaySlot==slot));}
                    v.ParkedAt=destination.Id;v.Status=VehicleStatus.QueuedForService;if(v.FirstWaitingTick==0)v.FirstWaitingTick=s.Tick;continue;
                }
                long remaining=v.Kind==VehicleKind.Bus?config.BusSpeed:config.TruckSpeed;int crossed=0;
                while(remaining>0 && v.Motion.Path.Count>0 && crossed++<8)
                {
                    var next=v.Motion.Path[0];
                    if(v.EdgeId==0)
                    {
                        if(departing && junctions.Contains(v.Motion.Cell)){v.Status=VehicleStatus.WaitingToDepart;if(v.FirstWaitingTick==0)v.FirstWaitingTick=s.Tick;break;}
                        var edge=RoadPathfinder.Edge(s,v.Motion.Cell,next);
                        if(edge==null||edge.Closing){v.Motion.Path.Clear();v.Status=VehicleStatus.WaitingNoPath;break;}
                        // One 4m reservation per directional lane, plus an exit-node
                        // permit before entry. Opposite lanes remain independent.
                        bool busy=s.Vehicles.Any(x=>x.Id!=v.Id && x.EdgeId==edge.Id && x.Motion.Cell.Equals(v.Motion.Cell));
                        // Keep the 4 m following reservation behind a stopped or
                        // departing vehicle. Opposing lanes remain independent.
                        bool occupiedExit=s.Vehicles.Any(x=>x.Id!=v.Id && x.ParkedAt==0 && (x.Kind==VehicleKind.Truck&&x.Assigned || x.Kind==VehicleKind.Bus&&x.OrderId!=0) && x.Motion.Cell.Equals(next) && !(x.Motion.Path.Count>0 && x.Motion.Path[0].Equals(v.Motion.Cell)));
                        bool noBay=next.Equals(destination.Access)&&v.Kind==VehicleKind.Truck&&s.Vehicles.Count(x=>x.Kind==VehicleKind.Truck&&x.ParkedAt==destination.Id)>=5;
                        if(busy||occupiedExit||noBay||junctions.Contains(next)||FreightRoadPermitOccupied(edge.Id,next)){v.Status=departing?VehicleStatus.WaitingToDepart:VehicleStatus.WaitingLane;if(v.FirstWaitingTick==0)v.FirstWaitingTick=s.Tick;break;}
                        junctions.Add(next);v.EdgeId=edge.Id;v.FirstWaitingTick=0;v.ParkedAt=0;v.BaySlot=-1;departing=false;
                    }
                    long move=Math.Min(remaining,4000-v.Motion.Progress);v.Motion.Progress+=move;remaining-=move;v.Status=VehicleStatus.ToStop;
                    if(v.Motion.Progress<4000)break;
                    v.Motion.Cell=next;v.Motion.Path.RemoveAt(0);v.Motion.Progress=0;v.EdgeId=0;
                    if(v.RouteRevision!=s.Route.Revision && v.Kind==VehicleKind.Truck){ResetVisit(v,true);break;}
                    if(!s.Route.Enabled && v.Kind==VehicleKind.Truck){v.Motion.Path.Clear();break;}
                }
                Inventory(v.InventoryId).Location=v.Motion.Cell;
                if(v.Kind==VehicleKind.Bus && v.OrderId!=0 && s.Town==null)
                {var order=s.Orders.Single(x=>x.Id==v.OrderId);if(order.Status==OrderStatus.Boarding)foreach(var id in order.EntityIds){var worker=s.Workers.Single(x=>x.Id==id);worker.Motion.Cell=v.Motion.Cell;Inventory(worker.InventoryId).Location=v.Motion.Cell;}}
            }
            foreach(var machine in s.Vehicles.Where(x=>x.Kind==VehicleKind.Machine))
            {AdvanceWalk(machine.Motion,config.MachineSpeed);Inventory(machine.InventoryId).Location=machine.Motion.Cell;}
            foreach(var edge in s.Roads.Where(x=>x.Closing && !s.Vehicles.Any(v=>v.EdgeId==x.Id) && !FreightUsesLink(x.Id)).ToArray()){s.Roads.Remove(edge);s.GraphVersion++;}
        }
        private void ArriveBus(Vehicle bus)
        {
            if(s.Town!=null){ArriveTownBus(bus);return;}
            var order=s.Orders.Single(x=>x.Id==bus.OrderId);
            if(bus.TargetId==Camp.Id)
            {
                foreach(var id in order.EntityIds){var worker=s.Workers.Single(x=>x.Id==id);worker.Employed=true;worker.EmployedSinceTick=s.Tick;worker.Motion.Cell=Camp.Access;worker.Task=WorkerTask.ToHousing;worker.TargetId=worker.HousingId;Send(worker.Motion,Building(worker.HousingId).Access);Inventory(worker.InventoryId).Location=Camp.Access;}
                order.Status=OrderStatus.Arrived;bus.TargetId=Gate.Id;bus.Motion.Path.Clear();Event("WorkersArrived",Camp.Id);
            }
            else {bus.OrderId=0;bus.TargetId=0;bus.Status=VehicleStatus.Idle;}
        }
    }
}
