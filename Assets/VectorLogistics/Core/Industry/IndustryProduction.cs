using System;
using System.Collections.Generic;
using System.Linq;

namespace VectorLogistics.Core
{
    public sealed partial class Simulation
    {
        internal static IndustryBatch IndustryBatchById(IndustryState industry, long id)
        {
            int first = 0, last = industry.Batches.Count - 1;
            while (first <= last)
            {
                int middle = first + (last - first) / 2;
                var batch = industry.Batches[middle];
                if (batch.Id == id) return batch;
                if (batch.Id < id) first = middle + 1;
                else last = middle - 1;
            }
            return null;
        }

        public static bool ValidIndustrialInput(GameConfig config, GameState state, Lot lot)
        {
            var batch = IndustryBatchById(state.Industry, lot.ProductionId);
            if (batch == null || batch.CompletedTick <= 0) return false;
            var recipe = IndustryRules.Recipe(config, batch.Kind);
            return recipe.Output == lot.Resource && (recipe.Inputs.Length == 0
                ? lot.Origin == Origin.OwnExtracted && lot.SourceEventId == batch.DepositId
                : lot.Origin == Origin.OwnProduced && lot.SourceEventId == batch.Id);
        }

        private bool AcceptsFreight(Building site, Lot lot)
        {
            if (s.Industry == null) return true;
            var recipe = IndustryRules.Recipe(config, site.Kind);
            return recipe == null || recipe.Inputs.Any(i => i.Resource == lot.Resource) && ValidIndustrialInput(config, s, lot);
        }

        internal static long OutputReservation(GameConfig config, Building producer, Resource? resource = null)
        {
            if (producer == null) return 0;
            var recipe = IndustryRules.Recipe(config, producer.Kind);
            if (recipe != null) return !resource.HasValue || resource == recipe.Output ? recipe.Quantity : 0;
            if (producer.Kind == BuildingKind.Mine && (!resource.HasValue || resource == Resource.IronOre)) return 2;
            if (producer.Kind == BuildingKind.Steelworks && (!resource.HasValue || resource == Resource.Steel)) return 1;
            return 0;
        }

        private void ProgressIndustry()
        {
            foreach (var building in s.Buildings.Where(b => b.Stage == Stage.Ready && b.ReadyTick < s.Tick &&
                IndustryRules.IsProduction(b.Kind)).OrderBy(b => b.Id))
            {
                if (EventRules.Blocker(s, config, building) != Reason.None) continue;
                var recipe = IndustryRules.Recipe(config, building.Kind);
                int workers = Math.Min(recipe.Jobs, s.Workers.Count(w => w.Employed && w.Task == WorkerTask.Produce &&
                    w.TargetId == building.Id && w.Motion.Path.Count == 0 && w.Motion.Cell.Equals(building.Access) && TownCanWork(w)));
                if (workers == 0) continue;
                var batch = building.JobId == 0 ? StartIndustryBatch(building, recipe) : IndustryBatchById(s.Industry, building.JobId);
                if (batch == null) continue;
                RecordTownLabor(building.Id, WorkerTask.Produce);
                building.JobWork = Math.Min(recipe.Labor, building.JobWork + workers);
                if (building.JobWork < recipe.Labor) continue;
                CompleteIndustryBatch(building, recipe, batch);
            }
        }

        private IndustryBatch StartIndustryBatch(Building building, IndustryRecipe recipe)
        {
            IndustryDeposit deposit = null;
            var parts = new List<(Lot Lot, long Amount)>();
            if (recipe.Inputs.Length == 0)
            {
                deposit = IndustryWorld.Deposit(s, config, building.Kind, building.Origin, building.Access, building.Rotation);
                if (deposit == null || deposit.Remaining < recipe.Quantity) return null;
            }
            else
            {
                foreach (var input in recipe.Inputs.OrderBy(i => i.Resource))
                {
                    long remaining = input.Quantity;
                    foreach (var lot in s.Lots.Where(l => l.InventoryId == building.InventoryId && l.Resource == input.Resource).OrderBy(l => l.Id))
                    {
                        if (!ValidIndustrialInput(config, s, lot)) continue;
                        long quantity = Math.Min(remaining, lot.Quantity - Reserved(lot.Id));
                        if (quantity <= 0) continue;
                        parts.Add((lot, quantity));
                        remaining -= quantity;
                        if (remaining == 0) break;
                    }
                    if (remaining != 0) return null;
                }
            }
            if (Free(building.InventoryId, recipe.Output) < recipe.Quantity) return null;

            var batch = new IndustryBatch { Id = Id(), BuildingId = building.Id, Kind = building.Kind,
                DepositId = deposit?.Id ?? 0, StartedTick = s.Tick };
            if (parts.Count > 0)
            {
                var wip = CreateInventory(batch.Id, parts.Sum(p => p.Amount), building.Access);
                batch.WipInventoryId = wip.Id;
                foreach (var part in parts)
                {
                    var lot = part.Lot;
                    batch.Portions.Add(new IndustryInput { LotId = lot.Id, Resource = lot.Resource, Origin = lot.Origin,
                        SourceId = lot.SourceEventId, ProductionId = lot.ProductionId, Quantity = part.Amount });
                    var reservation = Reserve(batch.Id, lot, wip.Id, part.Amount);
                    CommitTransfer(reservation);
                }
            }
            building.JobId = batch.Id;
            s.Industry.Batches.Add(batch);
            Event("ProductionStart", building.Id);
            return batch;
        }

