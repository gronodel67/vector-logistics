using System.Linq;
using NUnit.Framework;
using VectorLogistics.Core;
namespace VectorLogistics.Tests
{
    public sealed class ConstructionTests
    {
        [TestCase("site")][TestCase("carrying")][TestCase("committed")][TestCase("frame")]
        public void U05_CancellationAtPhysicalPhasesKeepsStockAndContinuation(string phase)
        {
            var d=new VectorLogistics.Infrastructure.ScenarioDriver(PresetCatalog.Get("m0-test-v2"),20261101,"win");var field=typeof(Simulation).GetField("s",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);long target=0;
            while(d.Simulation.CurrentTick<7000&&target==0)
            {
                d.Step();var s=(GameState)field.GetValue(d.Simulation);
                if(phase=="carrying"){var worker=s.Workers.FirstOrDefault(w=>w.Task==WorkerTask.Deliver&&s.Lots.Any(l=>l.InventoryId==w.InventoryId));if(worker!=null)target=worker.TargetId;}
                else{var b=s.Buildings.FirstOrDefault(x=>x.Kind!=BuildingKind.Camp&&x.Kind!=BuildingKind.Gate&&x.Stage<Stage.Ready&&(phase=="site"?!x.Committed&&x.Work==0:phase=="committed"?x.Committed:x.Stage==Stage.Frame));if(b!=null)target=b.Id;}
            }
            Assert.That(target,Is.GreaterThan(0),phase);var sim=d.Simulation;Assert.That(TestSessions.Send(sim,new GameCommand{Kind=CommandKind.CancelSite,EntityId=target}).Status,Is.EqualTo(ReceiptStatus.Accepted));long cancelledAt=sim.CurrentTick;var resumed=Simulation.Restore(sim.Config,sim.Capture());
            for(int i=0;i<1600;i++){sim.Step();resumed.Step();}Assert.That(resumed.ComputeLogicalHash(),Is.EqualTo(sim.ComputeLogicalHash()));var result=sim.Capture().State;Assert.That(result.Ledger.Any(x=>x.Tick>=cancelledAt&&x.Delta>0),Is.False);Assert.That(result.Resources[0].Lost+result.Resources[1].Lost,Is.Zero);InvariantChecker.Validate(sim.Config,result,true);
        }
        [Test]public void U05_NoWorkersBeforeExpeditionMeansNoLabor(){var sim=new Simulation(PresetCatalog.Get("m0-test-v2"),1);TestSessions.Send(sim,new GameCommand{Kind=CommandKind.PlaceBuilding,Building=BuildingKind.Warehouse,Origin=new CellPos(10,17),Access=new CellPos(10,16)});for(int i=0;i<100;i++)sim.Step();Assert.That(sim.Capture().State.Buildings.Single(x=>x.Kind==BuildingKind.Warehouse).Work,Is.Zero);}
        [Test]public void U05_CancelRetainsUncommittedPhysicalGoodsAndNoCashRefund(){var sim=TestSessions.Arrived();var receipt=TestSessions.Send(sim,new GameCommand{Kind=CommandKind.PlaceBuilding,Building=BuildingKind.Warehouse,Origin=new CellPos(10,17),Access=new CellPos(10,16)});for(int i=0;i<80;i++)sim.Step();long cash=sim.Capture().State.Cash;TestSessions.Send(sim,new GameCommand{Kind=CommandKind.CancelSite,EntityId=receipt.CreatedIds.Single()});for(int i=0;i<200;i++)sim.Step();var s=sim.Capture().State;Assert.That(s.Cash,Is.EqualTo(cash));Assert.That(s.Resources[0].ConstructionConsumed+s.Lots.Where(x=>x.Resource==Resource.Boards).Sum(x=>x.Quantity),Is.EqualTo(20));InvariantChecker.Validate(sim.Config,s,true);}
    }
}
