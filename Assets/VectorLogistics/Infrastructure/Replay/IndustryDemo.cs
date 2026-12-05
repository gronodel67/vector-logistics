using System;
using System.Collections.Generic;
using System.Linq;
using VectorLogistics.Core;

namespace VectorLogistics.Infrastructure
{
    public sealed class IndustryDemo
    {
        private readonly GameConfig config;
        private readonly IndustryPlan plan;
        private readonly Resource product, intermediate;
        private readonly BuildingKind intermediateKind, finalKind;
        private readonly Resource[] raw;
        private readonly HashSet<Resource> extracts=new HashSet<Resource>();
        private readonly HashSet<string> routes=new HashSet<string>();
        private ulong sequence;
        private bool recruited, surveyed, railOrdered;
        private readonly bool mixed;
        private readonly bool staggerConstruction;
        private readonly bool exerciseStrike;
        private readonly Dictionary<long, long> strikeCrew = new Dictionary<long, long>();
        private readonly List<long> interruptedServices = new List<long>();
        private bool strikeRemediationOrdered;
        private int sitesQueued, roadsQueued, networkQueued;
        public Simulation Simulation {get;set;}
        public readonly ReplayDto Recording;

        public IndustryDemo(IndustryDifficulty difficulty, uint seed,bool mixed=false,GameConfig eventConfig=null,bool exerciseStrike=false,
            bool staggerConstruction=false)
        {
            var assignment=IndustryRules.NewGame(difficulty,seed);
            config=eventConfig??assignment.Config;
            product=assignment.Product;
            var final=config.Industry.Recipes.Single(r=>r.Output==product);
            intermediate=final.Inputs[0].Resource;
            var first=config.Industry.Recipes.Single(r=>r.Output==intermediate);
            raw=first.Inputs.Select(i=>i.Resource).ToArray();
            intermediateKind=first.Building.Kind;
            finalKind=final.Building.Kind;
            this.mixed=mixed;
            this.staggerConstruction=staggerConstruction;
            this.exerciseStrike=exerciseStrike&&config.Events!=null;
            plan=IndustryPlan.Starter(config,product);
            if(mixed)plan.AddRailLeg();
            Simulation=new Simulation(config,seed);
            Recording=new ReplayDto { SchemaVersion=config.Events==null?2:3,Seed=seed,PresetId=config.PresetId,Scenario=config.Events==null?(mixed?"m3-industry-mixed-v1":"m3-industry-v1"):(mixed?"m4-industry-mixed-v1":"m4-industry-v1"),
                ConfigHash=CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(config)),
                Industry=new IndustryReplayContract {RulesVersion=config.RulesVersion,Difficulty=difficulty,Product=product,Quantity=assignment.Quantity} };
        }

        private void Queue(GameCommand command)
        {
            command.Sequence=++sequence;
            command.TargetTick=Simulation.CurrentTick+1;
            var receipt=Simulation.Enqueue(command);
            if(receipt.Status!=ReceiptStatus.Queued)throw new InvalidOperationException("M3 enqueue: "+receipt.Reason);
            Recording.Commands.Add(CanonicalStateWriter.Clone(command));
        }

        private void Goods(GameState state, params GoodsLine[] lines)
        {
            var quote=IndustryMarket.QuoteOrder(config,state,lines);
            Queue(new GameCommand {Kind=CommandKind.OrderGoods,Goods=lines.ToList(),
                Industry=new IndustryCommand{Action=IndustryAction.OrderGoods,MaximumCost=quote.Total}});
        }

        private static GoodsLine Line(Resource resource,long quantity)=>new GoodsLine{Resource=resource,Quantity=quantity};
        private static FreightOperation Operation(OperationKind kind,Resource resource,bool own)=>new FreightOperation {
            Kind=kind,Resource=resource,Quantity=10,OwnOnly=own,Wait=FreightWait.Immediate,Timeout=50
        };
        private static FreightStop Stop(Building b,params FreightOperation[] operations) =>
            new FreightStop{BuildingId=b.Id,Operations=operations.ToList()};

        private void Route(string name,params FreightStop[] stops)=>Route(name,TransportMode.Road,stops);
        private void Route(string name,TransportMode mode,params FreightStop[] stops)
        {
            if(routes.Contains(name))return;
            var route=new FreightRoute{Name=name,Enabled=true,Mode=mode,Stops=stops.ToList()};
            if(Simulation.CheckFreightRoute(route)!=Reason.None)return;
            routes.Add(name);
            Queue(new GameCommand{Kind=CommandKind.Freight,Freight=new FreightCommand{Kind=FreightCommandKind.Route,Route=route}});
        }

