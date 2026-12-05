using System;
using System.Collections.Generic;
using System.Linq;
namespace VectorLogistics.Core
{
    public static partial class InvariantChecker
    {
        private sealed class StockTotals {public long Held,Inbound;public long[] Stock,Reserved;public StockTotals(int count){Stock=new long[count];Reserved=new long[count];}}
        private static void Require(bool condition,string field) {if(!condition)throw new InvalidOperationException("SaveInvariantFailed: "+field);}
        public static void Validate(GameConfig config,GameState s,bool thorough)
        {
            Require(s!=null,"state");
            Require(s.SchemaVersion==config.SchemaVersion && s.GeneratorVersion==config.GeneratorVersion && s.RulesVersion==config.RulesVersion && s.PresetId==config.PresetId &&
                (s.Freight!=null)==(TownRules.HasFreight(s.RulesVersion)) && (s.Town!=null)==(config.Town!=null) && (s.Industry!=null)==(config.Industry!=null) && (s.Events!=null)==(config.Events!=null),"versions");
            Require(s.Tick>=0 && s.Tick<=config.DeadlineTicks && s.NextId>0 && s.NextId<1000000000,"clock/ids");
            Require(s.Cells!=null && s.Cells.Length==config.WorldSize*config.WorldSize && s.Resources!=null && s.Resources.Length==(s.Industry!=null?IndustryRules.ResourceCount:s.Town==null?4:6),"world/resources");
            int history=s.Industry==null?65536:IndustryRules.HistoryLimit;
            Require(s.Buildings!=null && s.Workers!=null && s.Vehicles!=null && s.Inventories!=null && s.Lots!=null && s.Reservations!=null && s.Roads!=null && s.Orders!=null && s.Ledger!=null && s.Obligations!=null && s.Production!=null && s.Handovers!=null && s.Pending!=null && s.Receipts!=null && s.Route!=null,"collections");
            Require(s.Workers.Count<=config.WorkerLimit && s.Vehicles.Count(x=>x.Kind==VehicleKind.Truck)<=5 && s.Vehicles.Count(x=>x.Kind==VehicleKind.Machine)<=1 && s.Vehicles.Count(x=>x.Kind==VehicleKind.Bus)<=1,"people/vehicle caps");
            Require(s.Buildings.Count(x=>x.Stage!=Stage.Cancelled)<=TownRules.BuildingLimit(config) && s.Roads.Count<=4096 && s.Lots.Count<=16384 && s.Orders.Count<=128 && s.Pending.Count<=4096 && s.Receipts.Count<=history && s.Ledger.Count<=history && s.Obligations.Count<=history && s.Production.Count<=history && s.Handovers.Count<=history && s.Reservations.Count<=4096,"bounds");
            Require(s.Cash>=-100000000000000 && s.Cash<=100000000000000 && s.Advance==config.Advance && s.NegativeTicks>=0 && s.NegativeTicks<=4200 && s.LastAccrualDay==s.Tick/600,"finance bounds");
            Require((s.Industry!=null?s.DepositId==0 && s.DepositRemaining==0:s.DepositRemaining>=0 && s.DepositRemaining<=10000) && s.DepositAnchor.Equals(new CellPos(25,18)) && s.ExpeditionState>=3 && s.ExpeditionState<=4 && s.ExpeditionProgress>=0 && s.ExpeditionProgress<=32000,"expedition/deposit");
            Require(s.StarterReservedIds!=null && s.StarterReservedIds.Count==23 && s.StarterReservedIds.Distinct().Count()==23 && s.StarterReservedIds.All(x=>x>0 && x<s.NextId),"starter IDs");
            Require(s.ExpeditionState==(s.Tick>=129?4:3) && s.ExpeditionProgress==(s.Tick<50?0:Math.Min(32000,(s.Tick-49)*400)),"expedition clock");
            Require(s.Resources[0].Initial==(s.ExpeditionState==4?20:0) && s.Resources[1].Initial==(s.ExpeditionState==4?8:0) && s.Resources[2].Initial==0 && s.Resources[3].Initial==0,"starter resources");
            long reservedStarters=s.ExpeditionState==4?0:8;
            Require(s.Town!=null || s.Workers.Count==(s.ExpeditionState==4?8:0)+s.Orders.Where(x=>x.Kind==OrderKind.Hire && x.Status>=OrderStatus.Boarding).Sum(x=>x.Quantity),"paid worker count");
            Require(s.Vehicles.Count(x=>x.Kind==VehicleKind.Truck)==(s.ExpeditionState==4?1:0)+s.Orders.Where(x=>x.Kind==OrderKind.Truck && x.Status==OrderStatus.Arrived).Sum(x=>x.Quantity),"paid truck count");
            Require(s.Vehicles.Count(x=>x.Kind==VehicleKind.Machine)==(s.ExpeditionState==4?1:0),"paid machine count");
            Require(s.Buildings.Count(x=>x.Kind==BuildingKind.Gate)==1 && s.Buildings.Count(x=>x.Kind==BuildingKind.Camp)==1,"gate/camp");
            var inventories=s.Inventories.ToDictionary(x=>x.Id);var lots=s.Lots.ToDictionary(x=>x.Id);
            long[] stock=new long[s.Resources.Length];var totals=s.Inventories.ToDictionary(i=>i.Id,i=>new StockTotals(s.Resources.Length));
            foreach(var lot in s.Lots)
            {
                Require(lot.Quantity>0 && lot.Quantity<=4096 && inventories.ContainsKey(lot.InventoryId) && TownRules.ResourceAllowed(s,lot.Resource) && Enum.IsDefined(typeof(Origin),lot.Origin),"lot");
                stock[(int)lot.Resource]=checked(stock[(int)lot.Resource]+lot.Quantity);
                var held=totals[lot.InventoryId];held.Held=checked(held.Held+lot.Quantity);held.Stock[(int)lot.Resource]=checked(held.Stock[(int)lot.Resource]+lot.Quantity);
                if(s.Industry==null){
                Require(lot.Origin!=Origin.OwnProduced || (lot.Resource==Resource.Steel && lot.ProductionId>0),"steel origin");
                Require(lot.Origin!=Origin.OwnExtracted || lot.Resource==Resource.IronOre,"ore origin");
                Require(lot.Resource!=Resource.IronOre || lot.Origin==Origin.OwnExtracted,"ore eligibility");
                Require(lot.Resource!=Resource.Coal || lot.Origin==Origin.MarketImported,"coal eligibility");
                }
                Require(lot.ParentId>=0 && lot.ParentId<lot.Id && lot.SourceEventId>0 && lot.SourceEventId<s.NextId,"lot lineage IDs");
            }
            for(int r=0;r<s.Resources.Length;r++)
            {
                var account=s.Resources[r];Require(account!=null && account.Initial>=0 && account.Imports>=0 && account.Produced>=0 && account.RecipeConsumed>=0 && account.ConstructionConsumed>=0 && account.Exported>=0 && (s.Events==null?account.Lost==0:account.Lost>=0),"resource account");
                Require(checked(account.Initial+account.Imports+account.Produced-account.RecipeConsumed-account.ConstructionConsumed-account.Exported-account.Lost-(s.Town!=null&&r>=4&&r<=5?s.Town.ServiceConsumed[r-4]:0))==stock[r],"conservation "+r);
            }
            ValidateEventBalances(s);
            if(s.Industry!=null)ValidateIndustryShape(config,s);
            else{
            Require(s.Resources[2].Produced==10000-s.DepositRemaining && s.Resources[1].Produced==s.Production.LongCount(x=>x.Completed),"production totals");
            Require(s.Resources[1].Exported==s.Delivered && s.Handovers.Sum(x=>x.Quantity)==s.Delivered,"handover totals");
            }
            foreach(var reservation in s.Reservations)
            {
                Require(reservation.Quantity>0&&reservation.Quantity<=10&&lots.ContainsKey(reservation.LotId)&&inventories.ContainsKey(reservation.DestinationInventoryId)&&lots[reservation.LotId].Resource==reservation.Resource,"reservation");
                var held=totals[reservation.DestinationInventoryId];held.Inbound=checked(held.Inbound+reservation.Quantity);held.Reserved[(int)reservation.Resource]=checked(held.Reserved[(int)reservation.Resource]+reservation.Quantity);
            }
            long gateInventory=s.Buildings.First(x=>x.Kind==BuildingKind.Gate).InventoryId;
            long pendingGoods=s.Orders.Where(x=>x.Kind==OrderKind.Goods&&x.Status<OrderStatus.AtGate).Sum(x=>x.Quantity);
            var producers=s.Buildings.Where(x=>x.JobId!=0).GroupBy(x=>x.InventoryId).ToDictionary(g=>g.Key,g=>g.First());
            foreach(var inv in s.Inventories)
            {
                Require(inv.Capacity>=0 && inv.Capacity<=4096 && inv.ResourceCaps!=null && inv.ResourceCaps.Length==s.Resources.Length && inv.ResourceCaps.All(x=>x>=0 && x<=4096) && s.InBounds(inv.Location),"inventory");
                var total=totals[inv.Id];long held=total.Held,inbound=total.Inbound;
                long orders=inv.Id==gateInventory?pendingGoods:0;
                producers.TryGetValue(inv.Id,out var producer);long output=Simulation.OutputReservation(config,producer);
                Require(held+inbound+orders+output<=inv.Capacity,"capacity");
                for(int r=0;r<s.Resources.Length;r++){long reservedOutput=Simulation.OutputReservation(config,producer,(Resource)r);Require(total.Stock[r]+total.Reserved[r]+reservedOutput<=inv.ResourceCaps[r],"resource capacity");}
            }
            foreach(var reservation in s.Reservations)Require(reservation.Quantity>0 && reservation.Quantity<=10 && lots.ContainsKey(reservation.LotId) && inventories.ContainsKey(reservation.DestinationInventoryId) && lots[reservation.LotId].Resource==reservation.Resource,"reservation");
            foreach(var group in s.Reservations.GroupBy(x=>x.LotId))Require(group.Sum(x=>x.Quantity)<=lots[group.Key].Quantity,"over-reserved");
            foreach(var worker in s.Workers)
            {
                Require(inventories.ContainsKey(worker.InventoryId) && inventories[worker.InventoryId].OwnerId==worker.Id && inventories[worker.InventoryId].Capacity==1 && worker.Mood>=0 && worker.Mood<=(s.Town==null?75:100) && Enum.IsDefined(typeof(WorkerTask),worker.Task),"worker");
                Require((s.Town==null?worker.Profession==Profession.Universal && worker.Wage==config.Wage:Enum.IsDefined(typeof(Profession),worker.Profession)&&worker.Wage>0&&worker.Wage<=1000000) && worker.EmployedSinceTick>=0 && worker.EmployedSinceTick<=s.Tick && (s.Town!=null|| (worker.Employed?worker.EmployedSinceTick>=129:worker.EmployedSinceTick==0)),"employment");
                Require(s.Buildings.Any(x=>x.Id==worker.HousingId && x.Stage==Stage.Ready && (x.Kind==BuildingKind.Camp || x.Kind==BuildingKind.Bunkhouse || s.Town!=null&&x.Kind==BuildingKind.Residence)),"housing reference");
                if(thorough)ValidateMotion(worker.Motion,s,true);
            }
            foreach(var house in s.Buildings.Where(x=>s.Town==null&&(x.Kind==BuildingKind.Camp||x.Kind==BuildingKind.Bunkhouse)))
            {
                Require((house.Kind==BuildingKind.Camp?reservedStarters:0)+s.Workers.Count(x=>x.HousingId==house.Id)+s.Orders.Where(x=>x.Kind==OrderKind.Hire && x.Status<OrderStatus.Boarding && x.ReservedHousingId==house.Id).Sum(x=>x.Quantity)<=(house.Stage==Stage.Ready?config.Definition(house.Kind).Beds:0),"beds");
                var beds=s.Workers.Where(x=>x.HousingId==house.Id).Select(x=>x.BedSlot).Concat(s.Orders.Where(x=>x.Kind==OrderKind.Hire && x.Status<OrderStatus.Boarding && x.ReservedHousingId==house.Id).SelectMany(x=>x.ReservedBedSlots)).Concat(house.Kind==BuildingKind.Camp?Enumerable.Range(0,(int)reservedStarters):Enumerable.Empty<int>()).ToArray();
                Require(beds.All(x=>x>=0 && x<config.Definition(house.Kind).Beds) && beds.Distinct().Count()==beds.Length,"unique reserved beds");
            }
            Require(s.Town!=null || reservedStarters+s.Workers.Count+s.Orders.Where(x=>x.Kind==OrderKind.Hire && x.Status<OrderStatus.Boarding).Sum(x=>x.Quantity)<=20,"reserved population");
            Require((s.ExpeditionState==4?0:1)+s.Vehicles.Count(x=>x.Kind==VehicleKind.Truck)+s.Orders.Where(x=>x.Kind==OrderKind.Truck && x.Status!=OrderStatus.Arrived).Sum(x=>x.Quantity)<=5,"reserved trucks");
            foreach(var vehicle in s.Vehicles)
            {
                Require(Enum.IsDefined(typeof(VehicleKind),vehicle.Kind) && Enum.IsDefined(typeof(VehicleStatus),vehicle.Status) && inventories.ContainsKey(vehicle.InventoryId) && inventories[vehicle.InventoryId].OwnerId==vehicle.Id,"vehicle");
                Require(vehicle.StopIndex>=0 && vehicle.OperationIndex>=0 && vehicle.ServiceTicks>=0 && vehicle.ServiceTicks<=config.ServiceTicksPerUnit && vehicle.WaitTicks>=0 && vehicle.WaitTicks<=600 && vehicle.EffectiveTarget>=-1 && vehicle.EffectiveTarget<=10 && vehicle.Transferred>=0 && vehicle.Transferred<=10,"vehicle timers");
                Require(vehicle.ParkedAt==0?vehicle.BaySlot==-1:vehicle.BaySlot>=0 && vehicle.BaySlot<5,"parking slot");
                if(vehicle.Kind==VehicleKind.Truck && vehicle.Assigned && vehicle.RouteRevision==s.Route.Revision && s.Route.Stops.Count>0)Require(vehicle.StopIndex<s.Route.Stops.Count && vehicle.OperationIndex<s.Route.Stops[vehicle.StopIndex].Operations.Count,"route index");
                if(vehicle.EdgeId!=0)Require(s.Roads.Any(x=>x.Id==vehicle.EdgeId && (x.A.Equals(vehicle.Motion.Cell)||x.B.Equals(vehicle.Motion.Cell))) && vehicle.Motion.Path.Count>0,"edge reference");
                if(thorough)ValidateMotion(vehicle.Motion,s,vehicle.Kind==VehicleKind.Machine);
            }
            foreach(var lane in s.Vehicles.Where(x=>x.EdgeId!=0).GroupBy(x=>x.EdgeId+":"+x.Motion.Cell.X+":"+x.Motion.Cell.Y))Require(lane.Count()==1,"lane collision");
            foreach(var node in s.Vehicles.Where(x=>x.EdgeId!=0 && x.Motion.Path.Count>0).GroupBy(x=>x.Motion.Path[0]))Require(node.Count()==1,"junction permit collision");
            foreach(var bay in s.Vehicles.Where(x=>x.ParkedAt!=0).GroupBy(x=>x.ParkedAt+":"+x.BaySlot))Require(bay.Count()==1,"parking collision");
            foreach(var service in s.Vehicles.Where(x=>x.Kind==VehicleKind.Truck && x.ReservationId!=0).GroupBy(x=>x.ParkedAt))Require(service.Key!=0 && service.Count()==1,"exclusive cargo service permit");
            foreach(var departure in s.Vehicles.Where(x=>x.Status==VehicleStatus.WaitingToDepart))Require(departure.ParkedAt!=0 && departure.EdgeId==0 && departure.ReservationId==0,"departure bay");
            var moving=s.Vehicles.Where(x=>x.Kind==VehicleKind.Truck && x.Assigned && x.ParkedAt==0 && x.Motion.Path.Count>0).ToArray();
            for(int i=0;i<moving.Length;i++)for(int j=i+1;j<moving.Length;j++)
            {
                var a=moving[i].Motion;var b=moving[j].Motion;int dx=a.Path[0].X-a.Cell.X,dy=a.Path[0].Y-a.Cell.Y;if(dx!=b.Path[0].X-b.Cell.X||dy!=b.Path[0].Y-b.Cell.Y)continue;
                long ax=a.Cell.X*4000L+a.Progress*dx,ay=a.Cell.Y*4000L+a.Progress*dy,bx=b.Cell.X*4000L+b.Progress*dx,by=b.Cell.Y*4000L+b.Progress*dy;
                if(dx!=0&&ay==by || dy!=0&&ax==bx)Require(Math.Abs(ax-bx)+Math.Abs(ay-by)>=4000,"truck following distance");
            }
            if(s.Town!=null)ValidateTown(config,s,thorough,null);
            if(!thorough)return;
            Require(s.Cells.All(x=>x.HeightDm>=0 && x.HeightDm<=WorldGenerator.MaximumHeightDm && Enum.IsDefined(typeof(Surface),x.Surface)),"cells");
            if(s.Industry==null){uint rng;Require(CanonicalStateWriter.Encode(s.Cells).SequenceEqual(CanonicalStateWriter.Encode(WorldGenerator.Generate(s.Seed,out rng))) && rng==s.WorldRngState,"generated world");}
            var allIds=new List<long>();if(s.Industry==null)allIds.Add(s.DepositId);allIds.AddRange(s.Buildings.Select(x=>x.Id));allIds.AddRange(s.Workers.Select(x=>x.Id));allIds.AddRange(s.Vehicles.Select(x=>x.Id));allIds.AddRange(s.Inventories.Select(x=>x.Id));allIds.AddRange(s.Lots.Select(x=>x.Id));allIds.AddRange(s.Reservations.Select(x=>x.Id));allIds.AddRange(s.Roads.Select(x=>x.Id));allIds.AddRange(s.Orders.Select(x=>x.Id));allIds.AddRange(s.Ledger.Select(x=>x.Id));allIds.AddRange(s.Obligations.Select(x=>x.Id));allIds.AddRange(s.Production.Select(x=>x.Id));allIds.AddRange(s.Handovers.Select(x=>x.Id));
            if(s.ExpeditionState!=4)allIds.AddRange(s.StarterReservedIds);
            if(s.Route.Id!=0){allIds.Add(s.Route.Id);allIds.AddRange(s.Route.Stops.Select(x=>x.Id));}
            if(s.Freight!=null)ValidateFreight(config,s,allIds);
            if(s.Town!=null)AddTownIds(s,allIds);
            ValidateEvents(config,s,allIds,inventories);
            if(s.Industry!=null)ValidateIndustry(config,s,allIds,inventories);
            Require(allIds.All(x=>x>0 && x<s.NextId) && allIds.Distinct().Count()==allIds.Count,"unique IDs");
            foreach(var inv in s.Inventories)Require(s.Buildings.Any(x=>x.Id==inv.OwnerId)||s.Workers.Any(x=>x.Id==inv.OwnerId)||s.Vehicles.Any(x=>x.Id==inv.OwnerId)||s.Production.Any(x=>x.Id==inv.OwnerId && !x.Completed)||s.Freight!=null && s.Freight.Carriers.Any(x=>x.Id==inv.OwnerId)||s.Industry!=null && Simulation.IndustryBatchById(s.Industry,inv.OwnerId) is IndustryBatch batch && batch.CompletedTick==0 && batch.WipInventoryId==inv.Id,"inventory owner");
            foreach(var road in s.Roads)Require(road.Mode==TransportMode.Road && PlacementValidator.RoadGeometry(s,config,road.A,road.B)==Reason.None,"road");
            Require(s.Roads.Select(x=>x.A.CompareTo(x.B)<0?s.Index(x.A)+":"+s.Index(x.B):s.Index(x.B)+":"+s.Index(x.A)).Distinct().Count()==s.Roads.Count,"duplicate edge");
            foreach(var b in s.Buildings)
            {
                Require(Enum.IsDefined(typeof(BuildingKind),b.Kind) && (s.Industry!=null || b.Kind<=BuildingKind.Clinic) && (s.Freight!=null || b.Kind<=BuildingKind.RecoveryCache) && Enum.IsDefined(typeof(Stage),b.Stage) && s.InBounds(b.Origin) && s.InBounds(b.Access) && b.Rotation>=0 && b.Rotation<(b.Kind==BuildingKind.FreightStation?8:4) && b.Work>=0 && b.StageWork>=0 && b.JobWork>=0,"building");
                if(b.Stage!=Stage.Cancelled)Require(inventories.ContainsKey(b.InventoryId),"building inventory");
                if(b.Kind<=BuildingKind.Steelworks)Require(b.Work<=config.Definition(b.Kind).Work && (b.Stage!=Stage.Ready || b.Kind==BuildingKind.Camp || b.Work==config.Definition(b.Kind).Work),"building work");
            }
            foreach(var job in s.Production)
            {
                Require(job.OreQuantity==2 && job.CoalQuantity==1 && job.SteelQuantity==1 && job.Inputs!=null && job.Inputs.Count>=2 && job.Inputs.Count<=3 && job.Inputs.All(x=>x.Quantity>0 && x.Quantity<=2 && x.LotId>0 && x.LotId<job.Id && ((x.Resource==Resource.IronOre && x.Origin==Origin.OwnExtracted)||(x.Resource==Resource.Coal && x.Origin==Origin.MarketImported))) && job.Inputs.Where(x=>x.Resource==Resource.IronOre).Sum(x=>x.Quantity)==2 && job.Inputs.Where(x=>x.Resource==Resource.Coal).Sum(x=>x.Quantity)==1,"recipe receipt");
                Require(s.Buildings.Any(x=>x.Id==job.BuildingId && x.Kind==BuildingKind.Steelworks),"production building");
                if(!job.Completed)Require(inventories.ContainsKey(job.WipInventoryId) && s.Buildings.Any(x=>x.JobId==job.Id),"WIP");
                long held=s.Lots.Where(x=>x.ProductionId==job.Id && x.Origin==Origin.OwnProduced).Sum(x=>x.Quantity),sold=s.Handovers.Where(x=>x.ProductionId==job.Id).Sum(x=>x.Quantity);
                Require(held+sold==(job.Completed?1:0),"steel receipt portion");
            }
            if(s.Industry==null)foreach(var lot in s.Lots.Where(x=>x.Origin==Origin.OwnProduced))Require(s.Production.Any(x=>x.Id==lot.ProductionId && x.Completed),"forged production");
            foreach(var handover in s.Handovers)Require(handover.Quantity>0 && handover.Quantity<=10 && handover.Tick<=s.Tick && s.Production.Any(x=>x.Id==handover.ProductionId && x.Completed) && s.Ledger.Any(x=>x.Id==handover.IncomeEventId && x.SourceId==handover.Id && x.Delta==handover.Quantity*config.SteelSalePrice),"sale receipt");
            long cash=0;foreach(var entry in s.Ledger.OrderBy(x=>x.Id)){Require(entry.Before==cash && entry.After==checked(entry.Before+entry.Delta) && entry.Tick<=s.Tick && entry.Kind>=0 && entry.Kind<=(s.Events!=null?EventRules.RepairDebit:s.Industry==null?8:9),"ledger chain");cash=entry.After;}Require(cash==s.Cash,"ledger balance");
            var obligationDebits=new Dictionary<(long,long),int>();
            foreach(var entry in s.Ledger){var key=(entry.SourceId,entry.Delta);obligationDebits.TryGetValue(key,out int count);obligationDebits[key]=count+1;}
            foreach(var debt in s.Obligations)Require(debt.Amount>0 && debt.Unpaid>=0 && debt.Paid>=0 && debt.Paid+debt.Unpaid==debt.Amount && (s.Town!=null||debt.DueTick%600==0) && debt.DueTick<=s.Tick && (debt.Kind==0 || debt.Kind==1) && obligationDebits.TryGetValue((debt.Id,-debt.Amount),out int count)&&count==1,"obligation");
            Require(s.Obligations.Sum(x=>x.Unpaid)==Math.Max(0,-s.Cash),"arrears cash");
            Require(s.Town!=null||s.Obligations.Select(x=>x.DueTick+":"+x.Kind+":"+x.EntityId).Distinct().Count()==s.Obligations.Count,"duplicate obligation");
            foreach(var order in s.Orders)Require(Enum.IsDefined(typeof(OrderKind),order.Kind) && Enum.IsDefined(typeof(OrderStatus),order.Status) && order.Quantity>0 && order.Quantity<=4096 && order.DueTick>0 && order.DueTick<=(s.Industry==null?72000:config.DeadlineTicks+Math.Max(config.GoodsDelay,Math.Max(config.AgencyDelay,config.TruckDelay))) && order.Goods!=null && order.Goods.Count<=(s.Town==null?4:6) && order.EntityIds!=null && order.EntityIds.Count<=20 && (order.Kind!=OrderKind.Goods || order.Goods.Sum(x=>x.Quantity)==order.Quantity) && order.ReservedBedSlots!=null && order.ReservedBedSlots.Count==(order.Kind==OrderKind.Hire?order.Quantity:0),"order");
            foreach(var order in s.Orders)
            {
                bool industryGoods=s.Industry!=null && order.Kind==OrderKind.Goods;
                Require((order.IndustryCost!=null)==industryGoods && (!industryGoods ||
                    order.IndustryCost.Goods>0 && order.IndustryCost.Shipping==config.GoodsShippingBase+order.Quantity*config.GoodsShippingUnit &&
                    order.Goods.All(g=>g.Quantity>0 && IndustryRules.ImportAllowed(g.Resource)) &&
                    order.Goods.Select(g=>g.Resource).Distinct().Count()==order.Goods.Count),"order quote");
                long goods=industryGoods?order.IndustryCost.Goods:order.Kind==OrderKind.Goods?order.Goods.Sum(x=>checked(x.Quantity*config.ImportPrices[(int)x.Resource])):order.Quantity*(order.Kind==OrderKind.Truck?config.TruckPrice:config.AgencyFee);
                long shipping=order.Kind==OrderKind.Goods?config.GoodsShippingBase+order.Quantity*config.GoodsShippingUnit:order.Quantity*(order.Kind==OrderKind.Truck?config.TruckShipping:config.HireShipping);
                Require(s.Ledger.Count(x=>x.SourceId==order.Id && x.Kind==7 && x.Delta==-goods)==1 && s.Ledger.Count(x=>x.SourceId==order.Id && x.Kind==8 && x.Delta==-shipping)==1,"paid order debits");
            }
            for(int r=0;r<s.Resources.Length;r++)Require(s.Resources[r].Imports==s.Orders.Where(x=>x.Kind==OrderKind.Goods && x.Status>=OrderStatus.AtGate).SelectMany(x=>x.Goods).Where(x=>(int)x.Resource==r).Sum(x=>x.Quantity),"paid import totals");
            Require(s.Route.Name!=null && s.Route.Name.Length<=64 && s.Route.Stops!=null && s.Route.Stops.Count<=256,"route");
            foreach(var stop in s.Route.Stops){Require(s.Buildings.Any(x=>x.Id==stop.BuildingId && x.Stage==Stage.Ready) && stop.Operations!=null && stop.Operations.Count>0 && stop.Operations.Count<=16,"stop");foreach(var op in stop.Operations)Require(Enum.IsDefined(typeof(OperationKind),op.Kind)&&Enum.IsDefined(typeof(Resource),op.Resource)&&Enum.IsDefined(typeof(WaitMode),op.Wait)&&op.Quantity>=1&&op.Quantity<=10&&op.Timeout>=1&&op.Timeout<=600,"operation");}
            Require(s.Receipts.Select(x=>x.SenderId+":"+x.Sequence).Distinct().Count()==s.Receipts.Count,"receipt identities");
            foreach(var command in s.Pending)Require(Simulation.ValidFreightPayload(command) && Simulation.ValidTownPayload(command) && Simulation.ValidIndustryPayload(command) && Simulation.ValidRepairPayload(command) && (s.Events!=null || command.Repair==null) && (s.Industry!=null || command.Industry==null) && command.TargetTick>s.Tick && command.TargetTick<=s.Tick+Simulation.CommandHorizon(s) && (s.Industry==null||command.TargetTick<=config.DeadlineTicks) && s.Receipts.Count(x=>x.SenderId==command.SenderId && x.Sequence==command.Sequence && x.Status==ReceiptStatus.Queued && x.PayloadHash==CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(command)))==1,"pending receipt");
            Require(Enum.IsDefined(typeof(Outcome),s.Outcome) && (s.Outcome==Outcome.Running?s.TerminalTick==0:s.TerminalTick==s.Tick),"outcome");
            var contract=Simulation.ContractResult(config,s);
            if(s.Industry!=null)
                Require(s.Outcome==contract.Outcome && s.TerminalVictoryPredicate==contract.Victory &&
                    s.TerminalDebtPredicate==contract.Debt && s.TerminalDeadlinePredicate==contract.Deadline,"industry terminal conditions");
            else if(s.Outcome!=Outcome.Running)
                Require(s.Outcome==contract.Outcome,"terminal conditions");
        }
        private static void ValidateMotion(Motion motion,GameState s,bool walker)
        {
            Require(motion!=null && motion.Path!=null && motion.Path.Count<=s.Cells.Length && s.InBounds(motion.Cell) && motion.Progress>=0 && motion.Progress<5001,"motion");
            var deck=FreightSurface.Deck(s);
            var previous=motion.Cell;foreach(var p in motion.Path){Require(s.InBounds(p) && CellPos.Distance(previous,p)==1 && (s.Cells[s.Index(p)].Surface!=Surface.Water || deck.ContainsKey(p)),"path");previous=p;}
            Require(motion.Path.Count>0 || motion.Progress==0,"motion offset");
            if(motion.Path.Count>0){long length=4000+(walker?Math.Abs((deck.TryGetValue(motion.Cell,out int deckA)?deckA:s.Cells[s.Index(motion.Cell)].HeightDm)-(deck.TryGetValue(motion.Path[0],out int deckB)?deckB:s.Cells[s.Index(motion.Path[0])].HeightDm))*100:0);Require(motion.Progress<length,"segment offset");}
        }
    }
}
