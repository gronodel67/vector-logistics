using System.Linq;
using System.Reflection;
using NUnit.Framework;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
namespace VectorLogistics.Tests
{
    public sealed class FinanceBoundaryTests
    {
        // Isolated financial phase inputs; accepted end-to-end traces use commands only.
        private static GameState State(Simulation sim)=>(GameState)typeof(Simulation).GetField("s",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(sim);
        private static void Phase(Simulation sim,string method,params object[] args)=>typeof(Simulation).GetMethod(method,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(sim,args);
        [Test]public void U11_PartialArrearsIncomeDoesNotDebitAgain()
        {
            var sim=TestSessions.Arrived();var s=State(sim);s.Cash=100;Phase(sim,"Oblige",s.Workers[0].Id,200L,0);Assert.That(s.Cash,Is.EqualTo(-100));var debt=s.Obligations.Last();Assert.That(debt.Paid,Is.EqualTo(100));Assert.That(debt.Unpaid,Is.EqualTo(100));
            Phase(sim,"Credit",70L,4,0L);Assert.That(s.Cash,Is.EqualTo(-30));Assert.That(debt.Paid,Is.EqualTo(170));Assert.That(debt.Unpaid,Is.EqualTo(30));Phase(sim,"Credit",50L,4,0L);Assert.That(s.Cash,Is.EqualTo(20));Assert.That(debt.Unpaid,Is.Zero);Assert.That(debt.Paid,Is.EqualTo(200));
        }
        [TestCase(39,100000,Outcome.Running)][TestCase(40,99999,Outcome.Running)][TestCase(40,100000,Outcome.Won)]
        public void U12_BothPredicatesAreRequired(long delivered,long profit,Outcome outcome)
        {var sim=TestSessions.Arrived();var s=State(sim);s.Delivered=delivered;s.Cash=s.Advance+profit;Phase(sim,"CheckOutcome");Assert.That(s.Outcome,Is.EqualTo(outcome));}
        [Test]public void I01_ExactDeadlineHandoverWinsBeforeDeadlineLoss()
        {var d=new ScenarioDriver(PresetCatalog.Get("m0-test-v2"),20261101,"win"){StartDelayTicks=1250};while(d.Simulation.Result==Outcome.Running)d.Step();var s=d.Simulation.Capture().State;Assert.That(s.Outcome,Is.EqualTo(Outcome.Won));Assert.That(s.Tick,Is.EqualTo(9000));Assert.That(s.TerminalDeadlinePredicate,Is.True);Assert.That(s.TerminalVictoryPredicate,Is.True);InvariantChecker.Validate(d.Simulation.Config,s,true);}
        [Test]public void I05_Insolvency4199RestoresAndLosesAt4200()
        {var d=new ScenarioDriver(PresetCatalog.Get("m0-test-v2"),20261101,"insolvency");while(d.Simulation.CurrentTick<4798)d.Step();Assert.That(d.Simulation.Capture().State.NegativeTicks,Is.EqualTo(4199));var sim=Simulation.Restore(d.Simulation.Config,d.Simulation.Capture());d.Step();sim.Step();Assert.That(sim.Result,Is.EqualTo(Outcome.LostInsolvency));Assert.That(sim.ComputeLogicalHash(),Is.EqualTo(d.Simulation.ComputeLogicalHash()));}
    }
}
