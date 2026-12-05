using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VectorLogistics.Core;

namespace VectorLogistics.Runtime
{
    public sealed partial class GameUi
    {
        private TMP_Text eventInspector, crisisMarket;
        private Button startRepair, locateFire, locateFacility;

        private void EventsPanel()
        {
            var content = Panel(L.Text("nav.events"));
            locateFire = ui.Button(content, L.Text("event.locateFire"), () =>
            {
                var fire = host.State.Events?.Fire;
                if (fire?.TargetId > 0) host.CenterEventZone(fire.Center);
            }, icon: UiIcon.Center);
            locateFacility = ui.Button(content, L.Text("event.locateSite"), () =>
            {
                var item = LatestFacilityEvent();
                if (item == null) return;
                host.Selection = item.TargetId;
                host.Center(item.TargetId);
                Show("inspector");
            }, icon: UiIcon.Center);
            details = ui.Label(content, "", 15);
            RefreshEvents();
        }

        private RegionalEvent LatestFacilityEvent()
        {
            return EventRules.Records(host.State.Events).Where(e => e.TargetId > 0 &&
                (e.Kind == RegionalEventKind.Strike || e.Kind == RegionalEventKind.Accident))
                .OrderByDescending(EventRules.Active).ThenByDescending(e => e.Id).FirstOrDefault();
        }

        private string EventRemaining(long end)
        {
            long seconds = (Math.Max(0, end - host.State.Tick) + 9) / 10;
            return L.Text("event.remaining", seconds / 60, seconds % 60);
        }

        private string EventText(RegionalEvent item)
        {
            var config = host.Config.Events;
            var state = host.State;
            string title = L.Text("event." + item.Kind) + " · " + L.Text("event.phase." + item.Phase);
            if (item.Phase == RegionalEventPhase.Skipped)
                return title + "\n" + L.Text("event.end." + item.Conclusion);
            var building = item.Kind == RegionalEventKind.Strike || item.Kind == RegionalEventKind.Accident
                ? state.Buildings.FirstOrDefault(b => b.Id == item.TargetId) : null;
            if (building != null) title += "\n" + L.Text("building." + building.Kind);
            if (item.WarningTick > 0)
                title += "\n" + L.Text("event.timeline", item.WarningTick, item.StartTick, item.EndTick == 0 ? "—" : item.EndTick.ToString());
            if (item.Phase == RegionalEventPhase.Warning)
                title += "\n" + L.Text("event.starts", EventRemaining(item.StartTick));
            else if (EventRules.Active(item) && item.EndTick > 0)
                title += "\n" + L.Text("event.ends", EventRemaining(item.EndTick));
            else if (item.Phase == RegionalEventPhase.Completed)
                title += "\n" + L.Text("event.end." + item.Conclusion);
            string facts;
            switch (item.Kind)
            {
                case RegionalEventKind.Crisis:
                    facts = L.Text("event.prices", config.SaleFactor / 10, config.ImportFactor / 10);
                    break;
                case RegionalEventKind.Fire:
                    facts = item.Phase == RegionalEventPhase.Warning
                        ? L.Text("event.fireForecast", config.FireLossLimit)
                        : L.Text("event.fireLoss", item.ForestLost, item.ForestBefore - item.ForestLost);
                    break;
                case RegionalEventKind.Strike:
                    int employed = state.Workers.Count(w => w.Employed && item.Participants.Contains(w.Id));
                    int ready = state.Workers.Count(w => w.Employed && item.Participants.Contains(w.Id) && w.Mood >= config.RecoveryMood);
                    var participants = state.Workers.Where(w => w.Employed && item.Participants.Contains(w.Id)).Select(w => w.Id).ToArray();
                    long debt = state.Obligations.Where(o => o.Kind == 0 && participants.Contains(o.EntityId)).Sum(o => o.Unpaid);
                    facts = L.Text("event.strikeState", ready, employed, config.RecoveryMood, config.RecoveryFraction / 10,
                        L.Money(debt), item.RecoveryDays, config.RecoveryDays);
                    if (EventRules.Active(item) && item.EndTick == 0)
                        facts += "\n" + L.Text("event.nextReview", EventRemaining((state.Tick / host.Config.DayTicks + 1) * host.Config.DayTicks));
                    if (participants.Length != 0 && EventRules.Active(item))
                    {
                        var people = state.Town.People.Where(p => participants.Contains(p.WorkerId)).ToArray();
                        facts += "\n" + L.Text("event.moodFactors", people.Sum(p => p.WageEffect),
                            people.Sum(p => p.DebtEffect), people.Sum(p => p.HousingEffect),
                            people.Sum(p => p.FoodEffect + p.GoodsEffect + p.MedicalEffect));
                    }
                    break;
                default:
                    facts = item.Phase == RegionalEventPhase.Warning
                        ? L.Text("event.accidentForecast", config.AccidentLossLimit)
                        : L.Text("event.accidentLoss", item.StockLosses.Sum(l => l.Quantity));
                    facts += "\n" + RepairText(item, building);
                    break;
            }
            return title + "\n" + facts;
        }

