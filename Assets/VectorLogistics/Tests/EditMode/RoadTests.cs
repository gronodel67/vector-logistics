using System.Linq;
using NUnit.Framework;
using VectorLogistics.Core;
namespace VectorLogistics.Tests
{
    public sealed class RoadTests
    {
        [Test]public void U07_DiagonalRoadIsAtomicRejection(){var sim=TestSessions.Arrived();long cash=sim.Capture().State.Cash;var receipt=TestSessions.Send(sim,new GameCommand{Kind=CommandKind.PlaceRoadPolyline,Cells={new CellPos(0,16),new CellPos(1,17)}});Assert.That(receipt.Reason,Is.EqualTo(Reason.InvalidPlacement));Assert.That(sim.Capture().State.Cash,Is.EqualTo(cash));}
        [Test]public void U07_DuplicatePolylineEdgeRejectsWholeCommand(){var sim=TestSessions.Arrived();var receipt=TestSessions.Send(sim,new GameCommand{Kind=CommandKind.PlaceRoadPolyline,Cells={new CellPos(0,16),new CellPos(1,16),new CellPos(0,16)}});Assert.That(receipt.Status,Is.EqualTo(ReceiptStatus.Rejected));Assert.That(sim.Capture().State.Roads,Is.Empty);}
        [Test]public void U07_LogicalVehicleAlwaysRemainsOnRoad(){var s=TestSessions.Win.Simulation.Capture().State;foreach(var v in s.Vehicles.Where(x=>x.Kind==VehicleKind.Truck))Assert.That(s.Roads.Any(x=>x.A.Equals(v.Motion.Cell)||x.B.Equals(v.Motion.Cell)),Is.True);}
    }
}
