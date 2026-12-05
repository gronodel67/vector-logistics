using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class MenuNavigationTests
    {
        private static IEnumerator OpenGame()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
        }

        [UnityTest]
        public IEnumerator NestedPageReturnsToTheSameControlAndScrollAfterLanguageChange()
        {
            yield return OpenGame();
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();
            host.Ui.ShowSettingsTab(GameUi.ControlsTab);
            yield return null;
            var before=host.Ui.CurrentPanel;
            const string buttonName="binding.Save";
            var button=before.GetComponentsInChildren<Button>().Single(x=>x.name==buttonName);
            button.Select();
            var scroll=before.GetComponentInChildren<SmoothUiScroll>();
            Canvas.ForceUpdateCanvases();
            Assert.That(scroll.content.rect.height,Is.GreaterThan(scroll.viewport.rect.height));
            scroll.verticalNormalizedPosition=.18f;
            host.Ui.Show("help");
            host.SetLanguage(host.L.Language=="ru"?"en":"ru");
            host.Ui.Close();
            yield return null;
            Assert.That(host.Ui.Page,Is.EqualTo("settings"));
            Assert.That(EventSystem.current.currentSelectedGameObject.name,Is.EqualTo(buttonName));
            Assert.That(host.Ui.CurrentPanel.GetComponentInChildren<SmoothUiScroll>().verticalNormalizedPosition,
                Is.EqualTo(.18f).Within(.02f));
        }

        [UnityTest]
        public IEnumerator ClosingAndRelocalizingAPublicRouteInvalidatesItsRequest()
        {
            yield return OpenGame();
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();
            var request=typeof(GameUi).GetField("contentOperation",BindingFlags.Instance|BindingFlags.NonPublic);
            host.Ui.Show("help");
            var original=((CancellationTokenSource)request.GetValue(host.Ui)).Token;
            host.SetLanguage(host.L.Language=="ru"?"en":"ru");
            var translated=((CancellationTokenSource)request.GetValue(host.Ui)).Token;
            Assert.That(original.IsCancellationRequested,Is.True);
            Assert.That(translated.IsCancellationRequested,Is.False);
            host.Ui.Show("new");
            var current=host.Ui.CurrentPanel;
            yield return null;
            Assert.That(translated.IsCancellationRequested,Is.True);
            Assert.That(host.Ui.CurrentPanel,Is.SameAs(current));
            Assert.That(host.Ui.Page,Is.EqualTo("new"));
        }

        [UnityTest]
        public IEnumerator DialogCanCloseDuringItsEntranceInEveryMotionMode()
        {
            yield return OpenGame();
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();
            int previous=UiTheme.MotionMode;
            try
            {
                foreach(int mode in new[]{0,1,2})
                {
                    UiTheme.MotionMode=mode;
                    host.Ui.Show("new");
                    var source=host.Ui.CurrentPanel.GetComponent<CanvasGroup>();
                    host.Ui.Show("quit");
                    var dialog=host.Ui.CurrentPanel.GetComponent<CanvasGroup>();
                    var artwork=host.Ui.CurrentPanel.Find("Menu panel artwork");
                    Assert.That(artwork.GetComponent<Image>().raycastTarget,Is.False);
                    Assert.That(source.interactable||source.blocksRaycasts,Is.False);
                    Assert.That(EventSystem.current.currentSelectedGameObject,Is.EqualTo(Button(host,"action.cancel").gameObject));
                    if(mode!=0||UiTheme.SystemReduced)Assert.That(artwork.localScale,Is.EqualTo(Vector3.one));
                    if(mode==2)Assert.That(dialog.alpha,Is.EqualTo(1));
                    host.Ui.Close();
                    Assert.That(host.Ui.Page,Is.EqualTo("new"));
                    Assert.That(!dialog.gameObject.activeSelf||!dialog.interactable&&!dialog.blocksRaycasts,Is.True);
                    host.Ui.Close();
                    yield return null;
                }
            }
            finally{UiTheme.MotionMode=previous;}
        }

        [UnityTest]
        public IEnumerator OverwriteRequiresItsOwnActionAndRetainsThePreviousBytes()
        {
            yield return OpenGame();
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();
            host.HarnessMode=true;
            host.NewM0DiagnosticGame(41);
            host.SetSpeed(0);
            string slot="menu-"+Guid.NewGuid().ToString("N").Substring(0,20);
            string file=Path.Combine(host.LocalSaveDirectory,slot+".vlsave");
            string backup=Path.Combine(host.LocalSaveDirectory,slot+".bak");
            try
            {
                var saved=host.SaveSlot(slot);
                yield return WaitForIo(host);
                Assert.That(saved.Result,Is.EqualTo(Core.Reason.None));
                byte[] original=File.ReadAllBytes(file);
                host.NewM0DiagnosticGame(42);
                host.SetSpeed(0);
                host.Ui.Show("menu");
                host.Ui.Show("save");
                var input=host.Ui.CurrentPanel.GetComponentInChildren<TMP_InputField>();
                input.text=slot;
                var save=Button(host,"save.save");
                save.Select();
                save.onClick.Invoke();
                Assert.That(host.Ui.Page,Is.EqualTo("overwriteSave"));
                Assert.That(EventSystem.current.currentSelectedGameObject,Is.EqualTo(Button(host,"action.cancel").gameObject));
                Assert.That(save.IsInteractable(),Is.False);
                save.onClick.Invoke();
                Assert.That(host.IoBusy,Is.False);
                Assert.That(File.ReadAllBytes(file),Is.EqualTo(original));

                host.Ui.Close();
                Assert.That(host.Ui.Page,Is.EqualTo("save"));
                Assert.That(EventSystem.current.currentSelectedGameObject.name,Is.EqualTo(host.L.Text("save.save")));
                Assert.That(File.Exists(backup),Is.False);
                Button(host,"save.save").onClick.Invoke();
                Button(host,"save.overwrite").onClick.Invoke();
                yield return WaitForIo(host);
                Assert.That(File.ReadAllBytes(backup),Is.EqualTo(original));
                Assert.That(File.ReadAllBytes(file),Is.Not.EqualTo(original));
            }
            finally
            {
                File.Delete(file);
                File.Delete(backup);
            }
        }

        [UnityTest]
        public IEnumerator QuickSaveFromPauseCanContinueAfterReturningHome()
        {
            if(!Environment.GetCommandLineArgs().Any(arg=>arg.StartsWith("--m5-output=",StringComparison.Ordinal)))
                Assert.Ignore("The quick save flow requires an isolated runtime directory.");
            yield return OpenGame();
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();
            host.HarnessMode=true;
            host.Ui.Show("new");
            var field=host.Ui.CurrentPanel.GetComponentInChildren<TMP_InputField>();
            field.text="4294967296";
            Assert.That(Button(host,"new.start").IsInteractable(),Is.False);
            field.text="00000000042";
            Assert.That(Button(host,"new.start").IsInteractable(),Is.True);
            Button(host,"new.start").onClick.Invoke();
            host.SetSpeed(0);
            Assert.That(host.State.Seed,Is.EqualTo(42));
            if(host.Ui.Page=="tutorial")host.Ui.Close();
            var hash=host.Simulation.ComputeLogicalHash();
            host.Ui.Show("menu");
            Button(host,"menu.mainMenu").onClick.Invoke();
            Button(host,"quit.save").onClick.Invoke();
            double deadline=Time.realtimeSinceStartupAsDouble+15;
            while(host!=null&&Time.realtimeSinceStartupAsDouble<deadline)yield return null;
            Assert.That(host==null,Is.True);
            yield return null;
            var home=UnityEngine.Object.FindFirstObjectByType<GameHost>();
            Assert.That(home.Simulation,Is.Null);
            while(home.CheckingQuickSave&&Time.realtimeSinceStartupAsDouble<deadline)yield return null;
            var resume=Button(home,"menu.continue");
            Assert.That(resume.IsInteractable(),Is.True);
            Assert.That(EventSystem.current.currentSelectedGameObject,Is.EqualTo(resume.gameObject));
            resume.onClick.Invoke();
            yield return WaitForIo(home);
            Assert.That(home.Simulation.ComputeLogicalHash(),Is.EqualTo(hash));
        }

        private static Button Button(GameHost host,string key) =>
            host.Ui.CurrentPanel.GetComponentsInChildren<Button>().Single(x=>x.name==host.L.Text(key));

        private static IEnumerator WaitForIo(GameHost host)
        {
            double deadline=Time.realtimeSinceStartupAsDouble+15;
            while(host.IoBusy&&Time.realtimeSinceStartupAsDouble<deadline)yield return null;
            Assert.That(host.IoBusy,Is.False);
        }
    }
}
