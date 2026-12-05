using System;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using VectorLogistics.Core;

namespace VectorLogistics.Runtime
{
    public sealed partial class GameUi
    {
        private Button continueAction, newContractAction;
        private TMP_Text quickStatus, homeError;
        private Reason quickLoadError, exitSaveError;
        private string offeredSeed;
        private IndustryDifficulty offeredDifficulty = IndustryDifficulty.Normal;
        private (uint Seed, IndustryDifficulty Difficulty) pendingContract;
        private bool awaitingInitialQuickFocus;

        private bool CanActInMenu => !host.IoBusy && !host.ModalInputLocked && !host.LeavingUi && !UnlockGuardActive && !MenuInputConsumed;
        public bool ExitConfirmationOpen => page is "leave" or "quit";

        private void Menu()
        {
            bool pause = host.Simulation != null;
            var col = Panel(L.Text(pause ? "ui.pauseTitle" : "menu.home"));
            awaitingInitialQuickFocus=!pause&&host.CheckingQuickSave&&restoreMenuLocation==null;
            continueAction = ui.Button(col, L.Text("menu.continue"), () => {
                if (!CanActInMenu) return;
                if (pause) Close();
                else if (host.CanContinue) host.Load("quick");
            }, icon: UiIcon.Play);
            if (!pause) quickStatus = ui.Label(col, "", 14, UiTheme.Muted);
            newContractAction = ui.Button(col, L.Text("menu.new"), () => Show("new"), icon: UiIcon.Contract);
            if (RankedNavigation)
            {
                ui.Button(col, L.Text("leaderboard.contract"), () => Show("rankedContracts"), icon: UiIcon.Contract);
                if (pause) ui.Button(col, L.Text("leaderboard.title"), () => Show("leaderboard"), icon: UiIcon.Ledger);
            }
            ui.Button(col, L.Text(pause ? "nav.save" : "menu.load"), () => Show("save"), icon: UiIcon.Load);
            if (pause)
            {
                ui.Button(col, L.Text("nav.settings"), () => Show("settings"), icon: UiIcon.Settings);
                ui.Button(col, L.Text("ui.help"), () => Show("help"), icon: UiIcon.Help);
                ui.Button(col, L.Text("online.profile"), () => Show("profile"), icon: UiIcon.Worker);
                ui.Button(col, L.Text("online.news"), () => Show("news"), icon: UiIcon.Ledger);
            }
            else homeError = ui.Label(col, "", 15, UiTheme.Coral);

            if(pause)ui.Button(col,L.Text("menu.credits"),()=>Show("credits"),icon:UiIcon.Info);
            var rule = ui.Box(col, "Menu divider", UiTheme.Border);
            rule.GetComponent<Image>().raycastTarget = false;
            rule.gameObject.AddComponent<LayoutElement>().preferredHeight = 1;
            var actions=Footer(64);
            if(pause)ui.Button(actions,L.Text("menu.mainMenu"),()=>RequestExit(true),icon:UiIcon.Menu);
            else ui.Button(actions,L.Text("menu.credits"),()=>Show("credits"),icon:UiIcon.Info);
            ui.Button(actions,L.Text("menu.exit"),()=>RequestExit(false),icon:UiIcon.Close);
            RefreshQuickAction();
            PreferMenuFocus(pause || host.CanContinue ? continueAction : newContractAction);
        }

        internal void RefreshQuickAction()
        {
            if (page != "menu" || continueAction == null) return;
            bool pause = host.Simulation != null;
            continueAction.interactable = pause || host.CanContinue;
            SetMenuAccent(continueAction, pause || host.CanContinue);
            SetMenuAccent(newContractAction, !pause && !host.CanContinue);
            if (quickStatus != null)
                quickStatus.text = L.Text(host.CheckingQuickSave ? "save.menuReading" : host.CanContinue ? "save.quick" : "save.noQuick");
            if(awaitingInitialQuickFocus&&!host.CheckingQuickSave)
            {
                awaitingInitialQuickFocus=false;
                if(host.CanContinue&&!host.ModalInputLocked&&!UnlockGuardActive&&
                    EventSystem.current?.currentSelectedGameObject==newContractAction.gameObject)
                {
                    continueAction.Select();
                    tooltip.Hide();
                }
            }
            if (homeError != null)
            {
                homeError.gameObject.SetActive(quickLoadError != Reason.None);
                if (quickLoadError != Reason.None) homeError.text = L.Text("reason." + quickLoadError);
            }
        }

