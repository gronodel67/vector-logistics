using System;
using System.Collections.Generic;
using System.Linq;
using VectorLogistics.Core;

namespace VectorLogistics.Infrastructure
{
    /// <summary>Сквозное поселение: только оплаченные штатные команды, без подмены состояния.</summary>
    public sealed class TownDemo
    {
        public Simulation Simulation {get;set;}
        public readonly ReplayDto Recording;
        private ulong sequence;
        private bool planned,recruited,routed,supplyRoute;
        private readonly HashSet<long> settlementRequested=new HashSet<long>();
        private long nextHouseholdTick;
        public TownDemo(uint seed=20261101,string preset="m2-town-v1")
        {
            var c=PresetCatalog.Get(preset);Simulation=new Simulation(c,seed);Recording=new ReplayDto{Seed=seed,PresetId=preset,ConfigHash=CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(c)),Scenario="m2-town"};
        }
        private void Queue(GameCommand c)
        {
            c.Sequence=++sequence;c.TargetTick=Simulation.CurrentTick+1;var r=Simulation.Enqueue(c);if(r.Status!=ReceiptStatus.Queued)throw new InvalidOperationException("M2 enqueue: "+r.Reason);Recording.Commands.Add(CanonicalStateWriter.Clone(c));
        }
        private static FreightOperation Op(OperationKind k,Resource r,int q=10,bool own=false)=>new FreightOperation{Kind=k,Resource=r,Quantity=q,OwnOnly=own,Wait=FreightWait.Immediate,Timeout=50};
        private static FreightStop Stop(long id,params FreightOperation[] ops)=>new FreightStop{BuildingId=id,Operations=ops.ToList()};
        private void Route(string name,params FreightStop[] stops)=>Queue(new GameCommand{Kind=CommandKind.Freight,Freight=new FreightCommand{Kind=FreightCommandKind.Route,Route=new FreightRoute{Name=name,Enabled=true,Mode=TransportMode.Road,Stops=stops.ToList()}}});
        public TickResult Step()
        {
            long tick=Simulation.CurrentTick;
            if(tick==130&&!planned)
            {
                planned=true;
                Queue(new GameCommand{Kind=CommandKind.Town,Town=new TownCommand{Kind=TownCommandKind.SetEmploymentWage,Profession=Profession.Universal,Wage=300}});
                Queue(new GameCommand{Kind=CommandKind.OrderGoods,Goods={new GoodsLine{Resource=Resource.Boards,Quantity=120},new GoodsLine{Resource=Resource.Steel,Quantity=70},new GoodsLine{Resource=Resource.Coal,Quantity=160},new GoodsLine{Resource=Resource.Food,Quantity=120},new GoodsLine{Resource=Resource.HouseholdGoods,Quantity=120}}});
                foreach(var p in new[]{Tuple.Create(BuildingKind.Warehouse,10,17),Tuple.Create(BuildingKind.Bunkhouse,10,21),Tuple.Create(BuildingKind.Bunkhouse,3,21),Tuple.Create(BuildingKind.Residence,7,21),Tuple.Create(BuildingKind.Canteen,14,21),Tuple.Create(BuildingKind.Shop,18,21),Tuple.Create(BuildingKind.Clinic,21,21),Tuple.Create(BuildingKind.Mine,24,17),Tuple.Create(BuildingKind.Steelworks,18,17)})
                    Queue(new GameCommand{Kind=CommandKind.PlaceBuilding,Building=p.Item1,Origin=new CellPos(p.Item2,p.Item3),Access=new CellPos(p.Item2,p.Item3-1)});
                Queue(new GameCommand{Kind=CommandKind.PlaceRoadPolyline,Cells=Enumerable.Range(0,25).Select(x=>new CellPos(x,16)).ToList()});
                Queue(new GameCommand{Kind=CommandKind.PlaceRoadPolyline,Cells=Enumerable.Range(16,5).Select(y=>new CellPos(12,y)).ToList()});
                Queue(new GameCommand{Kind=CommandKind.PlaceRoadPolyline,Cells=Enumerable.Range(3,22).Select(x=>new CellPos(x,20)).ToList()});
                for(int i=0;i<2;i++)Queue(new GameCommand{Kind=CommandKind.Freight,Freight=new FreightCommand{Kind=FreightCommandKind.Order,Class=FreightClass.Truck}});
            }
            if(tick>130&&tick%20==0)
            {
                var s=Simulation.Capture().State;
                long B(BuildingKind k)=>s.Buildings.Single(b=>b.Kind==k).Id;
                if(!supplyRoute&&RoadPathfinder.Find(s,new CellPos(0,16),new CellPos(8,16))!=null)
                {supplyRoute=true;Route("M2 supplies",Stop(B(BuildingKind.Gate),Op(OperationKind.Load,Resource.Boards,5),Op(OperationKind.Load,Resource.Steel,5)),Stop(B(BuildingKind.Camp),Op(OperationKind.Unload,Resource.Boards),Op(OperationKind.Unload,Resource.Steel)));}
                if(!routed&&s.Freight.Routes.Count>0)
                {
                    var route=s.Freight.Routes.First(r=>r.Name=="M2 supplies");var carrier=s.Freight.Carriers.FirstOrDefault(v=>v.Arrived&&v.RouteId==0&&v.RequestedRouteId==0);
                    if(carrier!=null)Queue(new GameCommand{Kind=CommandKind.Freight,EntityId=carrier.Id,Freight=new FreightCommand{Kind=FreightCommandKind.Assign,RouteId=route.Id}});
                }
                if(!recruited&&s.Buildings.Any(b=>b.Kind==BuildingKind.Bunkhouse&&b.Stage==Stage.Ready))
                {
                    recruited=true;
                    Queue(new GameCommand{Kind=CommandKind.Town,Quantity=3,Town=new TownCommand{Kind=TownCommandKind.RecruitWorkers,Profession=Profession.Universal,Wage=300}});
                    Queue(new GameCommand{Kind=CommandKind.Town,Quantity=4,Town=new TownCommand{Kind=TownCommandKind.RecruitWorkers,Profession=Profession.Industrial,Wage=450}});
                    Queue(new GameCommand{Kind=CommandKind.Town,Quantity=5,Town=new TownCommand{Kind=TownCommandKind.RecruitWorkers,Profession=Profession.Service,Wage=375}});
                }
                if(!routed&&s.Buildings.Where(b=>b.Kind!=BuildingKind.Gate&&b.Kind!=BuildingKind.Camp).All(b=>b.Stage==Stage.Ready)&&s.Roads.Count>=45)
                {
                    routed=true;
                    Route("M2 food",Stop(B(BuildingKind.Gate),Op(OperationKind.Load,Resource.Food)),Stop(B(BuildingKind.Canteen),Op(OperationKind.Unload,Resource.Food)));
                    Route("M2 household",Stop(B(BuildingKind.Gate),Op(OperationKind.Load,Resource.HouseholdGoods)),Stop(B(BuildingKind.Shop),Op(OperationKind.Unload,Resource.HouseholdGoods)));
                    Route("M2 steel",Stop(B(BuildingKind.Gate),Op(OperationKind.Load,Resource.Coal,4)),Stop(B(BuildingKind.Steelworks),Op(OperationKind.Unload,Resource.Coal,4)),Stop(B(BuildingKind.Mine),Op(OperationKind.Load,Resource.IronOre,8)),Stop(B(BuildingKind.Steelworks),Op(OperationKind.Unload,Resource.IronOre,8),Op(OperationKind.Load,Resource.Steel,5,true)),Stop(B(BuildingKind.Gate),Op(OperationKind.Unload,Resource.Steel,10,true)));
                }
                if(routed&&s.Freight.Routes.Count==4)
                {
                    var carriers=s.Freight.Carriers.Where(v=>v.Arrived).OrderBy(v=>v.Id).ToArray();var routes=s.Freight.Routes.Where(r=>r.Name!="M2 supplies").OrderBy(r=>r.Id).ToArray();
                    for(int i=0;i<Math.Min(3,carriers.Length);i++)if(carriers[i].RequestedRouteId!=routes[i].Id&&carriers[i].RouteId!=routes[i].Id)Queue(new GameCommand{Kind=CommandKind.Freight,EntityId=carriers[i].Id,Freight=new FreightCommand{Kind=FreightCommandKind.Assign,RouteId=routes[i].Id}});
                }
                var residence=s.Buildings.FirstOrDefault(b=>b.Kind==BuildingKind.Residence&&b.Stage==Stage.Ready);
                if(residence!=null)
                {
                    foreach(var p in s.Town.People.Where(p=>p.Employment==Employment.Employed&&p.Residency==Residency.Temporary&&p.SettlementHouse==0&&p.SettlementDays>=3).OrderBy(p=>p.WorkerId))
                        if(settlementRequested.Add(p.WorkerId))Queue(new GameCommand{Kind=CommandKind.Town,EntityId=p.WorkerId,HousingIds={residence.Id},Town=new TownCommand{Kind=TownCommandKind.RequestSettlement}});
                    long total=TownPopulation.Permanent(s)+s.Town.People.Count(p=>p.SettlementHouse!=0)+s.Town.Passengers.Where(g=>!g.Outgoing&&TownRules.Active(g)).Sum(g=>(long)g.Slots.Count);
                    if(total<24&&tick>=nextHouseholdTick&&s.Town.People.All(p=>p.Residency==Residency.Permanent))
                    {
                        int count=(int)Math.Min(4,24-total);
                        Queue(new GameCommand{Kind=CommandKind.Town,EntityId=residence.Id,Quantity=count,Town=new TownCommand{Kind=TownCommandKind.OrderHouseholdArrival}});nextHouseholdTick=tick+300;
                    }
                }
            }
            var result=Simulation.Step();
            foreach(var r in result.Commands)if(r.Status!=ReceiptStatus.Accepted)throw new InvalidOperationException("M2 demo command "+r.Sequence+" tick "+result.Tick+": "+r.Reason);
            if(result.DailyHash!=null)Recording.Hashes.Add(new HashSample{Tick=result.Tick,Hash=CanonicalStateWriter.Hex(result.DailyHash)});Recording.FinalTick=result.Tick;return result;
        }
    }
}
