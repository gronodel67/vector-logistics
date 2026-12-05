using System.Linq;
using System.Reflection;
using NUnit.Framework;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
namespace VectorLogistics.Tests
{
    public sealed class TransportRecoveryTests
    {
        private static GameState State(Simulation sim)=>(GameState)typeof(Simulation).GetField("s",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(sim);
        private static ScenarioDriver Ready(string phase)
        {
            var d=new ScenarioDriver(PresetCatalog.Get("m0-endurance-v2"),20261101,"nominal"){ScheduleRoadWork=false};
            while(d.Simulation.CurrentTick<10000){d.Step();var s=State(d.Simulation);if(d.NominalStartTick==0)continue;if(phase=="service"?s.Vehicles.Any(v=>v.ReservationId!=0):s.Vehicles.Any(v=>v.Kind==VehicleKind.Truck&&v.EdgeId!=0&&v.Motion.Progress>0&&v.Motion.Progress<3200))return d;}Assert.Fail("Phase not reached: "+phase);return d;
        }
        [Test]public void U07_OccupiedRoadClosesSafelyAndPhysicalRepairRestoresDeliveries()
        {
            var d=Ready("edge");var sim=d.Simulation;var s=State(sim);var truck=s.Vehicles.First(v=>v.Kind==VehicleKind.Truck&&v.EdgeId!=0&&v.Motion.Progress>0&&v.Motion.Progress<3200);var edge=CanonicalStateWriter.Clone(s.Roads.Single(r=>r.Id==truck.EdgeId));
            Assert.That(TestSessions.Send(sim,new GameCommand{Kind=CommandKind.RemoveRoad,EntityId=edge.Id}).Status,Is.EqualTo(ReceiptStatus.Accepted));Assert.That(State(sim).Roads.Any(r=>r.Id==edge.Id&&r.Closing),Is.True);
            for(int i=0;i<600;i++)sim.Step();Assert.That(State(sim).Roads.Any(r=>r.Id==edge.Id),Is.False);Assert.That(State(sim).Vehicles.Any(v=>v.Status==VehicleStatus.WaitingNoPath),Is.True);
            long delivered=State(sim).Delivered;Assert.That(TestSessions.Send(sim,new GameCommand{Kind=CommandKind.PlaceRoadPolyline,Cells={edge.A,edge.B}}).Status,Is.EqualTo(ReceiptStatus.Accepted));for(int i=0;i<3000;i++)sim.Step();
            Assert.That(State(sim).Roads.Any(r=>(r.A.Equals(edge.A)&&r.B.Equals(edge.B))||(r.A.Equals(edge.B)&&r.B.Equals(edge.A))),Is.True);Assert.That(State(sim).Delivered,Is.GreaterThan(delivered));InvariantChecker.Validate(sim.Config,sim.Capture().State,true);
        }
        [TestCase("edge")][TestCase("service")]
        public void U08_ShorterRouteRevisionDuringMotionOrServiceRetainsCargoAndRestores(string phase)
        {
            var d=Ready(phase);var sim=d.Simulation;var s=State(sim);var route=CanonicalStateWriter.Clone(s.Route);route.Stops=route.Stops.Take(2).ToList();route.Stops[0].Operations[0].Quantity=1;
            Assert.That(TestSessions.Send(sim,new GameCommand{Kind=CommandKind.ReplaceRoute,ExpectedRevision=s.Route.Revision,Route=route}).Status,Is.EqualTo(ReceiptStatus.Accepted));var resumed=Simulation.Restore(sim.Config,sim.Capture());for(int i=0;i<1200;i++){sim.Step();resumed.Step();}Assert.That(resumed.ComputeLogicalHash(),Is.EqualTo(sim.ComputeLogicalHash()));InvariantChecker.Validate(sim.Config,sim.Capture().State,true);
        }
    }
}
