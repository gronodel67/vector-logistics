using System;
using System.Collections.Generic;
using System.Linq;

namespace VectorLogistics.Core
{
    public sealed partial class Simulation
    {
        private Dictionary<long,TownWorker> townPeople;
        private long townPeopleTick=-1;
        private TownWorker Person(long id)
        {
            if(townPeople==null||townPeopleTick!=s.Tick||townPeople.Count!=s.Town.People.Count){townPeople=s.Town.People.ToDictionary(p=>p.WorkerId);townPeopleTick=s.Tick;}
            return townPeople[id];
        }
        private TownHouse House(long id)
        {
            var h=s.Town.Houses.FirstOrDefault(x=>x.HouseId==id);
            if(h==null){h=new TownHouse{HouseId=id};s.Town.Houses.Add(h);}return h;
        }
        private IEnumerable<int> FreeBeds(Building house)
        {
            var used=new HashSet<int>(s.Workers.Where(w=>w.HousingId==house.Id&&Person(w.Id).PlacedTick>0).Select(w=>w.BedSlot));
            if(s.ExpeditionState!=4&&house.Kind==BuildingKind.Camp)used.UnionWith(Enumerable.Range(0,8));
            var record=s.Town.Houses.FirstOrDefault(h=>h.HouseId==house.Id);if(record!=null)used.UnionWith(record.ResidentSlots);
            used.UnionWith(s.Town.Recruitment.SelectMany(o=>o.Seats).Where(b=>b.HouseId==house.Id&&b.Status!=SeatStatus.Placed&&b.Status!=SeatStatus.Cancelled).Select(b=>b.Slot));
            used.UnionWith(s.Town.People.Where(p=>p.SettlementHouse==house.Id).Select(p=>p.SettlementSlot));
            used.UnionWith(s.Town.Passengers.Where(g=>g.HouseId==house.Id&&!g.Outgoing&&TownRules.Active(g)).SelectMany(g=>g.Slots));
            return Enumerable.Range(0,(int)config.Definition(house.Kind).Beds).Where(i=>!used.Contains(i));
        }
        internal static bool ValidTownPayload(GameCommand c)=>c.Town==null?c.Kind!=CommandKind.Town:c.Kind==CommandKind.Town&&c.Freight==null&&Enum.IsDefined(typeof(TownCommandKind),c.Town.Kind)&&Enum.IsDefined(typeof(Profession),c.Town.Profession)&&c.Town.Wage>=0&&c.Town.Wage<=1000000&&c.Town.Priority>=0&&c.Town.Priority<=2&&c.Town.Limit>=0&&c.Town.Limit<=4;
        public int RecruitmentInterval(Profession profession,long wage)
        {
            if(config.Town==null||!Enum.IsDefined(typeof(Profession),profession)||wage<=0||wage>1000000)return 0;
            long ratio=Math.Min(1000,1000*wage/config.Town.MarketWages[(int)profession]);
            long attraction=Math.Max(config.Town.MinAttraction,ratio*s.Town.Attraction/1000);
            return (int)((config.Town.BaseCandidateInterval*1000L+attraction-1)/attraction);
        }
        public Reason PreviewRecruitment(GameCommand c,out long cost,out int interval)
        {return PlanRecruitment(c,out _,out _,out cost,out interval);}
        private Reason PlanRecruitment(GameCommand c,out List<TownSeat> seats,out long wage,out long cost,out int interval)
        {
            seats=new List<TownSeat>();wage=cost=interval=0;
            if(s.Town==null||c==null||!ValidTownPayload(c)||c.Town==null||c.Town.Kind!=TownCommandKind.RecruitWorkers||c.HousingIds==null||c.Quantity<1||c.Quantity>300)return Reason.InvalidCommand;
            long pending=s.Town.Recruitment.Sum(o=>(long)o.Seats.Count(b=>b.WorkerId==0&&b.Status!=SeatStatus.Cancelled));
            if((s.ExpeditionState==4?0:8)+s.Workers.Count+pending+c.Quantity>config.WorkerLimit)return Reason.WorkerLimit;
            if(TownPopulation.Total(s)+TownPopulation.Incoming(s)+(s.ExpeditionState==4?0:8)+c.Quantity>config.Town.ResidentLimit)return Reason.WorkerLimit;
            foreach(var h in s.Buildings.Where(b=>b.Stage==Stage.Ready&&(b.Kind==BuildingKind.Camp||b.Kind==BuildingKind.Bunkhouse)&&(c.HousingIds.Count==0||c.HousingIds.Contains(b.Id))).OrderBy(b=>b.Id))
                foreach(int slot in FreeBeds(h).Take((int)c.Quantity-seats.Count))seats.Add(new TownSeat{HouseId=h.Id,Slot=slot});
            if(seats.Count!=c.Quantity)return Reason.NoHousing;
            wage=c.Town.Wage;if(wage<=0||wage>1000000)return Reason.InvalidCommand;
            cost=c.Quantity*(config.AgencyFee+config.HireShipping);interval=RecruitmentInterval(c.Town.Profession,wage);
            if(Math.Max(s.Tick+config.AgencyDelay,s.Town.NextCandidateTick[(int)c.Town.Profession])+c.Quantity*interval>=100000000)return Reason.SessionCommandLimit;
            if(!CanPay(cost))return Reason.InsufficientCash;
            if(s.Town.Recruitment.Count>=1024||s.Town.Passengers.Count+s.Workers.Count+c.Quantity>=4096)return Reason.SessionCommandLimit;
            return Reason.None;
        }
        private Reason ApplyTown(GameCommand c,CommandReceipt receipt)
        {
            if(s.Town==null||!ValidTownPayload(c)||c.Town==null)return Reason.InvalidCommand;
            var t=c.Town;
            switch(t.Kind)
            {
                case TownCommandKind.RecruitWorkers:
                {
                    var reason=PlanRecruitment(c,out var seats,out long wage,out long cost,out int interval);if(reason!=Reason.None)return reason==Reason.InsufficientCash?CashRejected(receipt,cost):reason;
                    long next=Math.Max(s.Tick+config.AgencyDelay,s.Town.NextCandidateTick[(int)t.Profession]);
                    foreach(var seat in seats){seat.CandidateTick=next;next=checked(next+interval);}
                    var order=new RecruitmentOrder{Id=Id(),AcceptedTick=s.Tick,Profession=t.Profession,Wage=wage,Interval=interval,Seats=seats};
                    Debit(c.Quantity*config.AgencyFee,7,order.Id);Debit(c.Quantity*config.HireShipping,8,order.Id);
                    s.Town.NextCandidateTick[(int)t.Profession]=next;s.Town.Recruitment.Add(order);receipt.CreatedIds.Add(order.Id);Event("RecruitmentAccepted",order.Id);return Reason.None;
                }
                case TownCommandKind.CancelRecruitment:
                {
                    var order=s.Town.Recruitment.FirstOrDefault(o=>o.Id==c.EntityId);if(order==null)return Reason.InvalidCommand;
                    if(c.ExpectedRevision!=order.Revision)return Reason.StaleRouteRevision;
                    var seats=order.Seats.Where(b=>b.Status==SeatStatus.Waiting||b.Status==SeatStatus.Candidate).ToArray();if(seats.Length==0)return Reason.InvalidCommand;
                    long refund=0;foreach(var seat in seats){refund+=config.HireShipping+(seat.Status==SeatStatus.Waiting?config.AgencyFee:0);seat.Status=SeatStatus.Cancelled;}
                    order.Revision++;Credit(refund,7,order.Id);Event("RecruitmentCancelled",order.Id);return Reason.None;
                }
                case TownCommandKind.SetWageOffer:
                    if(t.Wage<=0)return Reason.InvalidCommand;s.Town.WageOffers[(int)t.Profession]=t.Wage;return Reason.None;
                case TownCommandKind.SetEmploymentWage:
                {
                    if(t.Wage<=0)return Reason.InvalidCommand;
                    var workers=s.Workers.Where(w=>w.Employed&&w.Profession==t.Profession&&(c.HousingIds.Count==0||c.HousingIds.Contains(w.Id))).ToArray();
                    if(workers.Length==0)return Reason.InvalidCommand;foreach(var w in workers)w.Wage=t.Wage;return Reason.None;
                }
                case TownCommandKind.SetWorkplacePolicy:
                {
                    var b=Building(c.EntityId);if(b==null||b.Stage==Stage.Cancelled||b.Stage==Stage.Ready&&!IndustryRules.IsProduction(b.Kind)&&TownRules.ServiceIndex(b.Kind)<0)return Reason.InvalidCommand;
                    int maximum=b.Stage<Stage.Ready?4:b.Kind==BuildingKind.Clinic?1:2;if(t.Limit>maximum)return Reason.InvalidCommand;
                    var previous=s.Town.Workplaces.FirstOrDefault(p=>p.BuildingId==b.Id);if(c.ExpectedRevision!=(previous?.Revision??0))return Reason.StaleRouteRevision;
                    var p=Policy(b);
                    p.Priority=t.Priority;p.Limit=t.Limit;p.Revision++;s.Town.WorkforceRevision++;RebalanceTownWorkplaces();return Reason.None;
                }
                case TownCommandKind.SetServiceEnabled:
                {
                    var b=Building(c.EntityId);if(b==null||b.Stage!=Stage.Ready||TownRules.ServiceIndex(b.Kind)<0)return Reason.InvalidCommand;
                    Policy(b).Enabled=c.Enabled;s.Town.WorkforceRevision++;return Reason.None;
                }
                case TownCommandKind.RequestSettlement:
                {
                    var w=s.Workers.FirstOrDefault(x=>x.Id==c.EntityId);var h=Building(c.HousingIds.FirstOrDefault());if(w==null||h==null||h.Kind!=BuildingKind.Residence||h.Stage!=Stage.Ready)return Reason.NoHousing;
                    var p=Person(w.Id);if(p.Employment!=Employment.Employed||p.Residency!=Residency.Temporary||p.SettlementHouse!=0||p.SettlementDays<config.Town.SettlementDays)return Reason.SettlementNotReady;
                    var beds=FreeBeds(h).ToArray();if(beds.Length==0)return Reason.NoHousing;if(WalkPath(w.Motion.Cell,h.Access)==null)return Reason.NoPath;
                    p.SettlementHouse=h.Id;p.SettlementSlot=beds[0];Event("SettlementRequested",w.Id);return Reason.None;
                }
                case TownCommandKind.CancelSettlement:
                {
                    var w=s.Workers.FirstOrDefault(x=>x.Id==c.EntityId);if(w==null)return Reason.InvalidCommand;var p=Person(w.Id);if(p.SettlementHouse==0||p.Employment!=Employment.Employed)return Reason.InvalidCommand;
                    if(w.Task==WorkerTask.Settle)p.SettlementCancelled=true;else{p.SettlementHouse=0;p.SettlementSlot=-1;}Event("SettlementCancelled",w.Id);return Reason.None;
                }
                case TownCommandKind.CancelHouseholdArrival:
                {
                    var g=s.Town.Passengers.FirstOrDefault(x=>x.Id==c.EntityId);if(g==null||g.Outgoing||g.WorkerIds.Count!=0||g.Stage!=PassengerStage.Waiting)return Reason.InvalidCommand;
                    g.Stage=PassengerStage.Cancelled;Credit(g.Slots.Count*config.Town.HouseholdShipping,8,g.Id);Event("HouseholdCancelled",g.Id);return Reason.None;
                }
                case TownCommandKind.OrderHouseholdArrival:
                {
                    var h=Building(c.EntityId);if(h==null||h.Stage!=Stage.Ready||h.Kind!=BuildingKind.Residence||!PermanentWorkers(h.Id).Any())return Reason.SettlementNotReady;
                    if(c.Quantity<1||c.Quantity>config.Town.BusCapacity)return Reason.InvalidCommand;
                    if(TownPopulation.Total(s)+TownPopulation.Incoming(s)+c.Quantity>config.Town.ResidentLimit)return Reason.WorkerLimit;
                    var slots=FreeBeds(h).Take((int)c.Quantity).ToList();if(slots.Count!=c.Quantity)return Reason.NoHousing;
                    long cost=c.Quantity*config.Town.HouseholdShipping;if(!CanPay(cost))return CashRejected(receipt,cost);
                    if(s.Town.Passengers.Count>=4096)return Reason.SessionCommandLimit;
                    var group=new PassengerGroup{Id=Id(),HouseId=h.Id,Slots=slots,ReadyTick=s.Tick+config.Town.HouseholdDelay,Motion=new Motion{Cell=Gate.Access}};
                    Debit(cost,8,group.Id);s.Town.Passengers.Add(group);receipt.CreatedIds.Add(group.Id);return Reason.None;
                }
                default:return Reason.InvalidCommand;
            }
        }
        private IEnumerable<Worker> PermanentWorkers(long house)=>s.Workers.Where(w=>w.HousingId==house&&Person(w.Id).PlacedTick>0&&Person(w.Id).Residency==Residency.Permanent);
        private void AdvanceRecruitment()
        {
            foreach(var order in s.Town.Recruitment.OrderBy(o=>o.AcceptedTick).ThenBy(o=>o.Id))
                foreach(var seat in order.Seats.Where(b=>b.Status==SeatStatus.Waiting&&b.CandidateTick<=s.Tick)){seat.Status=SeatStatus.Candidate;Event("CandidateReady",order.Id);}
            // Candidates remain cancellable until the bus actually starts boarding.
            if(s.Vehicles.Any(v=>v.Kind==VehicleKind.Bus&&v.OrderId!=0))return;
            var ready=s.Town.Recruitment.OrderBy(o=>o.AcceptedTick).ThenBy(o=>o.Id).FirstOrDefault(o=>o.Seats.Any(b=>b.Status==SeatStatus.Candidate));
            var pending=s.Town.Passengers.Where(g=>(g.Stage==PassengerStage.Waiting||g.Stage==PassengerStage.Returning&&g.Motion.Path.Count==0&&g.Motion.Cell.Equals(Camp.Access))&&g.ReadyTick<=s.Tick&&(g.Stage==PassengerStage.Returning||g.Outgoing||g.HouseId==0||PermanentWorkers(g.HouseId).Any())).OrderBy(g=>g.ReadyTick).ThenBy(g=>g.Id).FirstOrDefault();
            if(ready!=null&&(pending==null||ready.Seats.First(b=>b.Status==SeatStatus.Candidate).CandidateTick<=pending.ReadyTick))
            {
                var group=new PassengerGroup{Id=Id(),OrderId=ready.Id,ReadyTick=s.Tick,Motion=new Motion{Cell=Gate.Access}};
                foreach(var seat in ready.Seats.Where(b=>b.Status==SeatStatus.Candidate).Take(config.Town.BusCapacity))
                {
                    var w=CreateWorker(seat.HouseId,false,Gate.Access,bedSlot:seat.Slot);w.Profession=ready.Profession;w.Wage=ready.Wage;
                    var p=Person(w.Id);p.OrderId=ready.Id;p.GroupId=group.Id;p.Presence=Presence.Bus;
                    seat.WorkerId=w.Id;seat.GroupId=group.Id;seat.Status=SeatStatus.Boarding;group.WorkerIds.Add(w.Id);
                }
                s.Town.Passengers.Add(group);pending=group;
            }
            if(pending==null)return;
            var bus=s.Vehicles.FirstOrDefault(v=>v.Kind==VehicleKind.Bus)??CreateVehicle(VehicleKind.Bus,Gate.Access);
            bus.OrderId=pending.Id;bus.TargetId=Camp.Id;bus.Motion.Path.Clear();bus.Status=VehicleStatus.ToStop;
            if(pending.Stage!=PassengerStage.Returning)pending.Stage=PassengerStage.Inbound;Event("PassengerTripStarted",pending.Id);
        }
        private void ArriveTownBus(Vehicle bus)
        {
            var group=s.Town.Passengers.Single(g=>g.Id==bus.OrderId);
            if(bus.TargetId==Camp.Id)
            {
                if(group.Outgoing)
                {
                    group.Stage=PassengerStage.Outbound;
                    foreach(long id in group.WorkerIds){var p=Person(id);p.Presence=Presence.Bus;}
                }
                else if(group.Stage==PassengerStage.Returning||group.HouseId!=0&&!PermanentWorkers(group.HouseId).Any())
                {group.Stage=PassengerStage.ReturningBus;group.Motion.Cell=Camp.Access;group.Motion.Path.Clear();group.Motion.Progress=0;Event("HouseholdReturning",group.Id);}
                else
                {
                    group.Stage=PassengerStage.Walking;group.Motion.Cell=Camp.Access;
                    foreach(long id in group.WorkerIds){var w=s.Workers.Single(x=>x.Id==id);Person(id).Presence=Presence.OnMap;w.Motion.Cell=Camp.Access;w.Task=WorkerTask.ToHousing;w.TargetId=w.HousingId;Send(w.Motion,Building(w.HousingId).Access);}
                }
                bus.TargetId=Gate.Id;bus.Motion.Path.Clear();Event(group.Outgoing?"PassengersBoarded":"PassengersUnloaded",group.Id);
            }
            else
            {
                if(group.Outgoing)
                {
                    foreach(long id in group.WorkerIds)
                    {
                        var w=s.Workers.Single(x=>x.Id==id);s.Town.Departed.Add(new DepartedWorker{WorkerId=id,Tick=s.Tick,Profession=w.Profession});
                        s.Inventories.RemoveAll(i=>i.Id==w.InventoryId);s.Workers.Remove(w);s.Town.People.RemoveAll(p=>p.WorkerId==id);Event("WorkerDeparted",id);
                    }
                    if(group.HouseId!=0)House(group.HouseId).ResidentSlots.RemoveAll(slot=>group.Slots.Contains(slot));
                    group.Stage=PassengerStage.Completed;
                }
                if(group.Stage==PassengerStage.ReturningBus){group.Stage=PassengerStage.Cancelled;Event("HouseholdReturned",group.Id);}
                bus.OrderId=0;bus.TargetId=0;bus.Status=VehicleStatus.Idle;
            }
        }
        private void SyncTownPassengers()
        {
            foreach(var bus in s.Vehicles.Where(v=>v.Kind==VehicleKind.Bus&&v.OrderId!=0))
            {
                var group=s.Town.Passengers.Single(g=>g.Id==bus.OrderId);
                if(group.Stage==PassengerStage.Inbound&&!group.Outgoing||group.Stage==PassengerStage.Outbound)
                    foreach(long id in group.WorkerIds){var w=s.Workers.Single(x=>x.Id==id);w.Motion.Cell=bus.Motion.Cell;Inventory(w.InventoryId).Location=bus.Motion.Cell;}
            }
        }
        private void AdvanceTownPeople()
        {
            foreach(var w in s.Workers.OrderBy(x=>x.Id).ToArray())
            {
                var p=Person(w.Id);if(p.Presence!=Presence.OnMap)continue;
                if(p.Employment==Employment.AwaitingHousing)
                {
                    var h=Building(w.HousingId);if(w.Motion.Path.Count==0&&!w.Motion.Cell.Equals(h.Access))Send(w.Motion,h.Access);
                    AdvanceWalk(w.Motion,config.WorkerSpeed);Inventory(w.InventoryId).Location=w.Motion.Cell;
                    if(w.Motion.Path.Count==0&&w.Motion.Cell.Equals(h.Access))
                    {
                        w.Employed=true;w.EmployedSinceTick=s.Tick;p.PlacedTick=s.Tick;p.GroupId=0;p.Employment=Employment.Employed;Idle(w);House(h.Id);
                        var seat=s.Town.Recruitment.Single(o=>o.Id==p.OrderId).Seats.Single(b=>b.WorkerId==w.Id);seat.Status=SeatStatus.Placed;Event("WorkerHoused",w.Id);
                    }
                    continue;
                }
                bool safe=w.Motion.Progress==0&&!s.Lots.Any(l=>l.InventoryId==w.InventoryId)&&w.Task!=WorkerTask.Deliver&&w.Task!=WorkerTask.Return;
                if(p.Employment==Employment.Leaving&&w.Motion.Progress==0&&s.Lots.Any(l=>l.InventoryId==w.InventoryId)&&w.Task!=WorkerTask.Return)
                {Release(w.ReservationId);w.ReservationId=0;w.Task=WorkerTask.Return;w.Motion.Path.Clear();var source=Inventory(w.ReturnInventoryId);Send(w.Motion,source.Location);}
                if(safe&&(p.Employment==Employment.Leaving||p.SettlementHouse!=0))
                {
                    var target=p.Employment==Employment.Leaving?Camp:Building(p.SettlementCancelled?w.HousingId:p.SettlementHouse);
                    var task=p.Employment==Employment.Leaving?WorkerTask.ToDeparture:WorkerTask.Settle;
                    if(p.SettlementCancelled&&w.Motion.Path.Count>0&&!w.Motion.Path[w.Motion.Path.Count-1].Equals(target.Access))w.Motion.Path.Clear();
                    if(w.Task!=task){Idle(w);w.Task=task;w.TargetId=target.Id;}
                    if(w.Motion.Path.Count==0&&!w.Motion.Cell.Equals(target.Access))Send(w.Motion,target.Access);
                    if(w.Motion.Cell.Equals(target.Access)&&w.Motion.Path.Count==0)
                    {
                        if(task==WorkerTask.Settle){if(!p.SettlementCancelled){w.HousingId=target.Id;w.BedSlot=p.SettlementSlot;p.Residency=Residency.Permanent;House(target.Id);Event("WorkerSettled",w.Id);}p.SettlementHouse=0;p.SettlementSlot=-1;p.SettlementCancelled=false;Idle(w);}
                        else if(p.GroupId==0)
                        {
                            var g=s.Town.Passengers.Where(x=>x.Outgoing&&x.HouseId==0&&x.Stage==PassengerStage.Waiting&&x.WorkerIds.Count<config.Town.BusCapacity).OrderBy(x=>x.ReadyTick).ThenBy(x=>x.Id).FirstOrDefault();
                            if(g==null){g=new PassengerGroup{Id=Id(),Outgoing=true,ReadyTick=s.Tick,Motion=new Motion{Cell=Camp.Access}};s.Town.Passengers.Add(g);}
                            g.WorkerIds.Add(w.Id);p.GroupId=g.Id;Event("DepartureQueued",w.Id);
                        }
                    }
                }
            }
            foreach(var g in s.Town.Passengers.Where(g=>!g.Outgoing&&g.Stage==PassengerStage.Walking).OrderBy(g=>g.Id))
            {
                if(g.WorkerIds.Count>0){if(g.WorkerIds.All(id=>Person(id).PlacedTick>0))g.Stage=PassengerStage.Completed;continue;}
                if(!PermanentWorkers(g.HouseId).Any()){g.Stage=PassengerStage.Returning;g.ReadyTick=s.Tick;if(g.Motion.Progress>0&&g.Motion.Path.Count>1)g.Motion.Path.RemoveRange(1,g.Motion.Path.Count-1);else if(g.Motion.Progress==0)g.Motion.Path.Clear();Event("HouseholdReturning",g.Id);continue;}
                var h=Building(g.HouseId);if(g.Motion.Path.Count==0&&!g.Motion.Cell.Equals(h.Access))Send(g.Motion,h.Access);
                AdvanceWalk(g.Motion,config.WorkerSpeed);
                if(g.Motion.Cell.Equals(h.Access)&&g.Motion.Path.Count==0){House(h.Id).ResidentSlots.AddRange(g.Slots);g.Stage=PassengerStage.Completed;Event("HouseholdHoused",g.Id);}
            }
            foreach(var h in s.Town.Houses.Where(h=>h.ResidentSlots.Count>0&&!PermanentWorkers(h.HouseId).Any()).OrderBy(h=>h.HouseId))
            {
                if(s.Town.Passengers.Any(g=>g.Outgoing&&g.HouseId==h.HouseId&&TownRules.Active(g)))continue;
                // Aggregate residents walk as one group; their beds remain occupied until the gate exit.
                foreach(var batch in h.ResidentSlots.Select((slot,index)=>new{slot,index}).GroupBy(x=>x.index/config.Town.BusCapacity))
                {var g=new PassengerGroup{Id=Id(),Outgoing=true,HouseId=h.HouseId,ReadyTick=s.Tick,Slots=batch.Select(x=>x.slot).ToList(),Motion=new Motion{Cell=Building(h.HouseId).Access},Stage=PassengerStage.Walking};s.Town.Passengers.Add(g);}
            }
            foreach(var g in s.Town.Passengers.Where(g=>g.Outgoing&&g.Stage==PassengerStage.Walking||g.Stage==PassengerStage.Returning))
            {
                if(g.Motion.Path.Count==0&&!g.Motion.Cell.Equals(Camp.Access))Send(g.Motion,Camp.Access);AdvanceWalk(g.Motion,config.WorkerSpeed);
                if(g.Motion.Cell.Equals(Camp.Access)&&g.Motion.Path.Count==0&&g.Stage!=PassengerStage.Returning)g.Stage=PassengerStage.Waiting;
            }
        }
    }
}
