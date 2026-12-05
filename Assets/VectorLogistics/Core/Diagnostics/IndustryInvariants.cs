using System;
using System.Collections.Generic;
using System.Linq;

namespace VectorLogistics.Core
{
    public static partial class InvariantChecker
    {
        private static void ValidateIndustryShape(GameConfig config, GameState state)
        {
            var industry = state.Industry;
            var assignment = IndustryRules.Assign(config.Industry, state.Seed);
            Require(assignment.Product == industry.Product && assignment.Quantity == industry.DeliveryTarget &&
                industry.Deposits.Count == 4 && industry.Sectors.Count == 16 && industry.Surveys.Count <= 3 &&
                industry.Pressure.Length == IndustryRules.ResourceCount && industry.Batches.Count <= IndustryRules.HistoryLimit &&
                industry.Sales.Count <= IndustryRules.HistoryLimit && industry.Surveys.Count(o => !o.Completed) <= 1 &&
                state.Buildings.Count(b => b.Stage != Stage.Cancelled && IndustryRules.IsProduction(b.Kind)) <= IndustryRules.IndustrialLimit &&
                state.Production.Count == 0 && state.Handovers.Count == 0, "industry shape");
            Require(industry.Deposits.All(d => d.Remaining >= 0 && d.Remaining <= d.Initial) &&
                industry.Pressure.All(p => p.Value >= 0 && p.Value <= config.Industry.PressureMax && p.Tick >= 0 && p.Tick <= state.Tick),
                "industry reserves/pressure");
        }

