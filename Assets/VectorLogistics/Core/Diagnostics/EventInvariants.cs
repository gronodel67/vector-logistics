using System;
using System.Collections.Generic;
using System.Linq;

namespace VectorLogistics.Core
{
    public static partial class InvariantChecker
    {
        private static void ValidateEventBalances(GameState state)
        {
            if (state.Events == null) return;
            var losses = state.Events.Accident?.StockLosses;
            for (int resource = 0; resource < state.Resources.Length; resource++)
                Require(state.Resources[resource].Lost ==
                    (losses?.Where(loss => (int)loss.Resource == resource).Sum(loss => loss.Quantity) ?? 0),
                    "event stock balance");
        }

        private static bool ValidCrisisQuote(EventState events, long tick, CrisisQuote quote)
        {
            long id = EventRules.CrisisId(events, tick);
            return id == 0 ? quote == null : quote?.EventId == id;
        }

        private static void ValidateEvents(GameConfig config, GameState state, List<long> ids,
            Dictionary<long, Inventory> inventories)
        {
            var events = state.Events;
            if (events == null) return;
            var rules = config.Events;
            var original = EventRules.Create(config, state.Seed);
            Require(events.Strikes.Count <= EventRules.MaxStrikes &&
                events.StrikeRisks.Count <= IndustryRules.IndustrialLimit &&
                events.StrikeRisks.Select(r => r.Id).Distinct().Count() == events.StrikeRisks.Count, "event counts");
            if (rules.Neutral)
                Require(!EventRules.Records(events).Any() && events.StrikeRisks.Count == 0 &&
                    events.FireCheck == 0 && events.AccidentCheck == 0 && events.StrikeCooldownUntil == 0, "neutral schedule");
            else
            {
                ValidateEventWindow(events.Fire, events.FireCheck, original.FireCheck,
                    rules.FireLastDay * config.DayTicks, config.DayTicks, state.Tick, RegionalEventKind.Fire);
                ValidateEventWindow(events.Accident, events.AccidentCheck, original.AccidentCheck,
                    rules.AccidentLastDay * config.DayTicks, config.DayTicks, state.Tick, RegionalEventKind.Accident);
                long crisis = EventRules.Schedule(config, state.Seed, RegionalEventKind.Crisis, rules.CrisisDay, rules.CrisisChoices);
                long warning = Math.Max(1, crisis - rules.CrisisWarning);
                Require((events.Crisis != null) == (state.Tick >= warning), "crisis schedule");
                if (events.Crisis != null)
                    Require(events.Crisis.Kind == RegionalEventKind.Crisis && events.Crisis.TargetId == 0 &&
                        events.Crisis.WarningTick == warning && events.Crisis.StartTick == crisis &&
                        events.Crisis.EndTick == crisis + rules.CrisisDuration &&
                        events.Crisis.Phase == (state.Tick < crisis ? RegionalEventPhase.Warning :
                            state.Tick < events.Crisis.EndTick ? RegionalEventPhase.Active : RegionalEventPhase.Completed),
                        "crisis interval");
            }
            foreach (var item in EventRules.Records(events))
            {
                ids.Add(item.Id);
                Require(item.WarningTick >= 0 && item.WarningTick <= state.Tick &&
                    (item.Phase == RegionalEventPhase.Skipped || item.StartTick > item.WarningTick) &&
                    (item.Phase == RegionalEventPhase.Warning ? item.StartTick > state.Tick : item.StartTick <= state.Tick) &&
                    (EventRules.Active(item) ? item.EndTick == 0 || item.EndTick > state.Tick : true) &&
                    (item.Phase != RegionalEventPhase.Completed && item.Phase != RegionalEventPhase.Skipped ||
                        item.EndTick > 0 && item.EndTick <= state.Tick && item.Conclusion != EventConclusion.None),
                    "event dates");
                Require(item.Kind == RegionalEventKind.Strike || item.Participants.Count == 0 && item.RecoveryDays == 0,
                    "event participants");
                Require(item.Kind == RegionalEventKind.Fire || item.ForestBefore == 0 && item.ForestLost == 0, "event forest fields");
                Require(item.Kind == RegionalEventKind.Accident || item.Repair == null && item.StockLosses.Count == 0,
                    "event accident fields");
            }
            ValidateStrikeEvents(config, state);
            var fire = events.Fire;
            if (fire != null && fire.TargetId != 0)
            {
                var forest = state.Industry.Deposits.Single(d => d.Resource == Resource.Timber);
                Require(forest.Revealed && fire.TargetId == forest.Id &&
                    EventRules.FireCenter(state, config, forest) is CellPos expected && expected.Equals(fire.Center), "fire zone");
                bool skipped = fire.Phase == RegionalEventPhase.Skipped;
                Require(skipped ? fire.EndTick == fire.StartTick && fire.Conclusion == EventConclusion.NoStock :
                    fire.EndTick == fire.StartTick + rules.FireDuration, "fire duration");
                bool burned = !skipped && state.Tick >= fire.StartTick;
                long removedBeforeFire = state.Industry.Batches.Where(b => b.DepositId == forest.Id &&
                    b.CompletedTick > 0 && b.CompletedTick < fire.StartTick)
                    .Sum(b => (long)IndustryRules.Recipe(config, b.Kind).Quantity);
                Require(fire.StartTick == fire.WarningTick + rules.FireWarning &&
                    (burned ? fire.ForestBefore == forest.Initial - removedBeforeFire && fire.ForestLost > 0 &&
                        fire.ForestLost == EventRules.FireLoss(config, fire.ForestBefore) :
                        fire.ForestBefore == 0 && fire.ForestLost == 0), "fire loss");
                if (burned && state.Tick < fire.EndTick)
                    Require(fire.Phase == (state.Tick < fire.StartTick + rules.FireContainment
                        ? RegionalEventPhase.Active : RegionalEventPhase.Containment), "fire containment");
            }
            var accident = events.Accident;
            if (accident != null && accident.TargetId != 0)
                ValidateAccident(config, state, ids, inventories, accident);
            Require(state.Ledger.Count(l => l.Kind == EventRules.RepairDebit) == (accident?.Repair == null ? 0 : 1),
                "repair ledger count");
        }