        private void CompleteIndustryBatch(Building building, IndustryRecipe recipe, IndustryBatch batch)
        {
            var output = s.Resources[(int)recipe.Output];
            long produced = checked(output.Produced + recipe.Quantity);
            if (batch.DepositId != 0)
            {
                var deposit = s.Industry.Deposits.Single(d => d.Id == batch.DepositId);
                deposit.Remaining -= recipe.Quantity;
                AddLot(building.InventoryId, recipe.Output, recipe.Quantity, Origin.OwnExtracted, deposit.Id, batch.Id);
            }
            else
            {
                foreach (var input in batch.Portions)
                {
                    var account = s.Resources[(int)input.Resource];
                    account.RecipeConsumed = checked(account.RecipeConsumed + input.Quantity);
                }
                s.Lots.RemoveAll(l => l.InventoryId == batch.WipInventoryId);
                s.Inventories.RemoveAll(i => i.Id == batch.WipInventoryId);
                AddLot(building.InventoryId, recipe.Output, recipe.Quantity, Origin.OwnProduced, batch.Id, batch.Id);
            }
            output.Produced = produced;
            batch.CompletedTick = s.Tick;
            building.JobId = 0;
            building.JobWork = 0;
            Event("IndustryProduced", building.Id);
        }

        private static long FreeConstructionStock(GameState state, long inventory, Resource resource) =>
            state.Lots.Where(l => l.InventoryId == inventory && l.Resource == resource && IndustryRules.Imported(l))
                .Sum(l => l.Quantity - state.Reservations.Where(r => r.LotId == l.Id).Sum(r => r.Quantity));

        private long ConstructionStock(long inventory, Resource resource) => s.Industry == null
            ? Stock(inventory, resource) : FreeConstructionStock(s, inventory, resource);

        private static Reason IndustryBlocker(GameState state, Building building, GameConfig config, IndustryRecipe recipe)
        {
            var policy = state.Town.Workplaces.FirstOrDefault(p => p.BuildingId == building.Id);
            if (policy != null && !policy.Enabled || (state.Tick - 1) % config.DayTicks >= config.Town.WorkWindowTicks)
                return Reason.ShiftEnded;
            var workers = state.Workers.Where(w => w.Employed && w.Profession == Profession.Industrial).ToArray();
            if (workers.Length == 0) return Reason.WrongProfession;
            if (workers.All(w => WalkerPathfinder.Find(state, config, w.Motion.Cell, building.Access) == null))
                return Reason.NoPath;
            if (!workers.Any(w => w.Task == WorkerTask.Produce && w.TargetId == building.Id && w.Motion.Path.Count == 0 &&
                w.Motion.Cell.Equals(building.Access))) return Reason.NoArrivedWorkers;
            if (building.JobId != 0) return Reason.None;
            if (recipe.Inputs.Length == 0 && IndustryWorld.Deposit(state, config, building.Kind,
                building.Origin, building.Access, building.Rotation).Remaining < recipe.Quantity)
                return Reason.DepositDepleted;
            foreach (var input in recipe.Inputs)
                if (state.Lots.Where(l => l.InventoryId == building.InventoryId && l.Resource == input.Resource &&
                    ValidIndustrialInput(config, state, l)).Sum(l => l.Quantity - state.Reservations.Where(r => r.LotId == l.Id).Sum(r => r.Quantity)) < input.Quantity)
                    return Reason.WaitingCargo;
            var inventory = state.Inventories.Single(i => i.Id == building.InventoryId);
            long stock = state.Lots.Where(l => l.InventoryId == inventory.Id).Sum(l => l.Quantity);
            long inbound = state.Reservations.Where(r => r.DestinationInventoryId == inventory.Id).Sum(r => r.Quantity);
            long output = state.Lots.Where(l => l.InventoryId == inventory.Id && l.Resource == recipe.Output).Sum(l => l.Quantity);
            long outputInbound = state.Reservations.Where(r => r.DestinationInventoryId == inventory.Id && r.Resource == recipe.Output).Sum(r => r.Quantity);
            return Math.Min(inventory.Capacity - stock - inbound, inventory.ResourceCaps[(int)recipe.Output] - output - outputInbound)
                < recipe.Quantity ? Reason.DestinationFull : Reason.None;
        }
    }
}