        private static void SetMenuAccent(Button button, bool active)
        {
            button.image.color = active ? UiTheme.Accent : UiTheme.Raised;
            button.GetComponentInChildren<TMP_Text>(true).color = active ? UiTheme.Background : UiTheme.Text;
            foreach (var glyph in button.GetComponentsInChildren<Image>())
                if (glyph != button.image) glyph.color = active ? UiTheme.Background : UiTheme.Text;
        }

        internal void RequestExit(bool toMenu)
        {
            if (!CanActInMenu || toMenu && host.Simulation == null) return;
            if (!ExitConfirmationOpen) exitSaveError = Reason.None;
            Show(toMenu ? "leave" : "quit");
        }

        private void ConfirmLeave()
        {
            bool toMenu = page == "leave";
            bool busy = host.IoBusy;
            bool inGame = host.Simulation != null;
            var col = Panel(L.Text(toMenu ? "menu.mainMenu" : "menu.exit"));
            if (inGame)
            {
                bool unsaved = host.HasUnsavedProgress;
                ui.Heading(col, L.Text(busy ? "save.writing" : unsaved ? "quit.unsavedTitle" : "quit.savedTitle"),
                    20, unsaved ? UiTheme.Coral : UiTheme.Text);
                ui.Label(col, L.Text(toMenu ? "quit.menuBody" : "quit.desktopBody"), 16);
                ui.Label(col, L.Text("quit.slotHelp"), 14, UiTheme.Muted);
            }
            else ui.Label(col, L.Text("menu.quitQuestion"), 18);
            if (exitSaveError != Reason.None) ui.Label(col, L.Text("reason." + exitSaveError), 16, UiTheme.Coral);
            var actions = Footer();
            PreferMenuFocus(ui.Button(actions, L.Text("action.cancel"), Close, !busy, icon: UiIcon.Undo));
            MenuDanger(ui.Button(actions, L.Text(inGame ? "quit.discard" : "menu.exit"),
                () => host.ExitWithoutSaving(toMenu), !busy, icon: UiIcon.Close));
            if (inGame)
                ui.Button(actions, L.Text("quit.save"), () => host.SaveAndExit(toMenu), !busy, true, UiIcon.Save);
        }

        private static void MenuDanger(Button button)
        {
            SetMenuAccent(button, true);
            button.image.color = UiTheme.Coral;
        }

        internal void ShowExitSaveError(Reason reason)
        {
            if (!ExitConfirmationOpen) return;
            exitSaveError = reason;
            ReloadPage();
        }

        private static string RandomSeed()
        {
            var bytes = new byte[4];
            using (var random = System.Security.Cryptography.RandomNumberGenerator.Create()) random.GetBytes(bytes);
            return BitConverter.ToUInt32(bytes, 0).ToString(CultureInfo.InvariantCulture);
        }

