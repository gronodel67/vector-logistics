using System;
using System.Linq;
using NUnit.Framework;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Tests
{
    public sealed class IndustryTests
    {
        [Test]
        public void DeadlockAuditRequiresADeliverableCycleWithNoProgressFor600Ticks()
        {
            var state = new GameState { Freight = new FreightNetwork() };
            var first = new FreightCarrier { Id = 1, Arrived = true, Reason = Reason.WaitingLane, BlockingId = 2 };
            var second = new FreightCarrier { Id = 2, Arrived = true, Reason = Reason.WaitingLane, BlockingId = 1 };
            state.Freight.Carriers.Add(first);
            state.Freight.Carriers.Add(second);
            var audit = new FreightDeadlockAudit();
            Assert.That(audit.Observe(state, _ => true), Is.Empty);
            state.Tick = 599;
            Assert.That(audit.Observe(state, _ => true), Is.Empty);
            state.Tick = 600;
            Assert.That(audit.Observe(state, _ => true).Single(), Is.EqualTo(new long[] { 1, 2 }));
            first.Steps++;
            Assert.That(audit.Observe(state, _ => true), Is.Empty);
            state.Tick = 1200;
            Assert.That(audit.Observe(state, carrier => carrier.Id == first.Id), Is.Empty);
        }

        [Test]
        public void LoadCheckpointContainsTheFullNetworkAndSurvivesTheFormatSevenEnvelope()
        {
            var sim = IndustryLoadScenario.Create();
            var config = sim.Config;
            var state = sim.Capture().State;
            Assert.That(state.Workers.Count,Is.EqualTo(300));
            Assert.That(TownPopulation.Total(state),Is.EqualTo(1000));
            var permanent = state.Town.People.Where(p=>p.Residency==Residency.Permanent).Select(p=>p.WorkerId).ToHashSet();
            Assert.That(state.Town.Houses.Where(h=>h.ResidentSlots.Count>0).All(h=>
                state.Workers.Any(w=>w.HousingId==h.HouseId&&permanent.Contains(w.Id))),Is.True);
            Assert.That(state.Buildings.Count(b=>IndustryRules.IsProduction(b.Kind)&&b.Stage==Stage.Ready),Is.EqualTo(30));
            Assert.That(state.Buildings.Count(b=>b.Stage<Stage.Ready),Is.GreaterThan(0));
            Assert.That(state.Freight.Carriers.Count(c=>c.Class!=FreightClass.Train),Is.EqualTo(60));
            Assert.That(state.Freight.Carriers.Count(c=>c.Class==FreightClass.Train),Is.EqualTo(10));
            Assert.That(state.Freight.Links.Count(l=>l.Mode==TransportMode.Rail&&l.Bridge),Is.EqualTo(1));
            string hash = CanonicalStateWriter.Hex(sim.ComputeLogicalHash());
            var envelope = SaveValidator.Envelope(new SnapshotDto{Config=config,State=state,LogicalHash=hash});
            Assert.That(SaveValidator.Validate(envelope,null).LogicalHash,Is.EqualTo(hash));
        }

        [TestCase(IndustryDifficulty.Easy,3600000,24,36000)]
        [TestCase(IndustryDifficulty.Normal,3200000,48,63000)]
        [TestCase(IndustryDifficulty.Hard,2800000,72,72000)]
        public void AssignmentCoversAllProductsAndUsesTheAdvertisedContract(IndustryDifficulty difficulty,long advance,int residents,int deadline)
        {
            var config=IndustryRules.Config(difficulty);
            config.Validate();
            Assert.That(config.Advance,Is.EqualTo(advance));
            Assert.That(config.Town.TargetResidents,Is.EqualTo(residents));
            Assert.That(config.DeadlineTicks,Is.EqualTo(deadline));
            var assignments=IndustryMapQualification.Seeds.Select(s=>IndustryRules.Assign(config.Industry,s)).ToArray();
            CollectionAssert.AreEquivalent(config.Industry.Products,assignments.Select(a=>a.Product).Distinct().ToArray());
            Assert.That(assignments.All(a=>a.Quantity>=config.Industry.MinDelivery&&a.Quantity<=config.Industry.MaxDelivery),Is.True);
            var offer=IndustryRules.NewGame(difficulty,uint.MaxValue);
            var state=new Simulation(offer.Config,uint.MaxValue).Capture().State;
            Assert.That(state.Industry.Product,Is.EqualTo(offer.Product));
            Assert.That(state.Industry.DeliveryTarget,Is.EqualTo(offer.Quantity));
            Assert.That(state.Cash,Is.EqualTo(advance-config.StarterCharge));
            Assert.That(state.Cells.Length,Is.EqualTo(65536));
            Assert.That(state.Industry.Deposits.Single(d=>d.Revealed).Resource,Is.EqualTo(IndustryRules.Primary(offer.Product)));
        }

        [TestCase(0u)]
        [TestCase(uint.MaxValue)]
        [TestCase(20261101u)]
        public void StarterHasLegalRoadsFacilitiesAndReserves(uint seed)
        {
            var result=IndustryMapQualification.Check(IndustryRules.Config(IndustryDifficulty.Hard),seed);
            Assert.That(result.Passed,Is.True,SystemJson.Write(result.Evidence));
        }

        [Test]
        public void RoadCommandsCrossTheOldBoundaryAndReachTheNewEdge()
        {
            var sim=new Simulation(IndustryRules.Config(IndustryDifficulty.Normal),42);
            var state=sim.Capture().State;
            int FindX(int from,int to)=>Enumerable.Range(0,state.WorldSize)
                .First(y=>sim.PreviewRoad(new CellPos(from,y),new CellPos(to,y))==Reason.None&&
                    state.Cells[state.Index(new CellPos(to,y))].Surface==Surface.Ground);
            int middle=FindX(127,128),edge=FindX(254,255);
            var first=new GameCommand{Kind=CommandKind.PlaceRoadPolyline,Sequence=1,TargetTick=1,
                Cells={new CellPos(127,middle),new CellPos(128,middle)}};
            var second=new GameCommand{Kind=CommandKind.PlaceRoadPolyline,Sequence=2,TargetTick=1,
                Cells={new CellPos(254,edge),new CellPos(255,edge)}};
            var outside=new CellPos(256,edge);
            Assert.That(sim.PreviewRoad(new CellPos(255,edge),outside),Is.EqualTo(Reason.InvalidPlacement));
            Assert.That(sim.Enqueue(first).Status,Is.EqualTo(ReceiptStatus.Queued));
            Assert.That(sim.Enqueue(second).Status,Is.EqualTo(ReceiptStatus.Queued));
            Assert.That(sim.Step().Commands.All(r=>r.Status==ReceiptStatus.Accepted),Is.True);
            Assert.That(state.Index(new CellPos(255,255)),Is.EqualTo(65535));
            Assert.That(state.Index(new CellPos(128,0)),Is.Not.EqualTo(state.Index(new CellPos(0,1))));
        }

        [Test]
        public void BothHiddenPadsReserveTheSameGeometry()
        {
            var config=IndustryRules.Config(IndustryDifficulty.Normal);
            var sim=new Simulation(config,42);
            var state=sim.Capture().State;
            var hidden=state.Industry.Sectors.First(s=>s.Pads.Length==2&&s.Id!=1);
            foreach(var pad in hidden.Pads)
            {
                CellPos access=IndustryWorld.Access(pad);
                Assert.That(sim.PreviewBuilding(BuildingKind.Warehouse,pad,0,access),Is.EqualTo(Reason.InvalidPlacement));
                Assert.That(sim.PreviewBuilding(BuildingKind.Mine,pad,0,access),Is.EqualTo(Reason.SurveyRequired));
                Assert.That(sim.PreviewRoad(access,new CellPos(access.X+1,access.Y)),Is.EqualTo(Reason.None));
                Assert.That(sim.PreviewRoad(access,new CellPos(access.X,access.Y+1)),Is.EqualTo(Reason.InvalidPlacement));
            }
        }

        [Test]
        public void SurveyChargesOnceCompletesOnTimeAndSurvivesTwoSaves()
        {
            var sim=new Simulation(IndustryRules.Config(IndustryDifficulty.Normal),1);
            var original=sim.Capture().State;
            long sector=original.Industry.Deposits.First(d=>!d.Revealed).SectorId;
            long another=original.Industry.Deposits.Last(d=>!d.Revealed).SectorId;
            var order=Survey(sector,1,1);
            Assert.That(sim.Enqueue(order).Status,Is.EqualTo(ReceiptStatus.Queued));
            Assert.That(sim.Enqueue(Survey(another,2,1)).Status,Is.EqualTo(ReceiptStatus.Queued));
            var first=sim.Step();
            Assert.That(first.Commands[0].Status,Is.EqualTo(ReceiptStatus.Accepted));
            Assert.That(first.Commands[1].Reason,Is.EqualTo(Reason.SurveyInProgress));
            Assert.That(sim.Enqueue(order).CreatedIds,Is.EqualTo(first.Commands[0].CreatedIds));
            var running=sim.Capture().State;
            Assert.That(running.Cash,Is.EqualTo(original.Cash-sim.Config.Industry.SurveyCost));
            Assert.That(running.Industry.Deposits.Single(d=>d.SectorId==sector).Revealed,Is.False);
            Assert.That(sim.Enqueue(Survey(sector,3,2)).Status,Is.EqualTo(ReceiptStatus.Queued));
            Assert.That(sim.Step().Commands.Single().Reason,Is.EqualTo(Reason.SurveyAlreadyOrdered));
            long due=running.Industry.Surveys.Single().FinishTick;
            while(sim.CurrentTick<due-1)sim.Step();
            var copy=Roundtrip(sim);
            var clock=new FixedTickClock();
            clock.SetSpeed(0);
            Assert.That(clock.Advance(3,()=>copy.Step()),Is.EqualTo(0));
            Assert.That(copy.CurrentTick,Is.EqualTo(due-1));
            long expected=original.Industry.Deposits.Single(d=>d.SectorId==sector).Id;
            Assert.That(copy.Step().Events.Single(e=>e.Code=="SurveyComplete").EntityId,Is.EqualTo(expected));
            sim.Step();
            var completed=Roundtrip(copy);
            Assert.That(completed.ComputeLogicalHash(),Is.EqualTo(sim.ComputeLogicalHash()));
            Assert.That(completed.Capture().State.Industry.Deposits.Single(d=>d.Id==expected).Revealed,Is.True);
        }

        [Test]
        public void MarketRecoversAtSharedIntervalsAndSplitTradeKeepsThePrice()
        {
            var config=IndustryRules.Config(IndustryDifficulty.Normal);
            var state=new Simulation(config,1).Capture().State;
            const Resource resource=Resource.MachineParts;
            var batch=IndustryMarket.QuoteSale(config,state,resource,30);
            var first=IndustryMarket.QuoteSale(config,state,resource,13);
            state.Industry.Pressure[(int)resource].Value=first.PressureAfter;
            var second=IndustryMarket.QuoteSale(config,state,resource,17);
            Assert.That(first.Amount+second.Amount,Is.EqualTo(batch.Amount));
            Assert.That(second.PressureAfter,Is.EqualTo(batch.PressureAfter));
            Assert.That(batch.FirstPrice,Is.EqualTo(config.Industry.SaleBase[(int)resource]));
            Assert.That(batch.LastPrice,Is.EqualTo(config.Industry.SaleFloor[(int)resource]));
            Assert.That(IndustryMarket.NextPrice(config,state,Resource.Furniture),Is.EqualTo(config.Industry.SaleBase[(int)Resource.Furniture]));
            state.Industry.Pressure[(int)resource].Tick=5;
            state.Tick=6;
            Assert.That(IndustryMarket.Pressure(config.Industry,state.Industry.Pressure[(int)resource],state.Tick),Is.EqualTo(first.PressureAfter-1));
            state.Tick=config.Industry.RecoveryTicks*config.Industry.PressureMax;
            Assert.That(IndustryMarket.NextPrice(config,state,resource),Is.EqualTo(batch.FirstPrice));
        }

        [Test]
        public void OrdersSeparateShippingAndRejectCoalOrStaleConfirmation()
        {
            var sim=new Simulation(IndustryRules.Config(IndustryDifficulty.Normal),1);
            var state=sim.Capture().State;
            var config=sim.Config;
            var line=new GoodsLine{Resource=Resource.Steel,Quantity=2};
            var quote=IndustryMarket.QuoteOrder(config,state,new[]{line});
            Assert.That(quote.Goods,Is.EqualTo(6250));
            Assert.That(quote.Shipping,Is.EqualTo(2200));
            sim.Enqueue(Buy(line,1,quote.Total-1));
            sim.Enqueue(Buy(new GoodsLine{Resource=Resource.Coal,Quantity=2},2,quote.Total));
            sim.Enqueue(Buy(line,3,quote.Total));
            var receipts=sim.Step().Commands;
            Assert.That(receipts.Select(r=>r.Reason).ToArray(),Is.EqualTo(new[]{Reason.QuoteChanged,Reason.InvalidCommand,Reason.None}));
            var after=sim.Capture().State;
            Assert.That(after.Cash,Is.EqualTo(state.Cash-quote.Total));
            Assert.That(after.Orders.Single().IndustryCost.Shipping,Is.EqualTo(quote.Shipping));
            Assert.That(after.Orders.Single().DueTick,Is.EqualTo(quote.DueTick+1));
            Assert.That(SaveValidator.FormatFor(Roundtrip(sim).Capture().State),Is.EqualTo(7));
        }

        [Test]
        public void SurveyRefusesPaymentWhenTheBalanceIsTooLow()
        {
            var sim=new Simulation(IndustryRules.Config(IndustryDifficulty.Normal),2);
            var config=sim.Config;
            var before=sim.Capture().State;
            long unit=IndustryMarket.ImportUnitPrice(config,before,Resource.Steel)+config.GoodsShippingUnit;
            long quantity=(before.Cash-config.GoodsShippingBase)/unit;
            sim.Enqueue(Buy(new GoodsLine{Resource=Resource.Steel,Quantity=quantity},1,before.Cash));
            Assert.That(sim.Step().Commands.Single().Status,Is.EqualTo(ReceiptStatus.Accepted));
            var paid=sim.Capture().State;
            sim.Enqueue(Survey(paid.Industry.Deposits.First(d=>!d.Revealed).SectorId,2,2));
            Assert.That(sim.Step().Commands.Single().Reason,Is.EqualTo(Reason.InsufficientCash));
            var after=sim.Capture().State;
            Assert.That(after.Industry.Surveys,Is.Empty);
            Assert.That(after.Cash,Is.EqualTo(paid.Cash));
        }

        [Test]
        public void AllThreeContractConditionsMatterAndVictoryOnDeadlineWins()
        {
            var config=IndustryRules.Config(IndustryDifficulty.Hard);
            var state=new Simulation(config,2).Capture().State;
            state.Tick=config.DeadlineTicks;
            state.Cash=state.Advance+config.TargetProfit;
            state.Delivered=state.Industry.DeliveryTarget;
            var house=new TownHouse();
            for(int i=0;i<config.Town.TargetResidents;i++)house.ResidentSlots.Add(i);
            state.Town.Houses.Add(house);
            Assert.That(Simulation.ContractResult(config,state).Outcome,Is.EqualTo(Outcome.Won));
            state.Cash--;
            Assert.That(Simulation.ContractResult(config,state).Outcome,Is.EqualTo(Outcome.LostDeadline));
            state.Cash++;state.Delivered--;
            Assert.That(Simulation.ContractResult(config,state).Outcome,Is.EqualTo(Outcome.LostDeadline));
            state.Delivered++;house.ResidentSlots.RemoveAt(0);
            Assert.That(Simulation.ContractResult(config,state).Outcome,Is.EqualTo(Outcome.LostDeadline));
            state.NegativeTicks=config.InsolvencyTicks;
            Assert.That(Simulation.ContractResult(config,state).Outcome,Is.EqualTo(Outcome.LostInsolvency));
        }

        private static GameCommand Survey(long sector,ulong sequence,long tick)=>new GameCommand{
            Kind=CommandKind.Industry,Sequence=sequence,TargetTick=tick,
            Industry=new IndustryCommand{Action=IndustryAction.Survey,SectorId=sector}
        };

        private static GameCommand Buy(GoodsLine line,ulong sequence,long limit)=>new GameCommand{
            Kind=CommandKind.OrderGoods,Sequence=sequence,TargetTick=1,Goods={line},
            Industry=new IndustryCommand{Action=IndustryAction.OrderGoods,MaximumCost=limit}
        };

        private static Simulation Roundtrip(Simulation sim)
        {
            var config=sim.Config;
            var envelope=SaveValidator.Envelope(new SnapshotDto{Config=config,State=sim.Capture().State,
                LogicalHash=CanonicalStateWriter.Hex(sim.ComputeLogicalHash())});
            var dto=SaveValidator.Validate(envelope,null);
            return Simulation.Restore(config,new LogicalSnapshot{State=dto.State});
        }
    }
}
