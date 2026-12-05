using System.Linq;
using NUnit.Framework;
using VectorLogistics.Core;
namespace VectorLogistics.Tests
{
    public sealed class CommandTests
    {
        [Test]public void U03_DuplicatePendingAndAppliedCommandChargesOnce()
        {var sim=TestSessions.Arrived();var cmd=new GameCommand{Sequence=1,TargetTick=131,Kind=CommandKind.OrderGoods,Goods={new GoodsLine{Resource=Resource.Coal,Quantity=1}}};Assert.That(sim.Enqueue(cmd).Status,Is.EqualTo(ReceiptStatus.Queued));Assert.That(sim.Enqueue(cmd).Status,Is.EqualTo(ReceiptStatus.Queued));sim.Step();Assert.That(sim.Enqueue(cmd).Status,Is.EqualTo(ReceiptStatus.Accepted));Assert.That(sim.Capture().State.Cash,Is.EqualTo(696900));cmd.Goods[0].Quantity=2;Assert.That(sim.Enqueue(cmd).Reason,Is.EqualTo(Reason.DuplicateCommandConflict));}
        [Test]public void U03_InvalidPlacementDoesNotChargeOrReserve(){var sim=TestSessions.Arrived();var before=sim.Capture().State;Assert.That(TestSessions.Send(sim,new GameCommand{Kind=CommandKind.PlaceBuilding,Building=BuildingKind.Warehouse,Origin=new CellPos(-1,17)}).Status,Is.EqualTo(ReceiptStatus.Rejected));var after=sim.Capture().State;Assert.That(after.Cash,Is.EqualTo(before.Cash));Assert.That(after.Buildings.Count,Is.EqualTo(before.Buildings.Count));Assert.That(after.Lots.Sum(x=>x.Quantity),Is.EqualTo(before.Lots.Sum(x=>x.Quantity)));}
        [Test]public void U03_PastAndHugeQuantitiesAreRejected(){var sim=TestSessions.Arrived();Assert.That(sim.Enqueue(new GameCommand{Sequence=1,TargetTick=130}).Status,Is.EqualTo(ReceiptStatus.Rejected));Assert.That(sim.Enqueue(new GameCommand{Sequence=2,TargetTick=131,Quantity=long.MaxValue}).Status,Is.EqualTo(ReceiptStatus.Rejected));}
        [Test]public void U03_QueuedPayloadIsCopied(){var sim=TestSessions.Arrived();var c=new GameCommand{Sequence=1,TargetTick=131,Kind=CommandKind.OrderGoods,Goods={new GoodsLine{Resource=Resource.Coal,Quantity=1}}};sim.Enqueue(c);c.Goods[0].Quantity=4096;sim.Step();Assert.That(sim.Capture().State.Orders.Single().Quantity,Is.EqualTo(1));}
    }
}
