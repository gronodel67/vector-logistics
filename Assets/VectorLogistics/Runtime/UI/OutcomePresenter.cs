using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
using Result=VectorLogistics.Core.Outcome;

namespace VectorLogistics.Runtime
{
    public sealed partial class GameUi
    {
        private Result shownOutcome;
        private long shownOutcomeTick;

        private void Outcome()
        {
            RemoveDrawer();
            if(host.State==null || host.State.Outcome==Result.Running){page="";return;}
            var state=host.State;
            shownOutcome=state.Outcome;
            shownOutcomeTick=state.TerminalTick;
            var config=host.Config;
            bool won=state.Outcome==Result.Won;
            Color accent=won?UiTheme.OutcomeWin:UiTheme.OutcomeLoss;
            drawer=ui.Box(layoutRoot,"Outcome modal",new Color(.025f,.048f,.063f,.76f));
            drawer.GetComponent<Image>().sprite=null;
            UiFactory.Stretch(drawer);
            SetHudModal(true);

            var frame=ui.Box(drawer,"Outcome frame",UiTheme.Border);
            frame.anchorMin=frame.anchorMax=frame.pivot=new Vector2(.5f,.5f);
            var panel=ui.Box(frame,"Outcome report",UiTheme.OutcomePanel);
            UiFactory.Stretch(panel,1,1,1,1);

            var actions=ui.Row(panel);
            actions.name="Outcome actions";
            actions.anchorMin=Vector2.zero;actions.anchorMax=Vector2.right;
            actions.offsetMin=new Vector2(22,16);actions.offsetMax=new Vector2(-22,62);
            var restart=ui.Button(actions,L.Text("menu.new"),()=>Show("new"),true,true,UiIcon.Add);
            restart.image.color=accent;
            ui.Button(actions,L.Text("nav.contract"),()=>Show("contract"),icon:UiIcon.Contract);
            ui.IconButton(actions,UiIcon.Save,L.Text("save.save"),()=>Show("save"));
            ui.IconButton(actions,UiIcon.Menu,L.Text("nav.menu"),()=>Show("menu"));

            var close=ui.IconButton(panel,UiIcon.Close,L.Text("action.close"),Close,true,36);
            var closeRect=(RectTransform)close.transform;
            closeRect.anchorMin=closeRect.anchorMax=closeRect.pivot=Vector2.one;
            closeRect.anchoredPosition=new Vector2(-14,-14);closeRect.sizeDelta=new Vector2(36,36);

            var column=ui.Scroll(panel);
            var scroll=column.GetComponentInParent<SmoothUiScroll>();
            drawerScroll=(RectTransform)scroll.transform;
            UiFactory.Stretch(drawerScroll,8,10,8,74);
            scroll.viewport.GetComponent<Image>().color=Color.clear;
            var stack=column.GetComponent<VerticalLayoutGroup>();
            stack.padding=new RectOffset(13,8,13,4);stack.spacing=6;

            var header=ui.Column(column,1,0);
            header.GetComponent<VerticalLayoutGroup>().padding=new RectOffset(28,28,0,0);
            string contractKey=state.Industry==null?"new.contract":DeliveryKey(state);
            var eyebrow=OutcomeText(header,L.Text(contractKey).ToUpperInvariant(),14,UiTheme.Text);
            eyebrow.name="Outcome contract";
            eyebrow.characterSpacing=3;eyebrow.fontStyle=FontStyles.Bold;
            string date=host.Calendar==null?"":L.Calendar(host.Calendar.At(state.Tick));
            OutcomeText(header,date,13,UiTheme.Muted);
            var seam=ui.Box(column,"Report divider",UiTheme.Border);
            seam.gameObject.AddComponent<LayoutElement>().preferredHeight=1;

            var hero=new GameObject("Outcome emblem",typeof(RectTransform),typeof(LayoutElement),typeof(OutcomeEmblem));
            hero.transform.SetParent(column,false);
            var emblem=hero.GetComponent<OutcomeEmblem>();emblem.Initialize(won,accent);
            var heading=OutcomeText(column,L.Text(won?"outcome.victory":"outcome.defeat").ToUpperInvariant(),58,Color.Lerp(accent,Color.white,.16f));
            heading.name="Outcome title";heading.fontStyle=FontStyles.Bold;heading.characterSpacing=3;
            heading.enableWordWrapping=false;heading.enableAutoSizing=true;heading.fontSizeMin=32;heading.fontSizeMax=58;
            var reason=OutcomeText(column,L.Text(won&&state.Industry!=null?"industry.victory":won&&state.Town!=null?"town.victoryReason":"outcome.reason."+state.Outcome),17,UiTheme.Text);reason.name="Outcome reason";
            RankedOutcome(column);
            AddRivalCard(column);

            var metrics=ui.Row(column);metrics.name="Outcome metrics";
            Image steel=OutcomeMetric(metrics,IconLibrary.ForKey(DeliveryKey(state)),DeliveryKey(state),state.Delivered.ToString(),IndustryRules.DeliveryTarget(config,state).ToString(),accent);
            long profit=state.Cash-state.Advance;
            Image profitBar=OutcomeMetric(metrics,UiIcon.Profit,"ui.profit",L.Money(profit),L.Money(config.TargetProfit),accent);
            if(state.Town!=null){var population=OutcomeMetric(metrics,UiIcon.Bunkhouse,"town.residents",TownPopulation.Permanent(state).ToString(),config.Town.TargetResidents.ToString(),accent);population.rectTransform.anchorMax=new Vector2(Ratio(TownPopulation.Permanent(state),config.Town.TargetResidents),1);}
            if(state.Industry!=null)
            {
                OutcomeText(column,L.Text("industry.outcomeInfo",state.Tick,config.DeadlineTicks,state.Seed,L.Text("industry.difficulty."+config.Industry.Difficulty)),13,UiTheme.Muted);
                OutcomeText(column,L.Text("industry.outcomeVersion",config.RulesVersion,state.ConfigHash),12,UiTheme.Muted);
            }
            closeRect.SetAsLastSibling();
            drawer.gameObject.AddComponent<OutcomeMotion>().Initialize(frame,emblem,hero.GetComponent<LayoutElement>(),heading,
                accent,host.Settings.ReducedMotion,steel,Ratio(state.Delivered,IndustryRules.DeliveryTarget(config,state)),profitBar,Ratio(profit,config.TargetProfit));
        }
        private TMP_Text rivalStatus, rivalComparison;
        private Image rivalIcon;
        private long lastRivalTick = -1;
        private Result lastRivalOutcome;
        private RivalFailure lastRivalFailure;

