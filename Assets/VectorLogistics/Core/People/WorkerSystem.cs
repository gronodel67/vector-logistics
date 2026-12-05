using System;
using System.Collections.Generic;
using System.Linq;
namespace VectorLogistics.Core
{
    public sealed partial class Simulation
    {
        private readonly Dictionary<string,List<CellPos>> walkingCache=new Dictionary<string,List<CellPos>>();
        private string walkingSignature="";
        private long walkingSignatureTick=-1,walkingGraphVersion=-1;
        private int walkingBuildingCount=-1;
        private List<CellPos> WalkPath(CellPos from,CellPos to,bool roadMachine=false)
        {
            if(s.Town==null||walkingSignatureTick!=s.Tick||walkingGraphVersion!=s.GraphVersion||walkingBuildingCount!=s.Buildings.Count)
            {
                string signature=string.Join(";",s.Buildings.Where(x=>!FreightRules.IsLinear(x.Kind) && x.Kind!=BuildingKind.RecoveryCache && x.Stage!=Stage.Cancelled).OrderBy(x=>x.Id).Select(x=>x.Id+":"+(int)x.Kind+":"+x.Origin.X+":"+x.Origin.Y+":"+x.Rotation));
                if(s.Freight!=null)signature+="/"+s.GraphVersion;
                if(signature!=walkingSignature){walkingSignature=signature;walkingCache.Clear();}
                walkingSignatureTick=s.Tick;walkingGraphVersion=s.GraphVersion;walkingBuildingCount=s.Buildings.Count;
            }
            string key=from.X+","+from.Y+":"+to.X+","+to.Y;
            if(roadMachine)key+="/machine";
            if(!walkingCache.TryGetValue(key,out var path)){path=WalkerPathfinder.Find(s,config,from,to,roadMachine);if(walkingCache.Count>8192)walkingCache.Clear();walkingCache[key]=path;}
            return path==null?null:new List<CellPos>(path);
        }
        private bool Send(Motion motion,CellPos destination,bool road=false,int speed=800)
        {
            // Reassignment only happens at a node; an in-flight task finishes its edge.
            if(motion.Progress!=0)return false;
            var path=road?RoadPathfinder.Find(s,motion.Cell,destination,speed):WalkPath(motion.Cell,destination,
                s.Freight!=null && s.Vehicles.Any(v=>v.Kind==VehicleKind.Machine && ReferenceEquals(v.Motion,motion)));
            if(path==null)return false;motion.Path=path;return true;
        }
        private long StageMaterial(Building b,Resource r)
        {var def=config.Definition(b.Kind);long total=r==Resource.Boards?def.Boards:def.Steel;return b.Stage==Stage.Site?(total+1)/2:total/2;}
        private bool MaterialReady(Building b)
        {return b.Committed || (ConstructionStock(b.InventoryId,Resource.Boards)>=StageMaterial(b,Resource.Boards) && ConstructionStock(b.InventoryId,Resource.Steel)>=StageMaterial(b,Resource.Steel));}
        private void Idle(Worker worker)
        {Release(worker.ReservationId);worker.ReservationId=0;worker.Task=WorkerTask.Idle;worker.TargetId=0;if(worker.Motion.Progress==0)worker.Motion.Path.Clear();}
        private void AllocateWorkers()
        {
            if(s.Town==null){AllocateWorkersCore();return;}
            // Allocation may reserve/release stock, but never transfers or consumes
            // lots. Cache quantities only for this phase; reservations stay live.
            assignmentStock=new Dictionary<long,long[]>();assignmentTotals=new Dictionary<long,long>();
            foreach(var lot in s.Lots){if(!assignmentStock.TryGetValue(lot.InventoryId,out var quantities)){quantities=new long[s.Resources.Length];assignmentStock[lot.InventoryId]=quantities;}quantities[(int)lot.Resource]=checked(quantities[(int)lot.Resource]+lot.Quantity);assignmentTotals.TryGetValue(lot.InventoryId,out long total);assignmentTotals[lot.InventoryId]=checked(total+lot.Quantity);}
            assignmentLots=s.Lots.GroupBy(l=>(l.InventoryId,l.Resource)).ToDictionary(g=>g.Key,g=>g.OrderBy(l=>l.Id).ToArray());
            try{assignmentInventories=s.Inventories.ToDictionary(i=>i.Id);WithWorkforceLookups(()=>{PrepareTownWorkforceIndexed();AllocateWorkersCore();});}finally{assignmentStock=null;assignmentTotals=null;assignmentLots=null;assignmentInventories=null;}
        }
        private long WorkInventory(Building site) => EventRules.RepairSite(s,site.Id)?.Repair.InventoryId ?? site.InventoryId;
        private bool NeedsBuilders(Building site) => site.Stage<Stage.Ready ||
            EventRules.RepairSite(s,site.Id) is RegionalEvent repair && repair.EndTick==0;
        private bool OpenWorksite(Building site) => NeedsBuilders(site)&&!EventRules.ClosedSite(s,config,site);
        private bool WorksiteReady(Building site) => EventRules.RepairSite(s,site.Id) is RegionalEvent repair
            ? RepairMaterialsReady(repair.Repair) : MaterialReady(site);
        private bool WorksiteEnabled(Building site) => EventRules.RepairSite(s,site.Id)!=null || Policy(site).Enabled;
        private int WorksiteLimit(Building site) => EventRules.RepairSite(s,site.Id)!=null ? 4 : Policy(site).Limit;

