using System;
using System.Collections.Generic;
using System.Linq;

namespace VectorLogistics.Core
{
    public sealed partial class Simulation
    {
        private bool TownWorkWindow=>s.Town==null||(s.Tick-1)%config.DayTicks<config.Town.WorkWindowTicks;
        // Lookup scope is limited to the workforce phase: commands/construction
        // may replace buildings and policies between phases, even at equal counts.
        private bool workforceLookupsActive;
        private readonly Dictionary<long,Building> workforceBuildings=new Dictionary<long,Building>();
        private readonly Dictionary<long,WorkplacePolicy> workforcePolicies=new Dictionary<long,WorkplacePolicy>();
        private readonly Dictionary<long,List<Worker>> workforceCandidates=new Dictionary<long,List<Worker>>();
        private WorkplacePolicy Policy(Building b)
        {
            WorkplacePolicy p;if(workforceLookupsActive)workforcePolicies.TryGetValue(b.Id,out p);else p=s.Town.Workplaces.FirstOrDefault(x=>x.BuildingId==b.Id);
            if(p==null){p=new WorkplacePolicy{BuildingId=b.Id,Limit=b.Kind==BuildingKind.Clinic?1:b.Stage<Stage.Ready?4:2};s.Town.Workplaces.Add(p);if(workforceLookupsActive)workforcePolicies.Add(b.Id,p);}return p;
        }
        private bool TownCanAssign(Worker w)=>s.Town==null||Person(w.Id).Employment==Employment.Employed&&Person(w.Id).Presence==Presence.OnMap&&Person(w.Id).SettlementHouse==0&&TownWorkWindow;
        private bool TownCanWork(Worker w)=>s.Town==null||TownCanAssign(w);
        private void RebalanceTownWorkplaces()
        {
            foreach(var w in s.Workers.Where(w=>w.Employed&&w.Motion.Progress==0&&TotalStock(w.InventoryId)==0))
                if(w.Task!=WorkerTask.ToHousing&&w.Task!=WorkerTask.Settle&&w.Task!=WorkerTask.ToDeparture){Idle(w);Person(w.Id).WorkplaceId=0;Person(w.Id).PolicyRevision=s.Town.WorkforceRevision;}
        }
        private void PrepareTownWorkforce()=>WithWorkforceLookups(PrepareTownWorkforceIndexed);
        private void WithWorkforceLookups(Action work)
        {
            if(workforceLookupsActive){work();return;}
            try
            {
                foreach(var building in s.Buildings)if(!workforceBuildings.ContainsKey(building.Id))workforceBuildings.Add(building.Id,building);
                foreach(var policy in s.Town.Workplaces)if(!workforcePolicies.ContainsKey(policy.BuildingId))workforcePolicies.Add(policy.BuildingId,policy);
                foreach(var worker in s.Workers)
                {if(!workforceCandidates.TryGetValue(worker.TargetId,out var group))workforceCandidates.Add(worker.TargetId,group=new List<Worker>());group.Add(worker);}
                workforceLookupsActive=true;work();
            }
            finally{workforceLookupsActive=false;workforceBuildings.Clear();workforcePolicies.Clear();workforceCandidates.Clear();}
        }
        // Same order as OrderBy(path-empty).ThenBy(Id).Take(limit), evaluated
        // against the current mutable tasks for each worker; no stale cohort cache.
        private bool WithinWorkplaceLimit(Worker worker,int limit)
        {
            if(limit<=0)return false;bool stationary=worker.Motion.Path.Count==0;int preceding=0;
            var candidates=s.Workers;
            if(workforceLookupsActive)
            {
                // Only the currently processed worker can join a new task here.
                // Earlier members remain live references; filter stale tasks below.
                if(!workforceCandidates.TryGetValue(worker.TargetId,out candidates))workforceCandidates.Add(worker.TargetId,candidates=new List<Worker>());
                if(!candidates.Contains(worker))candidates.Add(worker);
            }
            for(int i=0;i<candidates.Count;i++)
            {
                var other=candidates[i];if(other.TargetId!=worker.TargetId||
                    (other.Task!=WorkerTask.Service&&other.Task!=WorkerTask.Produce&&other.Task!=WorkerTask.Build))continue;
                bool otherStationary=other.Motion.Path.Count==0;
                if((otherStationary&&!stationary||otherStationary==stationary&&other.Id<worker.Id)&&++preceding>=limit)return false;
            }
            return true;
        }
        private void PrepareTownWorkforceIndexed()
        {
            foreach(var w in s.Workers.OrderBy(w=>w.Id))
            {
                var p=Person(w.Id);if(p.Presence!=Presence.OnMap||p.PlacedTick==0)continue;
                if(p.PolicyRevision!=s.Town.WorkforceRevision&&w.Motion.Progress==0&&TotalStock(w.InventoryId)==0&&w.Task!=WorkerTask.Return&&w.Task!=WorkerTask.Deliver)
                {if(w.Task!=WorkerTask.ToHousing&&w.Task!=WorkerTask.Settle&&w.Task!=WorkerTask.ToDeparture)Idle(w);p.WorkplaceId=0;p.PolicyRevision=s.Town.WorkforceRevision;}
                if(p.WorkplaceId!=0)
                {
                    var assignedBuilding=Building(p.WorkplaceId);
                    if(assignedBuilding==null||assignedBuilding.Stage!=Stage.Ready||!Policy(assignedBuilding).Enabled||p.Employment!=Employment.Employed||p.SettlementHouse!=0)p.WorkplaceId=0;
                }
                if(w.Task==WorkerTask.Pickup&&(!TownCanAssign(w)||Building(w.TargetId)?.Stage==Stage.Cancelled)&&w.Motion.Progress==0)Idle(w);
                bool carrying=TotalStock(w.InventoryId)>0;
                if(!TownCanAssign(w))
                {
                    if(carrying||w.Motion.Progress!=0)continue;
                    if(w.Task!=WorkerTask.Settle&&w.Task!=WorkerTask.ToDeparture&&p.Employment!=Employment.Leaving&&p.SettlementHouse==0)
                    {
                        var h=Building(w.HousingId);if(w.Task!=WorkerTask.ToHousing){Idle(w);w.Task=WorkerTask.ToHousing;w.TargetId=h.Id;}
                        if(w.Motion.Path.Count==0&&!w.Motion.Cell.Equals(h.Access))Send(w.Motion,h.Access);
                    }
                    continue;
                }
                if(w.Task==WorkerTask.ToHousing)continue;
                if(w.Task==WorkerTask.Idle&&p.WorkplaceId!=0)
                {
                    var previous=Building(p.WorkplaceId);if(Send(w.Motion,previous.Access)){w.Task=w.Profession==Profession.Service?WorkerTask.Service:WorkerTask.Produce;w.TargetId=previous.Id;}
                }
                var b=Building(w.TargetId);
                if(b!=null&&(w.Task==WorkerTask.Service||w.Task==WorkerTask.Produce||w.Task==WorkerTask.Build))
                {
                    var policy=Policy(b);
                    bool repair=w.Task==WorkerTask.Build&&EventRules.RepairSite(s,b.Id)!=null;
                    if((!policy.Enabled&&!repair||!WithinWorkplaceLimit(w,repair?4:policy.Limit)||b.Stage==Stage.Cancelled)&&w.Motion.Progress==0&&!carrying){Idle(w);p.WorkplaceId=0;}
                }
            }
            if(!TownWorkWindow)return;
            var workplaceCounts=new Dictionary<long,int>();
            foreach(var person in s.Town.People){workplaceCounts.TryGetValue(person.WorkplaceId,out int count);workplaceCounts[person.WorkplaceId]=count+1;}
            foreach(var b in s.Buildings.Where(b=>b.Stage==Stage.Ready&&b.ReadyTick<s.Tick&&(IndustryRules.IsProduction(b.Kind)||TownRules.ServiceIndex(b.Kind)>=0)).OrderBy(b=>Policy(b).Priority).ThenBy(b=>b.Id))
            {
                var policy=Policy(b);if(!policy.Enabled||EventRules.Blocker(s,config,b)!=Reason.None)continue;
                var profession=TownRules.ServiceIndex(b.Kind)>=0?Profession.Service:Profession.Industrial;
                int maximum=b.Kind==BuildingKind.Clinic?1:2;
                workplaceCounts.TryGetValue(b.Id,out int assignedCount);
                for(int slot=assignedCount;slot<Math.Min(maximum,policy.Limit);slot++)
                {
                    var candidate=s.Workers.Where(w=>w.Employed&&w.Profession==profession&&TownCanAssign(w)&&Person(w.Id).WorkplaceId==0&&w.Task==WorkerTask.Idle&&w.Motion.Progress==0)
                        .Select(w=>new{Worker=w,Path=WalkPath(w.Motion.Cell,b.Access)}).Where(x=>x.Path!=null)
                        .OrderBy(x=>WalkCost(x.Worker.Motion.Cell,x.Path)).ThenBy(x=>x.Worker.Id).FirstOrDefault();
                    if(candidate==null)break;
                    candidate.Worker.Task=profession==Profession.Service?WorkerTask.Service:WorkerTask.Produce;candidate.Worker.TargetId=b.Id;candidate.Worker.Motion.Path=candidate.Path;
                    Person(candidate.Worker.Id).WorkplaceId=b.Id;
                    workplaceCounts.TryGetValue(b.Id,out int count);workplaceCounts[b.Id]=count+1;
                    Event("WorkAssigned",candidate.Worker.Id);
                }
            }
        }
        private void AccountTownWages()
        {
            foreach(var w in s.Workers.Where(w=>w.Employed).OrderBy(w=>w.Id))
            {
                var p=Person(w.Id);p.WageNumerator=checked(p.WageNumerator+w.Wage);
                if(w.Motion.Path.Count>0)p.ApproachTicks++;
                if(p.LastProductiveTick==s.Tick)p.ProductiveTicks++;
            }
        }
        private void RecordTownLabor(long building,WorkerTask task)
        {
            if(s.Town==null)return;foreach(var w in s.Workers.Where(w=>w.Employed&&w.TargetId==building&&w.Task==task&&w.Motion.Path.Count==0))Person(w.Id).LastProductiveTick=s.Tick;
        }
        private void AccrueTownDaily()
        {
            foreach(var w in s.Workers.Where(w=>w.Employed).OrderBy(w=>w.Id))
            {
                var p=Person(w.Id);long amount=p.WageNumerator/config.DayTicks;p.WageNumerator%=config.DayTicks;if(amount>0)Oblige(w.Id,amount,0);
            }
            foreach(var b in s.Buildings.Where(b=>b.Stage==Stage.Ready&&(b.Kind<=BuildingKind.Steelworks||TownRules.IsBuilding(b.Kind)||IndustryRules.IsProduction(b.Kind))).OrderBy(b=>b.Id))
            {long maintenance=config.Definition(b.Kind).Maintenance;if(maintenance>0)Oblige(b.Id,maintenance,1);}
            foreach(var v in s.Vehicles.Where(v=>v.Kind!=VehicleKind.Bus).OrderBy(v=>v.Id))Oblige(v.Id,v.Kind==VehicleKind.Truck?200:100,1);
            foreach(var v in s.Freight.Carriers.Where(v=>v.Arrived).OrderBy(v=>v.Id))Oblige(v.Id,v.Class==FreightClass.Train?400:200,1);
            s.LastAccrualDay=s.Tick/config.DayTicks;
        }
    }
}