        private void AddRivalCard(Transform parent, bool details = false)
        {
            if (host.Rival == null) return;
            var card = ui.Card(parent);
            var row = ui.Row(card);
            rivalIcon = ui.Icon(row, UiIcon.Clock, 26, UiTheme.Accent);
            var text = ui.Column(row, 3, 0);
            text.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            ui.Label(text, L.Text("rival.title"), 16);
            rivalStatus = ui.Label(text, "", 16);
            rivalStatus.name = "Rival status";
            rivalComparison = ui.Label(card, "", 14);
            rivalComparison.name = "Rival comparison";
            if (details)
                ui.Help(card, L.Text("rival.strategy", host.Config.RulesVersion, RivalSnapshot.CurrentStrategy));
            lastRivalTick = -1;
            RefreshRivalCard();
        }

        internal void RefreshRivalCard()
        {
            if ((page != "outcome" && page != "contract") || rivalStatus == null || host.Rival == null) return;
            var summary = host.Rival.Summary;
            long days = summary.Tick / host.Config.DayTicks;
            long shownTick = summary.Finished ? summary.Tick : days * host.Config.DayTicks;
            if (lastRivalTick == shownTick && lastRivalOutcome == summary.Outcome && lastRivalFailure == summary.Failure) return;
            lastRivalTick = shownTick; lastRivalOutcome = summary.Outcome; lastRivalFailure = summary.Failure;
            var icon = summary.Failure != RivalFailure.None ? UiIcon.Error : summary.Outcome == Result.Won ? UiIcon.Check :
                summary.Finished ? UiIcon.Deadline : UiIcon.Clock;
            rivalIcon.sprite = IconLibrary.Get(icon);
            string status = summary.Failure != RivalFailure.None ? "rival.error."+summary.Failure : "rival."+summary.Outcome;
            rivalStatus.text = L.Text(status, summary.Finished ?
                L.Text("rival.resultTime", RivalDays(days), RivalTime(summary.Tick)) : RivalDays(days));
            int? comparison = summary.CompareVictory(host.State.Outcome, host.State.TerminalTick);
            string caption = comparison.HasValue
                ? comparison.Value == 0 ? L.Text("rival.tie") : L.Text(comparison.Value < 0 ? "rival.playerFaster" : "rival.faster",
                    RivalTime(Math.Abs(host.State.TerminalTick - summary.Tick)))
                : !summary.Finished && host.State.Outcome != Result.Running ? L.Text("rival.calculating") : "";
            rivalComparison.text = caption;
            rivalComparison.gameObject.SetActive(caption.Length != 0);
        }

