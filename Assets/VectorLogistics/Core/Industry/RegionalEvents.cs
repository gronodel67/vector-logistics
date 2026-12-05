using System;
using System.Collections.Generic;
using System.Linq;

namespace VectorLogistics.Core
{
    public sealed partial class Simulation
    {
        internal static bool ValidRepairPayload(GameCommand command) => command.Kind == CommandKind.Repair
            ? command.Repair != null && command.Repair.EventId > 0 && command.Repair.BuildingId > 0 && command.Repair.MaximumFee >= 0
            : command.Repair == null;

        private void AdvanceRegionalEvents()
        {
            var state = s.Events;
            var rules = config.Events;
            if (state == null || rules.Neutral) return;
            var strike = state.Strikes.LastOrDefault();
            FinishRegionalEvent(state.Crisis);
            FinishRegionalEvent(strike);
            FinishRegionalEvent(state.Fire);
            FinishRegionalEvent(state.Accident);
            if (state.Crisis == null)
            {
                long start = EventRules.Schedule(config, s.Seed, RegionalEventKind.Crisis, rules.CrisisDay, rules.CrisisChoices);
                if (s.Tick == Math.Max(1, start - rules.CrisisWarning))
                    state.Crisis = Warn(RegionalEventKind.Crisis, 0, start, start + rules.CrisisDuration);
            }
            BeginRegionalEvent(state.Crisis);
            BeginRegionalEvent(strike);
            if (state.FireCheck == s.Tick) ScheduleFire();
            BeginRegionalEvent(state.Fire);
            if (EventRules.Active(state.Fire) && s.Tick == state.Fire.StartTick + rules.FireContainment)
            {
                state.Fire.Phase = RegionalEventPhase.Containment;
                Event("FireContained", state.Fire.Id);
            }
            if (state.AccidentCheck == s.Tick) ScheduleAccident();
            BeginRegionalEvent(state.Accident);
        }

        private RegionalEvent Warn(RegionalEventKind kind, long target, long start, long end = 0)
        {
            var item = new RegionalEvent { Id = Id(), Kind = kind, TargetId = target, WarningTick = s.Tick,
                StartTick = start, EndTick = end, Phase = RegionalEventPhase.Warning };
            Event("RegionalWarning", item.Id);
            return item;
        }

        private RegionalEvent Skip(RegionalEventKind kind)
        {
            var item = new RegionalEvent { Id = Id(), Kind = kind, EndTick = s.Tick,
                Phase = RegionalEventPhase.Skipped, Conclusion = EventConclusion.NoTarget };
            Event("RegionalSkipped", item.Id);
            return item;
        }

        private void FinishRegionalEvent(RegionalEvent item)
        {
            if (!EventRules.Active(item) || item.EndTick != s.Tick) return;
            item.Phase = RegionalEventPhase.Completed;
            if (item.Conclusion == EventConclusion.None) item.Conclusion = EventConclusion.Recovered;
            if (item.Kind == RegionalEventKind.Fire) s.GraphVersion++;
            if (item.Kind == RegionalEventKind.Strike)
            {
                s.Events.StrikeCooldownUntil = s.Tick + config.DayTicks * config.Events.StrikeCooldownDays;
                s.Events.StrikeRisks.Clear();
            }
            Event("RegionalRecovered", item.Id);
        }

        private void BeginRegionalEvent(RegionalEvent item)
        {
            if (item == null || item.Phase != RegionalEventPhase.Warning || item.StartTick != s.Tick) return;
            if (item.Kind == RegionalEventKind.Fire)
            {
                var forest = s.Industry.Deposits.Single(d => d.Id == item.TargetId);
                long lost = EventRules.FireLoss(config, forest.Remaining);
                if (lost == 0)
                {
                    item.EndTick = s.Tick;
                    item.Phase = RegionalEventPhase.Skipped;
                    item.Conclusion = EventConclusion.NoStock;
                    Event("RegionalSkipped", item.Id);
                    return;
                }
                item.ForestBefore = forest.Remaining;
                item.ForestLost = lost;
                forest.Remaining -= lost;
                s.GraphVersion++;
            }
            if (item.Kind == RegionalEventKind.Accident) LoseAccidentStock(item);
            item.Phase = RegionalEventPhase.Active;
            Event("RegionalStarted", item.Id);
        }

        private void ScheduleFire()
        {
            var state = s.Events;
            var forest = s.Industry.Deposits.Single(d => d.Resource == Resource.Timber);
            if (forest.Revealed && EventRules.FireLoss(config, forest.Remaining) > 0 && !Unfinished(state.Accident))
            {
                var center = EventRules.FireCenter(s, config, forest);
                if (center.HasValue)
                {
                    long start = s.Tick + config.Events.FireWarning;
                    state.Fire = Warn(RegionalEventKind.Fire, forest.Id, start, start + config.Events.FireDuration);
                    state.Fire.Center = center.Value;
                }
            }
            if (state.Fire == null && s.Tick >= config.Events.FireLastDay * config.DayTicks)
                state.Fire = Skip(RegionalEventKind.Fire);
            state.FireCheck = state.Fire == null ? s.Tick + config.DayTicks : 0;
        }

