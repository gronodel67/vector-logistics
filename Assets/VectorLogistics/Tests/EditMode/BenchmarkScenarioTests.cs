using System.Linq;
using NUnit.Framework;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Tests
{
    public sealed class BenchmarkScenarioTests
    {
        [Test]
        public void StagedRunBuildsAWorkingTownAndFreightNetworkAndExercisesRegionalEvents()
        {
            var driver=BenchmarkScenario.Create();
            var simulation=driver.Simulation;
            var initial=simulation.GetSnapshot().State;
            Assert.That(initial.Roads,Is.Empty);
            while(simulation.CurrentTick<BenchmarkScenario.FinalTick&&simulation.Result==Outcome.Running)
            {
                var result=driver.Step();
                if(result.Tick%1200!=0)continue;
                var progress=simulation.GetSnapshot().State;
                TestContext.WriteLine($"{result.Tick}: {progress.Buildings.Count} buildings, {progress.Roads.Count} roads, {progress.Delivered} deliveries, "+
                    string.Join(", ",EventRules.Records(progress.Events).Select(e=>$"{e.Kind}/{e.Phase}")));
            }
            var final=simulation.GetSnapshot().State;
            Assert.That(final.Tick,Is.EqualTo(BenchmarkScenario.FinalTick));
            Assert.That(final.Buildings.Any(site=>site.Kind==BuildingKind.Shop&&site.Stage==Stage.Ready),Is.True);
            Assert.That(final.Buildings.Any(site=>site.Kind==BuildingKind.Residence&&site.Stage==Stage.Ready),Is.True);
            Assert.That(final.Freight.Carriers.Any(carrier=>carrier.Class==FreightClass.Train&&carrier.RouteId!=0),Is.True);
            Assert.That(final.Delivered,Is.GreaterThan(0));
            var completed=EventRules.Records(final.Events).Where(item=>item.Phase==RegionalEventPhase.Completed)
                .Select(item=>item.Kind).ToArray();
            Assert.That(completed,Is.SupersetOf(new[]{RegionalEventKind.Crisis,RegionalEventKind.Fire,RegionalEventKind.Accident}));
            TestContext.WriteLine($"Final {final.Tick}: "+string.Join(", ",EventRules.Records(final.Events)
                .Select(item=>$"{item.Kind}/{item.Phase}/{item.TargetId}")));
        }
    }
}
