using System;
using System.Collections.Generic;
using System.Linq;
using VectorLogistics.Core;

namespace VectorLogistics.Infrastructure
{
    public static class IndustryMapQualification
    {
        public static readonly uint[] Seeds = new[] { 0u,uint.MaxValue,20261101u,20261125u }
            .Concat(Enumerable.Range(1,96).Select(i=>unchecked(2654435761u*(uint)i))).ToArray();

        // Проверка площадок использует рабочую геометрию Core.
        // Открытие в копии даёт проверить площадки всех будущих разведок.
        public static (bool Passed, object Evidence) Check(GameConfig config, uint seed)
        {
            var sim=new Simulation(config,seed);
            var state=sim.Capture().State;
            var layout=state.Industry;
            var failures=new List<string>();
            if(layout.Deposits.Count(d=>d.Revealed)!=1 ||
                layout.Deposits.Single(d=>d.Revealed).Resource!=IndustryRules.Primary(layout.Product))
                failures.Add("opening");
            var duplicate=new Simulation(config,seed).Capture().State;
            if(!state.Cells.SequenceEqual(duplicate.Cells) ||
                !CanonicalStateWriter.Hash(layout).SequenceEqual(CanonicalStateWriter.Hash(duplicate.Industry)))
                failures.Add("reproduction");

            var plan=IndustryPlan.Starter(config,layout.Product);
            var budgetPlan=IndustryPlan.Starter(config,layout.Product);
            var requiredRaw=IndustryRules.RawDemand(config.Industry,layout.Product,layout.DeliveryTarget);
            foreach(var deposit in layout.Deposits)
            {
                deposit.Revealed=true;
                plan.AddDeposit(config,deposit);
                if(requiredRaw.ContainsKey(deposit.Resource))budgetPlan.AddDeposit(config,deposit);
                var recipe=config.Industry.Recipes.Single(r=>r.Output==deposit.Resource);
                long required=IndustryWorld.Reserves(config.Industry,deposit.Resource);
                if(deposit.Initial/recipe.Quantity*recipe.Quantity<required)failures.Add("reserve "+deposit.Resource);
            }
            long next=state.NextId;
            foreach(var site in plan.Sites)
            {
                var check=PlacementValidator.Building(state,config,site.Building,site.Origin,0,site.Access);
                if(check!=Reason.None)failures.Add("site "+site.Building+" "+check);
                else state.Buildings.Add(new Building {Id=next++,Kind=site.Building,Origin=site.Origin,Access=site.Access});
            }
            foreach(var road in plan.Roads)
                for(int i=1;i<road.Cells.Count;i++)
                {
                    var a=road.Cells[i-1];var b=road.Cells[i];
                    var check=PlacementValidator.Road(state,config,a,b);
                    if(check!=Reason.None)failures.Add($"road {a.X},{a.Y} {b.X},{b.Y} {check}");
                    else state.Roads.Add(new RoadEdge{Id=next++,A=a,B=b});
                }

            var distances=new List<object>();
            foreach(var deposit in layout.Deposits)
            {
                var path=RoadPathfinder.Find(state,IndustryPlan.Gate,deposit.Access);
                var walk=WalkerPathfinder.Find(state,config,IndustryPlan.Camp,deposit.Access);
                if(path==null||walk==null)failures.Add("access "+deposit.Resource);
                long roundTrip=path==null?-1:FixedMath.Ceil(path.Count*8000,config.TruckSpeed);
                distances.Add(new{deposit.Resource,deposit.Initial,roadCells=path?.Count,walkCells=walk?.Count,roundTrip});
            }
            foreach(var site in plan.Sites)
            {
                if(WalkerPathfinder.Find(state,config,IndustryPlan.Camp,site.Access)==null)failures.Add("walk "+site.Building);
                var definition=config.Definition(site.Building);
                if(!TownRules.IsHousing(site.Building)&&RoadPathfinder.Find(state,IndustryPlan.Gate,site.Access)==null)
                    failures.Add("road access "+site.Building);
                if(definition.Boards+definition.Steel>128)failures.Add("site storage "+site.Building);
            }

            var defs=budgetPlan.Sites.Select(c=>config.Definition(c.Building)).ToArray();
            int startupRoads=budgetPlan.Roads.Sum(c=>c.Cells.Count-1);
            int roadCount=plan.Roads.Sum(c=>c.Cells.Count-1);
            var roadDef=config.Definition(BuildingKind.Road);
            var startup=IndustryMarket.QuoteOrder(config,state,new[]{
                new GoodsLine{Resource=Resource.Boards,Quantity=defs.Sum(d=>d.Boards)+startupRoads*roadDef.Boards-20},
                new GoodsLine{Resource=Resource.Steel,Quantity=defs.Sum(d=>d.Steel)-8},
                new GoodsLine{Resource=Resource.Food,Quantity=80},
                new GoodsLine{Resource=Resource.HouseholdGoods,Quantity=80}
            });
            const int workingDays=20;
            int industrial=(requiredRaw.Count+3)*2;
            int staff=4+5+industrial,carriers=requiredRaw.Count+5;
            long wages=12*300+5*375+industrial*450;
            long estimate=config.StarterCharge+3*config.Industry.SurveyCost+startup.Total+
                defs.Sum(d=>d.Fee)+startupRoads*roadDef.Fee+staff*(config.AgencyFee+config.HireShipping)+
                carriers*(FreightRules.Price(FreightClass.Truck)+config.TruckShipping)+
                workingDays*(wages+defs.Sum(d=>d.Maintenance)+carriers*200);
            if(estimate>=config.Advance)failures.Add("opening budget");
            if(defs.Where(d=>d.Kind==BuildingKind.Residence).Sum(d=>d.Beds)<config.Town.TargetResidents)
                failures.Add("permanent beds");
            if(defs.Where(d=>d.Kind==BuildingKind.Bunkhouse).Sum(d=>d.Beds)<staff)failures.Add("hire beds");
            return (failures.Count==0, new {
                passed=failures.Count==0, seed, config.PresetId, layout.Product, layout.DeliveryTarget,
                layout.GenerationAttempt, configHash=state.ConfigHash,
                mapHash=CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(state.Cells)),
                roadCount, startupRoads, startupEstimate=estimate, staffingAssumption=staff, operatingReserveDays=workingDays,
                distances, failures
            });
        }
    }
}