        private void PlanAt(GameState state)
        {
            long tick=state.Tick;
            if(exerciseStrike)ExerciseStrike(state);
            if(EventRules.Active(state.Events?.Accident) && state.Events.Accident.Repair==null &&
                state.Cash>=config.Events.RepairFee)
            {
                var accident=state.Events.Accident;
                Queue(new GameCommand { Kind=CommandKind.Repair, Repair=new RepairCommand
                { EventId=accident.Id,BuildingId=accident.TargetId,MaximumFee=config.Events.RepairFee } });
                Goods(state,Line(Resource.Boards,config.Events.RepairBoards),Line(Resource.Steel,config.Events.RepairSteel));
            }
            if(tick==130)
            {
                Queue(new GameCommand{Kind=CommandKind.Town,Town=new TownCommand{Kind=TownCommandKind.SetEmploymentWage,Profession=Profession.Universal,Wage=300}});
                Goods(state,Line(Resource.Boards,mixed?325:235),Line(Resource.Steel,mixed?116:80),Line(Resource.Food,105),Line(Resource.HouseholdGoods,105));
                for(int i=0;i<raw.Length+5+(mixed?1:0);i++)
                    Queue(new GameCommand{Kind=CommandKind.Freight,Freight=new FreightCommand{Kind=FreightCommandKind.Order,Class=FreightClass.Truck}});
            }

            if(!surveyed || raw.Any(r=>state.Industry.Deposits.All(d=>!d.Revealed||d.Resource!=r)))
            {
                var sector=state.Industry.Sectors.FirstOrDefault(s=>s.Pads.Length>0&&Simulation.SurveyStatus(state,config,s.Id)==Reason.None);
                if(sector!=null)
                {
                    surveyed=true;
                    Queue(new GameCommand {Kind=CommandKind.Industry,Industry=new IndustryCommand{Action=IndustryAction.Survey,SectorId=sector.Id}});
                }
            }
            foreach(var deposit in state.Industry.Deposits.Where(d=>d.Revealed && raw.Contains(d.Resource)))
                if(extracts.Add(deposit.Resource))plan.AddDeposit(config,deposit);
            if(staggerConstruction)
            {
                // Commission town services before the factories and reserve the rail corridor later.
                if(roadsQueued<plan.Roads.Count)Queue(plan.Roads[roadsQueued++]);
                if(tick>=300&&sitesQueued<plan.Sites.Count)Queue(plan.Sites[sitesQueued++]);
                if(tick>=1440&&networkQueued<plan.Network.Count)Queue(plan.Network[networkQueued++]);
            }
            else
            {
                while(sitesQueued<plan.Sites.Count)Queue(plan.Sites[sitesQueued++]);
                while(networkQueued<plan.Network.Count)Queue(plan.Network[networkQueued++]);
                while(roadsQueued<plan.Roads.Count)Queue(plan.Roads[roadsQueued++]);
            }

            var ready=state.Buildings.Where(b=>b.Stage==Stage.Ready).ToArray();
            Building One(BuildingKind kind)=>ready.FirstOrDefault(b=>b.Kind==kind);
            var gate=One(BuildingKind.Gate);
            var camp=One(BuildingKind.Camp);
            var first=One(intermediateKind);
            var finals=ready.Where(b=>b.Kind==finalKind).OrderBy(b=>b.Id).ToArray();
            Route("starter",Stop(gate,Operation(OperationKind.Load,Resource.Boards,false)),
                Stop(camp,Operation(OperationKind.Unload,Resource.Boards,false)));
            if(!recruited&&ready.Count(b=>b.Kind==BuildingKind.Bunkhouse)==2)
            {
                recruited=true;
                Hire(Profession.Universal,4,300);
                Hire(Profession.Service,5,375);
                Hire(Profession.Industrial,(raw.Length+3)*2,450);
            }

            foreach(var service in new[]{(BuildingKind.Canteen,Resource.Food),(BuildingKind.Shop,Resource.HouseholdGoods)})
            {
                var site=One(service.Item1);
                if(site==null)continue;
                Route(service.Item1.ToString(),Stop(gate,Operation(OperationKind.Load,service.Item2,false)),
                    Stop(site,Operation(OperationKind.Unload,service.Item2,false)));
            }
            if(first!=null)
            {
                foreach(var resource in raw)
                {
                    var source=One(config.Industry.Recipes.Single(r=>r.Output==resource).Building.Kind);
                    if(source==null)continue;
                    Route(resource.ToString(),Stop(source,Operation(OperationKind.Load,resource,true)),
                        Stop(first,Operation(OperationKind.Unload,resource,true)));
                }
                var sourceOfIntermediate=first;
                if(mixed)
                {
                    var from=ready.FirstOrDefault(b=>b.Kind==BuildingKind.FreightStation&&b.Origin.Equals(IndustryPlan.RailLoader));
                    var to=ready.FirstOrDefault(b=>b.Kind==BuildingKind.FreightStation&&b.Origin.Equals(IndustryPlan.RailReceiver));
                    if(from!=null&&to!=null)
                    {
                        Route("rail feeder",Stop(first,Operation(OperationKind.Load,intermediate,true)),
                            Stop(from,Operation(OperationKind.Unload,intermediate,true)));
                        Route("rail transfer",TransportMode.Rail,Stop(from,Operation(OperationKind.Load,intermediate,true)),
                            Stop(to,Operation(OperationKind.Unload,intermediate,true)));
                        if(!railOrdered&&state.Freight.Routes.Any(r=>r.Name=="rail transfer"))
                        {
                            railOrdered=true;
                            Queue(new GameCommand{Kind=CommandKind.Freight,EntityId=from.Id,
                                Freight=new FreightCommand{Kind=FreightCommandKind.Order,Class=FreightClass.Train}});
                        }
                    }
                    sourceOfIntermediate=to;
                }
                foreach(var site in finals.Where(_=>sourceOfIntermediate!=null))
                    Route("final-"+site.Id,Stop(sourceOfIntermediate,Operation(OperationKind.Load,intermediate,true)),
                        Stop(site,Operation(OperationKind.Unload,intermediate,true),Operation(OperationKind.Load,product,true)),
                        Stop(gate,Operation(OperationKind.Unload,product,true)));
            }

            var available=state.Freight.Carriers.Where(v=>v.Arrived&&v.RouteId==0&&v.RequestedRouteId==0).OrderBy(v=>v.Id).ToList();
            foreach(var route in state.Freight.Routes.OrderBy(r=>r.Id))
            {
                if(available.Count==0)break;
                if(state.Freight.Carriers.Any(v=>v.RouteId==route.Id||v.RequestedRouteId==route.Id))continue;
                int carrier=available.FindIndex(v=>FreightRules.Mode(v.Class)==route.Mode);
                if(carrier<0)continue;
                long id=available[carrier].Id;
                available.RemoveAt(carrier);
                Queue(new GameCommand{Kind=CommandKind.Freight,EntityId=id,
                    Freight=new FreightCommand{Kind=FreightCommandKind.Assign,RouteId=route.Id}});
            }

            if(tick%600==0 && tick>600)
                foreach(var resource in new[]{Resource.Food,Resource.HouseholdGoods})
                    if(state.Lots.Where(l=>l.InventoryId==gate.InventoryId&&l.Resource==resource).Sum(l=>l.Quantity)<40 && state.Cash>150000)
                        Goods(state,Line(resource,90));

            var houses=ready.Where(b=>b.Kind==BuildingKind.Residence).OrderBy(b=>b.Id).ToArray();
            if(houses.Length==0)return;
            int WorkersIn(Building house)=>state.Workers.Count(w=>w.HousingId==house.Id);
            long Slots(Building house)=>config.Definition(BuildingKind.Residence).Beds-
                WorkersIn(house)-(state.Town.Houses.FirstOrDefault(h=>h.HouseId==house.Id)?.ResidentSlots.Count??0)-
                TownPopulation.Reserved(state,house.Id);
            var house=houses.Where(h=>Slots(h)>0)
                .OrderBy(h=>WorkersIn(h)+state.Town.People.Count(p=>p.SettlementHouse==h.Id)).ThenBy(h=>h.Id).FirstOrDefault();
            if(house==null)return;
            var worker=state.Town.People.FirstOrDefault(p=>p.Employment==Employment.Employed&&p.Residency==Residency.Temporary&&
                p.SettlementHouse==0&&p.SettlementDays>=config.Town.SettlementDays);
            if(worker!=null)
                Queue(new GameCommand{Kind=CommandKind.Town,EntityId=worker.WorkerId,HousingIds={house.Id},
                    Town=new TownCommand{Kind=TownCommandKind.RequestSettlement}});
            else if(tick%300==0&&state.Delivered>0&&TownPopulation.Permanent(state)+TownPopulation.Incoming(state)<config.Town.TargetResidents&&
                state.Town.People.All(p=>p.Residency==Residency.Permanent||p.SettlementHouse!=0))
            {
                var hosts=state.Town.People.Where(p=>p.Residency==Residency.Permanent).Select(p=>p.WorkerId).ToHashSet();
                var family=houses.FirstOrDefault(h=>Slots(h)>0&&state.Workers.Any(w=>w.HousingId==h.Id&&hosts.Contains(w.Id)));
                if(family!=null)Queue(new GameCommand{Kind=CommandKind.Town,EntityId=family.Id,Quantity=Math.Min(4,Slots(family)),
                    Town=new TownCommand{Kind=TownCommandKind.OrderHouseholdArrival}});
            }

            void Hire(Profession profession,int quantity,long wage)=>Queue(new GameCommand{
                Kind=CommandKind.Town,Quantity=quantity,Town=new TownCommand{Kind=TownCommandKind.RecruitWorkers,Profession=profession,Wage=wage}
            });
        }

