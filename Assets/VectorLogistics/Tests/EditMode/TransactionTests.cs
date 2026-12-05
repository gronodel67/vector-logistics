using System;
using System.Linq;
using NUnit.Framework;
using VectorLogistics.Core;
namespace VectorLogistics.Tests
{
    public sealed class TransactionTests
    {
        [Test]public void U03_QueueCapacityRejectionIsIdempotentAfterQueueDrains()
        {
            var sim=new Simulation(PresetCatalog.Get("m0-test-v2"),20261101);
            for(ulong i=1;i<=4096;i++)sim.Enqueue(new GameCommand{Sequence=i,TargetTick=1,Kind=CommandKind.OrderGoods,Goods={new GoodsLine{Resource=Resource.Coal,Quantity=1}}});
            var command=new GameCommand{Sequence=4097,TargetTick=1,Kind=CommandKind.OrderGoods,Goods={new GoodsLine{Resource=Resource.Coal,Quantity=1}}};Assert.That(sim.Enqueue(command).Reason,Is.EqualTo(Reason.SessionCommandLimit));sim.Step();Assert.That(sim.Enqueue(command).Reason,Is.EqualTo(Reason.SessionCommandLimit));Assert.That(sim.Capture().State.Orders.Count,Is.EqualTo(128));
        }
        [Test]public void U03_PolylinePreviewValidatesWholePlanWithoutMutatingState()
        {var sim=TestSessions.Arrived();var hash=sim.ComputeLogicalHash();Assert.That(sim.PreviewRoad(new CellPos(0,16),new CellPos(24,16)),Is.EqualTo(Reason.None));Assert.That(sim.ComputeLogicalHash(),Is.EqualTo(hash));}
        [Test]public void U07_OccupancyCacheCannotCollideWhenOldSitesAreReplaced()
        {
            var sim=TestSessions.Arrived();var field=typeof(Simulation).GetField("s",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);var s=(GameState)field.GetValue(sim);
            var a=new Building{Id=s.NextId++,Kind=BuildingKind.Warehouse,Origin=new CellPos(10,21)};var b=new Building{Id=s.NextId++,Kind=BuildingKind.Warehouse,Origin=new CellPos(14,21)};s.Buildings.Add(a);s.Buildings.Add(b);
            var method=typeof(Simulation).GetMethod("WalkPath",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);method.Invoke(sim,new object[]{new CellPos(8,16),new CellPos(14,16),false});
            s.Buildings.Remove(a);s.Buildings.Remove(b);var replacement=new Building{Id=a.Id+b.Id,Kind=BuildingKind.Warehouse,Origin=new CellPos(10,16)};s.Buildings.Add(replacement);s.NextId=replacement.Id+1;
            var path=(System.Collections.Generic.List<CellPos>)method.Invoke(sim,new object[]{new CellPos(8,16),new CellPos(14,16),false});Assert.That(path,Is.Not.Null);Assert.That(path.Any(p=>PlacementValidator.Footprint(sim.Config,replacement.Kind,replacement.Origin,0).Contains(p)),Is.False);
        }
        [Test]public void U05_ReadyBuildingsAndRoadSitesShareThe64RecordLimit()
        {
            var sim=TestSessions.Arrived();var snapshot=sim.Capture();var s=snapshot.State;
            for(int i=0;i<62;i++){var b=new Building{Id=s.NextId++,Kind=BuildingKind.RecoveryCache,Stage=Stage.Ready,Origin=new CellPos(8,16),Access=new CellPos(8,16)};b.InventoryId=s.NextId++;s.Buildings.Add(b);s.Inventories.Add(new Inventory{Id=b.InventoryId,OwnerId=b.Id,Capacity=128,Location=b.Access});}
            sim=Simulation.Restore(sim.Config,snapshot);long cash=s.Cash;var receipt=TestSessions.Send(sim,new GameCommand{Kind=CommandKind.PlaceRoadPolyline,Cells={new CellPos(0,16),new CellPos(1,16)}});Assert.That(receipt.Status,Is.EqualTo(ReceiptStatus.Rejected));Assert.That(sim.Capture().State.Buildings.Count,Is.EqualTo(64));Assert.That(sim.Capture().State.Cash,Is.EqualTo(cash));
        }
        [Test]public void U04_RepeatedTransferDoesNotMoveTwice()
        {
            var s=new GameState{NextId=10};s.Lots.Add(new Lot{Id=1,InventoryId=2,Quantity=3,Resource=Resource.Coal,Origin=Origin.MarketImported,SourceEventId=1});var r=new Reservation{Id=3,LotId=1,Quantity=1,DestinationInventoryId=4,Resource=Resource.Coal};s.Reservations.Add(r);
            Assert.That(StockTransactions.CommitTransfer(s,r,()=>s.NextId++).Quantity,Is.EqualTo(1));long id=s.NextId;Assert.That(StockTransactions.CommitTransfer(s,r,()=>s.NextId++),Is.Null);Assert.That(s.NextId,Is.EqualTo(id));Assert.That(s.Lots.Sum(x=>x.Quantity),Is.EqualTo(3));Assert.That(s.Lots.Single(x=>x.InventoryId==4).Origin,Is.EqualTo(Origin.MarketImported));
        }
        [Test]public void U09_SharedRecipeRequiresOwnOreAndConsumesExactlyOnce()
        {
            var s=new GameState{NextId=100};var b=new Building{Id=1,InventoryId=2};s.Inventories.Add(new Inventory{Id=2,Capacity=32});s.Lots.Add(new Lot{Id=3,InventoryId=2,Resource=Resource.IronOre,Quantity=2,Origin=Origin.OwnExtracted});s.Lots.Add(new Lot{Id=4,InventoryId=2,Resource=Resource.Coal,Quantity=1,Origin=Origin.MarketImported});
            var job=SteelTransactions.Begin(s,b,()=>s.NextId++);Assert.That(job,Is.Not.Null);Assert.That(s.Lots.Any(x=>x.Resource==Resource.Steel),Is.False);Assert.That(SteelTransactions.Begin(s,b,()=>s.NextId++),Is.Null);
            Assert.That(SteelTransactions.Complete(s,b,job,()=>s.NextId++),Is.True);Assert.That(SteelTransactions.Complete(s,b,job,()=>s.NextId++),Is.False);Assert.That(s.Resources[2].RecipeConsumed,Is.EqualTo(2));Assert.That(s.Resources[3].RecipeConsumed,Is.EqualTo(1));Assert.That(s.Lots.Single().Origin,Is.EqualTo(Origin.OwnProduced));
        }
    }
}
