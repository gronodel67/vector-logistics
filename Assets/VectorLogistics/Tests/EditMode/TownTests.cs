using System;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Tests
{
    public sealed class TownTests
    {
        private static GameState State(Simulation sim)=>(GameState)typeof(Simulation).GetField("s",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(sim);
        private static Simulation Start(){var sim=new Simulation(PresetCatalog.Get("m2-town-v1"),20261101);while(sim.CurrentTick<130)sim.Step();return sim;}
        private static Building Ready(Simulation sim,BuildingKind kind,int x,int y)
        {
            var s=State(sim);var d=sim.Config.Definition(kind);var b=new Building{Id=s.NextId++,Kind=kind,Origin=new CellPos(x,y),Access=new CellPos(x,y-1),Stage=Stage.Ready,ReadyTick=1,Work=d.Work};
            var inv=new Inventory{Id=s.NextId++,OwnerId=b.Id,Capacity=128,Location=b.Access,ResourceCaps=new long[]{4096,4096,4096,4096,4096,4096}};b.InventoryId=inv.Id;s.Buildings.Add(b);s.Inventories.Add(inv);
            if(TownRules.ServiceIndex(kind)>=0){inv.Capacity=120;inv.ResourceCaps=new long[6];if(kind!=BuildingKind.Clinic)inv.ResourceCaps[kind==BuildingKind.Canteen?4:5]=120;}
            return b;
        }
        private static GameCommand Recruit(long n,Profession p=Profession.Industrial,long wage=0)=>new GameCommand{Kind=CommandKind.Town,Quantity=n,Town=new TownCommand{Kind=TownCommandKind.RecruitWorkers,Profession=p,Wage=wage==0?(p==Profession.Industrial?300:p==Profession.Service?250:200):wage}};
        private static CommandReceipt Send(Simulation sim,GameCommand c)=>TestSessions.Send(sim,c);
        private static void To(Simulation sim,long tick){while(sim.CurrentTick<tick&&sim.Result==Outcome.Running)sim.Step();}
        private static void Invoke(Simulation sim,string name)=>typeof(Simulation).GetMethod(name,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(sim,null);
        private static void Roads(GameState s){for(int x=0;x<8;x++)s.Roads.Add(new RoadEdge{Id=s.NextId++,A=new CellPos(x,16),B=new CellPos(x+1,16)});s.GraphVersion++;}
        private static void Supply(Simulation sim,Building b,Resource resource,int amount)
        {
            Assert.That(Send(sim,new GameCommand{Kind=CommandKind.OrderGoods,Goods={new GoodsLine{Resource=resource,Quantity=amount}}}).Status,Is.EqualTo(ReceiptStatus.Accepted));To(sim,sim.CurrentTick+160);var s=State(sim);var lot=s.Lots.Single(l=>l.Resource==resource);
            var r=new Reservation{Id=s.NextId++,OwnerId=b.Id,LotId=lot.Id,DestinationInventoryId=b.InventoryId,Resource=resource,Quantity=amount};s.Reservations.Add(r);StockTransactions.CommitTransfer(s,r,()=>s.NextId++);
        }
        private static Simulation Roundtrip(Simulation sim)
        {
            var dto=new SnapshotDto{Config=sim.Config,State=sim.Capture().State,LogicalHash=CanonicalStateWriter.Hex(sim.ComputeLogicalHash())};
            byte[] bytes=SaveValidator.Envelope(dto);Assert.That(BitConverter.ToUInt32(bytes,8),Is.EqualTo(6));var parsed=SaveValidator.Validate(bytes,sim.Config);
            return Simulation.Restore(sim.Config,new LogicalSnapshot{State=parsed.State});
        }

        [Test] public void M2_BuildersReserveDistinctSingleUnitLotsInStableIdOrder()
        {
            var sim=Start();var s=State(sim);var camp=s.Buildings.Single(b=>b.Kind==BuildingKind.Camp);var original=s.Lots.Single(l=>l.InventoryId==camp.InventoryId&&l.Resource==Resource.Boards);s.Lots.Remove(original);
            var parts=Enumerable.Range(0,(int)original.Quantity).Select(_=>new Lot{Id=s.NextId++,InventoryId=original.InventoryId,Resource=original.Resource,Origin=original.Origin,Quantity=1,SourceEventId=original.SourceEventId,ProductionId=original.ProductionId,ParentId=original.Id}).ToArray();s.Lots.InsertRange(0,parts.Reverse());
            Assert.That(Send(sim,new GameCommand{Kind=CommandKind.PlaceBuilding,Building=BuildingKind.Residence,Origin=new CellPos(7,21),Access=new CellPos(7,20)}).Status,Is.EqualTo(ReceiptStatus.Accepted));
            var held=s.Reservations.Where(r=>r.Resource==Resource.Boards).OrderBy(r=>r.Id).ToArray();Assert.That(held.Length,Is.GreaterThan(1));Assert.That(held.All(r=>r.Quantity==1),Is.True);Assert.That(held.Select(r=>r.LotId).Distinct().Count(),Is.EqualTo(held.Length));
            CollectionAssert.AreEqual(parts.Take(held.Length).Select(l=>l.Id),held.Select(r=>{var lot=s.Lots.Single(l=>l.Id==r.LotId);return lot.InventoryId==original.InventoryId?lot.Id:lot.ParentId;}));
            sim=Roundtrip(sim);To(sim,sim.CurrentTick+300);InvariantChecker.Validate(sim.Config,State(sim),true);
        }
        [Test] public void M2_T01_AtomicBedsAndIdempotency()
        {
            var sim=Start();Ready(sim,BuildingKind.Bunkhouse,10,21);var c=Recruit(12);c.Sequence=1;c.TargetTick=131;sim.Enqueue(c);sim.Enqueue(c);var result=sim.Step();Assert.That(result.Commands.Count,Is.EqualTo(1));Assert.That(result.Commands[0].Status,Is.EqualTo(ReceiptStatus.Accepted));
            long cash=State(sim).Cash,id=State(sim).NextId;Assert.That(Send(sim,Recruit(1)).Reason,Is.EqualTo(Reason.NoHousing));Assert.That(State(sim).Cash,Is.EqualTo(cash));Assert.That(State(sim).NextId,Is.EqualTo(id));Assert.That(sim.Enqueue(c).Status,Is.EqualTo(ReceiptStatus.Accepted));
        }
        [Test] public void M2_T02_SplitHousingCancelAndRestore()
        {
            var sim=Start();Ready(sim,BuildingKind.Bunkhouse,10,21);Ready(sim,BuildingKind.Bunkhouse,14,21);var accepted=Send(sim,Recruit(20));Assert.That(accepted.Status,Is.EqualTo(ReceiptStatus.Accepted));Assert.That(State(sim).Town.Recruitment[0].Seats.Select(b=>b.HouseId).Distinct().Count(),Is.EqualTo(2));
            sim=Roundtrip(sim);long cash=State(sim).Cash;var cancelled=Send(sim,new GameCommand{Kind=CommandKind.Town,EntityId=accepted.CreatedIds[0],Town=new TownCommand{Kind=TownCommandKind.CancelRecruitment}});Assert.That(cancelled.Status,Is.EqualTo(ReceiptStatus.Accepted));Assert.That(State(sim).Cash-cash,Is.EqualTo(20*11000));Assert.That(TownPopulation.Incoming(State(sim)),Is.Zero);
        }
        [Test] public void M2_T03_StarterUsesUniversalProfessionAndSingleCharge()
        {
            var sim=Start();Assert.That(State(sim).Workers.Count,Is.EqualTo(8));Assert.That(State(sim).Workers.All(w=>w.Profession==Profession.Universal&&w.Mood==70),Is.True);Assert.That(State(sim).Ledger.Count(l=>l.Kind==1),Is.EqualTo(1));
            Assert.That(Send(sim,new GameCommand{Kind=CommandKind.PlaceBuilding,Building=BuildingKind.Residence,Origin=new CellPos(7,21),Access=new CellPos(7,20)}).Status,Is.EqualTo(ReceiptStatus.Accepted));
            Assert.That(State(sim).Buildings.Single(b=>b.Kind==BuildingKind.Residence).Stage,Is.EqualTo(Stage.Site));
        }
        [Test] public void M2_T04_AgencyDoesNotCreateResidentsOrProductiveWorkers()
        {
            var sim=Start();Ready(sim,BuildingKind.Bunkhouse,10,21);Send(sim,Recruit(4));To(sim,340);Assert.That(TownPopulation.Total(State(sim)),Is.EqualTo(8));Assert.That(TownPopulation.Permanent(State(sim)),Is.Zero);Assert.That(State(sim).Workers.Count(w=>w.Employed),Is.EqualTo(8));
            Roads(State(sim));To(sim,1000);Assert.That(State(sim).Workers.Count(w=>w.Employed),Is.EqualTo(12));Assert.That(TownPopulation.Total(State(sim)),Is.EqualTo(12));
        }
        [Test] public void M2_T05_ProfessionsAndZeroLimit()
        {
            var sim=Start();var b=Ready(sim,BuildingKind.Mine,24,17);Send(sim,new GameCommand{Kind=CommandKind.Town,EntityId=b.Id,Town=new TownCommand{Kind=TownCommandKind.SetWorkplacePolicy,Limit=0}});To(sim,440);Assert.That(State(sim).Resources[2].Produced,Is.Zero);Assert.That(State(sim).Workers.Any(w=>w.Task==WorkerTask.Produce),Is.False);
        }
        [Test] public void M2_T05_PriorityReassignsAtSafeNodeAndRetainsOneSlot()
        {
            var sim=Start();var s=State(sim);var mine=Ready(sim,BuildingKind.Mine,24,17);var steel=Ready(sim,BuildingKind.Steelworks,18,17);var w=s.Workers[0];w.Profession=Profession.Industrial;
            Send(sim,new GameCommand{Kind=CommandKind.Town,EntityId=mine.Id,Town=new TownCommand{Kind=TownCommandKind.SetWorkplacePolicy,Priority=2,Limit=1}});Assert.That(s.Town.People[0].WorkplaceId,Is.EqualTo(steel.Id));
            var before=w.Motion.Cell;Send(sim,new GameCommand{Kind=CommandKind.Town,EntityId=mine.Id,ExpectedRevision=1,Town=new TownCommand{Kind=TownCommandKind.SetWorkplacePolicy,Priority=0,Limit=1}});Assert.That(CellPos.Distance(before,w.Motion.Cell),Is.LessThanOrEqualTo(1));To(sim,150);Assert.That(s.Town.People[0].WorkplaceId,Is.EqualTo(mine.Id));
            Send(sim,new GameCommand{Kind=CommandKind.Town,EntityId=mine.Id,ExpectedRevision=2,Town=new TownCommand{Kind=TownCommandKind.SetWorkplacePolicy,Priority=0,Limit=0}});To(sim,180);Assert.That(s.Town.People[0].WorkplaceId,Is.Not.EqualTo(mine.Id));Assert.That(s.Workers.Count(x=>x.Task==WorkerTask.Produce&&x.TargetId==mine.Id),Is.Zero);
        }
        [Test] public void M2_T06_NoProductionOutsideWindow()
        {
            var sim=Start();var s=State(sim);var b=Ready(sim,BuildingKind.Mine,24,17);var w=s.Workers[0];w.Profession=Profession.Industrial;w.Motion.Cell=b.Access;w.Task=WorkerTask.Produce;w.TargetId=b.Id;To(sim,450);long produced=s.Resources[2].Produced,work=b.JobWork;To(sim,599);Assert.That(s.Resources[2].Produced,Is.EqualTo(produced));Assert.That(b.JobWork,Is.EqualTo(work));Assert.That(w.Task==WorkerTask.Produce,Is.False);
        }
        [Test] public void M2_T08_ResourcesPreserveLegacyAndCompatibility()
        {
            Assert.That((int)Resource.Coal,Is.EqualTo(3));Assert.That(FreightRules.Compatible(FreightClass.DumpTruck,Resource.Food),Is.False);Assert.That(FreightRules.Compatible(FreightClass.Truck,Resource.HouseholdGoods),Is.True);
            var sim=Start();var r=Send(sim,new GameCommand{Kind=CommandKind.OrderGoods,Goods={new GoodsLine{Resource=Resource.Food,Quantity=20},new GoodsLine{Resource=Resource.HouseholdGoods,Quantity=10}}});Assert.That(r.Status,Is.EqualTo(ReceiptStatus.Accepted));To(sim,300);Assert.That(State(sim).Resources[4].Imports,Is.EqualTo(20));Assert.That(State(sim).Delivered,Is.Zero);Assert.That(State(sim).Town.ServiceConsumed.Sum(),Is.Zero);
        }
        [Test] public void M2_T07_PathBreakWaitsAtSafeNodeAndResumes()
        {
            var sim=Start();var s=State(sim);var b=Ready(sim,BuildingKind.Mine,24,17);var w=s.Workers[0];w.Profession=Profession.Industrial;w.Task=WorkerTask.Produce;w.TargetId=b.Id;w.Motion.Cell=new CellPos(11,16);w.Motion.Path=WalkerPathfinder.Find(s,sim.Config,w.Motion.Cell,b.Access);
            for(int y=0;y<128;y++)s.Cells[y*128+12].Surface=Surface.Water;s.GraphVersion++;To(sim,170);Assert.That(w.Motion.Cell.X,Is.EqualTo(11));Assert.That(b.JobWork,Is.Zero);
            s.Cells[16*128+12].Surface=Surface.Ground;s.GraphVersion++;To(sim,400);Assert.That(w.Motion.Cell,Is.EqualTo(b.Access));Assert.That(s.Resources[2].Produced,Is.GreaterThan(0));
        }
        [Test] public void M2_T10_SharedDemandAndPackageConsumedOnce()
        {
            var sim=Start();var a=Ready(sim,BuildingKind.Canteen,14,21);var b=Ready(sim,BuildingKind.Canteen,18,21);Supply(sim,a,Resource.Food,10);var s=State(sim);
            s.Town.Workplaces.Single(p=>p.BuildingId==a.Id).PowerMilli=100000;s.Town.Workplaces.Single(p=>p.BuildingId==b.Id).PowerMilli=100000;s.Tick=600;Invoke(sim,"DistributeServices");
            Assert.That(s.Town.Workplaces.Sum(p=>p.Served),Is.EqualTo(8));Assert.That(s.Town.ServiceConsumed[0],Is.EqualTo(1));Assert.That(s.Town.Consumption.Single().Quantity,Is.EqualTo(1));long id=s.NextId;Invoke(sim,"DistributeServices");Assert.That(s.NextId,Is.EqualTo(id));
        }
        [Test] public void M2_T11_WaterBarrierIsNotServiceCoverage()
        {
            var sim=Start();var a=Ready(sim,BuildingKind.Canteen,20,21);Supply(sim,a,Resource.Food,10);var s=State(sim);s.Town.Workplaces.Single(p=>p.BuildingId==a.Id).PowerMilli=100000;for(int y=0;y<128;y++)s.Cells[y*128+12].Surface=Surface.Water;s.GraphVersion++;s.Tick=600;Invoke(sim,"DistributeServices");Assert.That(s.Town.ServiceConsumed[0],Is.Zero);Assert.That(s.Town.Houses.Single(h=>h.HouseId==s.Workers[0].HousingId).Coverage[0],Is.Zero);
        }
        [Test] public void M2_T09_NoStaffNoCommodityNoPower()
        {
            var sim=Start();Ready(sim,BuildingKind.Canteen,14,21);To(sim,600);Assert.That(State(sim).Town.ServiceConsumed.Sum(),Is.Zero);Assert.That(State(sim).Town.Houses.All(h=>h.Coverage[0]==0),Is.True);
        }
        [Test] public void M2_T12_SettlementRetainsIdAndBedUntilArrival()
        {
            var sim=Start();var s=State(sim);var h=Ready(sim,BuildingKind.Residence,7,21);var w=s.Workers[0];var p=s.Town.People[0];p.SettlementDays=3;long old=w.HousingId;long id=w.Id;
            Assert.That(Send(sim,new GameCommand{Kind=CommandKind.Town,EntityId=w.Id,HousingIds={h.Id},Town=new TownCommand{Kind=TownCommandKind.RequestSettlement}}).Status,Is.EqualTo(ReceiptStatus.Accepted));Assert.That(w.HousingId,Is.EqualTo(old));Assert.That(TownPopulation.Permanent(s),Is.Zero);
            sim=Roundtrip(sim);To(sim,400);w=State(sim).Workers.Single(x=>x.Id==id);Assert.That(w.HousingId,Is.EqualTo(h.Id));Assert.That(TownPopulation.Permanent(State(sim)),Is.EqualTo(1));Assert.That(State(sim).Workers.Count,Is.EqualTo(8));
        }
        [Test] public void M2_T13_HouseholdReservationsAreNotPopulation()
        {
            var sim=Start();var s=State(sim);var h=Ready(sim,BuildingKind.Residence,7,21);s.Workers[0].HousingId=h.Id;s.Workers[0].BedSlot=0;s.Town.People[0].Residency=Residency.Permanent;
            var r=Send(sim,new GameCommand{Kind=CommandKind.Town,EntityId=h.Id,Quantity=8,Town=new TownCommand{Kind=TownCommandKind.OrderHouseholdArrival}});Assert.That(r.Status,Is.EqualTo(ReceiptStatus.Accepted));Assert.That(TownPopulation.Permanent(s),Is.EqualTo(1));Assert.That(TownPopulation.Incoming(s),Is.EqualTo(8));sim=Roundtrip(sim);Assert.That(TownPopulation.Incoming(State(sim)),Is.EqualTo(8));
        }
        [Test] public void M2_T13_InboundHouseholdWaitsForActualLastWorkerExit()
        {
            var sim=Start();var s=State(sim);Roads(s);var h=Ready(sim,BuildingKind.Residence,7,21);var w=s.Workers[0];w.HousingId=h.Id;w.BedSlot=0;w.Motion.Cell=h.Access;s.Town.People[0].Residency=Residency.Permanent;
            var receipt=Send(sim,new GameCommand{Kind=CommandKind.Town,EntityId=h.Id,Quantity=4,Town=new TownCommand{Kind=TownCommandKind.OrderHouseholdArrival}});long group=receipt.CreatedIds.Single();To(sim,350);
            Assert.That(s.Town.Passengers.Single(g=>g.Id==group).Stage,Is.EqualTo(PassengerStage.Inbound));s.Town.People[0].Employment=Employment.Leaving;w.Employed=false;To(sim,430);sim=Roundtrip(sim);To(sim,1000);s=State(sim);
            Assert.That(s.Town.Passengers.Single(g=>g.Id==group).Stage,Is.EqualTo(PassengerStage.Completed));Assert.That(TownPopulation.Incoming(s),Is.Zero);Assert.That(s.Town.Houses.Single(x=>x.HouseId==h.Id).ResidentSlots,Is.Empty);
            Assert.That(s.Ledger.Any(l=>l.SourceId==group&&l.Delta>0),Is.False);InvariantChecker.Validate(sim.Config,s,true);
        }
        [Test] public void M2_T13_WalkingHouseholdReturnsWithoutRidingTheEmptyBus()
        {
            var sim=Start();var s=State(sim);Roads(s);var h=Ready(sim,BuildingKind.Residence,7,80);var w=s.Workers[0];w.HousingId=h.Id;w.BedSlot=0;w.Motion.Cell=h.Access;s.Town.People[0].Residency=Residency.Permanent;
            long group=Send(sim,new GameCommand{Kind=CommandKind.Town,EntityId=h.Id,Quantity=4,Town=new TownCommand{Kind=TownCommandKind.OrderHouseholdArrival}}).CreatedIds.Single();To(sim,430);
            Assert.That(s.Town.Passengers.Single(g=>g.Id==group).Stage,Is.EqualTo(PassengerStage.Walking));w.Motion.Cell=s.Buildings.Single(b=>b.Kind==BuildingKind.Camp).Access;w.Motion.Progress=0;w.Motion.Path.Clear();s.Town.People[0].Employment=Employment.Leaving;w.Employed=false;To(sim,600);sim=Roundtrip(sim);To(sim,750);sim=Roundtrip(sim);To(sim,1600);s=State(sim);
            Assert.That(s.Town.Passengers.Single(g=>g.Id==group).Stage,Is.EqualTo(PassengerStage.Cancelled));Assert.That(TownPopulation.Incoming(s),Is.Zero);Assert.That(s.Town.Houses.Single(x=>x.HouseId==h.Id).ResidentSlots,Is.Empty);
        }
        [Test] public void M2_CancelMovingSettlementReturnsToOriginalBed()
        {
            var sim=Start();var h=Ready(sim,BuildingKind.Residence,7,21);var s=State(sim);var w=s.Workers[0];long home=w.HousingId;s.Town.People[0].SettlementDays=3;
            Send(sim,new GameCommand{Kind=CommandKind.Town,EntityId=w.Id,HousingIds={h.Id},Town=new TownCommand{Kind=TownCommandKind.RequestSettlement}});
            Send(sim,new GameCommand{Kind=CommandKind.Town,EntityId=w.Id,Town=new TownCommand{Kind=TownCommandKind.CancelSettlement}});sim=Roundtrip(sim);To(sim,350);s=State(sim);w=s.Workers.Single(x=>x.Id==w.Id);Assert.That(w.HousingId,Is.EqualTo(home));Assert.That(TownPopulation.Permanent(s),Is.Zero);Assert.That(s.Town.People[0].SettlementHouse,Is.Zero);
        }
        [Test] public void M2_CancelHouseholdBeforeBoardingRefundsOnce()
        {
            var sim=Start();var s=State(sim);var h=Ready(sim,BuildingKind.Residence,7,21);s.Workers[0].HousingId=h.Id;s.Workers[0].BedSlot=0;s.Town.People[0].Residency=Residency.Permanent;long before=s.Cash;
            var ordered=Send(sim,new GameCommand{Kind=CommandKind.Town,EntityId=h.Id,Quantity=4,Town=new TownCommand{Kind=TownCommandKind.OrderHouseholdArrival}});
            var cancel=new GameCommand{Kind=CommandKind.Town,EntityId=ordered.CreatedIds[0],Town=new TownCommand{Kind=TownCommandKind.CancelHouseholdArrival}};Assert.That(Send(sim,cancel).Status,Is.EqualTo(ReceiptStatus.Accepted));Assert.That(s.Cash,Is.EqualTo(before));Assert.That(TownPopulation.Incoming(s),Is.Zero);Assert.That(Send(sim,new GameCommand{Kind=CommandKind.Town,EntityId=ordered.CreatedIds[0],Town=new TownCommand{Kind=TownCommandKind.CancelHouseholdArrival}}).Status,Is.EqualTo(ReceiptStatus.Rejected));
        }
        [Test] public void M2_T14_SharedCandidateFlowSlowsBelowMarket()
        {
            var low=Start();Ready(low,BuildingKind.Bunkhouse,10,21);Ready(low,BuildingKind.Bunkhouse,14,21);Send(low,Recruit(12,wage:150));Send(low,Recruit(12,wage:150));
            var fair=Start();Ready(fair,BuildingKind.Bunkhouse,10,21);Ready(fair,BuildingKind.Bunkhouse,14,21);Send(fair,Recruit(12,wage:300));Send(fair,Recruit(12,wage:300));
            long horizon=1000;var lo=State(low).Town.Recruitment.SelectMany(o=>o.Seats).Count(b=>b.CandidateTick<=horizon);var hi=State(fair).Town.Recruitment.SelectMany(o=>o.Seats).Count(b=>b.CandidateTick<=horizon);Assert.That(lo,Is.LessThan(hi));Assert.That(State(fair).Town.Recruitment[1].Seats[0].CandidateTick,Is.GreaterThan(State(fair).Town.Recruitment[0].Seats.Last().CandidateTick));
        }
        [Test] public void M2_T15_WageRateChangeKeepsExactRemainder()
        {
            var sim=Start();To(sim,300);long before=State(sim).Town.People[0].WageNumerator;Send(sim,new GameCommand{Kind=CommandKind.Town,Town=new TownCommand{Kind=TownCommandKind.SetEmploymentWage,Profession=Profession.Universal,Wage=250}});Assert.That(State(sim).Town.People[0].WageNumerator,Is.EqualTo(before+250));sim=Roundtrip(sim);To(sim,600);var s=State(sim);long numerator=172*200+300*250;Assert.That(s.Obligations.Single(o=>o.EntityId==s.Workers[0].Id&&o.Kind==0).Amount,Is.EqualTo(numerator/600));Assert.That(s.Town.People[0].WageNumerator,Is.EqualTo(numerator%600));
        }
        [Test] public void M2_T16_DepartureThresholdIsStrictAndDaily()
        {
            var sim=Start();var s=State(sim);To(sim,1799);var w=s.Workers[0];w.Mood=36;s.Town.People[0].LowDays=2;sim.Step();Assert.That(w.Mood,Is.EqualTo(30));Assert.That(s.Town.People[0].LowDays,Is.Zero);Assert.That(w.Employed,Is.True);
        }
        [Test] public void M2_T19_PopulationRequiredForVictory()
        {
            var sim=Start();var s=State(sim);s.Cash=s.Advance+sim.Config.TargetProfit;s.Delivered=sim.Config.TargetSteel;typeof(Simulation).GetMethod("CheckOutcome",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(sim,null);Assert.That(sim.Result,Is.EqualTo(Outcome.Running));
        }
        [TestCase(false,false,true,0,Outcome.Running)]
        [TestCase(true,true,true,36000,Outcome.Won)]
        [TestCase(true,true,false,36000,Outcome.LostDeadline)]
        [TestCase(false,false,false,0,Outcome.LostInsolvency)]
        public void M2_T19_CompletedTickPredicates(bool finance,bool steel,bool population,long tick,Outcome outcome)
        {
            var sim=Start();var s=State(sim);s.Tick=tick;
            if(finance)s.Cash=s.Advance+sim.Config.TargetProfit;if(steel)s.Delivered=sim.Config.TargetSteel;
            if(population){var house=Ready(sim,BuildingKind.Residence,7,21);var w=s.Workers[0];w.HousingId=house.Id;w.BedSlot=0;s.Town.People[0].Residency=Residency.Permanent;s.Town.Houses.Add(new TownHouse{HouseId=house.Id,ResidentSlots=Enumerable.Range(1,23).ToList()});}
            if(outcome==Outcome.LostInsolvency){s.Cash=-1;s.NegativeTicks=sim.Config.InsolvencyTicks;}
            typeof(Simulation).GetMethod("CheckOutcome",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(sim,null);Assert.That(sim.Result,Is.EqualTo(outcome));
        }
        [Test] public void M2_CommandOnlyCrisisRecoversThenCompletesAllDepartures()
        {
            var crisis=new TownCrisis();int low=100,recovered=0;bool sawLeaving=false;
            while(crisis.Simulation.CurrentTick<TownCrisis.Horizon)
            {
                var tick=crisis.Step();if(new long[]{24030,24630,24777,25230}.Contains(tick.Tick))crisis.Simulation=Roundtrip(crisis.Simulation);
                if(tick.Tick%600!=0)continue;var s=crisis.Simulation.Capture().State;
                if(tick.Tick==16200)low=s.Workers.Min(w=>w.Mood);if(tick.Tick==18600)recovered=s.Workers.Min(w=>w.Mood);
                sawLeaving|=s.Town.People.Any(p=>p.Employment==Employment.Leaving);
            }
            var final=crisis.Simulation.Capture().State;Assert.That(recovered,Is.GreaterThan(low));Assert.That(sawLeaving,Is.True);
            Assert.That(final.Town.Departed.Count,Is.EqualTo(20));Assert.That(TownPopulation.Total(final),Is.Zero);Assert.That(final.Workers,Is.Empty);
            Assert.That(final.Town.Passengers.Where(TownRules.Active),Is.Empty);InvariantChecker.Validate(crisis.Simulation.Config,final,true);
        }
        [Test] public void M2_T17_LeavingReturnsCargoToRecoveryAndExitsByBus()
        {
            var sim=Start();var s=State(sim);Roads(s);var w=s.Workers[0];var p=s.Town.People[0];long id=w.Id;var source=s.Inventories.Single(i=>i.Id==w.ReturnInventoryId||i.OwnerId==w.HousingId);var lot=s.Lots.First(l=>l.InventoryId==source.Id&&l.Resource==Resource.Boards);
            var r=new Reservation{Id=s.NextId++,OwnerId=w.Id,LotId=lot.Id,Resource=lot.Resource,Quantity=1,DestinationInventoryId=w.InventoryId};s.Reservations.Add(r);StockTransactions.CommitTransfer(s,r,()=>s.NextId++);source.Capacity=s.Lots.Where(l=>l.InventoryId==source.Id).Sum(l=>l.Quantity);
            w.ReturnInventoryId=source.Id;w.Task=WorkerTask.Deliver;p.Employment=Employment.Leaving;w.Employed=false;To(sim,500);Assert.That(s.Workers.Any(x=>x.Id==id),Is.False);Assert.That(s.Town.Departed.Count(x=>x.WorkerId==id),Is.EqualTo(1));Assert.That(s.Resources[0].Initial,Is.EqualTo(s.Lots.Where(l=>l.Resource==Resource.Boards).Sum(l=>l.Quantity)));Assert.That(s.Buildings.Any(b=>b.Kind==BuildingKind.RecoveryCache),Is.True);
        }
        [Test] public void M2_T18_LastWorkerTriggersOneHouseholdDeparture()
        {
            var sim=Start();var s=State(sim);Roads(s);var h=Ready(sim,BuildingKind.Residence,7,21);var w=s.Workers[0];w.HousingId=h.Id;w.BedSlot=0;w.Motion.Cell=h.Access;var p=s.Town.People[0];p.Residency=Residency.Permanent;p.Employment=Employment.Leaving;w.Employed=false;s.Town.Houses.Add(new TownHouse{HouseId=h.Id,ResidentSlots={1,2,3,4}});
            To(sim,800);Assert.That(TownPopulation.Permanent(s),Is.Zero);Assert.That(s.Town.Passengers.Count(g=>g.HouseId==h.Id&&g.Outgoing),Is.EqualTo(1));Assert.That(s.Town.Passengers.Single(g=>g.HouseId==h.Id).Stage,Is.EqualTo(PassengerStage.Completed));
        }
        [Test] public void M2_FormatSixRoundtripAndLegacyHashExclusion()
        {
            var sim=Start();var restored=Roundtrip(sim);Assert.That(sim.ComputeLogicalHash(),Is.EqualTo(restored.ComputeLogicalHash()));To(sim,700);To(restored,700);Assert.That(sim.ComputeLogicalHash(),Is.EqualTo(restored.ComputeLogicalHash()));
            var legacy=PresetCatalog.Get("m1-network-v1");Assert.That(System.Text.Encoding.UTF8.GetString(StrictJson.Encode(legacy)).Contains("Town"),Is.False);Assert.That(new Simulation(legacy,1).Capture().State.Town,Is.Null);
        }
        [Test] public void M2_PathCacheReturnsIndependentPathsAndInvalidatesWithTheGraph()
        {
            var sim=Start();var state=State(sim);var config=sim.Config;var start=new CellPos(8,16);var goal=new CellPos(14,16);
            var path=WalkerPathfinder.Find(state,config,start,goal);var original=path.ToArray();path.Clear();
            Assert.That(WalkerPathfinder.Find(state,config,start,goal),Is.EqualTo(original));
            for(int y=0;y<128;y++)state.Cells[y*128+12].Surface=Surface.Water;state.GraphVersion++;
            Assert.That(WalkerPathfinder.Find(state,config,start,goal),Is.Null);
            state.Cells[16*128+12].Surface=Surface.Ground;state.GraphVersion++;
            Assert.That(WalkerPathfinder.Find(state,config,start,goal),Is.EqualTo(original));
        }
        [Test] public void M2_PresentationPathsReuseOnlyIdenticalTerrainAndTopology()
        {
            var config=PresetCatalog.Get("m2-town-v1");var state=new Simulation(config,20261101).Capture().State;
            var start=state.Buildings.Single(b=>b.Kind==BuildingKind.Camp).Access;var goal=state.Buildings.Single(b=>b.Kind==BuildingKind.Gate).Access;
            var path=WalkerPathfinder.Find(state,config,start,goal);Assert.That(path,Is.Not.Null);
            var next=CanonicalStateWriter.Clone(state);Assert.That(WalkerPathfinder.ReuseTownSnapshotPaths(state,next,config),Is.True);
            var independent=WalkerPathfinder.Find(next,config,start,goal);independent.Clear();Assert.That(WalkerPathfinder.Find(state,config,start,goal),Is.EqualTo(path));
            next.Cells[FixedMath.Index(goal)].Surface=Surface.Water;Assert.That(WalkerPathfinder.ReuseTownSnapshotPaths(state,next,config),Is.False);
            Assert.That(WalkerPathfinder.Find(next,config,start,goal),Is.Null);
            next=CanonicalStateWriter.Clone(state);next.GraphVersion++;Assert.That(WalkerPathfinder.ReuseTownSnapshotPaths(state,next,config),Is.False);
            next=CanonicalStateWriter.Clone(state);Assert.That(WalkerPathfinder.ReuseTownSnapshotPaths(state,next,CanonicalStateWriter.Clone(config)),Is.False);
        }
        [Test] public void M2_CompiledSnapshotCopyKeepsEveryByteAndOwnsNestedCollections()
        {
            var sim=TownLoadScenario.Create();var before=sim.ComputeLogicalHash();var source=sim.Capture().State;var bytes=CanonicalStateWriter.Encode(source);
            var copy=CanonicalStateWriter.Clone(source);Assert.That(CanonicalStateWriter.Encode(copy),Is.EqualTo(bytes));
            copy.Workers[0].Motion.Path.Add(new CellPos(1,1));copy.Town.People[0].WageNumerator++;
            copy.Town.Passengers[0].Slots.Clear();copy.Freight.Routes[0].Stops.Clear();copy.Inventories[0].ResourceCaps[0]++;
            Assert.That(CanonicalStateWriter.Encode(source),Is.EqualTo(bytes));Assert.That(sim.ComputeLogicalHash(),Is.EqualTo(before));
            copy.Workers[0].Motion=null;Assert.Throws<InvalidOperationException>(()=>CanonicalStateWriter.Clone(copy));
        }
        [Test] public void M2_OptionalCpuCountersDoNotChangeStateOrRestoration()
        {
            var sim=Start();var restored=Roundtrip(sim);sim.Profile=new TownCpuProfile();
            for(int i=0;i<700;i++){sim.Step();restored.Step();}
            Assert.That(sim.ComputeLogicalHash(),Is.EqualTo(restored.ComputeLogicalHash()));Assert.That(sim.Profile.Steps,Is.EqualTo(700));Assert.That(sim.Profile.Invariants,Is.Positive);
            Assert.That(Roundtrip(sim).ComputeLogicalHash(),Is.EqualTo(sim.ComputeLogicalHash()));
        }
        [Test] public void M2_CanonicalTownCollectionsIgnoreStorageOrder()
        {
            var sim=Start();Ready(sim,BuildingKind.Bunkhouse,10,21);Send(sim,Recruit(4));var snapshot=sim.Capture();snapshot.State.Workers.Reverse();snapshot.State.Buildings.Reverse();snapshot.State.Town.People.Reverse();snapshot.State.Town.Houses.Reverse();snapshot.State.Town.Workplaces.Reverse();snapshot.State.Town.Recruitment.Reverse();
            var restored=Simulation.Restore(sim.Config,snapshot);Assert.That(restored.ComputeLogicalHash(),Is.EqualTo(sim.ComputeLogicalHash()));for(int i=0;i<700;i++){sim.Step();restored.Step();}Assert.That(restored.ComputeLogicalHash(),Is.EqualTo(sim.ComputeLogicalHash()));
        }
        [Test] public void M2_T20_CommandOnlySettlementAndSteelVictory()
        {
            var demo=new TownDemo();
            while(demo.Simulation.Result==Outcome.Running)
            {
                var result=demo.Step();
                if(result.Tick%600==0){var state=demo.Simulation.Capture().State;Console.WriteLine("M2 tick="+state.Tick+" buildings="+state.Buildings.Count(b=>b.Stage==Stage.Ready)+" workers="+state.Workers.Count(w=>w.Employed)+" N="+TownPopulation.Permanent(state)+" V="+state.Delivered+" mood="+state.Workers.Where(w=>w.Employed).Select(w=>w.Mood).DefaultIfEmpty().Min());}
                if(result.Tick==2000)demo.Simulation=Roundtrip(demo.Simulation);
            }
            var s=demo.Simulation.Capture().State;string output="out/M2/evidence/command-demo-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ");Directory.CreateDirectory(output);ReplayStore.Write(Path.Combine(output,"commands.json"),demo.Recording);
            var tape=ReplayStore.Read(File.ReadAllBytes(Path.Combine(output,"commands.json")),demo.Simulation.Config);var replay=new Simulation(demo.Simulation.Config,tape.Seed);
            while(replay.CurrentTick<tape.FinalTick){foreach(var command in tape.Commands.Where(c=>c.TargetTick==replay.CurrentTick+1).OrderBy(c=>c.Sequence))replay.Enqueue(command);replay.Step();}
            Assert.That(replay.ComputeLogicalHash(),Is.EqualTo(demo.Simulation.ComputeLogicalHash()),"Recorded M2 commands must reproduce the full five-resource import and settlement");
            File.WriteAllText(Path.Combine(output,"result.json"),SystemJson.Write(new{passed=s.Outcome==Outcome.Won,tick=s.Tick,s.Outcome,population=TownPopulation.Permanent(s),s.Delivered,s.Cash,hash=CanonicalStateWriter.Hex(demo.Simulation.ComputeLogicalHash())}));
            Assert.That(s.Outcome,Is.EqualTo(Outcome.Won));Assert.That(TownPopulation.Permanent(s),Is.GreaterThanOrEqualTo(24));InvariantChecker.Validate(demo.Simulation.Config,s,true);
        }
        [Test] public void M2_CorruptTownRejectedBeforeInstall()
        {
            var sim=Start();var snap=sim.Capture();snap.State.Town.People.Add(CanonicalStateWriter.Clone(snap.State.Town.People[0]));Assert.Throws<InvalidOperationException>(()=>Simulation.Restore(sim.Config,snap));
            snap=sim.Capture();snap.State.Town.LastServiceDay=100;Assert.Throws<InvalidOperationException>(()=>Simulation.Restore(sim.Config,snap));
            snap=sim.Capture();snap.State.Inventories[0].ResourceCaps=new long[4];Assert.Throws<InvalidOperationException>(()=>Simulation.Restore(sim.Config,snap));
        }
        [Test] public void M2_T22_ThreeHundredWorkersAndSevenHundredResidents()
        {
            var sim=TownLoadScenario.Create();var s=sim.Capture().State;
            Assert.That(s.Workers.Count,Is.EqualTo(300));Assert.That(s.Town.Houses.Sum(h=>h.ResidentSlots.Count),Is.EqualTo(700));Assert.That(TownPopulation.Total(s),Is.EqualTo(1000));Assert.That(TownPopulation.Permanent(s),Is.EqualTo(1000));
            Assert.That(s.Freight.Carriers.Count(c=>c.Class==FreightClass.Train),Is.EqualTo(10));Assert.That(s.Freight.Carriers.Count(c=>c.Class!=FreightClass.Train),Is.EqualTo(60));
            sim=Roundtrip(sim);for(int i=0;i<301;i++)sim.Step();InvariantChecker.Validate(sim.Config,sim.Capture().State,true);
        }
        [Test] public void M2_LoadV5KeepsEveryFreightParkingRowAvailable()
        {
            var sim=TownLoadScenario.Create();var s=sim.Capture().State;var plan=TownLoadParking.Create(s,sim.Config);
            Assert.That(TownLoadScenario.Version,Is.EqualTo("m2-load-v5"));Assert.That(plan.Layouts.Where(x=>s.Buildings.Single(b=>b.Id==x.Key).Kind==BuildingKind.FreightStation).All(x=>x.Value.RowMillimeters==3600),Is.True);Assert.That(plan.Missing,Is.Empty);Assert.That(plan.Cells.Count,Is.GreaterThan(100));
            var measured=TownLoadParking.Create(s,sim.Config).Cells;
            CollectionAssert.AreEquivalent(plan.Cells,measured);
            foreach(var building in s.Buildings.Where(b=>b.Kind==BuildingKind.Residence))Assert.That(plan.Blocks(sim.Config,building.Kind,building.Origin,building.Rotation),Is.False,"home "+building.Id);
            Assert.That(plan.Layouts[s.Buildings.Single(b=>b.Kind==BuildingKind.Gate).Id].RowMillimeters,Is.EqualTo(8000));
            Assert.That(s.Buildings.Single(b=>b.Kind==BuildingKind.FreightStation&&b.Access.Equals(new CellPos(4,11))).Origin,Is.EqualTo(new CellPos(4,10)));
            foreach(var house in s.Buildings.Where(b=>b.Kind==BuildingKind.Residence&&b.Stage==Stage.Ready))
            foreach(var kind in new[]{BuildingKind.Canteen,BuildingKind.Shop,BuildingKind.Clinic})
                Assert.That(s.Buildings.Where(b=>b.Kind==kind).Any(b=>{var path=WalkerPathfinder.Find(s,sim.Config,house.Access,b.Access);return path!=null&&path.Count*4000<=sim.Config.Town.ServiceDistance;}),Is.True,"home "+house.Id+" service "+kind);
        }
        [Test] public void M2_ObligationStillRequiresExactlyOneMatchingDebit()
        {
            var sim=Start();To(sim,600);var original=sim.Capture();var debt=original.State.Obligations.First();
            var missing=CanonicalStateWriter.Clone(original);missing.State.Ledger.Single(e=>e.SourceId==debt.Id&&e.Delta==-debt.Amount).SourceId=0;
            StringAssert.Contains("obligation",Assert.Throws<InvalidOperationException>(()=>Simulation.Restore(sim.Config,missing)).Message);
            var duplicate=CanonicalStateWriter.Clone(original);var s=duplicate.State;s.Ledger.Add(new LedgerEntry{Id=s.NextId++,SourceId=debt.Id,Tick=s.Tick,Kind=7,Delta=-debt.Amount,Before=s.Cash,After=s.Cash-debt.Amount});s.Cash-=debt.Amount;
            StringAssert.Contains("obligation",Assert.Throws<InvalidOperationException>(()=>Simulation.Restore(sim.Config,duplicate)).Message);
        }
        [Test] public void M2_LongJournalsFitTheBoundedTownJsonTokenBudget()
        {
            var state=Start().Capture().State;
            // 16 tokens per entry, two collections. Both counts are valid; the
            // previous shared two-million-token ceiling rejected this shape.
            state.Ledger=Enumerable.Range(1,65000).Select(i=>new LedgerEntry{Id=i}).ToList();
            state.Obligations=Enumerable.Range(1,65000).Select(i=>new Obligation{Id=i}).ToList();
            var bytes=StrictJson.Encode(state);Assert.That(bytes.Length,Is.LessThan(StrictJson.MaximumPayload));
            var parsed=StrictJson.Decode<GameState>(bytes,6);Assert.That(parsed.Ledger.Count,Is.EqualTo(65000));Assert.That(parsed.Obligations.Count,Is.EqualTo(65000));
            Assert.Throws<InvalidDataException>(()=>StrictJson.Decode<GameState>(bytes,5));
            state.Ledger.AddRange(Enumerable.Range(1,537).Select(i=>new LedgerEntry{Id=i}));bytes=StrictJson.Encode(state);
            Assert.Throws<InvalidDataException>(()=>StrictJson.Decode<GameState>(bytes,6));
        }
        [Test] public void M2_SaveSafetyTwentyCyclesFaultsAndCorruptStates()
        {
            string output="out/M2/evidence/save-safety-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ");var result=TownSaveDiagnostics.Run(Start(),output);File.WriteAllText(Path.Combine(output,"io.json"),SystemJson.Write(result));
        }
    }
}
