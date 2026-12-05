using System.Collections;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using VectorLogistics.Core;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class OutcomeScreenTests
    {
        [UnityTest]
        public IEnumerator TerminalTickOpensCurrentResultAndRevealFinishesWhileSimulationIsPaused()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=Object.FindFirstObjectByType<GameHost>();
            host.HarnessMode=true;
            var config=PresetCatalog.Get("m0-test-v2");
            var simulation=new Simulation(config,20261101);
            while(simulation.Result==Outcome.Running&&simulation.CurrentTick<config.DeadlineTicks-1)simulation.Step();
            host.InstallSimulation(simulation);host.SetSpeed(0);
            Assert.That(host.State.Outcome,Is.EqualTo(Outcome.Running));
            bool reduced=host.Settings.ReducedMotion;
            int motion=UiTheme.MotionMode;
            try
            {
                host.Settings.ReducedMotion=false;UiTheme.MotionMode=0;
                var tick=simulation.Step();
                Assert.That(tick.Outcome,Is.EqualTo(Outcome.LostDeadline));
                host.Observe(tick);
                Assert.That(host.Ui.Page,Is.EqualTo("outcome"));
                Assert.That(host.State.Tick,Is.EqualTo(config.DeadlineTicks));
                Assert.That(Text(host,"Outcome title"),Is.EqualTo(host.L.Text("outcome.defeat").ToUpperInvariant()));
                Assert.That(Text(host,"Outcome reason"),Is.EqualTo(host.L.Text("outcome.reason.LostDeadline")));
                var alpha=host.Ui.CurrentPanel.GetComponent<CanvasGroup>();
                if(!UiTheme.SystemReduced)Assert.That(alpha.alpha,Is.LessThan(1));
                yield return new WaitForSecondsRealtime(1.55f);
                Assert.That(alpha.alpha,Is.EqualTo(1));
                Assert.That(simulation.CurrentTick,Is.EqualTo(tick.Tick));
                host.Ui.Close();
                Assert.That(host.Ui.Canvas.GetComponentsInChildren<Button>().Any(b=>b.name==host.L.Text("nav.contract")&&b.IsInteractable()),Is.True);
            }
            finally{host.Settings.ReducedMotion=reduced;UiTheme.MotionMode=motion;}
        }

        [UnityTest]
        public IEnumerator AllResultsUseLocalizedReasonsAndAccessibleFinalValues()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=Object.FindFirstObjectByType<GameHost>();
            host.HarnessMode=true;host.NewGame(20261101);host.SetSpeed(0);
            var simulation=host.Simulation;
            var before=simulation.ComputeLogicalHash();
            int motion=UiTheme.MotionMode;
            try
            {
                foreach(string language in new[]{"ru","en"})
                {
                    host.SetLanguage(language);UiTheme.MotionMode=1;
                    foreach(var outcome in new[]{Outcome.Won,Outcome.LostDeadline,Outcome.LostInsolvency})
                    {
                        var fixture=simulation.GetSnapshot();
                        fixture.State.Outcome=outcome;
                        long target=IndustryRules.DeliveryTarget(host.Config,fixture.State);
                        fixture.State.Delivered=outcome==Outcome.Won?target:target/2;
                        fixture.State.Cash=outcome==Outcome.Won?fixture.State.Advance+host.Config.TargetProfit:-100;
                        host.RefreshState(fixture);host.Ui.Show("outcome");
                        Assert.That(host.Ui.CurrentPanel.GetComponent<CanvasGroup>().alpha,Is.EqualTo(1));
                        Assert.That(Text(host,"Outcome contract"),Is.EqualTo(host.L.Text("resource."+fixture.State.Industry.Product).ToUpperInvariant()));
                        Assert.That(Text(host,"Outcome reason"),Is.EqualTo(host.L.Text(outcome==Outcome.Won&&host.State.Industry!=null?"industry.victory":outcome==Outcome.Won&&host.State.Town!=null?"town.victoryReason":"outcome.reason."+outcome)));
                        Assert.That(Text(host,"Rival status"),Is.EqualTo(host.L.Text("rival.Running",host.L.Text("rival.days.many",0))));
                        Assert.That(Text(host,"Rival comparison"),Is.EqualTo(host.L.Text("rival.calculating")));
                        var images=host.Ui.CurrentPanel.GetComponentsInChildren<Image>();
                        var icon=host.State.Industry==null?UiIcon.Steel:IconLibrary.ForKey("resource."+host.State.Industry.Product);
                        Assert.That(images.Single(i=>i.name=="Outcome progress "+icon).rectTransform.anchorMax.x,
                            Is.EqualTo((float)fixture.State.Delivered/target).Within(.0001f));
                        Assert.That(images.Single(i=>i.name=="Outcome progress Profit").rectTransform.anchorMax.x,Is.EqualTo(outcome==Outcome.Won?1:0));
                        if(outcome==Outcome.Won)
                        {
                            var motionView=host.Ui.CurrentPanel.GetComponent<OutcomeMotion>();
                            var profit=images.Single(i=>i.name=="Outcome progress Profit");
                            motionView.CaptureRevealAt(.45f);
                            Assert.That(profit.rectTransform.anchorMax.x,Is.GreaterThan(0).And.LessThan(1));
                            motionView.CaptureRevealAt(1.45f);
                            Assert.That(profit.rectTransform.anchorMax.x,Is.EqualTo(1));
                        }
                        Assert.That(host.Ui.Canvas.GetComponentsInChildren<Button>().Where(b=>b.name==host.L.Text("nav.build")).All(b=>!b.IsInteractable()),Is.True);
                        var contract=host.Ui.CurrentPanel.GetComponentsInChildren<Button>().Single(b=>b.name==host.L.Text("nav.contract"));
                        contract.onClick.Invoke();yield return null;
                        Assert.That(host.Ui.Page,Is.EqualTo("contract"));
                        host.Ui.CurrentPanel.GetComponentsInChildren<Button>().Single(b=>b.name==host.L.Text("outcome.title")).onClick.Invoke();
                        Assert.That(host.Ui.Page,Is.EqualTo("outcome"));
                    }
                }
                CollectionAssert.AreEqual(before,simulation.ComputeLogicalHash());
            }
            finally{UiTheme.MotionMode=motion;}
        }

        private static string Text(GameHost host,string name)=>host.Ui.CurrentPanel.GetComponentsInChildren<TMP_Text>()
            .Single(t=>t.name==name).text;
    }
}