        private void AllocateWorkersCore()
        {
            if(s.ExpeditionState!=4)return;
            foreach(var worker in s.Workers.Where(x=>x.Employed).OrderBy(x=>x.Id))
            {
                if(s.Town!=null&&(!TownCanAssign(worker)||worker.Profession!=Profession.Universal))continue;
                var target=Building(worker.TargetId);
                bool invalid=(worker.Task==WorkerTask.Pickup && !s.Reservations.Any(x=>x.Id==worker.ReservationId)) ||
                    (worker.Task==WorkerTask.Build && (target==null || !NeedsBuilders(target) || !WorksiteReady(target))) ||
                    (worker.Task==WorkerTask.Produce && (target==null || target.Stage!=Stage.Ready));
                if(invalid && worker.Motion.Progress==0)Idle(worker);
                if(worker.Task==WorkerTask.Deliver && (target==null||target.Stage==Stage.Cancelled))
                {
                    if(worker.Motion.Progress!=0)continue;
                    Release(worker.ReservationId);worker.ReservationId=0;worker.Task=WorkerTask.Return;
                    var inv=s.Inventories.FirstOrDefault(x=>x.Id==worker.ReturnInventoryId);
                    if(inv!=null)Send(worker.Motion,inv.Location);else Idle(worker);
                }
                if(worker.Task!=WorkerTask.Idle || worker.Motion.Progress!=0)continue;
                if(TotalStock(worker.InventoryId)>0)
                {worker.Task=WorkerTask.Return;Send(worker.Motion,Inventory(worker.ReturnInventoryId).Location);continue;}
                if(s.Town!=null)
                {
                    var prepared=s.Buildings.Where(b=>OpenWorksite(b)&&WorksiteReady(b)&&WorksiteEnabled(b)&&s.Workers.Count(w=>w.Task==WorkerTask.Build&&w.TargetId==b.Id)<WorksiteLimit(b))
                        .Select(b=>new{Building=b,Path=WalkPath(worker.Motion.Cell,b.Access)}).Where(x=>x.Path!=null).OrderBy(x=>Policy(x.Building).Priority).ThenBy(x=>WalkCost(worker.Motion.Cell,x.Path)).ThenBy(x=>x.Building.Id).FirstOrDefault();
                    if(prepared!=null){worker.Task=WorkerTask.Build;worker.TargetId=prepared.Building.Id;worker.Motion.Path=prepared.Path;continue;}
                }
                // Physical construction sources only. Productive cargo has no walker task.
                var candidates=new List<Tuple<long,Building,Lot>>();
                foreach(var site in s.Buildings.Where(x=>OpenWorksite(x)&&(s.Town==null||WorksiteEnabled(x)&&WorksiteLimit(x)>0)).OrderBy(x=>x.Id))
                {
                    var repair=EventRules.RepairSite(s,site.Id)?.Repair;
                    if(site.Committed||repair!=null&&repair.MaterialsTick!=0)continue;
                    long destination=WorkInventory(site);
                    foreach(Resource resource in new[]{Resource.Boards,Resource.Steel})
                    {
                        long needed=(repair==null?StageMaterial(site,resource):RepairRequirement(resource))-ConstructionStock(destination,resource)-s.Reservations.Where(x=>x.DestinationInventoryId==destination && x.Resource==resource).Sum(x=>x.Quantity);
                        if(needed<=0)continue;
                        foreach(var source in s.Buildings.Where(x=>x.Stage==Stage.Ready && (x.Kind==BuildingKind.Gate||x.Kind==BuildingKind.Camp||x.Kind==BuildingKind.Warehouse||x.Kind==BuildingKind.RecoveryCache)))
                        {
                            // Lots do not move in the allocation phase. The index
                            // retains the exact ID order; reservations remain live
                            // so two workers cannot claim the same final unit.
                            var lot=assignmentLots==null?s.Lots.Where(x=>x.InventoryId==source.InventoryId && x.Resource==resource && x.Quantity>Reserved(x.Id) && x.Origin<=Origin.MarketImported).OrderBy(x=>x.Id).FirstOrDefault():
                                assignmentLots.TryGetValue((source.InventoryId,resource),out var bucket)?bucket.FirstOrDefault(x=>x.Quantity>Reserved(x.Id)&&x.Origin<=Origin.MarketImported):null;
                            if(lot==null||EventRules.ClosedSite(s,config,source))continue;
                            var pickup=WalkPath(worker.Motion.Cell,source.Access);var delivery=WalkPath(source.Access,site.Access);if(pickup==null||delivery==null)continue;
                            long cost=WalkCost(worker.Motion.Cell,pickup)+WalkCost(source.Access,delivery);candidates.Add(Tuple.Create(cost,site,lot));
                        }
                    }
                }
                var best=candidates.OrderBy(x=>s.Town==null?0:Policy(x.Item2).Priority).ThenBy(x=>x.Item1).ThenBy(x=>x.Item2.Id).ThenBy(x=>x.Item3.Resource).ThenBy(x=>x.Item3.Id).FirstOrDefault();
                if(best!=null)
                {
                    var reservation=Reserve(worker.Id,best.Item3,WorkInventory(best.Item2),1);
                    if(reservation!=null){worker.Task=WorkerTask.Pickup;worker.TargetId=best.Item2.Id;worker.ReservationId=reservation.Id;worker.ReturnInventoryId=best.Item3.InventoryId;Send(worker.Motion,Inventory(best.Item3.InventoryId).Location);continue;}
                }
                var ready=s.Buildings.Where(x=>OpenWorksite(x) && WorksiteReady(x) && s.Workers.Count(w=>w.Task==WorkerTask.Build && w.TargetId==x.Id)<(s.Town==null?4:WorksiteLimit(x))).OrderBy(x=>s.Town==null?0:Policy(x).Priority).ThenBy(x=>x.Id).FirstOrDefault(x=>WalkPath(worker.Motion.Cell,x.Access)!=null);
                if(ready!=null){worker.Task=WorkerTask.Build;worker.TargetId=ready.Id;Send(worker.Motion,ready.Access);continue;}
                var production=s.Buildings.Where(x=>s.Town==null && x.Stage==Stage.Ready && x.ReadyTick<s.Tick && (x.Kind==BuildingKind.Mine || x.Kind==BuildingKind.Steelworks) && s.Workers.Count(w=>w.Task==WorkerTask.Produce && w.TargetId==x.Id)<2).OrderBy(x=>x.Id).FirstOrDefault(x=>WalkPath(worker.Motion.Cell,x.Access)!=null);
                if(production!=null){worker.Task=WorkerTask.Produce;worker.TargetId=production.Id;Send(worker.Motion,production.Access);}
                else
                {
                    var house=Building(worker.HousingId);
                    if(house!=null && !worker.Motion.Cell.Equals(house.Access)){worker.Task=WorkerTask.ToHousing;worker.TargetId=house.Id;Send(worker.Motion,house.Access);}
                }
            }
        }
        private long WalkCost(CellPos start,List<CellPos> path)
        {long cost=0;foreach(var p in path){cost+=4000+Math.Abs(WalkHeight(start)-WalkHeight(p))*100;start=p;}return cost;}
        private bool[] movementOccupied;
        private Dictionary<CellPos,int> movementDeck;
        private bool townMovementPhase;
        private void AdvanceWalkingActors()
        {
            if(s.Town==null){MoveWorkers();MoveVehicles();return;}
            // Placement commands have finished. These three movement passes
            // never change a solid footprint or bridge, so share its exact
            // occupancy instead of allocating every footprint for every step.
            if(movementOccupied==null)movementOccupied=new bool[s.Cells.Length];else Array.Clear(movementOccupied,0,movementOccupied.Length);
            foreach(var b in s.Buildings.Where(b=>b.Stage!=Stage.Cancelled&&!FreightRules.IsLinear(b.Kind)&&b.Kind!=BuildingKind.Gate&&b.Kind!=BuildingKind.RecoveryCache))
                foreach(var p in PlacementValidator.Footprint(config,b.Kind,b.Origin,b.Rotation))movementOccupied[s.Index(p)]=true;
            movementDeck=FreightSurface.Deck(s);townMovementPhase=true;
            try
            {
                AdvanceTownPeople();
                // Departure removes inventories before these walking passes.
                // Existing IDs then refer to the same inventory objects; a new
                // recovery cache uses the regular live lookup on a cache miss.
                walkingInventories=s.Inventories.ToDictionary(i=>i.Id);
                MoveWorkers();MoveVehicles();
            }
            finally{townMovementPhase=false;movementDeck=null;walkingInventories=null;}
        }
        private void AdvanceWalk(Motion motion,int speed)
        {
            long remaining=speed;int count=0;
            while(remaining>0 && motion.Path.Count>0 && count++<8)
            {
                if(motion.Progress==0 && (EventRules.ClosedCell(s,motion.Path[0])||((townMovementPhase?movementOccupied[s.Index(motion.Path[0])]:PlacementValidator.Occupied(s,config,motion.Path[0]))||s.Town!=null&&s.Cells[s.Index(motion.Path[0])].Surface==Surface.Water&&!(movementDeck??FreightSurface.Deck(s)).ContainsKey(motion.Path[0]))))
                {
                    var replacement=WalkPath(motion.Cell,motion.Path[motion.Path.Count-1]);if(replacement==null)return;motion.Path=replacement;if(motion.Path.Count==0)return;
                }
                var next=motion.Path[0];long length=4000+Math.Abs(WalkHeight(motion.Cell)-WalkHeight(next))*100;
                long distance=Math.Min(remaining,length-motion.Progress);motion.Progress+=distance;remaining-=distance;
                if(motion.Progress==length){motion.Cell=next;motion.Path.RemoveAt(0);motion.Progress=0;}else break;
            }
        }
        private void MoveWorkers()
        {
            foreach(var worker in s.Workers.Where(x=>x.Employed||s.Town!=null&&Person(x.Id).Employment==Employment.Leaving&&Person(x.Id).Presence==Presence.OnMap).OrderBy(x=>x.Id))
            {
                AdvanceWalk(worker.Motion,config.WorkerSpeed);Inventory(worker.InventoryId).Location=worker.Motion.Cell;
                if(worker.Motion.Path.Count>0)continue;
                var target=Building(worker.TargetId);
                if(worker.Task==WorkerTask.Pickup)
                {
                    var reservation=s.Reservations.FirstOrDefault(x=>x.Id==worker.ReservationId);if(reservation==null){Idle(worker);continue;}
                    var lot=s.Lots.First(x=>x.Id==reservation.LotId);
                    if(!worker.Motion.Cell.Equals(Inventory(lot.InventoryId).Location)||EventRules.ClosedCell(s,worker.Motion.Cell))continue;
                    if(EventRules.Active(s.Events?.Fire) && s.Buildings.FirstOrDefault(b=>b.InventoryId==lot.InventoryId) is Building sourceSite &&
                        EventRules.ClosedSite(s,config,sourceSite))continue;
                    // Rebind the stock reservation to the worker, retaining the site's
                    // space reservation for the already carried physical unit.
                    long siteInventory=reservation.DestinationInventoryId;reservation.DestinationInventoryId=worker.InventoryId;
                    var carried=CommitTransfer(reservation);
                    var delivery=Reserve(worker.Id,carried,siteInventory,1);
                    worker.ReservationId=delivery==null?0:delivery.Id;worker.Task=WorkerTask.Deliver;
                    if(target!=null && target.Stage!=Stage.Cancelled)Send(worker.Motion,target.Access);
                }
                else if(worker.Task==WorkerTask.Deliver && target!=null && NeedsBuilders(target))
                {
                    if (!worker.Motion.Cell.Equals(target.Access))
                    {
                        if(s.Events!=null)Send(worker.Motion,target.Access);
                        continue;
                    }
                    if (EventRules.ClosedSite(s,config,target)) continue;
                    var reservation=s.Reservations.FirstOrDefault(x=>x.Id==worker.ReservationId);
                    if(reservation!=null)CommitTransfer(reservation);Idle(worker);
                }
                else if(worker.Task==WorkerTask.Return)
                {
                    var source=s.Inventories.FirstOrDefault(x=>x.Id==worker.ReturnInventoryId);
                    if(source==null || !worker.Motion.Cell.Equals(source.Location))continue;
                    foreach(var lot in s.Lots.Where(x=>x.InventoryId==worker.InventoryId).ToArray())
                    {
                        var reservation=Reserve(worker.Id,lot,source.Id,lot.Quantity);
                        if(reservation!=null)CommitTransfer(reservation);
                        else
                        {
                            var cache=new Building {Id=Id(),Kind=BuildingKind.RecoveryCache,Origin=worker.Motion.Cell,Access=worker.Motion.Cell,Stage=Stage.Ready};cache.InventoryId=CreateInventory(cache.Id,128,cache.Access).Id;s.Buildings.Add(cache);lot.InventoryId=cache.InventoryId;
                        }
                    }
                    Idle(worker);
                }
                else if(worker.Task==WorkerTask.ToHousing&&(s.Town==null||target!=null&&worker.Motion.Cell.Equals(target.Access)))Idle(worker);
            }
        }
        private void DispatchMachine()
        {
            var machine=s.Vehicles.FirstOrDefault(x=>x.Kind==VehicleKind.Machine);if(machine==null)return;
            var target=Building(machine.TargetId);
            if(target!=null && target.Stage<Stage.Ready && MaterialReady(target))return;
            if(machine.Motion.Progress!=0)return;
            machine.TargetId=0;machine.Motion.Path.Clear();
            foreach(var b in s.Buildings.Where(x=>x.Stage<Stage.Ready && MaterialReady(x)).OrderBy(x=>x.Id))
                if(Send(machine.Motion,b.Access)){machine.TargetId=b.Id;break;}
        }
    }
}
