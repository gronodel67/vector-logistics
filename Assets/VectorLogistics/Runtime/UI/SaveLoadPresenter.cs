using System;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Runtime
{
    public sealed partial class GameUi
    {
        private string saveSelection, saveName, pendingSave, pendingLoad;
        private bool pendingBackup;
        private Reason saveError;
        private TMP_Text saveMessage;
        private long slotInspection;

        private static StringComparer SlotComparer => Path.DirectorySeparatorChar == '\\'
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

        private void SaveLoad()
        {
            var col = Panel(L.Text(host.Simulation == null ? "menu.load" : "nav.save"));
            string[] slots;
            Reason listError = Reason.None;
            try
            {
                slots = host.SaveSlots().OrderBy(x => !SlotComparer.Equals(x, "quick"))
                    .ThenBy(x => x, StringComparer.Ordinal).ToArray();
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                slots = Array.Empty<string>();
                listError = SaveStore.Classify(error);
            }
            saveSelection = saveSelection == null ? slots.FirstOrDefault() :
                slots.FirstOrDefault(x => SlotComparer.Equals(x, saveSelection));
            var columns = MenuColumns(col);
            var list = ui.Card(columns, 16);
            var detail = ui.Card(columns, 16);
            list.name = "Local slots";
            detail.name = "Slot details";
            ShareMenuWidth(list, detail);
            ui.Heading(list, L.Text("nav.save"), 22);
            if (listError != Reason.None) ui.Label(list, L.Text("reason." + listError), 16, UiTheme.Coral);
            else if (slots.Length == 0) ui.Label(list, L.Text("ui.noSaves"), 16, UiTheme.Muted);
            var rows = new Button[slots.Length];
            var title = ui.Heading(detail, "", 22);
            title.richText = false;
            var metadata = ui.Label(detail, "", 16, UiTheme.Muted);
            metadata.richText = false;
            var load = ui.Button(detail, L.Text("save.load"), () => RequestSlotLoad(saveSelection, false),
                false, true, UiIcon.Load);
            var backup = ui.Button(detail, L.Text("save.backup"), () => RequestSlotLoad(saveSelection, true),
                false, icon: UiIcon.Undo);
            TMP_InputField name = null;
            if (host.Simulation != null)
            {
                ui.Heading(detail, L.Text("save.save"), 20);
                ui.Label(detail, L.Text("save.slot"), 16, UiTheme.Muted);
                name = ui.Input(detail, saveName ??= saveSelection ?? "quick", L.Text("save.slot"), 0);
                name.name = "save.slotName";
                name.interactable = !host.IoBusy;
                var invalid = ui.Label(detail, L.Text("save.invalidName"), 14, UiTheme.Coral);
                var save = ui.Button(detail, L.Text("save.save"), () => RequestSlotSave(name.text),
                    !host.IoBusy, true, UiIcon.Save);
                void UpdateName()
                {
                    saveName = name.text;
                    bool valid = SavePathPolicy.IsValidSlot(saveName);
                    invalid.gameObject.SetActive(!valid);
                    save.interactable = valid && !host.IoBusy;
                }
                name.onValueChanged.AddListener(_ => UpdateName());
                UpdateName();
            }
            saveMessage = ui.Label(detail, "", 16, UiTheme.Muted);
            ShowSaveMessage();
            ui.Help(col, L.Text("save.description", host.BindingLabel("Save")) + "\n\n" + L.Text("save.atomic"));
            var actions = Footer();
            ui.Button(actions, L.Text("online.cloud"), () => Show("cloud"), icon: UiIcon.Save);
            ui.Button(actions, L.Text("report.title"), OpenReport, icon: UiIcon.Info);

            for (int i = 0; i < slots.Length; i++)
            {
                string slot = slots[i];
                rows[i] = PlainButton(list, SlotDisplayName(slot), () => SelectSlot(slot, true), UiIcon.Save);
                rows[i].name = "slot:" + slot;
            }
            SelectSlot(saveSelection, false);

            async void SelectSlot(string slot, bool explicitSelection)
            {
                if (host.IoBusy && explicitSelection) return;
                saveSelection = slot;
                if (explicitSelection && name != null) name.text = slot;
                for (int i = 0; i < slots.Length; i++) SetMenuAccent(rows[i], SlotComparer.Equals(slots[i], slot));
                long inspection = ++slotInspection;
                title.text = slot == null ? L.Text("save.details") : SlotDisplayName(slot);
                metadata.text = L.Text(slot == null ? "save.selectSlot" : "save.menuReading");
                load.interactable = backup.interactable = false;
                if (slot == null) return;
                var primaryTask = host.InspectSlot(slot);
                var backupTask = host.InspectSlot(slot, true);
                var primary = await primaryTask;
                var copy = await backupTask;
                if (inspection != slotInspection || page != "save" || detail == null || !detail.IsChildOf(drawer)) return;
                load.interactable = primary.Success && !host.IoBusy;
                backup.interactable = copy.Success && !host.IoBusy;
                var copyText = L.Text(copy.Success ? "save.backupValid" : "save.backupAbsent");
                if (!primary.Success)
                {
                    metadata.text = L.Text("reason." + primary.Reason) + "\n" + copyText;
                    return;
                }
                var candidate=primary.Candidate;
                var difficulty=candidate.Config.Industry?.Difficulty;
                string date = DateTimeOffset.TryParse(primary.Host.SavedAtUtc, out var saved) ?
                    L.Calendar(saved.ToLocalTime()) : L.Text("online.noData");
                metadata.text = L.Text("save.summary", date, candidate.CurrentTick, candidate.GetSnapshot().State.Seed, primary.Host.BuildId) +
                    (difficulty.HasValue?"\n"+L.Text("industry.difficulty")+": "+L.Text("industry.difficulty."+difficulty.Value):"")+
                    "\n"+copyText;
            }
        }

        private string SlotDisplayName(string slot) => SlotComparer.Equals(slot, "quick") ? L.Text("save.quick") : slot;

        private void ShowSaveMessage()
        {
            if (saveMessage == null) return;
            bool busy = host.IoBusy;
            saveMessage.gameObject.SetActive(busy || saveError != Reason.None);
            saveMessage.color = busy ? UiTheme.Muted : UiTheme.Coral;
            if (busy) saveMessage.text = L.Text("save.busy");
            else if (saveError != Reason.None) saveMessage.text = L.Text("reason." + saveError);
        }

        internal void ShowMenuLoadError(Reason reason)
        {
            if (page == "menu" && host.Simulation == null)
            {
                quickLoadError = reason;
                RefreshQuickAction();
            }
            else if (page == "save")
            {
                saveError = reason;
                ReloadPage();
            }
        }

        private void RequestSlotSave(string slot)
        {
            if (!CanActInMenu || !SavePathPolicy.IsValidSlot(slot)) return;
            string existing;
            try { existing = host.SaveSlots().FirstOrDefault(x => SlotComparer.Equals(x, slot)); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                saveError = SaveStore.Classify(error);
                ShowSaveMessage();
                return;
            }
            if (existing == null) WriteMenuSlot(slot, false);
            else
            {
                pendingSave = existing;
                Show("overwriteSave");
            }
        }

        private async void WriteMenuSlot(string slot, bool overwrite)
        {
            if (!CanActInMenu || slot == null) return;
            saveSelection = slot;
            saveError = Reason.None;
            var saving = host.SaveSlot(slot, allowOverwrite: overwrite);
            ReloadPage();
            var result = await saving;
            if (host == null || page != "save") return;
            if (result == Reason.None) saveSelection = slot;
            saveError = result;
            ReloadPage();
        }

        private void RequestSlotLoad(string slot, bool backup)
        {
            if (!CanActInMenu || slot == null) return;
            if (host.HasUnsavedProgress)
            {
                pendingLoad = slot;
                pendingBackup = backup;
                Show("replaceLoad");
            }
            else host.Load(slot, backup);
        }

        private void ConfirmSlotOperation()
        {
            bool overwrite = page == "overwriteSave";
            var slot = overwrite ? pendingSave : pendingLoad;
            bool useBackup = pendingBackup;
            var col = Panel(L.Text(overwrite ? "save.overwriteTitle" : "save.replaceTitle"));
            ui.Label(col, L.Text(overwrite ? "save.overwriteQuestion" : "save.replaceQuestion"), 17);
            PlainLabel(col, slot ?? "", 20, UiTheme.Text);
            var actions = Footer();
            PreferMenuFocus(ui.Button(actions, L.Text("action.cancel"), Close, icon: UiIcon.Undo));
            MenuDanger(ui.Button(actions, L.Text(overwrite ? "save.overwrite" : "save.load"), () => {
                if (!CanActInMenu || slot == null) return;
                ReturnInMenu();
                if (overwrite) WriteMenuSlot(slot, true);
                else host.Load(slot, useBackup);
            }, slot != null, icon: overwrite ? UiIcon.Save : UiIcon.Load));
        }
    }
}
