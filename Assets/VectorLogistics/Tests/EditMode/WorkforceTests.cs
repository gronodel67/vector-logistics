using System.Linq;
using NUnit.Framework;
using VectorLogistics.Core;
namespace VectorLogistics.Tests
{
    public sealed class WorkforceTests
    {
        [Test]public void U06_StarterBedsReservedBeforeArrival(){var sim=new Simulation(PresetCatalog.Get("m0-test-v2"),1);Assert.That(TestSessions.Send(sim,new GameCommand{Kind=CommandKind.Recruit,Quantity=1}).Reason,Is.EqualTo(Reason.NoHousing));while(sim.CurrentTick<400)sim.Step();Assert.That(sim.Capture().State.Workers.Count,Is.EqualTo(8));}
        [Test]public void U06_StarterTruckSlotReservedBeforeArrival(){var sim=new Simulation(PresetCatalog.Get("m0-test-v2"),1);Assert.That(TestSessions.Send(sim,new GameCommand{Kind=CommandKind.OrderTruck,Quantity=4}).Status,Is.EqualTo(ReceiptStatus.Accepted));Assert.That(TestSessions.Send(sim,new GameCommand{Kind=CommandKind.OrderTruck,Quantity=1}).Reason,Is.EqualTo(Reason.VehicleLimit));while(sim.CurrentTick<400)sim.Step();Assert.That(sim.Capture().State.Vehicles.Count(x=>x.Kind==VehicleKind.Truck),Is.EqualTo(5));}
        [Test]public void U06_ExpeditionArrivesOnceWithPaidKit(){var sim=new Simulation(PresetCatalog.Get("m0-test-v2"),20261101);while(sim.CurrentTick<128)sim.Step();Assert.That(sim.Capture().State.Workers,Is.Empty);sim.Step();var s=sim.Capture().State;Assert.That(s.Workers.Count,Is.EqualTo(8));Assert.That(s.Vehicles.Count,Is.EqualTo(2));Assert.That(s.Cash,Is.EqualTo(700000));Assert.That(s.Resources[0].Initial,Is.EqualTo(20));var restored=Simulation.Restore(sim.Config,sim.Capture());restored.Step();Assert.That(restored.Capture().State.Workers.Count,Is.EqualTo(8));}
        [Test]public void U06_UnfinishedHousingCannotReserveBeds(){var sim=TestSessions.Arrived();TestSessions.Send(sim,new GameCommand{Kind=CommandKind.PlaceBuilding,Building=BuildingKind.Bunkhouse,Origin=new CellPos(10,21),Access=new CellPos(10,20)});Assert.That(TestSessions.Send(sim,new GameCommand{Kind=CommandKind.Recruit,Quantity=1}).Reason,Is.EqualTo(Reason.NoHousing));}
    }
}