        private static bool Unfinished(RegionalEvent item) =>
            item != null && (item.Phase == RegionalEventPhase.Warning || EventRules.Active(item));

        private void ScheduleAccident()
        {
            var state = s.Events;
            if (!Unfinished(state.Fire))
            {
                var recent = new HashSet<long>();
                for (int i = s.Industry.Batches.Count - 1; i >= 0; i--)
                {
                    var batch = s.Industry.Batches[i];
                    if (batch.CompletedTick >= s.Tick - config.DayTicks) recent.Add(batch.BuildingId);
                }
                var facility = s.Buildings.Where(b => b.Stage == Stage.Ready &&
                    IndustryRules.Recipe(config, b.Kind)?.Inputs.Length > 0 &&
                    (b.JobId != 0 || recent.Contains(b.Id)) &&
                    !s.Town.Workplaces.Any(p => p.BuildingId == b.Id && !p.Enabled))
                    .OrderBy(b => WorldGenerator.Hash(s.Seed, (int)s.Tick, checked((int)b.Id), 633))
                    .ThenBy(b => b.Id).FirstOrDefault();
                if (facility != null)
                    state.Accident = Warn(RegionalEventKind.Accident, facility.Id, s.Tick + config.Events.AccidentWarning);
            }
            if (state.Accident == null && s.Tick >= config.Events.AccidentLastDay * config.DayTicks)
                state.Accident = Skip(RegionalEventKind.Accident);
            state.AccidentCheck = state.Accident == null ? s.Tick + config.DayTicks : 0;
        }

        private void LoseAccidentStock(RegionalEvent item)
        {
            // A ready industrial building cannot be removed by player commands.
            var building = Building(item.TargetId);
            var product = IndustryRules.Recipe(config, building.Kind).Output;
            long remaining = config.Events.AccidentLossLimit;
            foreach (var lot in s.Lots.Where(l => l.InventoryId == building.InventoryId && l.Resource == product &&
                l.Origin == Origin.OwnProduced).OrderBy(l => l.Id).ToArray())
            {
                long quantity = Math.Min(remaining, lot.Quantity - Reserved(lot.Id));
                if (quantity == 0) continue;
                item.StockLosses.Add(new EventStockLoss { LotId = lot.Id, BatchId = lot.ProductionId,
                    SourceId = lot.SourceEventId, Quantity = quantity, Resource = lot.Resource, Origin = lot.Origin });
                s.Resources[(int)product].Lost = checked(s.Resources[(int)product].Lost + quantity);
                lot.Quantity -= quantity;
                if (lot.Quantity == 0) s.Lots.Remove(lot);
                remaining -= quantity;
                if (remaining == 0) break;
            }
        }

        private void EvaluateStrikes()
        {
            var state = s.Events;
            var rules = config.Events;
            if (state == null || rules.Neutral) return;
            var strike = state.Strikes.LastOrDefault();
            if (EventRules.Active(strike))
            {
                var remaining = s.Workers.Where(w => w.Employed && strike.Participants.Contains(w.Id)).ToArray();
                bool ready = remaining.Length != 0 &&
                    1000 * remaining.Count(w => w.Mood >= rules.RecoveryMood) >= rules.RecoveryFraction * remaining.Length &&
                    !s.Obligations.Any(o => o.Kind == 0 && o.Unpaid > 0 && remaining.Any(w => w.Id == o.EntityId));
                strike.RecoveryDays = ready ? strike.RecoveryDays + 1 : 0;
                if (remaining.Length == 0 || strike.RecoveryDays == rules.RecoveryDays)
                {
                    strike.EndTick = s.Tick + 1;
                    strike.Conclusion = remaining.Length == 0 ? EventConclusion.ParticipantsLeft : EventConclusion.Recovered;
                }
                return;
            }
            if (s.Tick < state.StrikeCooldownUntil) return;
            var cohort = s.Workers.Where(w => w.Employed && w.Profession == Profession.Industrial)
                .Select(w => (Worker: w, Person: Person(w.Id)))
                .Where(w => w.Person.Presence == Presence.OnMap && w.Person.WorkplaceId != 0)
                .ToLookup(w => w.Person.WorkplaceId, w => w.Worker);
            var candidates = new List<StrikeRisk>();
            foreach (var building in s.Buildings.Where(b => b.Stage == Stage.Ready && IndustryRules.IsProduction(b.Kind))
                .OrderBy(b => b.Id))
            {
                var workers = cohort[building.Id].ToArray();
                var risk = state.StrikeRisks.Find(r => r.Id == building.Id);
                bool low = workers.Length >= rules.StrikeMinimum &&
                    workers.Count(w => w.Mood < rules.StrikeBelow) * 1000 >= workers.Length * rules.StrikeFraction &&
                    !s.Town.Workplaces.Any(p => p.BuildingId == building.Id && !p.Enabled);
                if (!low) continue;
                if (risk == null)
                {
                    risk = new StrikeRisk { Id = building.Id, FirstTick = s.Tick };
                    Event("StrikeRisk", building.Id);
                }
                risk.Days = Math.Min(rules.StrikeDays, risk.Days + 1);
                candidates.Add(risk);
            }
            state.StrikeRisks = candidates;
            var next = candidates.Where(r => r.Days == rules.StrikeDays)
                .OrderBy(r => r.FirstTick).ThenBy(r => r.Id).FirstOrDefault();
            if (next == null) return;
            var scheduled = Warn(RegionalEventKind.Strike, next.Id, s.Tick + 1);
            scheduled.Participants = cohort[next.Id].Select(w => w.Id).OrderBy(id => id).ToList();
            state.Strikes.Add(scheduled);
            state.StrikeRisks.Clear();
        }

