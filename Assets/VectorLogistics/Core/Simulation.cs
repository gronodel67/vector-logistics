using System;
using System.Collections.Generic;
using System.Linq;

namespace VectorLogistics.Core
{
    public sealed partial class Simulation
    {
        private readonly GameConfig config;
        private GameState s;
        private readonly List<SimulationEvent> events=new List<SimulationEvent>();
        public long CurrentTick { get { return s.Tick; } }
        public Outcome Result { get { return s.Outcome; } }
        public TownCpuProfile Profile {get;set;}
        public GameConfig Config { get { return CanonicalStateWriter.Clone(config); } }
        public Simulation(GameConfig configuration,uint seed)
        {
            config=CanonicalStateWriter.Clone(configuration);config.Validate();
            s=new GameState { Seed=seed, PresetId=config.PresetId, SchemaVersion=config.SchemaVersion, RulesVersion=config.RulesVersion, GeneratorVersion=config.GeneratorVersion,
                Freight=TownRules.HasFreight(config.RulesVersion)?new FreightNetwork():null, Town=config.Town==null?null:new TownState{WageOffers=(long[])config.Town.MarketWages.Clone(),Attraction=TownRules.InitialAttraction(config.Town)}, ConfigHash=CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(config)),
                Advance=config.Advance, Cash=0, DepositRemaining=config.DepositQuantity };
            if(config.Industry==null)s.Cells=WorldGenerator.Generate(seed,out s.WorldRngState);
            else
            {
                s.Cells=IndustryWorld.Generate(config,seed,Id,out s.Industry,out s.WorldRngState);
                s.DepositRemaining=0;
            }
            if(config.Events!=null)s.Events=EventRules.Create(config,seed);
            s.EventRngState=new DeterministicRandom(seed^0xC8013EA4u).State;
            if(s.Town!=null)s.Resources=Enumerable.Range(0,s.Industry==null?6:IndustryRules.ResourceCount)
                .Select(_=>new ResourceAccount()).ToArray();
            if(s.Industry==null)s.DepositId=Id();
            var gate=new Building {Id=Id(),Kind=BuildingKind.Gate,Origin=new CellPos(0,16),Access=new CellPos(0,16),Stage=Stage.Ready};
            gate.InventoryId=CreateInventory(gate.Id,4096,gate.Access).Id;s.Buildings.Add(gate);
            var camp=new Building {Id=Id(),Kind=BuildingKind.Camp,Origin=new CellPos(7,17),Access=new CellPos(8,16),Stage=Stage.Ready};
            camp.InventoryId=CreateInventory(camp.Id,128,camp.Access).Id;s.Buildings.Add(camp);
            Credit(config.Advance,0,0); Debit(config.StarterCharge,1,camp.Id);
            for(int i=0;i<23;i++)s.StarterReservedIds.Add(Id());
            s.ExpeditionState=3;
        }
        private Simulation(GameConfig configuration,GameState state) {config=configuration;s=state;}
        public static Simulation Restore(GameConfig config,LogicalSnapshot snapshot)
        {
            config.Validate();var state=CanonicalStateWriter.Clone(snapshot.State);
            if(state.ConfigHash!=CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(config)) || state.PresetId!=config.PresetId)throw new InvalidOperationException("ConfigInvalid");
            InvariantChecker.Validate(config,state,true);
            return new Simulation(CanonicalStateWriter.Clone(config),state);
        }
        public LogicalSnapshot Capture() {long start=Profile==null?0:TownCpuProfile.Stamp();var snapshot=new LogicalSnapshot {State=CanonicalStateWriter.Clone(s)};if(Profile!=null)Profile.Snapshots+=TownCpuProfile.Stamp()-start;return snapshot;}
        public PresentationSnapshot GetSnapshot() {long start=Profile==null?0:TownCpuProfile.Stamp();var snapshot=new PresentationSnapshot {State=CanonicalStateWriter.Clone(s)};if(Profile!=null)Profile.Snapshots+=TownCpuProfile.Stamp()-start;return snapshot;}
        public byte[] ComputeLogicalHash() {return CanonicalStateWriter.Hash(s);}
        private long Id() {return checked(s.NextId++);}
        private void Event(string code,long entity) {events.Add(new SimulationEvent {Id=Id(),Tick=s.Tick,EntityId=entity,Code=code});}
        private Building Building(long id) {return workforceLookupsActive?(workforceBuildings.TryGetValue(id,out var building)?building:null):s.Buildings.FirstOrDefault(x=>x.Id==id);}
        private Inventory Inventory(long id) {return walkingInventories!=null&&walkingInventories.TryGetValue(id,out var inventory)?inventory:assignmentInventories!=null&&assignmentInventories.TryGetValue(id,out var assignedInventory)?assignedInventory:s.Inventories.Single(x=>x.Id==id);}
        private Building Gate {get {return s.Buildings.First(x=>x.Kind==BuildingKind.Gate);}}
        private Building Camp {get {return s.Buildings.First(x=>x.Kind==BuildingKind.Camp);}}
        public TickResult Step() => Step(false);

        public TickResult Step(bool capturePresentation)
        {
            if(Profile==null)return StepCore(capturePresentation);long start=TownCpuProfile.Stamp();TownCpuProfile.Active=Profile;
            try{return StepCore(capturePresentation);}finally{TownCpuProfile.Active=null;Profile.Total+=TownCpuProfile.Stamp()-start;Profile.Steps++;}
        }
        private TickResult StepCore(bool capturePresentation)
        {
            long stamp=Profile==null?0:TownCpuProfile.Stamp();
            if(s.Outcome!=Outcome.Running)return new TickResult {Tick=s.Tick,Outcome=s.Outcome};
            checked {s.Tick++;}
            events.Clear();AdvanceRegionalEvents();var result=new TickResult {Advanced=true,Tick=s.Tick};
            foreach(var command in s.Pending.Where(x=>x.TargetTick<=s.Tick).OrderBy(x=>x.TargetTick).ThenBy(x=>x.SenderId).ThenBy(x=>x.Sequence).ToArray())
            {
                var receipt=s.Receipts.Single(x=>x.SenderId==command.SenderId && x.Sequence==command.Sequence);
                var reason=Apply(command,receipt);
                if(s.Town!=null)walkingSignatureTick=-1;
                receipt.Status=reason==Reason.None?ReceiptStatus.Accepted:ReceiptStatus.Rejected;receipt.Reason=reason;
                result.Commands.Add(CanonicalStateWriter.Clone(receipt));s.Pending.Remove(command);
            }
            AdvanceExpedition();AdvanceOrders();
            if(s.Industry!=null)CompleteSurveys();
            if(Profile!=null)TownCpuProfile.Mark(ref stamp,ref Profile.Commands);
            if(s.Town!=null)AdvanceRecruitment();
            AllocateWorkers();DispatchMachine();
            if(Profile!=null)TownCpuProfile.Mark(ref stamp,ref Profile.Assignment);
            AdvanceWalkingActors();ProcessCargo();if(s.Freight!=null)AdvanceFreight();
            if(Profile!=null)TownCpuProfile.Mark(ref stamp,ref Profile.Movement);
            if(capturePresentation)ProgressConstructionWithPresentation(result);else ProgressConstruction();
            ProgressRepair();ProgressProduction();CompactCancelledSites();
            if(Profile!=null)TownCpuProfile.Mark(ref stamp,ref Profile.Buildings);
            if(s.Town!=null){SyncTownPassengers();AccumulateServices();AccountTownWages();}
            if(s.Tick%config.DayTicks==0){if(s.Town==null)AccrueDaily();else{DistributeServices();AccrueTownDaily();EvaluateTownMood();EvaluateStrikes();}}
            s.NegativeTicks=s.Cash>=0?0:checked(s.NegativeTicks+1);
            CheckOutcome();
            if(Profile!=null)TownCpuProfile.Mark(ref stamp,ref Profile.Services);
            InvariantChecker.Validate(config,s,false);
            if(Profile!=null)TownCpuProfile.Mark(ref stamp,ref Profile.Invariants);
            result.Outcome=s.Outcome;result.Events.AddRange(events);
            if(s.Tick%600==0 || s.Outcome!=Outcome.Running)result.DailyHash=ComputeLogicalHash();
            return result;
        }
        public Reason PreviewBuilding(BuildingKind kind,CellPos origin,int rotation,CellPos access)
        {var reason=PlacementValidator.Building(s,config,kind,origin,rotation,access);if(reason!=Reason.None)return reason;if(!CanAddBuilding(kind))return Reason.InvalidPlacement;return CanPay(config.Definition(kind).Fee)?Reason.None:Reason.InsufficientCash;}
        public Reason PreviewRoad(CellPos a,CellPos b)
        {if(!s.InBounds(a)||!s.InBounds(b))return Reason.InvalidPlacement;var cells=new List<CellPos>{a};while(!a.Equals(b)&&cells.Count<=RoadPlanLimit){if(a.X!=b.X)a.X+=Math.Sign(b.X-a.X);else a.Y+=Math.Sign(b.Y-a.Y);cells.Add(a);}return ValidateRoadPlan(cells,out var edges);}
        public static Reason Blocker(GameState state,Building b,GameConfig cfg)
        {
            if(b.Stage==Stage.Cancelled)return Reason.None;
            var eventBlocker=EventRules.Blocker(state,cfg,b);if(eventBlocker!=Reason.None)return eventBlocker;
            if(b.Kind==BuildingKind.Camp && state.ExpeditionState!=4)return Reason.ExpeditionPending;
            if(state.Industry!=null && b.Stage==Stage.Ready && IndustryRules.Recipe(cfg,b.Kind) is IndustryRecipe recipe)
                return IndustryBlocker(state,b,cfg,recipe);
            if(state.Town!=null&&b.Stage==Stage.Ready&&(b.Kind==BuildingKind.Mine||b.Kind==BuildingKind.Steelworks)&&(state.Tick-1)%cfg.DayTicks>=cfg.Town.WorkWindowTicks)return Reason.ShiftEnded;
            if(state.Town!=null&&b.Stage==Stage.Ready&&(b.Kind==BuildingKind.Mine||b.Kind==BuildingKind.Steelworks)&&!state.Workers.Any(w=>w.Employed&&w.Profession==Profession.Industrial))return Reason.WrongProfession;
            if(state.Town!=null&&b.Stage==Stage.Ready&&TownRules.ServiceIndex(b.Kind)>=0)
            {
                var policy=state.Town.Workplaces.FirstOrDefault(p=>p.BuildingId==b.Id);
                if(policy!=null&&!policy.Enabled)return Reason.ShiftEnded;
                if((state.Tick-1)%cfg.DayTicks>=cfg.Town.WorkWindowTicks)return Reason.ShiftEnded;
                var workers=state.Workers.Where(w=>w.Employed&&w.Task==WorkerTask.Service&&w.TargetId==b.Id).ToArray();
                if(workers.Length==0)return Reason.NoServiceStaff;
                if(!workers.Any(w=>w.Motion.Path.Count==0&&w.Motion.Cell.Equals(b.Access)))return Reason.NoArrivedWorkers;
                int index=TownRules.ServiceIndex(b.Kind);
                if(index<2&&!state.Lots.Any(l=>l.InventoryId==b.InventoryId&&(int)l.Resource==index+4&&l.Quantity>state.Reservations.Where(r=>r.LotId==l.Id).Sum(r=>r.Quantity)))return Reason.NoFood;
            }
            if(b.Kind!=BuildingKind.Gate && WalkerPathfinder.Find(state,cfg,b.Access,new CellPos(8,16))==null)return Reason.NoPath;
            if(b.Stage==Stage.Ready && (b.Kind==BuildingKind.Mine||b.Kind==BuildingKind.Steelworks) && b.JobId==0)
            {
                var inv=state.Inventories.First(x=>x.Id==b.InventoryId);var output=b.Kind==BuildingKind.Mine?Resource.IronOre:Resource.Steel;long required=b.Kind==BuildingKind.Mine?2:1;
                long inbound=state.Reservations.Where(x=>x.DestinationInventoryId==inv.Id).Sum(x=>x.Quantity);if(inv.Capacity-state.Lots.Where(x=>x.InventoryId==inv.Id).Sum(x=>x.Quantity)-inbound<required || inv.ResourceCaps[(int)output]-state.Lots.Where(x=>x.InventoryId==inv.Id && x.Resource==output).Sum(x=>x.Quantity)-state.Reservations.Where(x=>x.DestinationInventoryId==inv.Id && x.Resource==output).Sum(x=>x.Quantity)<required)return Reason.DestinationFull;
            }
            if(b.Stage!=Stage.Ready)
            {
                var def=cfg.Definition(b.Kind);
                long boards=b.Stage==Stage.Site?(def.Boards+1)/2:def.Boards/2,steel=b.Stage==Stage.Site?(def.Steel+1)/2:def.Steel/2;
                if(!b.Committed && ((state.Industry!=null?FreeConstructionStock(state,b.InventoryId,Resource.Boards):state.Lots.Where(x=>x.InventoryId==b.InventoryId && x.Resource==Resource.Boards).Sum(x=>x.Quantity))<boards || (state.Industry!=null?FreeConstructionStock(state,b.InventoryId,Resource.Steel):state.Lots.Where(x=>x.InventoryId==b.InventoryId && x.Resource==Resource.Steel).Sum(x=>x.Quantity))<steel))return Reason.InsufficientMaterials;
                if(!state.Workers.Any(x=>x.Employed && x.Task==WorkerTask.Build && x.TargetId==b.Id && x.Motion.Path.Count==0))return Reason.NoArrivedWorkers;
            }
            if(b.Kind==BuildingKind.Mine && state.DepositRemaining==0)return Reason.DepositDepleted;
            if(b.Kind==BuildingKind.Mine || b.Kind==BuildingKind.Steelworks)
            {
                if(b.Kind==BuildingKind.Steelworks && b.JobId==0 && (state.Lots.Where(x=>x.InventoryId==b.InventoryId && x.Resource==Resource.IronOre && x.Origin==Origin.OwnExtracted).Sum(x=>x.Quantity)<2||!state.Lots.Any(x=>x.InventoryId==b.InventoryId && x.Resource==Resource.Coal && x.Origin==Origin.MarketImported)))return Reason.WaitingCargo;
                if(!state.Workers.Any(x=>x.Employed && x.Task==WorkerTask.Produce && x.TargetId==b.Id && x.Motion.Path.Count==0 && x.Motion.Cell.Equals(b.Access)))return Reason.NoArrivedWorkers;
            }
            return Reason.None;
        }
    }
}
