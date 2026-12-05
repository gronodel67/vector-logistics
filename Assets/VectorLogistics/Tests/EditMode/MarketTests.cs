using System.Linq;
using NUnit.Framework;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
namespace VectorLogistics.Tests
{
    public sealed class MarketTests
    {
        [Test]public void U10_BundleHasSingleShippingAndDelayedGateArrival(){var sim=TestSessions.Arrived();TestSessions.Send(sim,ScenarioCommands.Setup().First());var s=sim.Capture().State;Assert.That(s.Cash,Is.EqualTo(579600));Assert.That(s.Orders.Count,Is.EqualTo(1));Assert.That(s.Orders[0].DueTick,Is.EqualTo(281));Assert.That(s.Resources[3].Imports,Is.Zero);while(sim.CurrentTick<281)sim.Step();s=sim.Capture().State;Assert.That(s.Resources[3].Imports,Is.EqualTo(40));long gate=s.Buildings.Single(x=>x.Kind==BuildingKind.Gate).InventoryId;Assert.That(s.Lots.Where(x=>x.InventoryId==gate).Sum(x=>x.Quantity),Is.EqualTo(104));}
        [Test]public void U10_ImportedSteelCannotBeSold(){var sim=TestSessions.Arrived();TestSessions.Send(sim,new GameCommand{Kind=CommandKind.OrderGoods,Goods={new GoodsLine{Resource=Resource.Steel,Quantity=1}}});while(sim.CurrentTick<281)sim.Step();var s=sim.Capture().State;var lot=s.Lots.Single(x=>x.Origin==Origin.MarketImported);var receipt=TestSessions.Send(sim,new GameCommand{Kind=CommandKind.SellAtGate,EntityId=lot.Id,Quantity=1});Assert.That(receipt.Reason,Is.EqualTo(Reason.ImportResaleForbidden));Assert.That(sim.Capture().State.Delivered,Is.Zero);}
        [Test]public void U10_TruckLimitIncludesPaidOrders(){var sim=TestSessions.Arrived();Assert.That(TestSessions.Send(sim,new GameCommand{Kind=CommandKind.OrderTruck,Quantity=4}).Status,Is.EqualTo(ReceiptStatus.Accepted));Assert.That(TestSessions.Send(sim,new GameCommand{Kind=CommandKind.OrderTruck,Quantity=1}).Reason,Is.EqualTo(Reason.VehicleLimit));}
        [Test]public void U10_UnaffordableOrderIsAtomic(){var sim=TestSessions.Arrived();var before=sim.Capture().State;var receipt=TestSessions.Send(sim,new GameCommand{Kind=CommandKind.OrderGoods,Goods={new GoodsLine{Resource=Resource.Steel,Quantity=4096}}});var after=sim.Capture().State;Assert.That(receipt.Reason,Is.EqualTo(Reason.InsufficientCash));Assert.That(after.Cash,Is.EqualTo(before.Cash));Assert.That(after.NextId,Is.EqualTo(before.NextId));Assert.That(after.Orders,Is.Empty);}
    }
}
