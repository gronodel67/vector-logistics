using System.Linq;
using NUnit.Framework;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
namespace VectorLogistics.Tests
{
    public sealed class EndToEndTests
    {
        [Test]public void I01_CommandOnlyCanonicalWinBeforeDeadline(){var s=TestSessions.Win.Simulation.Capture().State;Assert.That(s.Outcome,Is.EqualTo(Outcome.Won));Assert.That(s.Tick,Is.LessThanOrEqualTo(9000));Assert.That(s.Delivered,Is.GreaterThanOrEqualTo(40));Assert.That(s.Cash-s.Advance,Is.GreaterThanOrEqualTo(100000));InvariantChecker.Validate(PresetCatalog.Get("m0-test-v2"),s,true);}
        [TestCase("deadline",9000,Outcome.LostDeadline)][TestCase("insolvency",4799,Outcome.LostInsolvency)]public void I02_I03_SeparateExactLosses(string scenario,long tick,Outcome outcome){var d=new ScenarioDriver(PresetCatalog.Get("m0-test-v2"),20261101,scenario);while(d.Simulation.Result==Outcome.Running)d.Step();var s=d.Simulation.Capture().State;Assert.That(s.Tick,Is.EqualTo(tick));Assert.That(s.Outcome,Is.EqualTo(outcome));Assert.That(s.Delivered,Is.Zero);if(scenario=="insolvency")Assert.That(s.NegativeTicks,Is.EqualTo(4200));}
        [Test]public void U12_TerminalStateCannotBeRevived(){var sim=Simulation.Restore(PresetCatalog.Get("m0-test-v2"),TestSessions.Win.Simulation.Capture());var hash=sim.ComputeLogicalHash();Assert.That(sim.Step().Advanced,Is.False);Assert.That(sim.ComputeLogicalHash(),Is.EqualTo(hash));}
        [Test]public void U09_SteelHasCompleteOwnRecipeReceipts(){var s=TestSessions.Win.Simulation.Capture().State;Assert.That(s.Production.Count,Is.GreaterThanOrEqualTo(40));foreach(var p in s.Production){Assert.That(p.Inputs.Where(x=>x.Resource==Resource.IronOre).Sum(x=>x.Quantity),Is.EqualTo(2));Assert.That(p.Inputs.Single(x=>x.Resource==Resource.Coal).Origin,Is.EqualTo(Origin.MarketImported));}Assert.That(s.Resources[2].RecipeConsumed,Is.EqualTo(s.Resources[1].Produced*2));}
        [Test]public void U08_RepeatedWarehouseStopsAndOwnFilterPersist(){var route=TestSessions.Win.Simulation.Capture().State.Route;Assert.That(route.Stops.Count,Is.EqualTo(7));Assert.That(route.Stops[4].BuildingId,Is.EqualTo(route.Stops[5].BuildingId));Assert.That(route.Stops[5].Operations[0].OwnOnly,Is.True);}
        [Test]public void U08_FullLoadTimeoutRemainsBounded(){var s=TestSessions.Win.Simulation.Capture().State;Assert.That(s.Vehicles.Where(x=>x.Kind==VehicleKind.Truck).All(x=>x.WaitTicks<=600),Is.True);}
        [Test]public void U11_LedgerAndDebtConserveCash(){var s=TestSessions.Win.Simulation.Capture().State;Assert.That(s.Ledger.Sum(x=>x.Delta),Is.EqualTo(s.Cash));Assert.That(s.Obligations.All(x=>x.Paid+x.Unpaid==x.Amount),Is.True);}
    }
}
