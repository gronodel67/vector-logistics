using System;
using System.Collections.Generic;
using System.Linq;
using VectorLogistics.Core;

namespace VectorLogistics.Infrastructure
{
    // A repeatable social transition inside the full 300/1000 load. Every
    // intervention uses ordinary commands; the fixture itself stays unchanged.
    public sealed class TownSoakDriver
    {
        public const string Version="m2-soak-v2";
        private readonly TownLoadDriver load=new TownLoadDriver();
        private readonly List<long> leaving=new List<long>();
        private readonly HashSet<long> settling=new HashSet<long>();
        private bool prepared,interrupted,restored,recruited;
        public Simulation Simulation=>load.Simulation;
        public int Departed,Arrived,Settled;
        public bool Complete=>restored&&recruited&&Departed==3&&Arrived==3&&Settled==3;
        private void Queue(GameCommand command,GameState state,ref ulong sequence)
        {command.TargetTick=state.Tick+1;command.Sequence=sequence++;Simulation.Enqueue(command);}
        public TickResult Step()
        {
            // Read only at intervention points and while replacements arrive.
            // Normal load frames retain the original driver's cost and cadence.
            if(!prepared){
                var initial=Simulation.Capture().State;ulong seq=initial.Receipts.Max(r=>r.Sequence)+1;
                foreach(var profession in new[]{Profession.Universal,Profession.Industrial,Profession.Service})Queue(new GameCommand{Kind=CommandKind.Town,Town=new TownCommand{Kind=TownCommandKind.SetEmploymentWage,Profession=profession,Wage=2*Simulation.Config.Town.MarketWages[(int)profession]}},initial,ref seq);prepared=true;
            }
            if(Simulation.CurrentTick>=24000&&Simulation.CurrentTick%60==0&&(!restored||!Complete))
            {
                var state=Simulation.Capture().State;var cfg=Simulation.Config;ulong sequence=state.Receipts.Max(r=>r.Sequence)+1;
                if(!interrupted)
                {
                    leaving.AddRange(state.Workers.Where(w=>w.Profession==Profession.Universal&&state.Workers.Count(other=>other.HousingId==w.HousingId)>1).OrderBy(w=>w.Mood).ThenBy(w=>w.Id).GroupBy(w=>w.HousingId).Take(3).Select(g=>g.First().Id));
                    if(leaving.Count!=3)throw new InvalidOperationException("M2 soak: missing cohort");
                    Queue(new GameCommand{Kind=CommandKind.Town,HousingIds=leaving.ToList(),Town=new TownCommand{Kind=TownCommandKind.SetEmploymentWage,Profession=Profession.Universal,Wage=1}},state,ref sequence);interrupted=true;
                    foreach(var service in state.Buildings.Where(b=>b.Stage==Stage.Ready&&TownRules.ServiceIndex(b.Kind)>=0))Queue(new GameCommand{Kind=CommandKind.Town,EntityId=service.Id,Enabled=false,Town=new TownCommand{Kind=TownCommandKind.SetServiceEnabled}},state,ref sequence);
                }
                if(!restored&&state.Tick>=30600){foreach(var service in state.Buildings.Where(b=>b.Stage==Stage.Ready&&TownRules.ServiceIndex(b.Kind)>=0))Queue(new GameCommand{Kind=CommandKind.Town,EntityId=service.Id,Enabled=true,Town=new TownCommand{Kind=TownCommandKind.SetServiceEnabled}},state,ref sequence);restored=true;}
                Departed=leaving.Count(id=>state.Town.Departed.Any(p=>p.WorkerId==id));
                if(restored&&!recruited&&Departed==3)
                {Queue(new GameCommand{Kind=CommandKind.Town,Quantity=3,Town=new TownCommand{Kind=TownCommandKind.RecruitWorkers,Profession=Profession.Universal,Wage=300}},state,ref sequence);recruited=true;}
                var orders=new HashSet<long>(state.Town.Recruitment.Where(o=>o.AcceptedTick>24000).Select(o=>o.Id));
                var replacements=state.Town.People.Where(p=>orders.Contains(p.OrderId)).ToArray();Arrived=replacements.Count(p=>p.PlacedTick>0);
                Settled=replacements.Count(p=>p.Residency==Residency.Permanent);
                foreach(var person in replacements.Where(p=>p.PlacedTick>0&&p.Residency==Residency.Temporary&&p.SettlementDays>=cfg.Town.SettlementDays&&!settling.Contains(p.WorkerId)))
                {
                    var house=state.Buildings.Where(b=>b.Kind==BuildingKind.Residence&&b.Stage==Stage.Ready)
                        .OrderBy(b=>CellPos.Distance(b.Access,new CellPos(8,16))).ThenBy(b=>b.Id)
                        .FirstOrDefault(b=>state.Workers.Count(w=>w.HousingId==b.Id&&state.Town.People.Single(p=>p.WorkerId==w.Id).PlacedTick>0)+
                            (state.Town.Houses.FirstOrDefault(h=>h.HouseId==b.Id)?.ResidentSlots.Count??0)+TownPopulation.Reserved(state,b.Id)<24);
                    if(house==null)throw new InvalidOperationException("M2 soak: replacement housing unavailable");
                    Queue(new GameCommand{Kind=CommandKind.Town,EntityId=person.WorkerId,HousingIds=new List<long>{house.Id},Town=new TownCommand{Kind=TownCommandKind.RequestSettlement}},state,ref sequence);
                    settling.Add(person.WorkerId);
                    // Include the pending reservation when choosing the next
                    // worker's bed during this same command batch.
                    state.Town.People.Single(p=>p.WorkerId==person.WorkerId).SettlementHouse=house.Id;
                }
                if(state.Tick>42000&&!Complete)throw new InvalidOperationException("M2 soak: social transition did not finish");
            }
            return load.Step();
        }
    }
}
