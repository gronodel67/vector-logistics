using System;
using System.Collections.Generic;
using System.Linq;

namespace VectorLogistics.Core
{
    public static partial class InvariantChecker
    {
        private static void AddTownIds(GameState s,List<long> ids)
        {
            ids.AddRange(s.Town.Recruitment.Select(o=>o.Id));ids.AddRange(s.Town.Passengers.Select(g=>g.Id));ids.AddRange(s.Town.Consumption.Select(c=>c.Id));ids.AddRange(s.Town.Departed.Select(w=>w.WorkerId));
        }
        private static void ValidateTown(GameConfig cfg,GameState s,bool thorough,List<long> ids)
        {
            var t=s.Town;var c=cfg.Town;
            Require(t.People!=null&&t.Houses!=null&&t.Recruitment!=null&&t.Passengers!=null&&t.Workplaces!=null&&t.Consumption!=null&&t.Departed!=null,"town collections");
            Require(t.People.Count==s.Workers.Count&&t.Houses.Count<=512&&t.Workplaces.Count<=512&&t.Recruitment.Count<=1024&&t.Passengers.Count<=4096&&t.Departed.Count<=4096&&t.Consumption.Count<=65536,"town bounds");
            Require(t.LastServiceDay==s.Tick/cfg.DayTicks&&t.LastMoodDay==s.Tick/cfg.DayTicks&&t.Attraction>=c.AttractionMin&&t.Attraction<=c.AttractionMax&&t.WorkforceRevision>=0&&t.WorkforceRevision<=65536,"town day");
            Require(t.NextCandidateTick!=null&&t.NextCandidateTick.Length==3&&t.NextCandidateTick.All(v=>v>=0&&v<100000000)&&t.WageOffers!=null&&t.WageOffers.Length==3&&t.WageOffers.All(v=>v>0&&v<=1000000)&&t.ServiceConsumed!=null&&t.ServiceConsumed.Length==2&&t.ServiceConsumed.All(v=>v>=0),"town counters");
            Require(t.People.Select(p=>p.WorkerId).Distinct().Count()==t.People.Count&&t.Houses.Select(h=>h.HouseId).Distinct().Count()==t.Houses.Count&&t.Workplaces.Select(p=>p.BuildingId).Distinct().Count()==t.Workplaces.Count,"town identities");
            var people=t.People.ToDictionary(p=>p.WorkerId);var workers=s.Workers.ToDictionary(w=>w.Id);
            Require(workers.Keys.All(people.ContainsKey),"town worker references");
            long pending=t.Recruitment.Sum(o=>(long)o.Seats.Count(b=>b.WorkerId==0&&b.Status!=SeatStatus.Cancelled));
            Require((s.ExpeditionState==4?0:8)+s.Workers.Count+pending<=cfg.WorkerLimit&&TownPopulation.Total(s)+TownPopulation.Incoming(s)+(s.ExpeditionState==4?0:8)<=c.ResidentLimit,"town population caps");
            // Equivalent paid-seat membership, including duplicate order IDs:
            // validate all original fields below; this index changes no checks.
            var paidSeats=new HashSet<(long,Profession,long)>();
            foreach(var order in t.Recruitment)foreach(var seat in order.Seats)paidSeats.Add((order.Id,order.Profession,seat.WorkerId));
            foreach(var p in t.People)
            {
                var w=workers[p.WorkerId];
                Require(Enum.IsDefined(typeof(Employment),p.Employment)&&Enum.IsDefined(typeof(Presence),p.Presence)&&Enum.IsDefined(typeof(Residency),p.Residency)&&w.Employed==(p.Employment==Employment.Employed),"town employment");
                Require(p.PlacedTick>=0&&p.PlacedTick<=s.Tick&&p.WageNumerator>=0&&p.WageNumerator<=1000000*cfg.DayTicks&&p.LowDays>=0&&p.LowDays<=c.DepartureDays&&p.SettlementDays>=0&&p.SettlementDays<=c.SettlementDays,"town worker counters");
                Require(p.ProductiveTicks>=0&&p.ProductiveTicks<=s.Tick&&p.ApproachTicks>=0&&p.ApproachTicks<=s.Tick&&p.LastProductiveTick>=0&&p.LastProductiveTick<=s.Tick,"town labor counters");
                Require(p.Residency!=Residency.Permanent||p.PlacedTick>0&&s.Buildings.Any(h=>h.Id==w.HousingId&&h.Kind==BuildingKind.Residence),"permanent housing");
                Require(p.SettlementHouse==0?p.SettlementSlot==-1:p.Residency==Residency.Temporary&&p.Employment==Employment.Employed&&s.Buildings.Any(h=>h.Id==p.SettlementHouse&&h.Kind==BuildingKind.Residence&&h.Stage==Stage.Ready),"settlement reference");
                Require(!p.SettlementCancelled||p.SettlementHouse!=0,"cancelled settlement");
                Require(p.PolicyRevision>=0&&p.PolicyRevision<=t.WorkforceRevision&&(p.WorkplaceId==0||s.Buildings.Any(b=>b.Id==p.WorkplaceId&&b.Stage==Stage.Ready&&(w.Profession==Profession.Industrial&&IndustryRules.IsProduction(b.Kind)||w.Profession==Profession.Service&&TownRules.ServiceIndex(b.Kind)>=0))),"worker slot reference");
                Require(p.OrderId==0?s.StarterReservedIds.Contains(w.Id):paidSeats.Contains((p.OrderId,w.Profession,w.Id)),"paid town worker");
                if(w.Task==WorkerTask.Produce)Require(w.Profession==Profession.Industrial,"industrial profession");
                if(w.Task==WorkerTask.Service)Require(w.Profession==Profession.Service&&s.Buildings.Any(b=>b.Id==w.TargetId&&TownRules.ServiceIndex(b.Kind)>=0),"service profession");
                if(w.Task==WorkerTask.Build||w.Task==WorkerTask.Deliver||w.Task==WorkerTask.Pickup)Require(w.Profession==Profession.Universal,"builder profession");
                if(p.GroupId!=0)Require(t.Passengers.Any(g=>g.Id==p.GroupId&&g.WorkerIds.Contains(w.Id)&&TownRules.Active(g)),"passenger reference");
            }
            foreach(var h in t.Houses)
                Require(s.Buildings.Any(b=>b.Id==h.HouseId&&TownRules.IsHousing(b.Kind)&&b.Stage==Stage.Ready)&&h.Coverage!=null&&h.Coverage.Length==3&&h.Coverage.All(v=>v>=0&&v<=1000)&&h.LastFullDay!=null&&h.LastFullDay.Length==3&&h.LastFullDay.All(v=>v>=0&&v<=t.LastServiceDay)&&h.ResidentSlots!=null&&h.ResidentSlots.Count<=1000,"town house");
            // Build the same per-house multiset once. Keep duplicate slots:
            // the original distinctness/capacity/range checks still reject them.
            var bedsByHouse=new Dictionary<long,List<int>>();
            void Bed(long house,int slot){if(!bedsByHouse.TryGetValue(house,out var slots))bedsByHouse.Add(house,slots=new List<int>());slots.Add(slot);}
            foreach(var worker in workers.Values)if(people[worker.Id].PlacedTick>0)Bed(worker.HousingId,worker.BedSlot);
            foreach(var order in t.Recruitment)foreach(var seat in order.Seats)if(seat.Status!=SeatStatus.Placed&&seat.Status!=SeatStatus.Cancelled)Bed(seat.HouseId,seat.Slot);
            foreach(var person in t.People)Bed(person.SettlementHouse,person.SettlementSlot);
            foreach(var house in t.Houses)foreach(int slot in house.ResidentSlots)Bed(house.HouseId,slot);
            foreach(var group in t.Passengers)if(!group.Outgoing&&TownRules.Active(group))foreach(int slot in group.Slots)Bed(group.HouseId,slot);
            foreach(var h in s.Buildings.Where(b=>TownRules.IsHousing(b.Kind)))
            {
                if(!bedsByHouse.TryGetValue(h.Id,out var beds))beds=new List<int>();
                if(s.ExpeditionState!=4&&h.Kind==BuildingKind.Camp)beds=beds.Concat(Enumerable.Range(0,8)).ToList();
                Require(beds.Count<=(h.Stage==Stage.Ready?cfg.Definition(h.Kind).Beds:0)&&beds.Distinct().Count()==beds.Count&&beds.All(v=>v>=0&&v<cfg.Definition(h.Kind).Beds),"town unique beds");
            }
            foreach(var o in t.Recruitment)
            {
                Require(o.AcceptedTick>0&&o.AcceptedTick<=s.Tick&&o.Wage>0&&o.Wage<=1000000&&o.Revision>=0&&o.Interval>0&&Enum.IsDefined(typeof(Profession),o.Profession)&&o.Seats!=null&&o.Seats.Count>0&&o.Seats.Count<=300,"recruitment");
                foreach(var b in o.Seats)Require(Enum.IsDefined(typeof(SeatStatus),b.Status)&&b.CandidateTick>=o.AcceptedTick+cfg.AgencyDelay&&b.CandidateTick<100000000&&s.Buildings.Any(h=>h.Id==b.HouseId&&h.Stage==Stage.Ready&&h.Kind!=BuildingKind.Residence&&TownRules.IsHousing(h.Kind))&&b.Slot>=0&&b.Slot<cfg.Definition(s.Buildings.Single(h=>h.Id==b.HouseId).Kind).Beds&&(b.WorkerId==0||workers.ContainsKey(b.WorkerId)||t.Departed.Any(w=>w.WorkerId==b.WorkerId)),"recruitment seat");
                if(thorough)Require(s.Ledger.Count(l=>l.SourceId==o.Id&&l.Kind==7&&l.Delta==-o.Seats.Count*cfg.AgencyFee)==1&&s.Ledger.Count(l=>l.SourceId==o.Id&&l.Kind==8&&l.Delta==-o.Seats.Count*cfg.HireShipping)==1,"recruitment payment");
            }
            foreach(var g in t.Passengers)
            {
                if(g.Stage==PassengerStage.Returning||g.Stage==PassengerStage.ReturningBus)Require(!g.Outgoing&&g.HouseId!=0&&g.WorkerIds.Count==0&&g.Slots.Count>0,"returning household");
                Require(Enum.IsDefined(typeof(PassengerStage),g.Stage)&&g.WorkerIds!=null&&g.WorkerIds.Distinct().Count()==g.WorkerIds.Count&&g.Slots!=null&&g.WorkerIds.Count+g.Slots.Count<=c.BusCapacity&&g.ReadyTick>=0&&g.ReadyTick<s.Tick+100000000,"passenger group");
                if(TownRules.Active(g))Require(g.WorkerIds.All(workers.ContainsKey),"passenger workers");
                if(g.HouseId!=0)Require(s.Buildings.Any(h=>h.Id==g.HouseId&&h.Kind==BuildingKind.Residence&&h.Stage==Stage.Ready)&&g.Slots.Distinct().Count()==g.Slots.Count,"household destination");
                if(thorough)ValidateMotion(g.Motion,s,true);
            }
            Require(t.Passengers.Where(g=>TownRules.Active(g)).SelectMany(g=>g.WorkerIds).GroupBy(id=>id).All(g=>g.Count()==1),"duplicate passenger");
            foreach(var p in t.Workplaces)Require(s.Buildings.Any(b=>b.Id==p.BuildingId)&&p.Priority>=0&&p.Priority<=2&&p.Revision>=0&&p.Limit>=0&&p.Limit<=4&&p.PowerMilli>=0&&p.PowerMilli<=100000000&&p.PowerRemainder>=0&&p.PowerRemainder<c.WorkWindowTicks&&p.Served>=0&&p.Consumed>=0,"workplace policy");
            foreach(var v in s.Vehicles.Where(v=>v.Kind==VehicleKind.Bus&&v.OrderId!=0))Require(t.Passengers.Any(g=>g.Id==v.OrderId&&(g.Stage==PassengerStage.Inbound||g.Stage==PassengerStage.Outbound||g.Stage==PassengerStage.Walking||g.Stage==PassengerStage.Completed||g.Stage==PassengerStage.Returning||g.Stage==PassengerStage.ReturningBus)),"town bus");
            for(int resource=0;resource<2;resource++)Require(t.Consumption.Where(x=>(int)x.Resource==resource+4).Sum(x=>x.Quantity)==t.ServiceConsumed[resource],"service conservation");
            if(!thorough)return;
            foreach(var x in t.Consumption)Require(x.Tick>0&&x.Tick<=s.Tick&&x.Tick%cfg.DayTicks==0&&x.Quantity>0&&x.Quantity<=120&&x.LotId>0&&x.LotId<x.Id&&s.Buildings.Any(b=>b.Id==x.BuildingId&&TownRules.ServiceIndex(b.Kind)==(int)x.Resource-4)&&s.Orders.Any(o=>o.Id==x.SourceEventId&&o.Kind==OrderKind.Goods),"service consumption receipt");
            foreach(var b in s.Buildings.Where(b=>TownRules.IsBuilding(b.Kind)))
            {
                Require(b.Work<=cfg.Definition(b.Kind).Work&&b.StageWork<=cfg.Definition(b.Kind).Work&&PlacementValidator.Footprint(cfg,b.Kind,b.Origin,b.Rotation).All(p=>s.InBounds(p)&&(s.Industry!=null||!p.Equals(s.DepositAnchor))),"town geometry");
                if(b.Stage==Stage.Ready&&TownRules.ServiceIndex(b.Kind)>=0)Require(s.Inventories.Single(i=>i.Id==b.InventoryId).ResourceCaps.Where((v,i)=>i!=(b.Kind==BuildingKind.Canteen?4:b.Kind==BuildingKind.Shop?5:-1)).All(v=>v==0),"service inventory filter");
            }
        }
    }
}
