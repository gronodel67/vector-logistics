using System.Linq;
namespace VectorLogistics.Core
{
    public sealed partial class Simulation
    {
        private Vehicle CreateVehicle(VehicleKind kind,CellPos position,long reservedId=0,long reservedInventory=0)
        {
            var vehicle=new Vehicle {Id=reservedId==0?Id():reservedId,Kind=kind,Motion=new Motion {Cell=position}};
            vehicle.InventoryId=CreateInventory(vehicle.Id,kind==VehicleKind.Truck?10:0,position,reservedInventory).Id;s.Vehicles.Add(vehicle);return vehicle;
        }
        private Worker CreateWorker(long housing,bool employed,CellPos position,long reservedId=0,long reservedInventory=0,int bedSlot=0)
        {
            var worker=new Worker {Id=reservedId==0?Id():reservedId,HousingId=housing,Employed=employed,Motion=new Motion {Cell=position},Wage=config.Wage,EmployedSinceTick=employed?s.Tick:0,BedSlot=bedSlot};
            worker.InventoryId=CreateInventory(worker.Id,1,position,reservedInventory).Id;s.Workers.Add(worker);
            if(s.Town!=null){worker.Mood=config.Town.InitialMood;worker.Wage=config.Town.MarketWages[0];s.Town.People.Add(new TownWorker{WorkerId=worker.Id,Employment=employed?Employment.Employed:Employment.AwaitingHousing,Presence=employed?Presence.OnMap:Presence.Outside,PlacedTick=employed?s.Tick:0});if(employed)House(housing);}
            return worker;
        }
        private void AdvanceExpedition()
        {
            if(s.ExpeditionState==4)return;
            if(s.Tick<50)return;
            s.ExpeditionProgress=System.Math.Min(32000,s.ExpeditionProgress+400);
            if(s.ExpeditionProgress<32000)return;
            s.ExpeditionState=4;
            for(int i=0;i<8;i++)CreateWorker(Camp.Id,true,Camp.Access,s.StarterReservedIds[i*2],s.StarterReservedIds[i*2+1],i);
            CreateVehicle(VehicleKind.Truck,Camp.Access,s.StarterReservedIds[16],s.StarterReservedIds[17]);CreateVehicle(VehicleKind.Machine,Camp.Access,s.StarterReservedIds[18],s.StarterReservedIds[19]);
            long delivery=s.StarterReservedIds[20];AddLot(Camp.InventoryId,Resource.Boards,20,Origin.StarterImported,delivery,0,0,s.StarterReservedIds[21]);AddLot(Camp.InventoryId,Resource.Steel,8,Origin.StarterImported,delivery,0,0,s.StarterReservedIds[22]);
            s.Resources[0].Initial=20;s.Resources[1].Initial=8;Event("ExpeditionArrived",Camp.Id);
        }
        private void AdvanceOrders()
        {
            foreach(var order in s.Orders.Where(x=>x.DueTick<=s.Tick && x.Status!=OrderStatus.Arrived).OrderBy(x=>x.Id))
            {
                if(order.Kind==OrderKind.Goods)
                {
                    if(order.Status>=OrderStatus.AtGate)continue;
                    order.Status=OrderStatus.AtGate;
                    foreach(var line in order.Goods){AddLot(Gate.InventoryId,line.Resource,line.Quantity,Origin.MarketImported,order.Id);s.Resources[(int)line.Resource].Imports+=line.Quantity;}
                    Event("GoodsArrived",Gate.Id);
                }
                else if(order.Kind==OrderKind.Truck)
                {
                    for(int i=0;i<order.Quantity;i++)order.EntityIds.Add(CreateVehicle(VehicleKind.Truck,Gate.Access).Id);
                    order.Status=OrderStatus.Arrived;Event("TruckArrived",Gate.Id);
                }
                else if(order.Kind==OrderKind.Hire)
                {
                    if(order.Status<OrderStatus.Boarding)
                    {
                        order.Status=OrderStatus.Boarding;
                        for(int i=0;i<order.Quantity;i++)order.EntityIds.Add(CreateWorker(order.ReservedHousingId,false,Gate.Access,0,0,order.ReservedBedSlots[i]).Id);
                    }
                    if(s.Vehicles.Any(x=>x.Kind==VehicleKind.Bus && x.OrderId!=order.Id && x.OrderId!=0))continue;
                    var bus=s.Vehicles.FirstOrDefault(x=>x.Kind==VehicleKind.Bus) ?? CreateVehicle(VehicleKind.Bus,Gate.Access);
                    if(bus.OrderId==0){bus.OrderId=order.Id;bus.TargetId=Camp.Id;bus.Status=VehicleStatus.ToStop;}
                }
            }
        }
    }
}
