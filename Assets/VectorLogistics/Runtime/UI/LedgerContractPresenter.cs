using System;
using System.Linq;
using VectorLogistics.Core;
namespace VectorLogistics.Runtime
{
    public sealed partial class GameUi
    {
        private TMPro.TMP_Text contractSteel,contractProfit,contractDeadline,contractPopulation;private UnityEngine.UI.Image contractSteelBar,contractProfitBar;
        private TMPro.TMP_Text ledgerCash,ledgerProfit;
        private void Ledger(){var col=Panel(L.Text("nav.ledger"));var summary=ui.Card(col);var row=ui.Row(summary);ui.Icon(row,UiIcon.Cash,32,UiTheme.Accent);ledgerCash=ui.Label(row,L.Money(host.State.Cash),24);var profit=ui.Row(summary);ui.Icon(profit,UiIcon.Profit,24);ledgerProfit=ui.Label(profit,L.Money(host.State.Cash-host.State.Advance),20);details=ui.Label(col,LedgerText(),14);}
        private void Contract()
        {
            var col=Panel(L.Text("nav.contract"));
            bool finished=host.State.Outcome!=VectorLogistics.Core.Outcome.Running;
            if(finished)
            {
                ui.Button(col,L.Text("outcome.title"),()=>Show("outcome"),icon:UiIcon.Contract);
                AddRivalCard(col,true);
            }
            ContractCards(col);
            if(!finished)AddRivalCard(col,true);
            ui.Help(col,ContractText(finished));
        }
        private void ContractCards(UnityEngine.Transform col)
        {
            var s=host.State;var c=host.Config;
            foreach(bool steel in new[]{true,false}){var card=ui.Card(col);var row=ui.Row(card);ui.Icon(row,steel?IconLibrary.ForKey(DeliveryKey(s)):UiIcon.Profit,32,UiTheme.Accent);ui.Label(row,L.Text(steel?DeliveryKey(s):"ui.profit"),18);var label=ui.Label(card,"",24);var bar=ui.Progress(card,0);if(steel){contractSteel=label;contractSteelBar=bar;}else{contractProfit=label;contractProfitBar=bar;}}
            if(s.Town!=null){var population=ui.Card(col);ui.Icon(population,UiIcon.Bunkhouse,28,UiTheme.Accent);contractPopulation=ui.Label(population,"",22);}
            var deadline=ui.Row(col);ui.Icon(deadline,UiIcon.Deadline,28,UiTheme.Coral);contractDeadline=ui.Label(deadline,"",18);UpdateContractCards();
        }
        private void UpdateContractCards(){if(contractSteel==null||host.State==null)return;var s=host.State;var c=host.Config;if(contractPopulation!=null&&s.Town!=null)contractPopulation.text=L.Text("town.populationGoal",TownPopulation.Permanent(s),c.Town.TargetResidents);contractSteel.text=L.Text("ui.goal",s.Delivered,IndustryRules.DeliveryTarget(c,s));contractProfit.text=L.Text("ui.goal",L.Money(s.Cash-s.Advance),L.Money(c.TargetProfit));contractDeadline.text=L.Text("ui.deadline")+": "+System.Math.Max(0,c.DeadlineTicks-s.Tick)/600;contractSteelBar.rectTransform.anchorMax=new UnityEngine.Vector2(UnityEngine.Mathf.Clamp01((float)s.Delivered/System.Math.Max(1,IndustryRules.DeliveryTarget(c,s))),1);contractProfitBar.rectTransform.anchorMax=new UnityEngine.Vector2(UnityEngine.Mathf.Clamp01((float)(s.Cash-s.Advance)/System.Math.Max(1,c.TargetProfit)),1);}
        private string LedgerText()
        {
            if(host.State==null)return "";var s=host.State;
            return L.Text("ledger.summary",L.Money(s.Advance),L.Money(s.Cash),L.Money(s.Cash-s.Advance),L.Money(s.Obligations.Where(x=>x.Kind==0).Sum(x=>x.Unpaid)),L.Money(s.Obligations.Where(x=>x.Kind==1).Sum(x=>x.Unpaid)))+"\n\n"+string.Join("\n",s.Ledger.OrderByDescending(x=>x.Id).Take(80).Select(x=>L.Text("ledger.row",x.Tick,L.Text("ledgerKind."+x.Kind),(x.Delta>=0?"+":"")+L.Money(x.Delta),L.Money(x.After))));
        }
        private string ContractText(bool outcome)
        {
            if(host.State==null)return "";var s=host.State;var c=host.Config;
            if(s.Industry!=null)return L.Text("industry.contractInfo",L.Text("industry.difficulty."+c.Industry.Difficulty),L.Text(DeliveryKey(s)),s.Tick,c.DeadlineTicks)+
                "\n\n"+L.Text("contract.version",s.Seed,c.PresetId,s.ConfigHash,host.Content.BuildId,s.TerminalTick,
                    TimeSpan.FromMilliseconds(s.Tick*100).ToString(@"hh\:mm\:ss"),host.Clock.ActiveRealSeconds.ToString("F1"),host.Clock.PausedSeconds.ToString("F1"));
            return (outcome?L.Text("outcome."+s.Outcome)+"\n\n":"")+L.Text("contract.conditions",L.Money(s.Cash),L.Money(s.Advance),L.Money(s.Cash-s.Advance),L.Money(c.TargetProfit),s.Delivered,IndustryRules.DeliveryTarget(c,s),c.DeadlineTicks,s.Tick,s.NegativeTicks,c.InsolvencyTicks)+"\n\n"+L.Text("contract.recipe")+"\n\n"+L.Text("contract.version",s.Seed,c.PresetId,s.ConfigHash,host.Content.BuildId,s.TerminalTick,TimeSpan.FromMilliseconds(s.Tick*100).ToString(@"hh\:mm\:ss"),host.Clock.ActiveRealSeconds.ToString("F1"),host.Clock.PausedSeconds.ToString("F1"));
        }
    }
}