        private void NewGame()
        {
            var col = Panel(L.Text("menu.new"));
            var columns = MenuColumns(col);
            var form = ui.Card(columns, 16);
            form.name = "Contract form";
            var contract = ui.Card(columns, 16);
            contract.name = "Contract offer";
            ShareMenuWidth(form, contract);
            ui.Heading(form, L.Text("industry.difficulty"), 21);
            var difficulties = (IndustryDifficulty[])Enum.GetValues(typeof(IndustryDifficulty));
            var choices = new Button[difficulties.Length];
            Action preview = null;
            foreach (var difficulty in difficulties)
            {
                var button = ui.Button(form, L.Text("industry.difficulty." + difficulty), () => {
                    if (offeredDifficulty == difficulty) return;
                    offeredDifficulty = difficulty;
                    preview();
                }, icon: UiIcon.Contract);
                button.name = "difficulty." + difficulty;
                choices[(int)difficulty] = button;
            }
            ui.Heading(form, L.Text("new.seed"), 20);
            var seed = ui.Input(form, offeredSeed ??= RandomSeed(), L.Text("new.seedPlaceholder"), 0);
            seed.name = "contract.seed";
            ui.Button(form, L.Text("new.random"), () => seed.text = RandomSeed(), icon: UiIcon.Undo);
            var error = ui.Label(form, L.Text("new.invalidSeed"), 14, UiTheme.Coral);
            ui.Heading(contract, L.Text("new.offer"), 21);
            var productRow = ui.Row(contract);
            var productIcon = ui.Icon(productRow, UiIcon.Steel, 28, UiTheme.Accent);
            var product = ui.Label(productRow, "", 20);
            var values = ui.Column(contract, 4, 0);
            var fields = new[] { "new.delivery", "new.advance", "new.charge", "new.profit", "new.population", "new.deadline" };
            var measures = new TMP_Text[fields.Length];
            for (int i = 0; i < fields.Length; i++) measures[i] = ui.Label(values, "", 16);
            ui.Label(contract, L.Text("rival.opening"), 14, UiTheme.Muted);
            bool ReadSeed(out uint value) => uint.TryParse(seed.text, NumberStyles.None, CultureInfo.InvariantCulture, out value)
                && seed.text.All(c => c >= '0' && c <= '9');
            var start = ui.Button(Footer(), L.Text("new.start"), () => {
                if (!CanActInMenu || !ReadSeed(out uint value)) return;
                if (host.HasUnsavedProgress)
                {
                    pendingContract = (value, offeredDifficulty);
                    Show("replaceContract");
                }
                else host.StartNewContractFromUi(value, offeredDifficulty, OfferTutorial);
            }, true, true, UiIcon.Play);
            (uint, IndustryDifficulty)? rendered = null;
            preview = () => {
                foreach (var difficulty in difficulties) SetMenuAccent(choices[(int)difficulty], difficulty == offeredDifficulty);
                bool valid = ReadSeed(out uint value);
                error.gameObject.SetActive(!valid);
                start.interactable = valid;
                values.gameObject.SetActive(valid);
                productRow.gameObject.SetActive(valid);
                if (!valid || rendered == (value, offeredDifficulty)) return;
                rendered = (value, offeredDifficulty);
                var offer = EventRules.NewGame(offeredDifficulty, value);
                var config = offer.Config;
                string key = "resource." + offer.Product;
                product.text = L.Text(key);
                productIcon.sprite = IconLibrary.Get(IconLibrary.ForKey(key));
                object[] amounts = { offer.Quantity, L.Money(config.Advance), L.Money(config.StarterCharge),
                    L.Money(config.TargetProfit), config.Town.TargetResidents, config.DeadlineTicks / config.DayTicks };
                for (int i = 0; i < fields.Length; i++) measures[i].text = L.Text(fields[i], amounts[i]);
            };
            seed.onValueChanged.AddListener(value => { offeredSeed = value; preview(); });
            preview();
        }

        private void ConfirmNewContract()
        {
            var col = Panel(L.Text("menu.new"));
            ui.Label(col, L.Text("new.replaceQuestion"), 18);
            var actions = Footer();
            PreferMenuFocus(ui.Button(actions, L.Text("action.cancel"), Close, icon: UiIcon.Undo));
            var target = pendingContract;
            MenuDanger(ui.Button(actions, L.Text("new.start"), () => {
                if (CanActInMenu) host.StartNewContractFromUi(target.Seed, target.Difficulty, OfferTutorial);
            }, icon: UiIcon.Play));
        }

        private RectTransform MenuColumns(Transform parent)
        {
            if (CompactMenu) return ui.Column(parent, 16, 0);
            var row = ui.Row(parent);
            var layout = row.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 16;
            layout.childAlignment = TextAnchor.UpperLeft;
            return row;
        }

        private static void ShareMenuWidth(params RectTransform[] columns)
        {
            foreach (var col in columns)
            {
                var layout = col.GetComponent<LayoutElement>();
                layout.preferredWidth = 0;
                layout.flexibleWidth = 1;
            }
        }
    }
}