        private string RivalTime(long ticks)
        {
            var culture = System.Globalization.CultureInfo.GetCultureInfo(L.Language == "en" ? "en-US" : "ru-RU");
            return L.Text("rival.exactTime", ticks, (ticks / 10m).ToString("N1", culture));
        }

        private string RivalDays(long days)
        {
            long last = days % 10, lastTwo = days % 100;
            string form = L.Language == "en" ? days == 1 ? "one" : "many" :
                lastTwo >= 11 && lastTwo <= 14 ? "many" : last == 1 ? "one" : last >= 2 && last <= 4 ? "few" : "many";
            return L.Text("rival.days."+form, days);
        }

        private TMP_Text OutcomeText(Transform parent,string value,int size,Color color)
        {
            var label=ui.Label(parent,value,size,color);
            label.alignment=TextAlignmentOptions.Center;
            // Height is determined by actual localized wrapping; the report body scrolls.
            label.overflowMode=TextOverflowModes.Overflow;
            return label;
        }

        private Image OutcomeMetric(Transform parent,UiIcon icon,string key,string value,string target,Color accent)
        {
            var card=ui.Card(parent,11);card.name="Outcome metric "+icon;
            card.GetComponent<Image>().color=UiTheme.OutcomeTile;
            var layout=card.GetComponent<LayoutElement>();layout.preferredWidth=0;layout.flexibleWidth=1;
            card.GetComponent<VerticalLayoutGroup>().spacing=3;
            var labelRow=ui.Row(card);labelRow.GetComponent<LayoutElement>().minHeight=24;
            ui.Icon(labelRow,icon,22,accent);
            var label=ui.Label(labelRow,L.Text(key),14,UiTheme.Muted);
            label.GetComponent<LayoutElement>().flexibleWidth=1;
            var amount=ui.Label(card,value,24);amount.fontStyle=FontStyles.Bold;
            ui.Label(card,L.Text("outcome.target",target),13,UiTheme.Muted);
            var bar=ui.Progress(card,0,accent);bar.name="Outcome progress "+icon;
            return bar;
        }

        private static float Ratio(long actual,long goal)=>Mathf.Clamp01((float)(actual/(double)Math.Max(1,goal)));

        private bool hudModal;
        private void SetHudModal(bool active)
        {
            hudModal=active;
            void SetGroup(RectTransform root)
            {
                if(root==null)return;
                var group=root.GetComponent<CanvasGroup>();
                if(group==null&&active)group=root.gameObject.AddComponent<CanvasGroup>();
                if(group==null)return;
                group.interactable=group.blocksRaycasts=!active;
            }
            SetGroup(hud);SetGroup(nav);
        }
    }
}