        private Reason StartRepair(GameCommand command, CommandReceipt receipt)
        {
            var item = s.Events?.Accident;
            var costs = config.Events;
            var request = command.Repair;
            if (!EventRules.Active(item) || item.Id != request.EventId || item.TargetId != request.BuildingId || item.Repair != null)
                return Reason.RepairUnavailable;
            if (request.MaximumFee < costs.RepairFee)
            {
                receipt.RequiredCash = costs.RepairFee;
                return Reason.QuoteChanged;
            }
            if (!CanPay(costs.RepairFee)) return CashRejected(receipt, costs.RepairFee);
            var building = Building(item.TargetId);
            var order = new RepairOrder { Id = Id(), PaidTick = s.Tick };
            var inventory = CreateInventory(building.Id, costs.RepairBoards + costs.RepairSteel, building.Access);
            inventory.ResourceCaps = new long[s.Resources.Length];
            inventory.ResourceCaps[(int)Resource.Boards] = costs.RepairBoards;
            inventory.ResourceCaps[(int)Resource.Steel] = costs.RepairSteel;
            order.InventoryId = inventory.Id;
            order.LedgerId = Debit(costs.RepairFee, EventRules.RepairDebit, order.Id).Id;
            item.Repair = order;
            receipt.CreatedIds.Add(order.Id);
            Event("RepairOrdered", item.Id);
            return Reason.None;
        }

        private long RepairRequirement(Resource resource) => resource == Resource.Boards
            ? config.Events.RepairBoards : config.Events.RepairSteel;

        private bool RepairMaterialsReady(RepairOrder order) => order.MaterialsTick != 0 ||
            ConstructionStock(order.InventoryId, Resource.Boards) >= RepairRequirement(Resource.Boards) &&
            ConstructionStock(order.InventoryId, Resource.Steel) >= RepairRequirement(Resource.Steel);

        private void ProgressRepair()
        {
            var item = s.Events?.Accident;
            if (!EventRules.Active(item) || item.Repair == null || item.EndTick != 0) return;
            var building = Building(item.TargetId);
            var order = item.Repair;
            if (EventRules.ClosedSite(s, config, building) || !RepairMaterialsReady(order)) return;
            var builders = s.Workers.Where(w => w.Employed && w.Task == WorkerTask.Build && w.TargetId == building.Id &&
                w.Motion.Path.Count == 0 && w.Motion.Cell.Equals(building.Access) && TownCanWork(w))
                .OrderBy(w => w.Id).Take((int)Math.Min(4, config.Events.RepairLabor - order.Labor)).ToArray();
            if (builders.Length == 0) return;
            if (order.MaterialsTick == 0)
            {
                foreach (var lot in s.Lots.Where(l => l.InventoryId == order.InventoryId).OrderBy(l => l.Id))
                    order.Materials.Add(new RepairMaterial { LotId = lot.Id, SourceId = lot.SourceEventId,
                        Resource = lot.Resource, Origin = lot.Origin, Quantity = lot.Quantity });
                Consume(order.InventoryId, Resource.Boards, config.Events.RepairBoards, false);
                Consume(order.InventoryId, Resource.Steel, config.Events.RepairSteel, false);
                order.MaterialsTick = s.Tick;
                Event("RepairMaterialsUsed", item.Id);
            }
            foreach (var worker in builders) Person(worker.Id).LastProductiveTick = s.Tick;
            order.Labor += builders.Length;
            if (order.Labor == config.Events.RepairLabor)
            {
                if (TotalStock(order.InventoryId) != 0 || s.Reservations.Any(r => r.DestinationInventoryId == order.InventoryId))
                    throw new InvalidOperationException("SaveInvariantFailed: repair inventory");
                s.Inventories.Remove(Inventory(order.InventoryId));
                item.EndTick = s.Tick + 1;
                Event("RepairWorkCompleted", item.Id);
            }
        }
    }
}
