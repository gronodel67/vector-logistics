using System;
using System.Linq;
namespace VectorLogistics.Core
{
    public static class StockTransactions
    {
        public static Lot CommitTransfer(GameState state,Reservation request,Func<long> nextId)
        {
            if(request==null)return null;
            var reservation=state.Reservations.SingleOrDefault(x=>x.Id==request.Id);if(reservation==null)return null;
            var lot=state.Lots.Single(x=>x.Id==reservation.LotId);
            if(reservation.Quantity<=0 || reservation.Quantity>lot.Quantity)throw new InvalidOperationException("SaveInvariantFailed: transfer");
            var moved=new Lot{Id=nextId(),InventoryId=reservation.DestinationInventoryId,Resource=lot.Resource,Quantity=reservation.Quantity,Origin=lot.Origin,SourceEventId=lot.SourceEventId,ProductionId=lot.ProductionId,ParentId=lot.Id};
            state.Reservations.Remove(reservation);lot.Quantity-=reservation.Quantity;if(lot.Quantity==0)state.Lots.Remove(lot);state.Lots.Add(moved);return moved;
        }
    }
}