        private string RepairText(RegionalEvent item, Building building)
        {
            var c = host.Config.Events;
            string estimate = L.Text("event.repairEstimate", L.Money(c.RepairFee), c.RepairBoards, c.RepairSteel, c.RepairLabor);
            var repair = item.Repair;
            if (repair == null) return estimate;
            var s = host.State;
            if (repair.MaterialsTick == 0)
            {
                long boards = s.Lots.Where(l => l.InventoryId == repair.InventoryId && l.Resource == Resource.Boards).Sum(l => l.Quantity);
                long steel = s.Lots.Where(l => l.InventoryId == repair.InventoryId && l.Resource == Resource.Steel).Sum(l => l.Quantity);
                estimate += "\n" + L.Text("event.repairDelivery", boards, c.RepairBoards, steel, c.RepairSteel);
            }
            else estimate += "\n" + L.Text("event.repairConsumed", c.RepairBoards, c.RepairSteel);
            estimate += "\n" + L.Text("event.repairProgress", repair.Labor, c.RepairLabor);
            if (!EventRules.Active(item) || item.EndTick > 0 || building == null) return estimate;
            if (EventRules.ClosedSite(s, host.Config, building)) return estimate + "\n" + L.Text("reason.EventFire");
            if (s.Tick > 0 && (s.Tick - 1) % host.Config.DayTicks >= host.Config.Town.WorkWindowTicks)
                return estimate + "\n" + L.Text("reason.ShiftEnded");
            var builders = s.Workers.Where(w => w.Employed && w.Profession == Profession.Universal).ToArray();
            if (builders.Length == 0) return estimate + "\n" + L.Text("reason.WrongProfession");
            var camp = s.Buildings.First(b => b.Kind == BuildingKind.Camp);
            if (WalkerPathfinder.Find(s, host.Config, camp.Access, building.Access) == null)
                return estimate + "\n" + L.Text("reason.NoPath");
            if (repair.MaterialsTick == 0) return estimate + "\n" + L.Text("reason.InsufficientMaterials");
            return estimate + "\n" + L.Text("event.repairAssigned", builders.Count(w => w.TargetId == building.Id && w.Task == WorkerTask.Build));
        }

        private void AddEventInspector(RectTransform content, Building building)
        {
            if (building == null || host.State.Events == null) return;
            eventInspector = ui.Label(content, "", 15);
            if (!IndustryRules.IsProduction(building.Kind)) return;
            startRepair = ui.Button(content, L.Text("event.repair"), () =>
            {
                var item = host.State.Events?.Accident;
                if (!EventRules.Active(item) || item.TargetId != building.Id || item.Repair != null) return;
                host.Submit(new GameCommand { Kind = CommandKind.Repair, Repair = new RepairCommand
                {
                    EventId = item.Id, BuildingId = building.Id, MaximumFee = host.Config.Events.RepairFee
                }});
            }, icon: UiIcon.Construction);
        }

        private void RefreshEvents()
        {
            var s = host.State;
            if (s?.Events == null) return;
            if (page == "events" && details != null)
            {
                var items = EventRules.Records(s.Events).OrderByDescending(e => e.Id).Select(EventText);
                var risks = s.Events.StrikeRisks.Select(r => L.Text("event.risk", r.Days, host.Config.Events.StrikeDays));
                string text = string.Join("\n\n", risks.Concat(items));
                details.text = text.Length > 0 ? text : L.Text("event.empty");
                locateFire.gameObject.SetActive(s.Events.Fire?.TargetId > 0);
                locateFacility.gameObject.SetActive(LatestFacilityEvent() != null);
            }
            if (page == "market" && crisisMarket != null)
            {
                var item = s.Events.Crisis;
                bool visible = item != null && item.Phase != RegionalEventPhase.Completed;
                crisisMarket.gameObject.SetActive(visible);
                if (visible) crisisMarket.text = EventText(item);
            }
            if (page != "inspector" || eventInspector == null) return;
            var selected = s.Buildings.FirstOrDefault(b => b.Id == host.Selection);
            var related = EventRules.Records(s.Events).Where(e => e.TargetId == host.Selection &&
                (e.Kind == RegionalEventKind.Accident || e.Kind == RegionalEventKind.Strike))
                .OrderByDescending(e => e.Id).Take(3).Select(EventText);
            string description = string.Join("\n\n", related);
            var risk = s.Events.StrikeRisks.Find(r => r.Id == host.Selection);
            if (risk != null) description += L.Text("event.risk", risk.Days, host.Config.Events.StrikeDays);
            if (selected != null && EventRules.ClosedSite(s, host.Config, selected))
                description = L.Text("reason.EventFire") + "\n" + description;
            eventInspector.text = description;
            eventInspector.gameObject.SetActive(description.Length > 0);
            if (startRepair != null)
            {
                var active = s.Events.Accident;
                startRepair.gameObject.SetActive(EventRules.Active(active) && active.TargetId == host.Selection && active.Repair == null);
            }
        }

        private void ResetEventsPanel()
        {
            eventInspector = null;
            crisisMarket = null;
            startRepair = locateFire = locateFacility = null;
        }
    }
}
