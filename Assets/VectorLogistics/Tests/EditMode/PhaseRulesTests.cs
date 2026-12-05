using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using VectorLogistics.Core;
namespace VectorLogistics.Tests
{
    // Isolated phase fixtures deliberately control inputs. Accepted playthroughs
    // continue to use paid commands only.
    public sealed class PhaseRulesTests
    {
        private static GameState State(Simulation sim)=>(GameState)typeof(Simulation).GetField("s",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(sim);
        private static object Phase(Simulation sim,string name,params object[] args)=>typeof(Simulation).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(sim,args);
        private static Building Facility(GameState s,BuildingKind kind,Stage stage=Stage.Ready)
        {var b=new Building{Id=s.NextId++,Kind=kind,Stage=stage,Access=new CellPos(8,16),ReadyTick=0};b.InventoryId=s.NextId++;s.Buildings.Add(b);s.Inventories.Add(new Inventory{Id=b.InventoryId,OwnerId=b.Id,Capacity=100,Location=b.Access});return b;}
        private static void Lot(GameState s,long inv,Resource r,long qty,Origin origin=Origin.MarketImported)
        {s.Lots.Add(new Lot{Id=s.NextId++,InventoryId=inv,Resource=r,Quantity=qty,Origin=origin,SourceEventId=1});}
        private static void Workers(GameState s,Building b,int count,WorkerTask task)
        {foreach(var w in s.Workers)w.Task=WorkerTask.Idle;for(int i=0;i<count;i++){var w=s.Workers[i];w.Task=task;w.TargetId=b.Id;w.Motion.Cell=b.Access;w.Motion.Path.Clear();}}
        [TestCase(0,false,0)][TestCase(1,false,1)][TestCase(2,false,2)][TestCase(4,false,4)][TestCase(5,false,4)]
        [TestCase(0,true,0)][TestCase(1,true,2)][TestCase(2,true,4)][TestCase(4,true,8)][TestCase(8,true,8)]
        public void U05_ArrivedBuilderScalingAndMachineCap(int count,bool machine,int expected)
        {
            var sim=TestSessions.Arrived();var s=State(sim);var b=Facility(s,BuildingKind.Warehouse,Stage.Site);Workers(s,b,count,WorkerTask.Build);
            Lot(s,b.InventoryId,Resource.Boards,20);Lot(s,b.InventoryId,Resource.Steel,8);var m=s.Vehicles.Single(x=>x.Kind==VehicleKind.Machine);m.TargetId=machine?b.Id:0;m.Motion.Cell=b.Access;m.Motion.Path.Clear();
            Phase(sim,"ProgressConstruction");Assert.That(b.Work,Is.EqualTo(expected));Assert.That(b.Committed,Is.EqualTo(expected>0));
        }
        [Test]public void U05_MissingMaterialsAndTravellingBuildersProduceNoWork()
        {
            var sim=TestSessions.Arrived();var s=State(sim);var b=Facility(s,BuildingKind.Warehouse,Stage.Site);Workers(s,b,4,WorkerTask.Build);Phase(sim,"ProgressConstruction");Assert.That(b.Work,Is.Zero);
            Lot(s,b.InventoryId,Resource.Boards,20);Lot(s,b.InventoryId,Resource.Steel,8);foreach(var w in s.Workers.Where(x=>x.TargetId==b.Id))w.Motion.Path.Add(b.Access);Phase(sim,"ProgressConstruction");Assert.That(b.Work,Is.Zero);Assert.That(b.Committed,Is.False);
        }
        [TestCase(1,40)][TestCase(2,20)]public void U09_MineProducesAtWorkBoundaryAndStopsAtDepletion(int workers,int ticks)
        {
            var sim=TestSessions.Arrived();var s=State(sim);var b=Facility(s,BuildingKind.Mine);Workers(s,b,workers,WorkerTask.Produce);s.DepositRemaining=2;
            for(int i=1;i<ticks;i++)Phase(sim,"ProgressProduction");Assert.That(s.Lots.Any(x=>x.InventoryId==b.InventoryId),Is.False);Phase(sim,"ProgressProduction");Assert.That(s.Lots.Where(x=>x.InventoryId==b.InventoryId).Sum(x=>x.Quantity),Is.EqualTo(2));Assert.That(s.DepositRemaining,Is.Zero);
            for(int i=0;i<100;i++)Phase(sim,"ProgressProduction");Assert.That(s.Lots.Where(x=>x.InventoryId==b.InventoryId).Sum(x=>x.Quantity),Is.EqualTo(2));
        }
        [TestCase(0,40)][TestCase(2,0)]public void U09_MineNeedsLaborAndOutputCapacity(int workers,int capacity)
        {var sim=TestSessions.Arrived();var s=State(sim);var b=Facility(s,BuildingKind.Mine);Workers(s,b,workers,WorkerTask.Produce);s.Inventories.Single(x=>x.Id==b.InventoryId).Capacity=capacity;for(int i=0;i<100;i++)Phase(sim,"ProgressProduction");Assert.That(b.JobId,Is.Zero);Assert.That(s.Lots.Any(x=>x.InventoryId==b.InventoryId),Is.False);Assert.That(s.DepositRemaining,Is.EqualTo(10000));}
        [TestCase(1,80)][TestCase(2,40)]public void U09_SteelReservesOutputAndDoesNotCompleteEarly(int workers,int ticks)
        {
            var sim=TestSessions.Arrived();var s=State(sim);var b=Facility(s,BuildingKind.Steelworks);Workers(s,b,workers,WorkerTask.Produce);s.Inventories.Single(x=>x.Id==b.InventoryId).ResourceCaps[(int)Resource.Steel]=1;Lot(s,b.InventoryId,Resource.IronOre,2,Origin.OwnExtracted);Lot(s,b.InventoryId,Resource.Coal,1);
            Phase(sim,"ProgressProduction");Assert.That((long)Phase(sim,"Free",b.InventoryId,Resource.Steel),Is.Zero);for(int i=1;i<ticks-1;i++)Phase(sim,"ProgressProduction");Assert.That(s.Lots.Any(x=>x.InventoryId==b.InventoryId&&x.Resource==Resource.Steel),Is.False);Phase(sim,"ProgressProduction");Assert.That(s.Lots.Single(x=>x.InventoryId==b.InventoryId).Quantity,Is.EqualTo(1));Assert.That(s.Production.Single().Completed,Is.True);
        }
        private static Vehicle Truck(GameState s,Building b,int operation,long age)
        {var v=new Vehicle{Id=s.NextId++,Kind=VehicleKind.Truck,Assigned=true,ParkedAt=b.Id,BaySlot=operation,FirstWaitingTick=age,OperationIndex=operation,RouteRevision=s.Route.Revision,Motion=new Motion{Cell=b.Access}};v.InventoryId=s.NextId++;s.Inventories.Add(new Inventory{Id=v.InventoryId,OwnerId=v.Id,Capacity=10,Location=b.Access});s.Vehicles.Add(v);return v;}
        private static void Route(GameState s,Building b,params RouteOperation[] ops)
        {s.Route=new Route{Id=s.NextId++,Enabled=true,Revision=1,Stops={new RouteStop{Id=s.NextId++,BuildingId=b.Id,Operations=ops.ToList()}}};foreach(var v in s.Vehicles)v.Assigned=false;}
        [TestCase(0,5)][TestCase(1,7)]public void U08_FullLoadTimesOutWithEmptyOrPartialRetainedCargo(int stock,int departTick)
        {
            var sim=TestSessions.Arrived();var s=State(sim);var b=Facility(s,BuildingKind.Warehouse);Route(s,b,new RouteOperation{Kind=OperationKind.Load,Resource=Resource.Coal,Quantity=2,Wait=WaitMode.FullRequested,Timeout=5});var v=Truck(s,b,0,1);if(stock>0)Lot(s,b.InventoryId,Resource.Coal,stock);
            for(int i=1;i<departTick;i++){Phase(sim,"ProcessCargo");Assert.That(v.Status,Is.Not.EqualTo(VehicleStatus.WaitingToDepart),"departed early at "+i);}Phase(sim,"ProcessCargo");Assert.That(v.Status,Is.EqualTo(VehicleStatus.WaitingToDepart));Assert.That(v.ParkedAt,Is.EqualTo(b.Id));Assert.That(s.Lots.Where(x=>x.InventoryId==v.InventoryId).Sum(x=>x.Quantity),Is.EqualTo(stock));
        }
        [Test]public void U08_ExistingUnitPermitCannotBePreemptedByNewlyUnblockedOlderTruck()
        {
            var sim=TestSessions.Arrived();var s=State(sim);var b=Facility(s,BuildingKind.Warehouse);Route(s,b,new RouteOperation{Resource=Resource.Coal,Quantity=2},new RouteOperation{Resource=Resource.IronOre,Quantity=2});var older=Truck(s,b,0,1);var active=Truck(s,b,1,2);Lot(s,b.InventoryId,Resource.Coal,1);Lot(s,b.InventoryId,Resource.IronOre,1,Origin.OwnExtracted);var ore=s.Lots.Single(x=>x.InventoryId==b.InventoryId&&x.Resource==Resource.IronOre);
            var reservation=new Reservation{Id=s.NextId++,OwnerId=active.Id,LotId=ore.Id,DestinationInventoryId=active.InventoryId,Quantity=1,Resource=Resource.IronOre};s.Reservations.Add(reservation);active.ReservationId=reservation.Id;active.ServiceTicks=1;active.EffectiveTarget=2;
            Phase(sim,"ProcessCargo");Assert.That(active.ReservationId,Is.Zero);Assert.That(older.ReservationId,Is.Zero);Assert.That(s.Lots.Where(x=>x.InventoryId==active.InventoryId).Sum(x=>x.Quantity),Is.EqualTo(1));Assert.That(older.WaitTicks,Is.Zero);
        }
        [Test]public void U08_FullResourceDestinationReleasesPermitForProgressCapableUnload()
        {
            var sim=TestSessions.Arrived();var s=State(sim);var b=Facility(s,BuildingKind.Warehouse);Route(s,b,new RouteOperation{Kind=OperationKind.Unload,Resource=Resource.Coal},new RouteOperation{Kind=OperationKind.Unload,Resource=Resource.IronOre});var blocked=Truck(s,b,0,1);var moving=Truck(s,b,1,2);Lot(s,blocked.InventoryId,Resource.Coal,1);Lot(s,moving.InventoryId,Resource.IronOre,1,Origin.OwnExtracted);s.Inventories.Single(x=>x.Id==b.InventoryId).ResourceCaps[(int)Resource.Coal]=0;
            Phase(sim,"ProcessCargo");Assert.That(blocked.Status,Is.EqualTo(VehicleStatus.WaitingDestinationFull));Assert.That(blocked.ReservationId,Is.Zero);Assert.That(moving.ReservationId,Is.Not.Zero);Phase(sim,"ProcessCargo");Assert.That(s.Lots.Where(x=>x.InventoryId==b.InventoryId&&x.Resource==Resource.IronOre).Sum(x=>x.Quantity),Is.EqualTo(1));Assert.That(s.Lots.Where(x=>x.InventoryId==blocked.InventoryId).Sum(x=>x.Quantity),Is.EqualTo(1));
        }
        [Test]public void U07_NodePermitStaysHeldWhileAnotherTruckApproachesAcrossTicks()
        {
            var sim=TestSessions.Arrived();var s=State(sim);var b=Facility(s,BuildingKind.Warehouse);Route(s,b,new RouteOperation{Resource=Resource.Coal});var first=Truck(s,b,0,1);var waiting=Truck(s,b,0,2);
            first.ParkedAt=waiting.ParkedAt=0;first.BaySlot=waiting.BaySlot=-1;first.TargetId=waiting.TargetId=b.Id;
            first.Motion.Cell=new CellPos(7,16);waiting.Motion.Cell=new CellPos(8,15);first.Motion.Path.Add(b.Access);waiting.Motion.Path.Add(b.Access);
            var a=new RoadEdge{Id=s.NextId++,A=first.Motion.Cell,B=b.Access};var c=new RoadEdge{Id=s.NextId++,A=waiting.Motion.Cell,B=b.Access};s.Roads.Add(a);s.Roads.Add(c);first.EdgeId=a.Id;first.Motion.Progress=800;
            Phase(sim,"MoveVehicles");Assert.That(first.Motion.Progress,Is.GreaterThan(800));Assert.That(waiting.EdgeId,Is.Zero);Assert.That(waiting.Motion.Progress,Is.Zero);Assert.That(waiting.Status,Is.EqualTo(VehicleStatus.WaitingLane));
        }
        [Test]public void U07_FollowerCannotEnterOccupiedExitNodeBehindStoppedTruck()
        {
            var sim=TestSessions.Arrived();var s=State(sim);var b=Facility(s,BuildingKind.Warehouse);Route(s,b,new RouteOperation{Resource=Resource.Coal});var stopped=Truck(s,b,0,1);var follower=Truck(s,b,0,2);
            stopped.ParkedAt=follower.ParkedAt=0;stopped.BaySlot=follower.BaySlot=-1;stopped.TargetId=follower.TargetId=b.Id;
            stopped.Motion.Cell=new CellPos(1,16);stopped.Motion.Path.Add(new CellPos(2,16));follower.Motion.Cell=new CellPos(0,16);follower.Motion.Path.Add(stopped.Motion.Cell);
            s.Roads.Add(new RoadEdge{Id=s.NextId++,A=follower.Motion.Cell,B=stopped.Motion.Cell});
            Phase(sim,"MoveVehicles");Assert.That(stopped.Status,Is.EqualTo(VehicleStatus.WaitingNoPath));Assert.That(follower.EdgeId,Is.Zero);Assert.That(follower.Motion.Progress,Is.Zero);Assert.That(follower.Status,Is.EqualTo(VehicleStatus.WaitingLane));
        }
        [Test]public void U07_OpposingVehiclesCanLeaveAdjacentNodesOnSeparateLanes()
        {
            var sim=TestSessions.Arrived();var s=State(sim);var b=Facility(s,BuildingKind.Warehouse);Route(s,b,new RouteOperation{Resource=Resource.Coal});s.Route.Stops[0].BuildingId=s.Buildings.Single(x=>x.Kind==BuildingKind.Gate).Id;s.Route.Stops.Add(new RouteStop{Id=s.NextId++,BuildingId=b.Id,Operations={new RouteOperation{Resource=Resource.Coal}}});var west=Truck(s,b,0,1);var east=Truck(s,b,0,2);west.ParkedAt=east.ParkedAt=0;west.BaySlot=east.BaySlot=-1;east.StopIndex=1;
            west.Motion.Cell=new CellPos(2,16);west.Motion.Path.Add(new CellPos(1,16));east.Motion.Cell=new CellPos(1,16);east.Motion.Path.Add(new CellPos(2,16));var edge=new RoadEdge{Id=s.NextId++,A=west.Motion.Cell,B=east.Motion.Cell};s.Roads.Add(edge);Phase(sim,"MoveVehicles");Assert.That(west.EdgeId,Is.EqualTo(edge.Id));Assert.That(east.EdgeId,Is.EqualTo(edge.Id));Assert.That(west.Motion.Progress,Is.EqualTo(800));Assert.That(east.Motion.Progress,Is.EqualTo(800));
        }
        [Test]public void U07_ParkedDepartureRetainsBayUntilIncomingNodePermitClears()
        {
            var sim=TestSessions.Arrived();var s=State(sim);var b=Facility(s,BuildingKind.Warehouse);b.Access=new CellPos(18,16);Route(s,b,new RouteOperation{Resource=Resource.Coal});s.Route.Stops[0].BuildingId=s.Buildings.Single(x=>x.Kind==BuildingKind.Gate).Id;s.Route.Stops.Add(new RouteStop{Id=s.NextId++,BuildingId=b.Id,Operations={new RouteOperation{Resource=Resource.Coal}}});var leaving=Truck(s,b,0,1);leaving.Status=VehicleStatus.WaitingToDepart;leaving.Motion.Path.Add(new CellPos(17,16));var incoming=Truck(s,b,0,2);incoming.StopIndex=1;incoming.ParkedAt=0;incoming.BaySlot=-1;incoming.Motion.Cell=new CellPos(19,16);incoming.Motion.Path.Add(b.Access);incoming.Motion.Progress=800;
            var edge=new RoadEdge{Id=s.NextId++,A=incoming.Motion.Cell,B=b.Access};s.Roads.Add(edge);incoming.EdgeId=edge.Id;s.Roads.Add(new RoadEdge{Id=s.NextId++,A=b.Access,B=new CellPos(17,16)});Phase(sim,"MoveVehicles");Assert.That(leaving.ParkedAt,Is.EqualTo(b.Id));Assert.That(leaving.EdgeId,Is.Zero);Assert.That(leaving.Status,Is.EqualTo(VehicleStatus.WaitingToDepart));Assert.That(incoming.Motion.Progress,Is.EqualTo(1600));
        }
    }
}