        private static void ValidateEventWindow(RegionalEvent item, long next, long first, long last,
            long day, long tick, RegionalEventKind kind)
        {
            if (item == null)
            {
                Require(next > tick && next >= first && next <= last && (next - first) % day == 0, "event window");
                return;
            }
            Require(next == 0 && item.Kind == kind, "event window resolution");
            Require(item.TargetId == 0
                ? item.Phase == RegionalEventPhase.Skipped && item.Conclusion == EventConclusion.NoTarget &&
                    item.WarningTick == 0 && item.StartTick == 0 && item.EndTick == last
                : item.WarningTick >= first && item.WarningTick <= last && (item.WarningTick - first) % day == 0,
                "event window decision");
        }

        private static void ValidateStrikeEvents(GameConfig config, GameState state)
        {
            var events = state.Events;
            var rules = config.Events;
            var known = new HashSet<long>(state.Workers.Select(w => w.Id));
            known.UnionWith(state.Town.Departed.Select(w => w.WorkerId));
            long nextAllowed = 0;
            foreach (var item in events.Strikes)
            {
                Require(item.Kind == RegionalEventKind.Strike && item.WarningTick >= nextAllowed &&
                    item.WarningTick % config.DayTicks == 0 && item.StartTick == item.WarningTick + 1 &&
                    item.Phase != RegionalEventPhase.Containment && item.Phase != RegionalEventPhase.Skipped &&
                    state.Buildings.Any(b => b.Id == item.TargetId && IndustryRules.IsProduction(b.Kind)) &&
                    item.Participants.Count >= rules.StrikeMinimum && item.Participants.Count <= 2 &&
                    item.Participants.SequenceEqual(item.Participants.Distinct().OrderBy(id => id)) &&
                    item.Participants.All(known.Contains) && item.RecoveryDays >= 0 && item.RecoveryDays <= rules.RecoveryDays,
                    "strike state");
                nextAllowed = item.Phase == RegionalEventPhase.Completed
                    ? item.EndTick + config.DayTicks * rules.StrikeCooldownDays : long.MaxValue;
            }
            long newestCompleted = events.Strikes.LastOrDefault(e => e.Phase == RegionalEventPhase.Completed)?.EndTick ?? 0;
            Require(events.StrikeCooldownUntil == (newestCompleted == 0 ? 0 :
                newestCompleted + config.DayTicks * rules.StrikeCooldownDays), "strike cooldown");
            foreach (var risk in events.StrikeRisks)
                Require(risk.FirstTick > 0 && risk.FirstTick % config.DayTicks == 0 && risk.FirstTick <= state.Tick &&
                    risk.Days >= 1 && risk.Days < rules.StrikeDays &&
                    state.Buildings.Any(b => b.Id == risk.Id && b.Stage == Stage.Ready && IndustryRules.IsProduction(b.Kind)),
                    "strike risk");
        }