        private void ExerciseStrike(GameState state)
        {
            if(strikeRemediationOrdered)return;
            if(strikeCrew.Count==0)
            {
                if(state.Delivered==0)return;
                var identified=state.Town.People.Where(p=>p.WorkplaceId!=0)
                    .GroupBy(p=>p.WorkplaceId).Where(g=>g.Count()==2).OrderBy(g=>g.Key)
                    .FirstOrDefault(g=>state.Buildings.Any(b=>b.Id==g.Key&&IndustryRules.IsProduction(b.Kind)));
                if(identified==null)return;
                foreach(var worker in state.Workers.Where(w=>identified.Any(p=>p.WorkerId==w.Id)))
                    strikeCrew.Add(worker.Id,worker.Wage);
                SetWages(1);
                foreach(var site in state.Buildings.Where(b=>b.Stage==Stage.Ready&&TownRules.ServiceIndex(b.Kind)>=0 &&
                    !state.Town.Workplaces.Any(p=>p.BuildingId==b.Id&&!p.Enabled)).OrderBy(b=>b.Id))
                {
                    interruptedServices.Add(site.Id);
                    SetService(site.Id,false);
                }
            }
            else if(state.Events.Strikes.Any(e=>EventRules.Active(e)&&e.Participants.All(strikeCrew.ContainsKey)))
            {
                strikeRemediationOrdered=true;
                SetWages(Math.Max(strikeCrew.Values.Max(),config.Town.MarketWages[(int)Profession.Industrial]*5/4));
                foreach(long id in interruptedServices)SetService(id,true);
            }

            void SetWages(long wage) => Queue(new GameCommand {Kind=CommandKind.Town,
                HousingIds=strikeCrew.Keys.OrderBy(id=>id).ToList(),Town=new TownCommand
                {Kind=TownCommandKind.SetEmploymentWage,Profession=Profession.Industrial,Wage=wage}});
            void SetService(long id,bool enabled) => Queue(new GameCommand {Kind=CommandKind.Town,EntityId=id,Enabled=enabled,
                Town=new TownCommand {Kind=TownCommandKind.SetServiceEnabled}});
        }

        public TickResult Step()
        {
            long tick=Simulation.CurrentTick;
            if(tick==130 || tick>130 && tick%30==0) PlanAt(Simulation.Capture().State);
            var result=Simulation.Step();
            foreach(var receipt in result.Commands)
                if(receipt.Status!=ReceiptStatus.Accepted)
                    throw new InvalidOperationException($"M3 command {receipt.Sequence} tick {result.Tick}: {receipt.Reason}");
            if(result.DailyHash!=null)Recording.Hashes.Add(new HashSample{Tick=result.Tick,Hash=CanonicalStateWriter.Hex(result.DailyHash)});
            Recording.FinalTick=result.Tick;
            return result;
        }
    }
}
