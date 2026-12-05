using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
namespace VectorLogistics.Tests
{
    public sealed class PersistenceTests
    {
        [TestCase(0)][TestCase(49)][TestCase(50)][TestCase(128)][TestCase(129)][TestCase(130)]
        public void I05_EveryStarterBoundarySerializesWithoutRepeatingArrival(int tick)
        {
            var sim=new Simulation(PresetCatalog.Get("m0-test-v2"),20261101);while(sim.CurrentTick<tick)sim.Step();var resumed=EnvelopeRoundtrip(sim);while(sim.CurrentTick<180){sim.Step();resumed.Step();}Assert.That(resumed.ComputeLogicalHash(),Is.EqualTo(sim.ComputeLogicalHash()));var s=resumed.Capture().State;Assert.That(s.Workers.Count,Is.EqualTo(8));Assert.That(s.Vehicles.Count,Is.EqualTo(2));Assert.That(s.Ledger.Count,Is.EqualTo(2));
        }
        private static Simulation EnvelopeRoundtrip(Simulation sim)
        {var dto=new SnapshotDto{Config=sim.Config,State=sim.Capture().State,LogicalHash=CanonicalStateWriter.Hex(sim.ComputeLogicalHash())};var parsed=SaveValidator.Validate(SaveValidator.Envelope(dto),sim.Config);return Simulation.Restore(sim.Config,new LogicalSnapshot{State=parsed.State});}
        [Test]public void I05_PartiallyPaidSalarySerializesAndRepaymentIsNotRepeated()
        {
            var sim=TestSessions.Arrived();var orders=ScenarioCommands.Insolvency().ToList();orders.Last().Goods[0].Quantity=38;orders.First(c=>c.Kind==CommandKind.OrderGoods&&c.Goods[0].Resource==Resource.Coal&&c.Goods[0].Quantity==1).Goods[0].Quantity=2;
            ulong sequence=0;foreach(var c in orders){c.Sequence=++sequence;c.TargetTick=131;sim.Enqueue(c);}sim.Step();Assert.That(sim.Capture().State.Cash,Is.EqualTo(100));while(sim.CurrentTick<600)sim.Step();Assert.That(sim.Capture().State.Obligations.Any(o=>o.Paid>0&&o.Unpaid>0),Is.True);
            var resumed=EnvelopeRoundtrip(sim);for(int i=0;i<1000;i++){sim.Step();resumed.Step();}Assert.That(resumed.ComputeLogicalHash(),Is.EqualTo(sim.ComputeLogicalHash()));
        }
        [Test]public void I05_Negative4199EnvelopeRoundtripPreservesTerminalTick()
        {var d=new ScenarioDriver(PresetCatalog.Get("m0-test-v2"),20261101,"insolvency");while(d.Simulation.CurrentTick<4798)d.Step();var resumed=EnvelopeRoundtrip(d.Simulation);resumed.Step();Assert.That(resumed.CurrentTick,Is.EqualTo(4799));Assert.That(resumed.Result,Is.EqualTo(Outcome.LostInsolvency));}
        [TestCase("carry")][TestCase("frame")][TestCase("goods")][TestCase("bus")][TestCase("truck")][TestCase("service")][TestCase("wip")]
        public void I05_PhysicalPhaseSavePreservesContinuation(string phase)
        {
            var d=new ScenarioDriver(PresetCatalog.Get("m0-endurance-v2"),20261101,"nominal"){ScheduleRoadWork=false};var field=typeof(Simulation).GetField("s",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);bool found=false;
            while(d.Simulation.CurrentTick<10000&&!found)
            {
                d.Step();var s=(GameState)field.GetValue(d.Simulation);
                found=phase=="carry"?s.Workers.Any(w=>w.Task==WorkerTask.Deliver&&s.Lots.Any(l=>l.InventoryId==w.InventoryId)):phase=="frame"?s.Buildings.Any(b=>b.Stage==Stage.Frame&&b.StageWork>0):phase=="goods"?s.Orders.Any(o=>o.Kind==OrderKind.Goods&&o.Status<OrderStatus.AtGate):phase=="bus"?s.Orders.Any(o=>o.Kind==OrderKind.Hire&&o.Status==OrderStatus.Boarding):phase=="truck"?s.Vehicles.Any(v=>v.Kind==VehicleKind.Truck&&v.EdgeId!=0&&v.Motion.Progress>0&&s.Lots.Any(l=>l.InventoryId==v.InventoryId)):phase=="service"?s.Vehicles.Any(v=>v.ReservationId!=0):s.Production.Any(p=>!p.Completed);
            }
            Assert.That(found,Is.True,phase);var resumed=EnvelopeRoundtrip(d.Simulation);for(int i=0;i<1000;i++){d.Simulation.Step();resumed.Step();}Assert.That(resumed.ComputeLogicalHash(),Is.EqualTo(d.Simulation.ComputeLogicalHash()));
        }
        [Test]public void I05_DeadlineMinusOneRoundtripPreservesLossBoundary()
        {var sim=new Simulation(PresetCatalog.Get("m0-test-v2"),20261101);while(sim.CurrentTick<8999)sim.Step();var resumed=EnvelopeRoundtrip(sim);sim.Step();resumed.Step();Assert.That(resumed.Result,Is.EqualTo(Outcome.LostDeadline));Assert.That(resumed.ComputeLogicalHash(),Is.EqualTo(sim.ComputeLogicalHash()));}
        [TestCase(1)][TestCase(2)][TestCase(3)][TestCase(4)][TestCase(5)][TestCase(6)][TestCase(7)][TestCase(8)][TestCase(9)][TestCase(10)][TestCase(11)][TestCase(12)][TestCase(13)][TestCase(14)][TestCase(15)][TestCase(16)][TestCase(17)][TestCase(18)][TestCase(20)]
        public void U14_FaultLeavesOldOrFullyCommittedNew(int fault)
        {
            string root=Path.Combine(Path.GetTempPath(),"vl-m0-tests",Guid.NewGuid().ToString("N"));var sim=TestSessions.Arrived();var store=new SaveStore(root,sim.Config);
            Assert.That(store.SaveAsync("slot",sim.Capture()).Result.Success,Is.True);Assert.That(store.SaveAsync("slot",sim.Capture()).Result.Success,Is.True);var old=sim.ComputeLogicalHash();sim.Step();var newer=sim.ComputeLogicalHash();
            var result=store.SaveAsync("slot",sim.Capture(),new HostMetadata(),checkpoint=>{if(checkpoint==fault)throw new IOException("Injected fault "+fault);}).Result;
            Assert.That(result.Success,Is.False);var loaded=store.ValidateLoadAsync("slot",sim.Config).Result;Assert.That(loaded.Success,Is.True);var actual=loaded.Candidate.ComputeLogicalHash();Assert.That(actual.SequenceEqual(old)||actual.SequenceEqual(newer),Is.True);Assert.That(store.ValidateLoadAsync("slot",sim.Config,true).Result.Success,Is.True);
        }
        [Test]public void U14_CompetingSavesAreSerialized()
        {string root=Path.Combine(Path.GetTempPath(),"vl-m0-tests",Guid.NewGuid().ToString("N"));var sim=TestSessions.Arrived();var store=new SaveStore(root,sim.Config);var first=store.SaveAsync("slot",sim.Capture());sim.Step();var second=store.SaveAsync("slot",sim.Capture());Task.WaitAll(first,second);Assert.That(first.Result.Success&&second.Result.Success,Is.True);Assert.That(store.ValidateLoadAsync("slot",sim.Config).Result.Candidate.ComputeLogicalHash(),Is.EqualTo(sim.ComputeLogicalHash()));}
        [TestCase(151)][TestCase(501)][TestCase(1001)][TestCase(2051)][TestCase(3101)][TestCase(3901)][TestCase(4501)]
        public void I05_SaveAtWorkAndTransportContinuesIdentically(int tick)
        {
            var driver=new ScenarioDriver(PresetCatalog.Get("m0-test-v2"),20261101,"win");while(driver.Simulation.CurrentTick<tick)driver.Step();var snapshot=driver.Simulation.Capture();
            var dto=new SnapshotDto{Config=driver.Simulation.Config,State=snapshot.State,LogicalHash=CanonicalStateWriter.Hex(driver.Simulation.ComputeLogicalHash())};var loaded=SaveValidator.Validate(SaveValidator.Envelope(dto),driver.Simulation.Config);var resumed=Simulation.Restore(driver.Simulation.Config,new LogicalSnapshot{State=loaded.State});
            // Equal completed-tick continuation, with no host clock or graphics inputs.
            for(int i=0;i<100;i++){driver.Simulation.Step();resumed.Step();}Assert.That(driver.Simulation.ComputeLogicalHash(),Is.EqualTo(resumed.ComputeLogicalHash()));
        }
        [Test]public void U14_PendingCommandAndIdempotencySurviveRestore(){var sim=TestSessions.Arrived();var command=new GameCommand{Sequence=1,TargetTick=131,Kind=CommandKind.OrderGoods,Goods={new GoodsLine{Resource=Resource.Coal,Quantity=1}}};sim.Enqueue(command);var restored=Simulation.Restore(sim.Config,sim.Capture());sim.Step();restored.Step();Assert.That(restored.ComputeLogicalHash(),Is.EqualTo(sim.ComputeLogicalHash()));Assert.That(restored.Enqueue(command).Status,Is.EqualTo(ReceiptStatus.Accepted));}
        [Test]public void U14_CanonicalPrefixAndLittleEndianGolden(){Assert.That(CanonicalStateWriter.Hex(CanonicalStateWriter.Encode(0x01020304)),Is.EqualTo("564c4d30484153483104030201"));}
        [Test]public void StrictJsonPreservesIntegerBoundariesWithoutAcceptingCoercion()
        {
            var utf8=System.Text.Encoding.UTF8;
            Assert.That(StrictJson.Decode<ulong>(utf8.GetBytes("18446744073709551615")),Is.EqualTo(ulong.MaxValue));
            Assert.That(StrictJson.Decode<long>(utf8.GetBytes("-9223372036854775808")),Is.EqualTo(long.MinValue));
            foreach(var invalid in new[]{"-1","18446744073709551616","1.0","1e0","\"1\""})
                Assert.Throws<InvalidDataException>(()=>StrictJson.Decode<ulong>(utf8.GetBytes(invalid)),invalid);
        }
    }
}
