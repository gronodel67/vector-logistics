using System;
using System.Linq;
namespace VectorLogistics.Core
{
    public sealed partial class Simulation
    {
        private void ProgressConstruction() => ProgressConstructionWithPresentation(null);

        private void ProgressConstructionWithPresentation(TickResult presentation)
        {
            foreach(var b in s.Buildings.Where(x=>x.Stage<Stage.Ready).OrderBy(x=>x.Id).ToArray())
            {
                if(EventRules.ClosedSite(s,config,b))continue;
                int builders=s.Workers.Count(x=>x.Employed && x.Task==WorkerTask.Build && x.TargetId==b.Id && x.Motion.Path.Count==0 && x.Motion.Cell.Equals(b.Access) && TownCanWork(x));
                if(builders==0 || !MaterialReady(b))continue;
                if(!b.Committed)
                {
                    Consume(b.InventoryId,Resource.Boards,StageMaterial(b,Resource.Boards),false);Consume(b.InventoryId,Resource.Steel,StageMaterial(b,Resource.Steel),false);b.Committed=true;
                }
                var def=config.Definition(b.Kind);long stageTarget=b.Stage==Stage.Site?(def.Work+1)/2:def.Work/2;
                bool machine=s.Vehicles.Any(x=>x.Kind==VehicleKind.Machine && x.TargetId==b.Id && x.Motion.Path.Count==0 && x.Motion.Cell.Equals(b.Access));
                long work=Math.Min(stageTarget-b.StageWork,Math.Min(4,builders)*(machine?2:1));
                bool started=work>0&&b.Work==0,frame=b.Stage==Stage.Site&&b.StageWork+work>=stageTarget;
                if(presentation!=null&&(started||frame))
                    (presentation.ConstructionChanges??=new System.Collections.Generic.List<ConstructionPresentationChange>())
                        .Add(new ConstructionPresentationChange(b.Id,b.Origin,started,frame));
                if(work>0)RecordTownLabor(b.Id,WorkerTask.Build);b.StageWork+=work;b.Work+=work;
                if(b.StageWork<stageTarget)continue;
                b.StageWork=0;b.Committed=false;b.Stage++;
                if(b.Stage!=Stage.Ready)continue;
                b.ReadyTick=s.Tick;var inventory=Inventory(b.InventoryId);
                if(b.Kind==BuildingKind.Warehouse)inventory.Capacity=256;
                if(b.Kind==BuildingKind.FreightStation)inventory.Capacity=FreightRules.StationCapacity;
                if(FreightRules.IsLinkSite(b.Kind)){s.GraphVersion++;s.Inventories.Remove(inventory);s.Buildings.Remove(b);}
                if(s.Industry==null && b.Kind==BuildingKind.Mine){inventory.Capacity=40;inventory.ResourceCaps=new long[]{0,0,40,0};}
                if(s.Industry==null && b.Kind==BuildingKind.Steelworks){inventory.Capacity=100;inventory.ResourceCaps=new long[]{0,20,40,40};}
                if(s.Town!=null){inventory.ResourceCaps=inventory.ResourceCaps.Concat(Enumerable.Repeat(0L,s.Resources.Length-inventory.ResourceCaps.Length)).ToArray();if(TownRules.IsHousing(b.Kind))House(b.Id);if(TownRules.ServiceIndex(b.Kind)>=0){inventory.Capacity=config.Town.ServiceInventoryCapacity;inventory.ResourceCaps=new long[s.Resources.Length];if(b.Kind!=BuildingKind.Clinic)inventory.ResourceCaps[b.Kind==BuildingKind.Canteen?4:5]=config.Town.ServiceInventoryCapacity;Policy(b);}}
                var recipe=IndustryRules.Recipe(config,b.Kind);
                if(recipe!=null)
                {
                    inventory.Capacity=recipe.Capacity;
                    inventory.ResourceCaps=new long[s.Resources.Length];
                    inventory.ResourceCaps[(int)recipe.Output]=recipe.OutputCapacity;
                    foreach(var input in recipe.Inputs)inventory.ResourceCaps[(int)input.Resource]=recipe.InputCapacity;
                }
                if(b.Kind==BuildingKind.Road)
                {
                    s.Roads.Add(new RoadEdge{Id=b.Id,A=b.Origin,B=b.RoadEnd});s.GraphVersion++;
                    // Empty completed road sites have no future inventory; stable edge ID survives.
                    if(!s.Lots.Any(x=>x.InventoryId==b.InventoryId)){s.Inventories.Remove(inventory);s.Buildings.Remove(b);}
                }
                if(s.Town!=null){if(!s.Buildings.Contains(b))s.Town.Workplaces.RemoveAll(p=>p.BuildingId==b.Id);else{var p=s.Town.Workplaces.FirstOrDefault(x=>x.BuildingId==b.Id);if(p!=null&&(IndustryRules.IsProduction(b.Kind)||TownRules.ServiceIndex(b.Kind)>=0))p.Limit=Math.Min(p.Limit,b.Kind==BuildingKind.Clinic?1:2);}}
                Event("BuildComplete",b.Id);
            }
        }
        private void CompactCancelledSites()
        {
            foreach(var site in s.Buildings.Where(x=>x.Stage==Stage.Cancelled && !s.Workers.Any(w=>w.TargetId==x.Id) && !s.Vehicles.Any(v=>v.TargetId==x.Id)).ToArray())
            {
                if(site.InventoryId!=0)
                {
                    if(s.Lots.Any(x=>x.InventoryId==site.InventoryId)||s.Reservations.Any(x=>x.DestinationInventoryId==site.InventoryId))continue;
                    s.Inventories.RemoveAll(x=>x.Id==site.InventoryId);
                }
                s.Freight?.Links.RemoveAll(x=>x.Id==site.Id);
                s.Town?.Workplaces.RemoveAll(x=>x.BuildingId==site.Id);
                s.Buildings.Remove(site);
            }
        }
    }
}
