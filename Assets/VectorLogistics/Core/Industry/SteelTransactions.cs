using System;
using System.Linq;
namespace VectorLogistics.Core
{
    // Shared by playable production and the separately bounded forecast workload.
    public static class SteelTransactions
    {
        public static ProductionReceipt Begin(GameState state,Building facility,Func<long> id)
        {
            long Available(Resource r,Origin origin)=>state.Lots.Where(x=>x.InventoryId==facility.InventoryId && x.Resource==r && x.Origin==origin).Sum(x=>x.Quantity-state.Reservations.Where(v=>v.LotId==x.Id).Sum(v=>v.Quantity));
            if(facility.JobId!=0 || Available(Resource.IronOre,Origin.OwnExtracted)<2 || Available(Resource.Coal,Origin.MarketImported)<1)return null;
            var job=new ProductionReceipt{Id=id(),BuildingId=facility.Id,OreQuantity=2,CoalQuantity=1,SteelQuantity=1};
            job.WipInventoryId=id();state.Inventories.Add(new Inventory{Id=job.WipInventoryId,OwnerId=job.Id,Capacity=3,Location=facility.Access});
            if(state.Town!=null)state.Inventories[state.Inventories.Count-1].ResourceCaps=new long[]{4096,4096,4096,4096,0,0};
            foreach(var resource in new[]{Resource.IronOre,Resource.Coal})
            {
                long need=resource==Resource.IronOre?2:1;
                foreach(var input in state.Lots.Where(x=>x.InventoryId==facility.InventoryId && x.Resource==resource && x.Origin==(resource==Resource.IronOre?Origin.OwnExtracted:Origin.MarketImported)).OrderBy(x=>x.Id).ToArray())
                {
                    long amount=Math.Min(need,input.Quantity-state.Reservations.Where(x=>x.LotId==input.Id).Sum(x=>x.Quantity));if(amount==0)continue;
                    job.Inputs.Add(new InputPortion{LotId=input.Id,Quantity=amount,Resource=resource,Origin=input.Origin});
                    if(resource==Resource.IronOre && job.OreLotId==0)job.OreLotId=input.Id;if(resource==Resource.Coal)job.CoalLotId=input.Id;
                    var request=new Reservation{Id=id(),OwnerId=job.Id,LotId=input.Id,DestinationInventoryId=job.WipInventoryId,Quantity=amount,Resource=resource};state.Reservations.Add(request);StockTransactions.CommitTransfer(state,request,id);need-=amount;if(need==0)break;
                }
            }
            state.Production.Add(job);facility.JobId=job.Id;facility.JobWork=0;return job;
        }
        public static bool Complete(GameState state,Building facility,ProductionReceipt job,Func<long> id)
        {
            if(job.Completed || facility.JobId!=job.Id)return false;
            var inputs=state.Lots.Where(x=>x.InventoryId==job.WipInventoryId).ToArray();
            if(inputs.Where(x=>x.Resource==Resource.IronOre && x.Origin==Origin.OwnExtracted).Sum(x=>x.Quantity)!=2 || inputs.Where(x=>x.Resource==Resource.Coal && x.Origin==Origin.MarketImported).Sum(x=>x.Quantity)!=1)throw new InvalidOperationException("SaveInvariantFailed: recipe inputs");
            foreach(var input in inputs){state.Resources[(int)input.Resource].RecipeConsumed+=input.Quantity;state.Lots.Remove(input);}
            state.Lots.Add(new Lot{Id=id(),InventoryId=facility.InventoryId,Resource=Resource.Steel,Quantity=1,Origin=Origin.OwnProduced,SourceEventId=job.Id,ProductionId=job.Id});state.Resources[1].Produced++;
            job.Completed=true;state.Inventories.RemoveAll(x=>x.Id==job.WipInventoryId);job.WipInventoryId=0;facility.JobId=0;facility.JobWork=0;return true;
        }
    }
}
