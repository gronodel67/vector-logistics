using System;
using System.Collections.Generic;
using System.Linq;
using VectorLogistics.Core;

namespace VectorLogistics.Infrastructure
{
    /// <summary>Предсобранная инженерная нагрузка. Не является доказательством баланса или командного старта.</summary>
    public static class TownLoadScenario
    {
        public const string Version="m2-load-v5";
        private static void ClearGateDriveway(GameState s)
        {
            // The first north station's old bays crossed the gate driveway.
            // Relocate only this prebuilt M2 fixture; M1 stays byte-identical.
            var station=s.Buildings.Single(b=>b.Kind==BuildingKind.FreightStation&&b.Origin.Equals(new CellPos(4,12)));
            var old=station.Access;station.Origin.Y-=2;station.Access.Y-=2;station.RoadEnd.Y-=2;
            s.Inventories.Single(i=>i.Id==station.InventoryId).Location=station.Access;
            foreach(var carrier in s.Freight.Carriers.Where(c=>c.RoadBerth==station.Id))
            {carrier.Cell=station.Access;s.Inventories.Single(i=>i.Id==carrier.InventoryId).Location=station.Access;}
            for(int y=station.Access.Y;y<old.Y;y++)s.Roads.Add(new RoadEdge{Id=s.NextId++,A=new CellPos(old.X,y),B=new CellPos(old.X,y+1)});
            s.GraphVersion++;
        }
        public static Simulation Create(uint seed=20261101)
        {
            var cfg=PresetCatalog.Get("m2-load-v1");var s=FreightLoadScenario.Create(seed).Capture().State;
            s.SchemaVersion=3;s.RulesVersion=TownRules.Version;s.PresetId=cfg.PresetId;s.ConfigHash=CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(cfg));
            long delta=cfg.Advance-s.Advance;s.Advance=cfg.Advance;s.Cash+=delta;
            foreach(var e in s.Ledger){if(e.Kind==0){e.Delta+=delta;e.After+=delta;}else{e.Before+=delta;e.After+=delta;}}
            s.Resources=s.Resources.Concat(new[]{new ResourceAccount(),new ResourceAccount()}).ToArray();
            foreach(var i in s.Inventories)i.ResourceCaps=i.ResourceCaps.Concat(new long[]{4096,4096}).ToArray();
            s.Town=new TownState();
            var parkingSites=new List<long>();var parking=TownLoadParking.Create(s,cfg,parkingSites);
            if(parking.Missing.Count!=0)throw new InvalidOperationException("M2 load base has no parking: "+string.Join(",",parking.Missing));
            bool Fits(BuildingKind kind,CellPos origin,CellPos access)
            {
                if(parking.Blocks(cfg,kind,origin))return false;
                var candidate=new Building{Id=s.NextId,Kind=kind,Origin=origin,Access=access,Stage=Stage.Ready};s.Buildings.Add(candidate);
                bool fits=!TownLoadParking.Create(s,cfg,parkingSites.Concat(new[]{candidate.Id})).Missing.Contains(candidate.Id);s.Buildings.Remove(candidate);return fits;
            }
            foreach(var w in s.Workers){w.Mood=70;s.Town.People.Add(new TownWorker{WorkerId=w.Id,Employment=Employment.Employed,Presence=Presence.OnMap,PlacedTick=w.EmployedSinceTick,WageNumerator=(s.Tick-w.EmployedSinceTick+1)*w.Wage});}
            int initialRoadCount=s.Roads.Count;ClearGateDriveway(s);var houses=new List<Building>();
            var services=new List<Building>();
            foreach(var kind in new[]{BuildingKind.Canteen,BuildingKind.Shop,BuildingKind.Clinic})
            {
                int needed=kind==BuildingKind.Clinic?5:kind==BuildingKind.Canteen?7:6;
                for(int y=28+TownRules.ServiceIndex(kind)*3;y<90&&services.Count(b=>b.Kind==kind)<needed;y+=3)
                    for(int x=1;x<37&&services.Count(b=>b.Kind==kind)<needed;x+=kind==BuildingKind.Clinic?9:6)
                    {
                        var origin=new CellPos(x,y);var access=new CellPos(x,y-1);if(PlacementValidator.Building(s,cfg,kind,origin,0,access)!=Reason.None||s.Freight.Links.Any(l=>FreightGraph.OnSegment(l.A,l.B,access))||parking.Blocks(cfg,kind,origin)||kind!=BuildingKind.Clinic&&!Fits(kind,origin,access))continue;
                        if(RoadPlan(s,cfg,new CellPos(31,16),access)==null)continue;
                        var service=AddBuilding(s,cfg,kind,origin,access);services.Add(service);
                        if(kind!=BuildingKind.Clinic){parkingSites.Add(service.Id);parking=TownLoadParking.Create(s,cfg,parkingSites);}
                        var path=RoadPlan(s,cfg,new CellPos(31,16),access);if(path==null)throw new InvalidOperationException("M2 service blocks its approach");var previous=new CellPos(31,16);
                        foreach(var p in path){if(RoadPathfinder.Edge(s,previous,p)==null)s.Roads.Add(new RoadEdge{Id=s.NextId++,A=previous,B=p});previous=p;}
                    }
                if(services.Count(b=>b.Kind==kind)!=needed)throw new InvalidOperationException("M2 load: insufficient service plots");
            }
            // Keep the measured walking corridors open when industry is added.
            var walkingCorridors=new HashSet<CellPos>();
            // Compact homes remain inside the measured walking catchment of all three services.
            for(int y=28;y<90&&houses.Count<42;y+=4)
                for(int x=1;x<37&&houses.Count<42;x+=4)
                {
                    var origin=new CellPos(x,y);var access=new CellPos(x,y-1);
                    var footprint=PlacementValidator.Footprint(cfg,BuildingKind.Residence,origin,0);
                    if(PlacementValidator.Building(s,cfg,BuildingKind.Residence,origin,0,access)!=Reason.None||parking.Blocks(cfg,BuildingKind.Residence,origin)||footprint.Any(walkingCorridors.Contains))continue;
                    bool covered=true;var connections=new List<CellPos>();
                    foreach(var kind in new[]{BuildingKind.Canteen,BuildingKind.Shop,BuildingKind.Clinic})
                    {
                        bool found=false;foreach(var provider in services.Where(b=>b.Kind==kind).OrderBy(b=>CellPos.Distance(b.Access,access)))
                        {var path=WalkerPathfinder.Find(s,cfg,access,provider.Access);if(path!=null&&path.Count*4000<=cfg.Town.ServiceDistance&&!path.Any(footprint.Contains)){found=true;connections.AddRange(path);break;}}
                        if(!found){covered=false;break;}
                    }
                    if(covered){houses.Add(AddBuilding(s,cfg,BuildingKind.Residence,origin,access));walkingCorridors.Add(access);walkingCorridors.UnionWith(connections);}
                }
            if(houses.Count!=42)throw new InvalidOperationException("M2 load: insufficient covered housing plots: "+houses.Count);
            var industry=new List<Building>();var activeIndustry=new List<Building>();var industryAccess=new HashSet<CellPos>();
            foreach(var origin in Enumerable.Range(1,124).SelectMany(y=>Enumerable.Range(1,124).Select(x=>new CellPos(x,y))).OrderBy(p=>CellPos.Distance(p,new CellPos(12,16))).ThenBy(p=>p))
            {
                if(industry.Count==75)break;var access=new CellPos(origin.X,origin.Y-1);
                if(PlacementValidator.Building(s,cfg,BuildingKind.Steelworks,origin,0,access)!=Reason.None||parking.Blocks(cfg,BuildingKind.Steelworks,origin)||PlacementValidator.Footprint(cfg,BuildingKind.Steelworks,origin,0).Any(p=>industryAccess.Contains(p)||walkingCorridors.Contains(p)))continue;
                var path=activeIndustry.Count<2?RoadPlan(s,cfg,new CellPos(31,16),access):null;
                if(path!=null&&!Fits(BuildingKind.Steelworks,origin,access))continue;
                var built=AddBuilding(s,cfg,BuildingKind.Steelworks,origin,access);industry.Add(built);
                if(path!=null){activeIndustry.Add(built);parkingSites.Add(built.Id);parking=TownLoadParking.Create(s,cfg,parkingSites);industryAccess.UnionWith(path);}
            }
            if(industry.Count!=75)throw new InvalidOperationException("M2 load: industrial plots "+industry.Count);
            if(activeIndustry.Count!=2)throw new InvalidOperationException("M2 load: no reachable industrial supply sites");
            foreach(var b in activeIndustry)
            {
                var path=RoadPlan(s,cfg,new CellPos(31,16),b.Access);if(path==null)throw new InvalidOperationException("M2 load: industrial road");var previous=new CellPos(31,16);
                foreach(var p in path){if(RoadPathfinder.Edge(s,previous,p)==null)s.Roads.Add(new RoadEdge{Id=s.NextId++,A=previous,B=p});previous=p;}
            }
            int sites=0;
            foreach(var origin in Enumerable.Range(28,60).SelectMany(y=>Enumerable.Range(1,60).Select(x=>new CellPos(x,y))).OrderBy(p=>CellPos.Distance(p,new CellPos(18,40))).ThenBy(p=>p))
            {
                if(sites==8)break;var access=new CellPos(origin.X,origin.Y-1);
                if(PlacementValidator.Building(s,cfg,BuildingKind.Residence,origin,0,access)==Reason.None&&!parking.Blocks(cfg,BuildingKind.Residence,origin)&&!PlacementValidator.Footprint(cfg,BuildingKind.Residence,origin,0).Any(walkingCorridors.Contains)){AddBuilding(s,cfg,BuildingKind.Residence,origin,access,false);sites++;}
            }
            if(sites!=8)throw new InvalidOperationException("M2 load: construction plots");
            // Historical temporary housing is retained for the paid recruitment receipts.
            var camp=s.Buildings.Single(b=>b.Kind==BuildingKind.Camp);long gate=s.Buildings.Single(b=>b.Kind==BuildingKind.Gate).InventoryId;
            foreach(var profession in new[]{Profession.Universal,Profession.Industrial,Profession.Service})
            {
                int count=profession==Profession.Universal?92:profession==Profession.Industrial?150:50;
                var order=new RecruitmentOrder{Id=s.NextId++,AcceptedTick=1,Wage=cfg.Town.MarketWages[(int)profession],Interval=80,Profession=profession};
                Pay(s,order.Id,count*cfg.AgencyFee,7);Pay(s,order.Id,count*cfg.HireShipping,8);
                for(int j=0;j<count;j++)
                {
                    var w=new Worker{Id=s.NextId++,Employed=true,EmployedSinceTick=201,Wage=order.Wage,Mood=70,Profession=profession,HousingId=camp.Id,BedSlot=j%8,Motion=new Motion{Cell=camp.Access}};
                    w.InventoryId=Inventory(s,w.Id,1,w.Motion.Cell).Id;s.Workers.Add(w);order.Seats.Add(new TownSeat{HouseId=camp.Id,Slot=j%8,CandidateTick=201,WorkerId=w.Id,Status=SeatStatus.Placed});
                    s.Town.People.Add(new TownWorker{WorkerId=w.Id,OrderId=order.Id,PlacedTick=201,Residency=Residency.Permanent,Employment=Employment.Employed,Presence=Presence.OnMap,WageNumerator=(s.Tick-200)*w.Wage});
                }
                s.Town.Recruitment.Add(order);
            }
            foreach(var h in houses)s.Town.Houses.Add(new TownHouse{HouseId=h.Id});
            var occupants=houses.ToDictionary(h=>h.Id,h=>0);int servicePerson=0;
            foreach(var w in s.Workers.OrderBy(w=>w.Profession==Profession.Service?0:1).ThenBy(w=>w.Id))
            {
                Building h;
                if(w.Profession==Profession.Service){var provider=services[servicePerson++%services.Count];h=houses.Where(x=>occupants[x.Id]<24).OrderBy(x=>CellPos.Distance(x.Access,provider.Access)*10+occupants[x.Id]*4).ThenBy(x=>x.Id).First();}
                else h=houses.Where(x=>occupants[x.Id]<24).OrderBy(x=>occupants[x.Id]).ThenBy(x=>x.Id).First();
                w.HousingId=h.Id;w.BedSlot=occupants[h.Id]++;w.Motion.Cell=h.Access;w.Task=WorkerTask.Idle;w.TargetId=0;s.Inventories.Single(i=>i.Id==w.InventoryId).Location=h.Access;s.Town.People.Single(p=>p.WorkerId==w.Id).Residency=Residency.Permanent;
            }
            int additional=700;
            foreach(var h in houses)
            {
                var record=s.Town.Houses.Single(x=>x.HouseId==h.Id);
                for(int slot=s.Workers.Count(w=>w.HousingId==h.Id);slot<24&&additional>0;slot++,additional--)record.ResidentSlots.Add(slot);
                foreach(var batch in record.ResidentSlots.Select((slot,index)=>new{slot,index}).GroupBy(x=>x.index/cfg.Town.BusCapacity))
                {
                    var group=new PassengerGroup{Id=s.NextId++,HouseId=h.Id,ReadyTick=201,Stage=PassengerStage.Completed,Slots=batch.Select(x=>x.slot).ToList(),Motion=new Motion{Cell=h.Access}};
                    s.Town.Passengers.Add(group);Pay(s,group.Id,group.Slots.Count*cfg.Town.HouseholdShipping,8);
                }
            }
            if(additional!=0)throw new InvalidOperationException("M2 load: population fixture");
            s.Town.Houses.Add(new TownHouse{HouseId=camp.Id});
            // Service stocks are paid imports, split by the common stock transaction function.
            foreach(var resource in new[]{Resource.Food,Resource.HouseholdGoods})
            {
                var targets=services.Where(b=>TownRules.ServiceIndex(b.Kind)==(int)resource-4).ToArray();
                var lot=Import(s,cfg,resource,targets.Length*120);
                foreach(var b in targets)
                {
                    var r=new Reservation{Id=s.NextId++,OwnerId=b.Id,LotId=lot.Id,DestinationInventoryId=b.InventoryId,Resource=resource,Quantity=120};s.Reservations.Add(r);StockTransactions.CommitTransfer(s,r,()=>s.NextId++);
                }
            }
            Import(s,cfg,Resource.Boards,200);Import(s,cfg,Resource.Steel,100);Import(s,cfg,Resource.Coal,300);
            // Предвыработка нагрузочного checkpoint: оплаченная добытая руда, не импорт и не доказательство игрового старта.
            foreach(var b in industry)
            {
                SeedOre(s,cfg,b.InventoryId,40);var coal=Import(s,cfg,Resource.Coal,20);var r=new Reservation{Id=s.NextId++,OwnerId=b.Id,LotId=coal.Id,DestinationInventoryId=b.InventoryId,Resource=Resource.Coal,Quantity=20};s.Reservations.Add(r);StockTransactions.CommitTransfer(s,r,()=>s.NextId++);
            }
            SeedOre(s,cfg,gate,400);
            foreach(var b in services)
            {
                var path=RoadPlan(s,cfg,new CellPos(31,16),b.Access);if(path==null)throw new InvalidOperationException("M2 load: service road is unreachable: "+b.Kind+" "+b.Access.X+","+b.Access.Y);var previous=new CellPos(31,16);
                foreach(var p in path){if(RoadPathfinder.Edge(s,previous,p)==null)s.Roads.Add(new RoadEdge{Id=s.NextId++,A=previous,B=p});previous=p;}
            }
            if(RoadPathfinder.Edge(s,new CellPos(0,16),new CellPos(1,16))==null)s.Roads.Add(new RoadEdge{Id=s.NextId++,A=new CellPos(0,16),B=new CellPos(1,16)});
            int added=s.Roads.Count-initialRoadCount;s.GraphVersion++;
            if(added>0){Pay(s,0,added*cfg.Definition(BuildingKind.Road).Fee,2);var materials=Import(s,cfg,Resource.Boards,added);s.Lots.Remove(materials);s.Resources[0].ConstructionConsumed+=added;}
            var trucks=s.Freight.Carriers.Where(v=>v.Class==FreightClass.Truck).OrderBy(v=>v.Id).ToArray();var deliveries=new List<FreightRoute>();
            foreach(var b in services.Where(b=>b.Kind!=BuildingKind.Clinic))
            {
                var resource=b.Kind==BuildingKind.Canteen?Resource.Food:Resource.HouseholdGoods;
                var route=new FreightRoute{Id=s.NextId++,Revision=1,Name="Town supply "+b.Id,Enabled=true,Mode=TransportMode.Road,Stops={new FreightStop{BuildingId=camp.Kind==BuildingKind.Gate?camp.Id:s.Buildings.Single(x=>x.Kind==BuildingKind.Gate).Id,Operations={new FreightOperation{Kind=OperationKind.Load,Resource=resource,Wait=FreightWait.Immediate}}},new FreightStop{BuildingId=b.Id,Operations={new FreightOperation{Kind=OperationKind.Unload,Resource=resource,Wait=FreightWait.Immediate}}}}};
                s.Freight.Routes.Add(route);deliveries.Add(route);
            }
            for(int i=0;i<trucks.Length;i++)trucks[i].RequestedRouteId=deliveries[i%deliveries.Count].Id;
            var dumpers=s.Freight.Carriers.Where(c=>c.Class==FreightClass.DumpTruck).OrderBy(c=>c.Id).Take(6).ToArray();
            int dumper=0;
            foreach(var b in activeIndustry)
            {
                var ore=SupplyRoute(s,"Town ore "+b.Id,s.Buildings.Single(x=>x.Kind==BuildingKind.Gate).Id,b.Id,Resource.IronOre);
                for(int n=0;n<2;n++)dumpers[dumper++].RequestedRouteId=ore.Id;
                dumpers[dumper++].RequestedRouteId=SupplyRoute(s,"Town coal "+b.Id,s.Buildings.Single(x=>x.Kind==BuildingKind.Gate).Id,b.Id,Resource.Coal).Id;
            }
            var steel=new FreightRoute{Id=s.NextId++,Revision=1,Name="Town own steel",Enabled=true,Mode=TransportMode.Road};
            foreach(var b in activeIndustry)steel.Stops.Add(new FreightStop{BuildingId=b.Id,Operations={new FreightOperation{Kind=OperationKind.Load,Resource=Resource.Steel,OwnOnly=true,Wait=FreightWait.Immediate}}});
            steel.Stops.Add(new FreightStop{BuildingId=s.Buildings.Single(x=>x.Kind==BuildingKind.Gate).Id,Operations={new FreightOperation{Kind=OperationKind.Unload,Resource=Resource.Steel,OwnOnly=true,Wait=FreightWait.Immediate}}});s.Freight.Routes.Add(steel);trucks.Last().RequestedRouteId=steel.Id;
            var finalParking=TownLoadParking.Create(s,cfg);if(finalParking.Missing.Count!=0)throw new InvalidOperationException("M2 load has no parking: "+string.Join(",",finalParking.Missing));
            return Simulation.Restore(cfg,new LogicalSnapshot{State=s});
        }
        private static FreightRoute SupplyRoute(GameState s,string name,long from,long to,Resource resource)
        {
            var route=new FreightRoute{Id=s.NextId++,Name=name,Revision=1,Enabled=true,Mode=TransportMode.Road,Stops={new FreightStop{BuildingId=from,Operations={new FreightOperation{Kind=OperationKind.Load,Resource=resource,Wait=FreightWait.Immediate}}},new FreightStop{BuildingId=to,Operations={new FreightOperation{Kind=OperationKind.Unload,Resource=resource,Wait=FreightWait.Immediate}}}}};s.Freight.Routes.Add(route);return route;
        }
        private static void SeedOre(GameState s,GameConfig cfg,long inventory,int quantity)
        {
            long source=s.NextId++;long labor=(quantity*cfg.MineWork/2*cfg.Town.MarketWages[(int)Profession.Industrial]+cfg.DayTicks-1)/cfg.DayTicks;Pay(s,source,labor,7);
            s.Lots.Add(new Lot{Id=s.NextId++,InventoryId=inventory,Resource=Resource.IronOre,Origin=Origin.OwnExtracted,Quantity=quantity,SourceEventId=source});s.DepositRemaining-=quantity;s.Resources[2].Produced+=quantity;
        }
        private static List<CellPos> RoadPlan(GameState s,GameConfig cfg,CellPos start,CellPos goal)
        {
            var previous=new int[16384];for(int i=0;i<previous.Length;i++)previous[i]=-1;var queue=new Queue<CellPos>();queue.Enqueue(start);previous[FixedMath.Index(start)]=FixedMath.Index(start);
            while(queue.Count>0)
            {
                var p=queue.Dequeue();if(p.Equals(goal)){var path=new List<CellPos>();int index=FixedMath.Index(goal);while(index!=FixedMath.Index(start)){path.Add(new CellPos(index%128,index/128));index=previous[index];}path.Reverse();return path;}
                foreach(var next in new[]{new CellPos(p.X,p.Y-1),new CellPos(p.X-1,p.Y),new CellPos(p.X+1,p.Y),new CellPos(p.X,p.Y+1)})
                    if(FixedMath.InBounds(next)&&previous[FixedMath.Index(next)]<0&&PlacementValidator.Road(s,cfg,p,next)==Reason.None){previous[FixedMath.Index(next)]=FixedMath.Index(p);queue.Enqueue(next);}
            }
            return null;
        }
        private static Inventory Inventory(GameState s,long owner,int cap,CellPos p)
        {var i=new Inventory{Id=s.NextId++,OwnerId=owner,Capacity=cap,Location=p,ResourceCaps=new long[]{4096,4096,4096,4096,4096,4096}};s.Inventories.Add(i);return i;}
        private static void Pay(GameState s,long source,long cost,int kind)
        {s.Ledger.Add(new LedgerEntry{Id=s.NextId++,SourceId=source,Tick=s.Tick,Kind=kind,Delta=-cost,Before=s.Cash,After=s.Cash-cost});s.Cash-=cost;}
        private static Lot Import(GameState s,GameConfig c,Resource resource,int amount)
        {
            // Счета предсобранной фикстуры объединяются до установки состояния, без изменения старых счетов M1.
            var o=s.Orders.FirstOrDefault(x=>x.CommandSequence==0&&x.Kind==OrderKind.Goods&&x.Goods.Count==1&&x.Goods[0].Resource==resource);
            if(o==null){o=new ExternalOrder{Id=s.NextId++,Kind=OrderKind.Goods,Status=OrderStatus.AtGate,Quantity=amount,DueTick=s.Tick,Goods={new GoodsLine{Resource=resource,Quantity=amount}}};s.Orders.Add(o);Pay(s,o.Id,amount*c.ImportPrices[(int)resource],7);Pay(s,o.Id,c.GoodsShippingBase+amount*c.GoodsShippingUnit,8);}
            else{o.Quantity+=amount;o.Goods[0].Quantity+=amount;ExtendInvoice(s,s.Ledger.Single(e=>e.SourceId==o.Id&&e.Kind==7),amount*c.ImportPrices[(int)resource]);ExtendInvoice(s,s.Ledger.Single(e=>e.SourceId==o.Id&&e.Kind==8),amount*c.GoodsShippingUnit);}
            s.Resources[(int)resource].Imports+=amount;
            var l=new Lot{Id=s.NextId++,InventoryId=s.Buildings.Single(b=>b.Kind==BuildingKind.Gate).InventoryId,Resource=resource,Quantity=amount,Origin=Origin.MarketImported,SourceEventId=o.Id};s.Lots.Add(l);return l;
        }
        private static void ExtendInvoice(GameState s,LedgerEntry entry,long amount)
        {entry.Delta-=amount;entry.After-=amount;foreach(var later in s.Ledger.Where(e=>e.Id>entry.Id)){later.Before-=amount;later.After-=amount;}s.Cash-=amount;}
        private static Building AddBuilding(GameState s,GameConfig cfg,BuildingKind kind,CellPos origin,CellPos access,bool ready=true)
        {
            var d=cfg.Definition(kind);var b=new Building{Id=s.NextId++,Kind=kind,Origin=origin,Access=access,Stage=ready?Stage.Ready:Stage.Site,Work=ready?d.Work:0,ReadyTick=ready?s.Tick:0};b.InventoryId=Inventory(s,b.Id,TownRules.ServiceIndex(kind)>=0?cfg.Town.ServiceInventoryCapacity:128,access).Id;
            if(TownRules.ServiceIndex(kind)>=0){var inv=s.Inventories.Last();inv.ResourceCaps=new long[6];if(kind!=BuildingKind.Clinic)inv.ResourceCaps[kind==BuildingKind.Canteen?4:5]=120;}
            if(kind==BuildingKind.Mine){var inv=s.Inventories.Last();inv.Capacity=40;inv.ResourceCaps=new long[]{0,0,40,0,0,0};}
            if(kind==BuildingKind.Steelworks){var inv=s.Inventories.Last();inv.Capacity=100;inv.ResourceCaps=new long[]{0,20,40,40,0,0};}
            s.Buildings.Add(b);Pay(s,b.Id,d.Fee,2);
            if(!ready)return b;
            foreach(var pair in new[]{Tuple.Create(Resource.Boards,d.Boards),Tuple.Create(Resource.Steel,d.Steel)})
            {var lot=Import(s,cfg,pair.Item1,(int)pair.Item2);s.Lots.Remove(lot);s.Resources[(int)pair.Item1].ConstructionConsumed+=pair.Item2;}
            return b;
        }
    }
    public sealed class TownLoadDriver
    {
        public Simulation Simulation {get;set;}
        public TownLoadDriver(uint seed=20261101){Simulation=TownLoadScenario.Create(seed);}
        public TickResult Step()
        {
            if(Simulation.CurrentTick==6000||Simulation.CurrentTick==12000||Simulation.CurrentTick==18000)
            {
                var plan=Simulation.Capture().State;ulong sequence=plan.Receipts.Max(r=>r.Sequence)+1;int count=0;var cfg=Simulation.Config;var parking=TownLoadParking.Create(plan,cfg);
                foreach(var house in plan.Buildings.Where(b=>b.Kind==BuildingKind.Residence&&b.Stage==Stage.Ready))
                foreach(var kind in new[]{BuildingKind.Canteen,BuildingKind.Shop,BuildingKind.Clinic})
                foreach(var service in plan.Buildings.Where(b=>b.Kind==kind&&b.Stage==Stage.Ready).OrderBy(b=>CellPos.Distance(b.Access,house.Access)))
                {var path=WalkerPathfinder.Find(plan,cfg,house.Access,service.Access);if(path==null||path.Count*4000>cfg.Town.ServiceDistance)continue;parking.Cells.Add(house.Access);parking.Cells.UnionWith(path);break;}
                foreach(var origin in Enumerable.Range(28,60).SelectMany(y=>Enumerable.Range(1,80).Select(x=>new CellPos(x,y))).OrderBy(p=>CellPos.Distance(p,new CellPos(18,40))).ThenBy(p=>p))
                {
                    if(count==8)break;var access=new CellPos(origin.X,origin.Y-1);if(PlacementValidator.Building(plan,cfg,BuildingKind.Residence,origin,0,access)!=Reason.None||parking.Blocks(cfg,BuildingKind.Residence,origin))continue;
                    Simulation.Enqueue(new GameCommand{Kind=CommandKind.PlaceBuilding,Building=BuildingKind.Residence,Origin=origin,Access=access,TargetTick=plan.Tick+1,Sequence=sequence++});
                    plan.Buildings.Add(new Building{Id=plan.NextId++,Kind=BuildingKind.Residence,Origin=origin,Access=access,Stage=Stage.Site});count++;
                }
                if(count!=8)throw new InvalidOperationException("M2 load: construction wave has insufficient plots");
                Simulation.Enqueue(new GameCommand{Kind=CommandKind.OrderGoods,TargetTick=plan.Tick+1,Sequence=sequence,Goods={new GoodsLine{Resource=Resource.Boards,Quantity=96},new GoodsLine{Resource=Resource.Steel,Quantity=64}}});
            }
            if(Simulation.CurrentTick>=4200&&(Simulation.CurrentTick-4200)%4800==0)
            {
                var s=Simulation.Capture().State;long gate=s.Buildings.Single(b=>b.Kind==BuildingKind.Gate).InventoryId;
                var lines=new[]{Resource.Food,Resource.HouseholdGoods}.Select(r=>new GoodsLine{Resource=r,Quantity=Math.Max(0,1000-s.Lots.Where(l=>l.InventoryId==gate&&l.Resource==r).Sum(l=>l.Quantity))}).Where(l=>l.Quantity>0).ToList();
                if(lines.Count>0)Simulation.Enqueue(new GameCommand{Kind=CommandKind.OrderGoods,TargetTick=s.Tick+1,Sequence=s.Receipts.Max(r=>r.Sequence)+1,Goods=lines});
            }
            var result=Simulation.Step();if(result.Commands.Any(r=>r.Status!=ReceiptStatus.Accepted))throw new InvalidOperationException("M2 load supply rejected");return result;
        }
    }
}
