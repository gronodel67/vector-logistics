using System;
using System.Collections.Generic;
using System.Linq;
namespace VectorLogistics.Core
{
    public sealed partial class Simulation
    {
        private Inventory CreateInventory(long owner,long capacity,CellPos location,long reservedId=0)
        {
            var inv=new Inventory {Id=reservedId==0?Id():reservedId,OwnerId=owner,Capacity=capacity,Location=location};if(s.Town!=null)inv.ResourceCaps=Enumerable.Repeat(4096L,s.Resources.Length).ToArray();s.Inventories.Add(inv);return inv;
        }
        private Dictionary<long,long[]> assignmentStock;
        private Dictionary<long,long> assignmentTotals;
        private Dictionary<(long,Resource),Lot[]> assignmentLots;
        private Dictionary<long,Inventory> walkingInventories;
        private Dictionary<long,Inventory> assignmentInventories;
        private long Stock(long inventory,Resource resource) {if(assignmentStock!=null)return assignmentStock.TryGetValue(inventory,out var stock)?stock[(int)resource]:0;return s.Lots.Where(x=>x.InventoryId==inventory && x.Resource==resource).Sum(x=>x.Quantity);}
        private long TotalStock(long inventory)=>assignmentTotals!=null?(assignmentTotals.TryGetValue(inventory,out long quantity)?quantity:0):s.Lots.Where(x=>x.InventoryId==inventory).Sum(x=>x.Quantity);
        private long Reserved(long lot) {return s.Reservations.Where(x=>x.LotId==lot).Sum(x=>x.Quantity);}
        private long Free(long inventory,Resource resource)
        {
            var inv=Inventory(inventory);
            long inbound=s.Reservations.Where(x=>x.DestinationInventoryId==inventory).Sum(x=>x.Quantity);
            long reservedResource=s.Reservations.Where(x=>x.DestinationInventoryId==inventory && x.Resource==resource).Sum(x=>x.Quantity);
            long orders=inventory==Gate.InventoryId?s.Orders.Where(x=>x.Kind==OrderKind.Goods && x.Status<OrderStatus.AtGate).SelectMany(x=>x.Goods).Sum(x=>x.Quantity):0;
            var facility=s.Buildings.FirstOrDefault(x=>x.InventoryId==inventory && x.JobId!=0);
            long outputReservation=OutputReservation(config,facility);
            long outputResource=OutputReservation(config,facility,resource);
            return Math.Max(0,Math.Min(inv.Capacity-TotalStock(inventory)-inbound-orders-outputReservation,
                inv.ResourceCaps[(int)resource]-Stock(inventory,resource)-reservedResource-outputResource));
        }
        private Lot AddLot(long inventory,Resource resource,long quantity,Origin origin,long source,long production=0,long parent=0,long reservedId=0)
        {
            if(quantity<=0)throw new InvalidOperationException("SaveInvariantFailed: quantity");
            var lot=new Lot {Id=reservedId==0?Id():reservedId,InventoryId=inventory,Resource=resource,Quantity=quantity,Origin=origin,SourceEventId=source,ProductionId=production,ParentId=parent};
            s.Lots.Add(lot);return lot;
        }
        private Lot Available(long inventory,Resource resource,bool own=false, Building receiver=null)
        {
            return s.Lots.Where(x=>x.InventoryId==inventory && x.Resource==resource && x.Quantity>Reserved(x.Id) && (!own || IndustryRules.Own(s,x)) && (receiver==null || AcceptsFreight(receiver,x))).OrderBy(x=>x.Id).FirstOrDefault();
        }
        private Reservation Reserve(long owner,Lot lot,long destination,long quantity)
        {
            if(lot==null || lot.Quantity-Reserved(lot.Id)<quantity || Free(destination,lot.Resource)<quantity)return null;
            var reservation=new Reservation {Id=Id(),OwnerId=owner,LotId=lot.Id,DestinationInventoryId=destination,Quantity=quantity,Resource=lot.Resource};s.Reservations.Add(reservation);return reservation;
        }
        private Lot CommitTransfer(Reservation reservation)
        {
            return StockTransactions.CommitTransfer(s,reservation,Id);
        }
        private void Release(long reservation) {s.Reservations.RemoveAll(x=>x.Id==reservation);}
        private void Consume(long inventory,Resource resource,long quantity,bool recipe)
        {
            long remaining=quantity;
            foreach(var lot in s.Lots.Where(x=>x.InventoryId==inventory && x.Resource==resource && (s.Industry==null || recipe || IndustryRules.Imported(x))).OrderBy(x=>x.Id).ToArray())
            {
                long amount=Math.Min(remaining,lot.Quantity-Reserved(lot.Id));lot.Quantity-=amount;remaining-=amount;if(lot.Quantity==0)s.Lots.Remove(lot);if(remaining==0)break;
            }
            if(remaining!=0)throw new InvalidOperationException("SaveInvariantFailed: consumption");
            if(recipe)s.Resources[(int)resource].RecipeConsumed=checked(s.Resources[(int)resource].RecipeConsumed+quantity);
            else s.Resources[(int)resource].ConstructionConsumed=checked(s.Resources[(int)resource].ConstructionConsumed+quantity);
        }
        private long Sell(Lot lot,long quantity)
        {
            if(s.Industry!=null)return SellIndustry(lot,quantity);
            if(lot.Resource!=Resource.Steel || lot.Origin!=Origin.OwnProduced || lot.InventoryId!=Gate.InventoryId || quantity<1 || quantity>lot.Quantity)throw new InvalidOperationException("ImportResaleForbidden");
            long receipt=Id();var entry=Credit(checked(quantity*config.SteelSalePrice),4,receipt);
            s.Handovers.Add(new HandoverReceipt {Id=receipt,LotId=lot.Id,ProductionId=lot.ProductionId,Quantity=quantity,Tick=s.Tick,IncomeEventId=entry.Id});
            lot.Quantity-=quantity;if(lot.Quantity==0)s.Lots.Remove(lot);s.Delivered=checked(s.Delivered+quantity);s.Resources[1].Exported=checked(s.Resources[1].Exported+quantity);
            Event("TradeComplete",Gate.Id);return receipt;
        }
    }
}