        private static void ValidateIndustry(GameConfig config, GameState state, List<long> ids,
            Dictionary<long, Inventory> inventories)
        {
            var industry = state.Industry;
            long id = 0;
            var cells = IndustryWorld.Generate(config, state.Seed, () => ++id, out var original, out uint rng);
            Require(state.WorldRngState == rng && cells.SequenceEqual(state.Cells) &&
                original.GenerationAttempt == industry.GenerationAttempt &&
                CanonicalStateWriter.Encode(original.Sectors).SequenceEqual(CanonicalStateWriter.Encode(industry.Sectors)),
                "generated industry world");

            var ledger = state.Ledger.ToDictionary(l => l.Id);
            var buildings = state.Buildings.ToDictionary(b => b.Id);
            var deposits = industry.Deposits.ToDictionary(d => d.Id);
            var surveyed = industry.Surveys.ToDictionary(o => o.SectorId);
            foreach (var expected in original.Deposits)
            {
                Require(deposits.TryGetValue(expected.Id, out var deposit), "deposit ID");
                bool opened = expected.Revealed || surveyed.TryGetValue(deposit.SectorId, out var completed) && completed.Completed;
                Require(deposit.Access.Equals(expected.Access) && deposit.Origin.Equals(expected.Origin) &&
                    deposit.SectorId == expected.SectorId && deposit.Resource == expected.Resource &&
                    deposit.Initial == expected.Initial && deposit.Revealed == opened, "deposit geometry/details");
            }
            long previousFinish = 0;
            foreach (var order in industry.Surveys.OrderBy(o => o.Id))
            {
                Require(original.Deposits.Any(d => d.SectorId == order.SectorId && !d.Revealed) &&
                    order.PaidTick > 0 && order.PaidTick >= previousFinish && order.PaidTick <= state.Tick &&
                    order.FinishTick == order.PaidTick + config.Industry.SurveyTicks &&
                    order.Completed == (order.FinishTick <= state.Tick) &&
                    state.Ledger.Count(l => l.Kind == 9 && l.SourceId == order.Id && l.Delta == -config.Industry.SurveyCost &&
                        l.Tick == order.PaidTick) == 1, "survey receipt");
                previousFinish = order.FinishTick;
            }

            var usedDeposits = new HashSet<long>();
            foreach (var building in state.Buildings.Where(b => b.Stage != Stage.Cancelled && !FreightRules.IsLinear(b.Kind) &&
                b.Kind != BuildingKind.Gate && b.Kind != BuildingKind.RecoveryCache))
            {
                var recipe = IndustryRules.Recipe(config, building.Kind);
                var area = PlacementValidator.Footprint(config, building.Kind, building.Origin, building.Rotation);
                Require(area.All(state.InBounds) && !IndustryWorld.Reserved(industry, building.Access, false), "industry footprint");
                if (recipe != null && recipe.Inputs.Length == 0)
                {
                    var deposit = IndustryWorld.Deposit(state, config, building.Kind, building.Origin, building.Access, building.Rotation);
                    Require(deposit != null && usedDeposits.Add(deposit.Id), "industry deposit occupancy");
                }
                else Require(area.All(p => !IndustryWorld.Reserved(industry, p, true)), "industry reserve");
                if (recipe == null) continue;
                Require(building.Work <= recipe.Building.Work && building.StageWork <= recipe.Building.Work &&
                    (building.Stage != Stage.Ready || building.Work == recipe.Building.Work), "industry construction");
                if (building.Stage != Stage.Ready) continue;
                var storage = inventories[building.InventoryId];
                var caps = new long[IndustryRules.ResourceCount];
                caps[(int)recipe.Output] = recipe.OutputCapacity;
                foreach (var input in recipe.Inputs) caps[(int)input.Resource] = recipe.InputCapacity;
                Require(storage.OwnerId == building.Id && storage.Capacity == recipe.Capacity &&
                    caps.SequenceEqual(storage.ResourceCaps), "industry storage");
                Require(state.Lots.Where(l => l.InventoryId == storage.Id).All(l =>
                    Simulation.ValidIndustrialInput(config,state,l)), "industry facility provenance");
            }

            var batches = industry.Batches.ToDictionary(b => b.Id);
            var wip = state.Lots.ToLookup(l => l.InventoryId);
            var production = new long[IndustryRules.ResourceCount];
            var consumed = new long[IndustryRules.ResourceCount];
            var remainingOutput = new Dictionary<long, long>();
            var extracted = industry.Deposits.ToDictionary(d => d.Id, _ => 0L);
            var running = new HashSet<long>();
            long lastBatch = 0;
            foreach (var batch in industry.Batches)
            {
                var recipe = IndustryRules.Recipe(config, batch.Kind);
                Require(batch.Id > lastBatch && recipe != null && buildings.TryGetValue(batch.BuildingId, out var source) &&
                    source.Kind == batch.Kind && source.Stage == Stage.Ready && batch.StartedTick > source.ReadyTick &&
                    batch.StartedTick <= state.Tick && (batch.CompletedTick == 0 ||
                    batch.CompletedTick >= batch.StartedTick && batch.CompletedTick <= state.Tick), "industry batch");
                lastBatch = batch.Id;
                var building = buildings[batch.BuildingId];
                bool finished = batch.CompletedTick > 0;
                if (!finished)
                    Require(running.Add(building.Id) && building.JobId == batch.Id && building.JobWork > 0 &&
                        building.JobWork < recipe.Labor, "industry active labor");

                if (recipe.Inputs.Length == 0)
                {
                    var deposit = IndustryWorld.Deposit(state, config, batch.Kind, building.Origin, building.Access, building.Rotation);
                    Require(deposit != null && batch.DepositId == deposit.Id && batch.Portions.Count == 0 &&
                        batch.WipInventoryId == 0 && (finished || deposit.Remaining >= recipe.Quantity), "extraction receipt");
                    if (finished) extracted[batch.DepositId] += recipe.Quantity;
                }
                else
                {
                    Require(batch.DepositId == 0 && batch.WipInventoryId > batch.Id && batch.WipInventoryId < state.NextId &&
                        batch.Portions.Select(i => i.LotId).Distinct().Count() == batch.Portions.Count &&
                        batch.Portions.All(i => i.Quantity > 0 && i.LotId > i.ProductionId && i.LotId < batch.Id &&
                            recipe.Inputs.Any(input => input.Resource == i.Resource)) &&
                        recipe.Inputs.All(input => batch.Portions.Where(p => p.Resource == input.Resource).Sum(p => p.Quantity) == input.Quantity),
                        "industry inputs");
                    foreach (var part in batch.Portions)
                    {
                        Require(batches.TryGetValue(part.ProductionId, out var origin) && origin.CompletedTick > 0 &&
                            origin.CompletedTick <= batch.StartedTick && IndustryRules.Recipe(config, origin.Kind).Output == part.Resource &&
                            (origin.DepositId != 0 ? part.Origin == Origin.OwnExtracted && part.SourceId == origin.DepositId :
                                part.Origin == Origin.OwnProduced && part.SourceId == origin.Id), "industry input provenance");
                        if (finished)
                        {
                            consumed[(int)part.Resource] += part.Quantity;
                            remainingOutput[part.ProductionId] -= part.Quantity;
                        }
                    }
                    if (!finished)
                    {
                        Require(inventories.TryGetValue(batch.WipInventoryId, out var storage) && storage.OwnerId == batch.Id &&
                            storage.Location.Equals(building.Access) && wip[storage.Id].Count() == batch.Portions.Count &&
                            storage.Capacity == batch.Portions.Sum(i => i.Quantity) &&
                            state.Reservations.All(r => r.DestinationInventoryId != storage.Id &&
                                wip[storage.Id].All(l => l.Id != r.LotId)) && batch.Portions.All(i =>
                                    wip[storage.Id].Count(l => l.ParentId == i.LotId && l.Quantity == i.Quantity && l.Resource == i.Resource &&
                                        l.Origin == i.Origin && l.ProductionId == i.ProductionId && l.SourceEventId == i.SourceId) == 1),
                            "industry WIP");
                    }
                    else Require(!inventories.ContainsKey(batch.WipInventoryId), "closed WIP inventory");
                }
                if (finished)
                {
                    production[(int)recipe.Output] += recipe.Quantity;
                    remainingOutput.Add(batch.Id, recipe.Quantity);
                }
            }
            Require(state.Buildings.All(b => b.JobId == 0 ? b.JobWork == 0 : running.Contains(b.Id)), "industry building cycle");
            var fire = state.Events?.Fire;
            Require(industry.Deposits.All(d => d.Initial - d.Remaining == extracted[d.Id] +
                (fire != null && fire.TargetId == d.Id ? fire.ForestLost : 0)), "extraction totals");
            if (state.Events?.Accident is RegionalEvent accident)
                foreach (var loss in accident.StockLosses)
                    remainingOutput[loss.BatchId] -= loss.Quantity;
            foreach (var lot in state.Lots.Where(l => IndustryRules.Own(state, l)))
            {
                Require(Simulation.ValidIndustrialInput(config, state, lot) && lot.ProductionId < lot.Id, "industry lot provenance");
                remainingOutput[lot.ProductionId] -= lot.Quantity;
            }
            foreach (var lot in state.Lots.Where(IndustryRules.Imported))
                Require(lot.ProductionId == 0 && IndustryRules.ImportAllowed(lot.Resource), "industry import provenance");

            var market = Enumerable.Range(0, IndustryRules.ResourceCount).Select(_ => new MarketPressure()).ToArray();
            var exports = new long[IndustryRules.ResourceCount];
            long delivered = 0, lastSale = 0, lastTick = 0;
            foreach (var sale in industry.Sales)
            {
                Require(sale.Id > lastSale && sale.Tick >= lastTick && sale.Tick > 0 && sale.Tick <= state.Tick &&
                    sale.Quantity > 0 && sale.Quantity <= 4096 && TownRules.ResourceAllowed(state, sale.Resource) &&
                    config.Industry.SaleBase[(int)sale.Resource] > 0 && sale.LotId > sale.BatchId && sale.LotId < sale.Id &&
                    batches.TryGetValue(sale.BatchId, out var batch) && batch.CompletedTick > 0 &&
                    batch.CompletedTick <= sale.Tick && IndustryRules.Recipe(config, batch.Kind).Output == sale.Resource, "industry sale identity");
                int r = (int)sale.Resource;
                var expected = IndustryMarket.QuoteSale(config.Industry, sale.Resource, sale.Quantity,
                    IndustryMarket.Pressure(config.Industry, market[r], sale.Tick), IndustryMarket.SaleFactor(config, state.Events, sale.Tick));
                Require(ValidCrisisQuote(state.Events,sale.Tick,sale.Crisis) && sale.PressureBefore == expected.PressureBefore && sale.PressureAfter == expected.PressureAfter &&
                    sale.FirstPrice == expected.FirstPrice && sale.LastPrice == expected.LastPrice && sale.Amount == expected.Amount &&
                    ledger.TryGetValue(sale.IncomeId, out var income) && income.Kind == 4 && income.SourceId == sale.Id &&
                    income.Delta == sale.Amount && income.Tick == sale.Tick && sale.Delivered ==
                    (sale.Resource == industry.Product ? sale.Quantity : 0), "industry sale receipt");
                market[r].Value = sale.PressureAfter;
                market[r].Tick = sale.Tick;
                remainingOutput[sale.BatchId] -= sale.Quantity;
                exports[r] += sale.Quantity;
                delivered += sale.Delivered;
                lastSale = sale.Id;
                lastTick = sale.Tick;
            }
            Require(remainingOutput.Values.All(q => q == 0) && delivered == state.Delivered &&
                state.Ledger.Count(l => l.Kind == 4) == industry.Sales.Count &&
                state.Ledger.Count(l => l.Kind == 9) == industry.Surveys.Count, "industry batch and sale totals");
            for (int r = 0; r < state.Resources.Length; r++)
                Require(production[r] == state.Resources[r].Produced && consumed[r] == state.Resources[r].RecipeConsumed &&
                    exports[r] == state.Resources[r].Exported && market[r].Value == industry.Pressure[r].Value &&
                    market[r].Tick == industry.Pressure[r].Tick, "industry resource totals");
            var salesByResource = industry.Sales.ToLookup(s => s.Resource);
            foreach (var order in state.Orders.Where(o => o.Kind == OrderKind.Goods))
            {
                Require(order.IndustryCost != null && order.Goods.All(g => IndustryRules.ImportAllowed(g.Resource)),
                    "industry order quote");
                long paidTick = order.DueTick - config.GoodsDelay;
                Require(paidTick > 0 && paidTick <= state.Tick && ValidCrisisQuote(state.Events,paidTick,order.IndustryCost.Crisis), "industry order date");
                long goods = 0;
                foreach (var line in order.Goods)
                {
                    int pressure = 0;
                    if (line.Resource == Resource.Boards || line.Resource == Resource.Steel)
                    {
                        var last = salesByResource[line.Resource].LastOrDefault(s => s.Id < order.Id);
                        pressure = last == null ? 0 : IndustryMarket.Pressure(config.Industry,
                            new MarketPressure { Value = last.PressureAfter, Tick = last.Tick }, paidTick);
                    }
                    goods = checked(goods + line.Quantity * IndustryMarket.ImportUnitPrice(config,state.Events,line.Resource,paidTick,pressure));
                }
                Require(goods == order.IndustryCost.Goods && state.Ledger.Any(l => l.SourceId == order.Id && l.Kind == 7 &&
                    l.Tick == paidTick && l.Delta == -goods), "industry historic order price");
            }
            ids.AddRange(industry.Batches.Select(b => b.Id));
            ids.AddRange(industry.Deposits.Select(d => d.Id));
            ids.AddRange(industry.Surveys.Select(o => o.Id));
            ids.AddRange(industry.Sales.Select(s => s.Id));
        }
    }
}