        private static void ValidateAccident(GameConfig config, GameState state, List<long> ids,
            Dictionary<long, Inventory> inventories, RegionalEvent item)
        {
            var rules = config.Events;
            var building = state.Buildings.SingleOrDefault(b => b.Id == item.TargetId);
            Require(building != null && building.Stage == Stage.Ready &&
                IndustryRules.Recipe(config, building.Kind)?.Inputs.Length > 0 &&
                item.StartTick == item.WarningTick + rules.AccidentWarning, "accident target");
            Require(item.Phase != RegionalEventPhase.Containment && item.Phase != RegionalEventPhase.Skipped &&
                (item.Phase != RegionalEventPhase.Warning || item.StockLosses.Count == 0 && item.Repair == null),
                "accident phase");
            var recipe = IndustryRules.Recipe(config, building.Kind);
            long previousLot = 0, lost = 0;
            foreach (var loss in item.StockLosses)
            {
                var batch = Simulation.IndustryBatchById(state.Industry, loss.BatchId);
                Require(loss.LotId > previousLot && loss.LotId < state.NextId && loss.Resource == recipe.Output &&
                    loss.Origin == Origin.OwnProduced && loss.SourceId == loss.BatchId && batch != null &&
                    batch.BuildingId == building.Id && batch.CompletedTick > 0 && batch.CompletedTick < item.StartTick &&
                    loss.Quantity > 0, "accident stock receipt");
                previousLot = loss.LotId;
                lost = checked(lost + loss.Quantity);
            }
            Require(lost <= rules.AccidentLossLimit, "accident loss cap");
            var repair = item.Repair;
            if (repair == null)
            {
                Require(item.EndTick == 0, "unpaid repair");
                return;
            }
            ids.Add(repair.Id);
            Require(repair.PaidTick >= item.StartTick && repair.PaidTick <= state.Tick && repair.InventoryId > repair.Id &&
                repair.LedgerId > repair.InventoryId && state.Ledger.Count(l => l.Id == repair.LedgerId &&
                    l.Kind == EventRules.RepairDebit && l.SourceId == repair.Id && l.Delta == -rules.RepairFee &&
                    l.Tick == repair.PaidTick) == 1, "repair payment");
            Require(repair.Labor >= 0 && repair.Labor <= rules.RepairLabor &&
                (repair.MaterialsTick == 0 ? repair.Labor == 0 && repair.Materials.Count == 0 :
                    repair.MaterialsTick >= repair.PaidTick && repair.MaterialsTick <= state.Tick &&
                    repair.Labor > 0 && repair.Labor <= 4 * (state.Tick - repair.MaterialsTick + 1)), "repair work");
            if (repair.Labor == rules.RepairLabor)
                Require(item.EndTick > repair.MaterialsTick && !inventories.ContainsKey(repair.InventoryId), "repair completion");
            else
                Require(item.EndTick == 0 && inventories.TryGetValue(repair.InventoryId, out var inv) &&
                    inv.OwnerId == building.Id && inv.Id != building.InventoryId && inv.Location.Equals(building.Access) &&
                    inv.Capacity == rules.RepairBoards + rules.RepairSteel &&
                    inv.ResourceCaps[0] == rules.RepairBoards && inv.ResourceCaps[1] == rules.RepairSteel &&
                    inv.ResourceCaps.Skip(2).All(cap => cap == 0) &&
                    state.Lots.Where(l => l.InventoryId == inv.Id).All(IndustryRules.Imported), "repair inventory");
            if (repair.MaterialsTick == 0) return;
            Require(repair.Materials.Select(m => m.LotId).Distinct().Count() == repair.Materials.Count &&
                repair.Materials.All(m => m.LotId > repair.InventoryId && m.LotId < state.NextId && m.SourceId > 0 &&
                    m.SourceId < m.LotId && m.Quantity > 0 && (m.Resource == Resource.Boards || m.Resource == Resource.Steel) &&
                    (m.Origin == Origin.MarketImported || m.Origin == Origin.StarterImported)) &&
                repair.Materials.Where(m => m.Resource == Resource.Boards).Sum(m => m.Quantity) == rules.RepairBoards &&
                repair.Materials.Where(m => m.Resource == Resource.Steel).Sum(m => m.Quantity) == rules.RepairSteel &&
                state.Resources[0].ConstructionConsumed >= rules.RepairBoards &&
                state.Resources[1].ConstructionConsumed >= rules.RepairSteel, "repair materials");
        }
    }
}
