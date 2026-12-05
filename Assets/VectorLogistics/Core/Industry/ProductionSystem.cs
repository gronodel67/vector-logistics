using System;
using System.Linq;
namespace VectorLogistics.Core
{
    public sealed partial class Simulation
    {
        private void ProgressProduction()
        {
            if(s.Industry!=null){ProgressIndustry();return;}
            foreach(var b in s.Buildings.Where(x=>x.Stage==Stage.Ready && x.ReadyTick<s.Tick && (x.Kind==BuildingKind.Mine||x.Kind==BuildingKind.Steelworks)).OrderBy(x=>x.Id))
            {
                int workers=Math.Min(2,s.Workers.Count(x=>x.Employed && x.Task==WorkerTask.Produce && x.TargetId==b.Id && x.Motion.Path.Count==0 && x.Motion.Cell.Equals(b.Access) && TownCanWork(x)));
                if(workers==0)continue;
                if(b.Kind==BuildingKind.Mine)
                {
                    if(b.JobId==0){if(s.DepositRemaining<2||Free(b.InventoryId,Resource.IronOre)<2)continue;b.JobId=Id();b.JobWork=0;}
                    RecordTownLabor(b.Id,WorkerTask.Produce);b.JobWork=Math.Min(config.MineWork,b.JobWork+workers);if(b.JobWork<config.MineWork)continue;
                    s.DepositRemaining-=2;AddLot(b.InventoryId,Resource.IronOre,2,Origin.OwnExtracted,b.JobId);s.Resources[2].Produced+=2;b.JobId=0;b.JobWork=0;
                }
                else
                {
                    if(b.JobId==0)
                    {
                        long ore=s.Lots.Where(x=>x.InventoryId==b.InventoryId && x.Resource==Resource.IronOre && x.Origin==Origin.OwnExtracted).Sum(x=>x.Quantity-Reserved(x.Id));
                        long coal=s.Lots.Where(x=>x.InventoryId==b.InventoryId && x.Resource==Resource.Coal && x.Origin==Origin.MarketImported).Sum(x=>x.Quantity-Reserved(x.Id));
                        if(ore<2||coal<1||Free(b.InventoryId,Resource.Steel)<1)continue;
                        SteelTransactions.Begin(s,b,Id);Event("ProductionStart",b.Id);
                    }
                    RecordTownLabor(b.Id,WorkerTask.Produce);b.JobWork=Math.Min(config.SteelWork,b.JobWork+workers);if(b.JobWork<config.SteelWork)continue;
                    var receipt=s.Production.Single(x=>x.Id==b.JobId);
                    SteelTransactions.Complete(s,b,receipt,Id);Event("SteelProduced",b.Id);
                }
            }
        }
    }
}
