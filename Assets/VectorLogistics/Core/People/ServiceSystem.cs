using System;
using System.Collections.Generic;
using System.Linq;

namespace VectorLogistics.Core
{
    public sealed partial class Simulation
    {
        private readonly Dictionary<string,long> servicePaths=new Dictionary<string,long>();
        private string serviceSignature="";
        private long ServiceDistance(Building a,Building b)
        {
            var path=WalkPath(a.Access,b.Access);
            if(serviceSignature!=walkingSignature){serviceSignature=walkingSignature;servicePaths.Clear();}
            string key=a.Id+":"+b.Id;
            if(!servicePaths.TryGetValue(key,out long cost)){cost=path==null?long.MaxValue:WalkCost(a.Access,path);servicePaths[key]=cost;}return cost;
        }
        private void AccumulateServices()
        {
            if(!TownWorkWindow)return;
            foreach(var b in s.Buildings.Where(b=>b.Stage==Stage.Ready&&b.ReadyTick<s.Tick&&TownRules.ServiceIndex(b.Kind)>=0).OrderBy(b=>b.Id))
            {
                var p=Policy(b);if(!p.Enabled||EventRules.ClosedSite(s,config,b))continue;int service=TownRules.ServiceIndex(b.Kind);
                int workers=s.Workers.Count(w=>w.Employed&&w.Task==WorkerTask.Service&&w.TargetId==b.Id&&w.Motion.Path.Count==0&&w.Motion.Cell.Equals(b.Access)&&TownCanWork(w));
                if(workers==0||service<2&&!s.Lots.Any(l=>l.InventoryId==b.InventoryId&&(int)l.Resource==service+4&&l.Quantity>Reserved(l.Id)))continue;
                RecordTownLabor(b.Id,WorkerTask.Service);
                long numerator=checked(p.PowerRemainder+workers*config.Town.ServiceCapacity[service]*1000L);
                p.PowerMilli+=numerator/config.Town.WorkWindowTicks;p.PowerRemainder=numerator%config.Town.WorkWindowTicks;
            }
        }
        private void DistributeServices()
        {
            long day=s.Tick/config.DayTicks;if(s.Town.LastServiceDay>=day)return;
            foreach(var b in s.Buildings.Where(b=>b.Stage==Stage.Ready&&TownRules.IsHousing(b.Kind)))House(b.Id);
            foreach(var p in s.Town.Workplaces){p.Served=0;p.Consumed=0;p.Demand=0;}
            for(int service=0;service<3;service++)
            {
                var suppliers=s.Buildings.Where(b=>b.Stage==Stage.Ready&&TownRules.ServiceIndex(b.Kind)==service&&Policy(b).Enabled&&!EventRules.ClosedSite(s,config,b)).ToArray();
                // Allocate a shared budget before consuming rounded packages; a partly used package can serve several homes.
                var budgets=suppliers.ToDictionary(b=>b.Id,b=>Math.Min(Policy(b).PowerMilli/1000,service==2?long.MaxValue:s.Lots.Where(l=>l.InventoryId==b.InventoryId&&(int)l.Resource==service+4).Sum(l=>l.Quantity-Reserved(l.Id))*config.Town.ResidentsPerUnit));
                foreach(var house in s.Town.Houses.OrderBy(h=>h.LastFullDay[service]).ThenBy(h=>h.HouseId))
                {
                    long demand=s.Workers.Count(w=>w.HousingId==house.HouseId&&Person(w.Id).PlacedTick>0)+house.ResidentSlots.Count;
                    long served=0;var building=Building(house.HouseId);
                    foreach(var b in suppliers.Select(b=>new{Building=b,Distance=ServiceDistance(b,building)}).Where(x=>x.Distance<=config.Town.ServiceDistance).OrderBy(x=>x.Distance).ThenBy(x=>x.Building.Id))
                    {
                        var p=Policy(b.Building);p.Demand+=demand;long portion=Math.Min(demand-served,budgets[b.Building.Id]);if(portion<=0)continue;
                        budgets[b.Building.Id]-=portion;p.Served+=portion;served+=portion;if(served==demand)break;
                    }
                    house.Coverage[service]=demand==0?0:(int)(served*1000/demand);if(demand>0&&served==demand)house.LastFullDay[service]=day;
                }
                foreach(var b in suppliers)
                {
                    var p=Policy(b);if(service==2||p.Served==0)continue;
                    long units=(p.Served+config.Town.ResidentsPerUnit-1)/config.Town.ResidentsPerUnit;p.Consumed=units;
                    foreach(var lot in s.Lots.Where(l=>l.InventoryId==b.InventoryId&&(int)l.Resource==service+4).OrderBy(l=>l.Id).ToArray())
                    {
                        long amount=Math.Min(units,lot.Quantity-Reserved(lot.Id));if(amount==0)continue;
                        s.Town.Consumption.Add(new ServiceConsumption{Id=Id(),Tick=s.Tick,BuildingId=b.Id,LotId=lot.Id,SourceEventId=lot.SourceEventId,ParentId=lot.ParentId,Resource=lot.Resource,Quantity=amount});
                        lot.Quantity-=amount;units-=amount;s.Town.ServiceConsumed[service]+=amount;if(lot.Quantity==0)s.Lots.Remove(lot);if(units==0)break;
                    }
                    if(units!=0)throw new InvalidOperationException("SaveInvariantFailed: service stock");Event("ServiceConsumed",b.Id);
                }
            }
            foreach(var p in s.Town.Workplaces){p.PowerMilli=0;p.PowerRemainder=0;}
            s.Town.LastServiceDay=day;
        }
    }
}
