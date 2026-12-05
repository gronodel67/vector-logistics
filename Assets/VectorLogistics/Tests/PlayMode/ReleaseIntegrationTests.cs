using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class ReleaseIntegrationTests
    {
        [UnityTest]
        public IEnumerator RepeatedSectionAndSettingsTabKeepTheSamePanel()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();
            host.NewGame(42);
            host.SetSpeed(0);
            var market=host.Ui.Canvas.transform.Find("Actions").GetComponentsInChildren<Button>()
                .Single(button=>button.name==host.L.Text("nav.market"));
            market.onClick.Invoke();
            var panel=host.Ui.CurrentPanel;
            var scroll=panel.GetComponentInChildren<ScrollRect>();
            Canvas.ForceUpdateCanvases();
            scroll.verticalNormalizedPosition=0;
            float position=scroll.verticalNormalizedPosition;
            market.onClick.Invoke();
            Assert.That(host.Ui.CurrentPanel,Is.SameAs(panel));
            Assert.That(scroll.verticalNormalizedPosition,Is.EqualTo(position));

            host.Ui.ShowSettingsTab(GameUi.ControlsTab);
            var controls=host.Ui.CurrentPanel;
            var controlTab=controls.GetComponentsInChildren<Button>()
                .Single(button=>button.name==host.L.Text("binding.title"));
            controlTab.onClick.Invoke();
            Assert.That(host.Ui.CurrentPanel,Is.SameAs(controls));
            host.Ui.ShowSettingsTab(1);
            Assert.That(host.Ui.CurrentPanel,Is.Not.SameAs(controls));
            Assert.That(host.Ui.CurrentPanel.GetComponentsInChildren<TMP_Text>()
                .Any(label=>label.text==host.L.Text("settings.sfx")),Is.True);
        }

        [UnityTest]
        public IEnumerator PauseCanCancelOrReturnToAMainMenuWithoutASession()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();
            host.NewGame(42);
            host.SetSpeed(0);
            var simulation=host.Simulation;
            var savedSlots=host.SaveSlots();
            host.Ui.Show("menu");
            Click(host,"menu.mainMenu");
            Assert.That(host.Ui.Page,Is.EqualTo("leave"));
            Assert.That(host.Ui.CurrentPanel.GetComponentsInChildren<Button>()
                .Any(button=>button.name==host.L.Text("quit.save")),Is.True);
            Click(host,"action.cancel");
            Assert.That(host.Ui.Page,Is.EqualTo("menu"));
            Assert.That(host.Simulation,Is.SameAs(simulation));
            Click(host,"menu.mainMenu");
            Click(host,"quit.discard");

            float deadline=Time.realtimeSinceStartup+10;
            while(host!=null&&Time.realtimeSinceStartup<deadline)yield return null;
            Assert.That(host==null,Is.True);
            yield return null;
            var menu=UnityEngine.Object.FindFirstObjectByType<GameHost>();
            Assert.That(menu,Is.Not.Null);
            Assert.That(menu.Ui.Page,Is.EqualTo("menu"));
            Assert.That(menu.Simulation,Is.Null);
            Assert.That(menu.Rival,Is.Null);
            Assert.That(menu.SaveSlots(),Is.EquivalentTo(savedSlots));
            Assert.That(menu.Ui.Canvas.transform.Find("Actions").gameObject.activeSelf,Is.False);

            static void Click(GameHost target,string key)=>target.Ui.CurrentPanel.GetComponentsInChildren<Button>()
                .Single(button=>button.name==target.L.Text(key)).onClick.Invoke();
        }

        [Test]
        public void SettingsKeepLastVerifiedBackupWhenPrimaryIsDamaged()
        {
            string root=Path.Combine(Application.temporaryCachePath,"m6-settings-test-"+Guid.NewGuid().ToString("N"));
            try
            {
                var store=new SettingsStore(root);
                var settings=new HostSettings{Quality=GraphicsPreset.High,HideTutorial=true,Language="en"};
                store.Save(settings);
                settings.Music=20;
                store.Save(settings);
                string profile=Path.Combine(root,SettingsStore.ProfileName);
                File.WriteAllText(profile,"broken");
                var recovered=store.Load();
                Assert.That(store.Recovered,Is.True);
                Assert.That(recovered.Quality==GraphicsPreset.High && recovered.HideTutorial && recovered.Language=="en",Is.True);
                Assert.That(recovered.Music,Is.EqualTo(50));
                byte[] backup=File.ReadAllBytes(profile+".bak");
                store.Save(recovered);
                Assert.That(File.ReadAllBytes(profile+".bak"),Is.EqualTo(backup));
            }
            finally
            {
                if(Directory.Exists(root)) Directory.Delete(root,true);
            }
        }

        [TestCase(3,false,false,GraphicsPreset.Low)]
        [TestCase(4,false,true,GraphicsPreset.Low)]
        [TestCase(5,true,false,GraphicsPreset.Medium)]
        [TestCase(6,true,true,GraphicsPreset.High)]
        public void GraphicsProfileMigratesLegacyFlags(int version,bool medium,bool high,GraphicsPreset expected)
        {
            string root=Path.Combine(Application.temporaryCachePath,"vl-graphics-"+Guid.NewGuid().ToString("N"));
            var store=new SettingsStore(root);
            try
            {
                string legacy="{\"Width\":1280,\"Height\":720,\"WindowWidth\":1100,\"WindowHeight\":680,"+
                    "\"Fullscreen\":false,\"ReducedMotion\":false,\"DiagnosticTrace\":false,\"UiScale\":100,"+
                    "\"Music\":24,\"Sfx\":72,\"VSync\":false,\"FrameLimit\":120,\"Language\":\"en\","+
                    "\"QuietMusicWhenMinimized\":true,\"Animations\":0,\"Weather\":true,\"HideTutorial\":false,"+
                    $"\"Medium\":{(medium?"true":"false")},\"High\":{(high?"true":"false")}}}";
                string previous=Path.Combine(root,$"settings-v{version}.json");
                File.WriteAllText(previous,legacy);
                var settings=store.Load();
                Assert.That(settings.Quality,Is.EqualTo(expected));
                Assert.That(store.Recovered,Is.False);
                Assert.That((settings.Music,settings.Sfx,settings.WindowWidth,settings.WindowHeight,settings.FrameLimit),
                    Is.EqualTo((24,72,1100,680,120)));
                Assert.That(settings.QuietMusicWhenMinimized,Is.True);
                settings.PreviousQuality=settings.Quality;
                settings.Quality=GraphicsPreset.Ultra;
                store.Save(settings);
                Assert.That(store.Load().Quality,Is.EqualTo(GraphicsPreset.Ultra));
                Assert.That(store.Load().PreviousQuality,Is.EqualTo(expected));
                Assert.That(File.ReadAllText(previous),Is.EqualTo(legacy));
            }
            finally{Directory.Delete(root,true);}
        }

        [UnityTest]
        public IEnumerator UnavailableUltraKeepsCurrentWorldAndRecoversSavedPreset()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();
            var russian=new LocalizationCatalog(host.Content.Russian.text,"ru");
            var english=new LocalizationCatalog(host.Content.English.text,"en");
            Assert.That(russian.Text("settings.ultra"),Is.EqualTo("Ультра"));
            Assert.That(russian.Text("settings.ultraContentUnavailable"),Is.EqualTo("Ресурсы «Ультра» недоступны."));
            Assert.That(english.Text("settings.ultra"),Is.EqualTo("Ultra"));
            Assert.That(english.Text("settings.ultraContentUnavailable"),Is.EqualTo("Ultra assets are unavailable."));
            host.NewGame(14);
            host.SetSpeed(0);
            host.Settings.Quality=GraphicsPreset.High;
            host.ApplySettings(false);
            var world=host.World;
            var pipeline=QualitySettings.renderPipeline;
            byte[] hash=host.Simulation.ComputeLogicalHash();
            byte[] settings=StrictJson.Encode(host.Settings);
            host.Ui.ShowSettingsTab(GameUi.GraphicsTab);
            var dropdown=host.Ui.CurrentPanel.GetComponentsInChildren<TMP_Dropdown>()
                .Single(item=>item.options.Any(option=>option.text==host.L.Text("settings.ultra")));
            dropdown.value=(int)GraphicsPreset.Ultra;
            Assert.That(dropdown.value,Is.EqualTo((int)GraphicsPreset.High));
            Assert.That(host.World,Is.SameAs(world));
            Assert.That(QualitySettings.renderPipeline,Is.SameAs(pipeline));
            Assert.That(host.Simulation.ComputeLogicalHash(),Is.EqualTo(hash));
            Assert.That(StrictJson.Encode(host.Settings),Is.EqualTo(settings));
            host.Settings.PreviousQuality=GraphicsPreset.Medium;
            host.Settings.Quality=GraphicsPreset.Ultra;
            host.ApplySettings(false);
            Assert.That(host.Settings.Quality,Is.EqualTo(GraphicsPreset.Medium));
            Assert.That(host.World,Is.SameAs(world));
            Assert.That(host.Simulation.ComputeLogicalHash(),Is.EqualTo(hash));
        }

        [TestCase("ru-RU","ru")]
        [TestCase("uk_UA.UTF-8","ru")]
        [TestCase("be-BY","ru")]
        [TestCase("kk-KZ","ru")]
        [TestCase("uz-Latn-UZ","ru")]
        [TestCase("hy-AM","ru")]
        [TestCase("ro-MD","ru")]
        [TestCase("ro-RO","en")]
        [TestCase("en-KZ","en")]
        [TestCase("ja-JP","en")]
        [TestCase("C.UTF-8","en")]
        public void SystemLanguageMapsDisplayLocaleToAvailableTranslations(string locale,string expected)
        {
            var defaults=new HostSettings();
            Assert.That(defaults.Language,Is.EqualTo(LocalizationCatalog.SystemPreference));
            Assert.That(defaults.PauseWhenMinimized||defaults.QuietMusicWhenMinimized,Is.False);
            Assert.That(LocalizationCatalog.LanguageForLocale(locale),Is.EqualTo(expected));
            Assert.That(LocalizationCatalog.ResolveLanguage("ru"),Is.EqualTo("ru"));
            Assert.That(LocalizationCatalog.ResolveLanguage("en"),Is.EqualTo("en"));
        }

        [UnityTest]
        public IEnumerator AudioSlidersUpdateIndependentValuesAndAccessibleReadouts()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();
            string root=Path.Combine(Application.temporaryCachePath,"m6-volume-"+Guid.NewGuid().ToString("N"));
            try
            {
                var store=new SettingsStore(root);
                SetHostField(host,"settingsStore",store);
                host.Ui.ShowSettingsTab(1);
                var panel=host.Ui.CurrentPanel;
                var sliders=panel.GetComponentsInChildren<Slider>();
                Assert.That(sliders.Length,Is.EqualTo(2));
                var music=sliders.Single(slider=>slider.name==host.L.Text("settings.music"));
                var effects=sliders.Single(slider=>slider.name==host.L.Text("settings.sfx"));
                music.value=27;
                Assert.That(host.Settings.Music,Is.EqualTo(27));
                Assert.That(host.Settings.Sfx,Is.EqualTo(effects.value));
                effects.value=0;
                Assert.That(host.Settings.Sfx,Is.Zero);
                Assert.That(host.Settings.Music,Is.EqualTo(27));
                Assert.That(panel.GetComponentsInChildren<TMP_Text>()
                    .Select(label=>label.text),Does.Contain(host.L.Text("settings.volumePercent",27))
                    .And.Contain(host.L.Text("settings.volumePercent",0)));
                yield return new WaitForSecondsRealtime(.45f);
                Assert.That(store.Load().Music,Is.EqualTo(27));
                Assert.That(store.Load().Sfx,Is.Zero);
            }
            finally
            {
                if(Directory.Exists(root))Directory.Delete(root,true);
            }
        }

        [UnityTest]
        public IEnumerator ExitSaveFailureLeavesDialogOpenAndRetrySavesTheSameGame()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();
            host.NewGame(42);
            host.SetSpeed(0);
            string root=Path.Combine(Application.temporaryCachePath,"m6-exit-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            string saves=Path.Combine(root,"Saves");
            try
            {
                File.WriteAllText(saves,"simulated file in place of save directory");
                SetHostField(host,"dataRoot",root);
                host.QuitWithFeedback();
                Assert.That(host.Ui.Page,Is.EqualTo("quit"));
                Assert.That(host.Ui.CurrentPanel.GetComponentsInChildren<TMP_Text>()
                    .Any(label=>label.text==host.L.Text("quit.unsavedTitle")),Is.True);
                Click("quit.save");
                Assert.That(host.Ui.Page,Is.EqualTo("quit"));
                Assert.That(host.Ui.CurrentPanel.GetComponentsInChildren<TMP_Text>()
                    .Any(label=>label.text==host.L.Text("reason.SaveWriteFailed")),Is.True);

                File.Delete(saves);
                Click("action.cancel");
                Assert.That(host.Ui.Page,Is.Empty);
                host.Save("quick");
                yield return new WaitUntil(()=>!host.IoBusy);
                host.QuitWithFeedback();
                Assert.That(host.Ui.CurrentPanel.GetComponentsInChildren<TMP_Text>()
                    .Any(label=>label.text==host.L.Text("quit.savedTitle")),Is.True);
                Click("action.cancel");
                host.Ui.Show("menu");
                Click("menu.mainMenu");
                byte[] hash=host.Simulation.ComputeLogicalHash();
                var config=host.Config;
                Click("quit.save");
                float deadline=Time.realtimeSinceStartup+10;
                while(host!=null&&Time.realtimeSinceStartup<deadline)yield return null;
                Assert.That(host==null,Is.True);
                var read=new SaveStore(saves,config).ValidateLoadAsync("quick",config);
                yield return new WaitUntil(()=>read.IsCompleted);
                Assert.That(read.Result.Success,Is.True);
                Assert.That(read.Result.Candidate.ComputeLogicalHash(),Is.EqualTo(hash));
            }
            finally
            {
                if(Directory.Exists(root))Directory.Delete(root,true);
            }

            void Click(string key)=>host.Ui.CurrentPanel.GetComponentsInChildren<Button>()
                .Single(button=>button.name==host.L.Text(key)).onClick.Invoke();
        }

        private static void SetHostField(GameHost host,string name,object value)=>
            typeof(GameHost).GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).SetValue(host,value);

        [UnityTest]
        public IEnumerator ResetSettingsWarnsAndResetsTheWholeProfileWithoutChangingTheSession()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();
            host.NewGame(42);
            host.SetSpeed(0);
            var simulation=host.Simulation;
            byte[] hash=simulation.ComputeLogicalHash();
            string[] slots=host.SaveSlots();
            string root=Path.Combine(Application.temporaryCachePath,"vl-reset-"+Guid.NewGuid().ToString("N"));
            var store=new SettingsStore(root);
            SetHostField(host,"settingsStore",store);
            try
            {
                var pause=host.Bindings.Slots.Single(slot=>slot.Action.name=="Pause");
                var legacy=new[]{new ControlOverride{Id=pause.Id,Path="<Keyboard>/p"}};
                string legacyControls=Path.Combine(root,"controls-v1.json");
                File.WriteAllBytes(legacyControls,StrictJson.Encode(legacy));
                Assert.That(store.Load().ControlOverrides.Single().Path,Is.EqualTo("<Keyboard>/p"));

                host.SetLanguage("en");
                host.Settings.PauseWhenMinimized=true;
                host.Settings.QuietMusicWhenMinimized=true;
                host.Settings.HideTutorial=true;
                host.Settings.Width=2560;
                host.Settings.Height=1440;
                host.Settings.WindowWidth=1160;
                host.Settings.WindowHeight=660;
                host.Settings.UiScale=125;
                host.Settings.Music=19;
                host.Settings.Sfx=23;
                host.Settings.Weather=false;
                host.Settings.VSync=false;
                host.Settings.FrameLimit=144;
                host.ApplySettings();
                var saveBinding=typeof(GameHost).GetMethod("SaveBinding",BindingFlags.NonPublic|BindingFlags.Instance);
                Assert.That(saveBinding.Invoke(host,new object[]{pause,"<Keyboard>/p"}),Is.EqualTo(true));
                Assert.That(pause.Path,Is.EqualTo("<Keyboard>/p"));

                host.Ui.ShowSettingsTab(1);
                Click("settings.resetAll");
                Assert.That(host.Ui.Page,Is.EqualTo("settingsReset"));
                Assert.That(host.Settings.Music,Is.EqualTo(19));
                Assert.That(store.Load().Music,Is.EqualTo(19));
                Click("action.cancel");
                Assert.That(host.Ui.Page,Is.EqualTo("settings"));
                Assert.That(host.Ui.CurrentPanel.GetComponentsInChildren<Slider>().Length,Is.EqualTo(2));
                Assert.That(pause.Path,Is.EqualTo("<Keyboard>/p"));

                Click("settings.resetAll");
                Click("settings.resetConfirm");
                var expected=new HostSettings{ControlOverrides=Array.Empty<ControlOverride>()};
                Assert.That(StrictJson.Encode(host.Settings),Is.EqualTo(StrictJson.Encode(expected)));
                Assert.That(StrictJson.Encode(new SettingsStore(root).Load()),Is.EqualTo(StrictJson.Encode(expected)));
                Assert.That(File.ReadAllBytes(legacyControls),Is.EqualTo(StrictJson.Encode(legacy)));
                Assert.That(pause.Path,Is.EqualTo(pause.DefaultPath));
                Assert.That(host.Ui.Page,Is.EqualTo("settings"));
                Assert.That(host.L.Language,Is.EqualTo(LocalizationCatalog.ResolveLanguage(LocalizationCatalog.SystemPreference)));
                Assert.That(host.Simulation,Is.SameAs(simulation));
                Assert.That(simulation.ComputeLogicalHash(),Is.EqualTo(hash));
                Assert.That(host.SaveSlots(),Is.EquivalentTo(slots));
            }
            finally{Directory.Delete(root,true);}

            void Click(string key)=>host.Ui.CurrentPanel.GetComponentsInChildren<Button>()
                .Single(button=>button.name==host.L.Text(key)).onClick.Invoke();
        }

        [UnityTest]
        public IEnumerator AudioResetUpdatesOpenSlidersAndKeepsOtherSettings()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();
            string root=Path.Combine(Application.temporaryCachePath,"vl-audio-reset-"+Guid.NewGuid().ToString("N"));
            var store=new SettingsStore(root);
            SetHostField(host,"settingsStore",store);
            try
            {
                host.Settings.UiScale=125;
                host.Settings.Weather=false;
                host.Settings.QuietMusicWhenMinimized=true;
                host.ApplySettings();
                host.Ui.ShowSettingsTab(1);
                var panel=host.Ui.CurrentPanel;
                var music=panel.GetComponentsInChildren<Slider>().Single(slider=>slider.name==host.L.Text("settings.music"));
                var effects=panel.GetComponentsInChildren<Slider>().Single(slider=>slider.name==host.L.Text("settings.sfx"));
                music.value=13;
                effects.value=0;
                var before=StrictJson.Decode<HostSettings>(StrictJson.Encode(host.Settings));
                panel.GetComponentsInChildren<Button>().Single(button=>button.name==host.L.Text("settings.resetAudio")).onClick.Invoke();
                Assert.That(host.Ui.CurrentPanel,Is.SameAs(panel));
                Assert.That(music.value,Is.EqualTo(HostSettings.DefaultMusic));
                Assert.That(effects.value,Is.EqualTo(HostSettings.DefaultSfx));
                Assert.That(panel.GetComponentsInChildren<TMP_Text>().Select(label=>label.text),
                    Does.Contain(host.L.Text("settings.volumePercent",HostSettings.DefaultMusic))
                    .And.Contain(host.L.Text("settings.volumePercent",HostSettings.DefaultSfx)));
                before.Music=HostSettings.DefaultMusic;
                before.Sfx=HostSettings.DefaultSfx;
                Assert.That(StrictJson.Encode(host.Settings),Is.EqualTo(StrictJson.Encode(before)));
                Assert.That(StrictJson.Encode(new SettingsStore(root).Load()),Is.EqualTo(StrictJson.Encode(before)));
            }
            finally{Directory.Delete(root,true);}
        }

        [Test]
        public void WindowDimensionsAreStoredSeparatelyFromTheFullscreenPreset()
        {
            string root=Path.Combine(Application.temporaryCachePath,"m6-settings-test-"+Guid.NewGuid().ToString("N"));
            try
            {
                var store=new SettingsStore(root);
                const string legacy="{\"Width\":1920,\"Height\":1080,\"Fullscreen\":false,\"Medium\":true,"+
                    "\"ReducedMotion\":false,\"DiagnosticTrace\":false,\"UiScale\":125,\"Music\":50,\"Sfx\":70,"+
                    "\"VSync\":true,\"FrameLimit\":60,\"Language\":\"en\",\"Animations\":0,\"Weather\":true,\"High\":false,\"HideTutorial\":false}";
                string previous=Path.Combine(root,"settings-v3.json");
                File.WriteAllText(previous,legacy);
                var settings=store.Load();
                Assert.That(settings.Width,Is.EqualTo(1920));
                Assert.That(settings.UiScale,Is.EqualTo(125));
                Assert.That(settings.WindowWidth,Is.Zero);
                Assert.That(store.Recovered,Is.False);

                settings.WindowWidth=1143;
                settings.WindowHeight=671;
                store.Save(settings);
                var updated=new SettingsStore(root).Load();
                Assert.That((updated.Width,updated.Height),Is.EqualTo((1920,1080)));
                Assert.That((updated.WindowWidth,updated.WindowHeight),Is.EqualTo((1143,671)));
                Assert.That(File.ReadAllText(previous),Is.EqualTo(legacy));
            }
            finally
            {
                if(Directory.Exists(root)) Directory.Delete(root,true);
            }
        }

        [UnityTest]
        public IEnumerator CurrencyAndCreditsAreAvailableInBothLanguages()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();
            foreach(string language in new[]{"ru","en"})
            {
                var source=language=="en"?host.Content.English:host.Content.Russian;
                var catalog=new LocalizationCatalog(source.text,language);
                Assert.That(catalog.Text("guide.currency"),Does.EndWith("(V·)"));
                Assert.That(catalog.Money(123400),Does.EndWith("\u00A0V·"));
                Assert.That(catalog.Wage(123),Is.EqualTo(language=="ru"?"1,23\u00A0V·":"1.23\u00A0V·"));
                Assert.That(catalog.Text("credits.studio"),Does.Contain("Leocallidus Games"));
            }
            host.Ui.Show("help");
            Assert.That(host.Ui.CurrentPanel.GetComponentsInChildren<TMP_Text>()
                .Any(label=>label.text==host.L.Text("guide.currency")),Is.True);
            host.Ui.Show("credits");
            var panel=host.Ui.CurrentPanel;
            Assert.That(panel.GetComponentsInChildren<TMP_Text>()
                .Any(label=>label.text==host.L.Text("credits.studio")),Is.True);
            var licenses=panel.GetComponentsInChildren<TMP_Text>(true)
                .Single(label=>label.text==host.L.Text("credits.licenses"));
            Assert.That(licenses.gameObject.activeInHierarchy,Is.False);
            panel.GetComponentsInChildren<Button>().Single(button=>button.name==host.L.Text("ui.details")).onClick.Invoke();
            Assert.That(licenses.gameObject.activeInHierarchy,Is.True);
        }

        [Test]
        public void ReportRejectsUntrustedJournalTextAndIncompleteTail()
        {
            string root=Path.Combine(Application.temporaryCachePath,"m6-journal-test-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var type=typeof(GameHost).Assembly.GetType("VectorLogistics.Runtime.PlayerJournal",true);
                using var journal=(IDisposable)Activator.CreateInstance(type,root);
                File.WriteAllText(Path.Combine(root,"events-0.jsonl"),
                    "{\"Type\":\"load_failed\",\"Tick\":7,\"Entity\":0,\"Reason\":0,\"Hash\":\"\",\"Quantity\":0}\n"+
                    "{\"Type\":\"load_failed\",\"Tick\":9,\"Entity\":0,\"Reason\":0,\"Hash\":\"/home/REPORT_SENTINEL\",\"Quantity\":0}\n"+
                    "{\"Type\":\"load_failed\",\"Tick\":11,\"Entity\":0,\"Reason\":0,\"Hash\":\"\",\"Quantity\":0}");
                string result=(string)type.GetMethod("Preview").Invoke(journal,new object[]{"m6-test",null,null,new HostSettings()});
                Assert.That(result,Does.Contain("\"Tick\":7"));
                Assert.That(result,Does.Not.Contain("REPORT_SENTINEL"));
                Assert.That(result,Does.Not.Contain("\"Tick\":11"));
                Assert.That(result,Does.Not.Contain("seed="));
            }
            finally { Directory.Delete(root,true); }
        }

        [UnityTest]
        public IEnumerator HelpReportAndHighUseOrdinaryPlayerEntryPoints()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();
            host.Ui.Show("help");
            Assert.That(host.Ui.CurrentPanel.GetComponentsInChildren<TMP_Text>()
                .Any(label=>label.text==host.L.Text("guide.blocked")),Is.True);
            host.NewGame(4);
            host.SetSpeed(0);
            byte[] before=host.Simulation.ComputeLogicalHash();
            host.Settings.Quality=GraphicsPreset.High;
            host.ApplySettings(false);
            var assetType=typeof(GameHost).Assembly.GetType("VectorLogistics.Runtime.HighDetail",true);
            using(var detail=(IDisposable)Activator.CreateInstance(assetType))
            {
                var standard=host.Content.Models[5].GetComponent<MeshFilter>().sharedMesh;
                var refined=(Mesh)assetType.GetMethod("Select").Invoke(detail,new object[]{standard});
                Assert.That(refined,Is.Not.SameAs(standard));
                Assert.That(refined.GetIndexCount(0),Is.GreaterThan(standard.GetIndexCount(0)));
            }
            host.Ui.Show("tutorial");
            yield return null;
            Assert.That(host.Ui.CurrentPanel.GetComponentsInChildren<TMP_Text>()
                .Any(label=>label.text==host.L.Text("tutorial.construction")),Is.True);
            var formerPanel=host.Ui.CurrentPanel;
            host.Ui.Show("report");
            Assert.That(formerPanel.gameObject.activeSelf,Is.False);
            var preview=host.Ui.CurrentPanel.GetComponentInChildren<TMP_InputField>();
            Assert.That(preview.readOnly,Is.True);
            Assert.That(preview.text,Does.Contain("seed=4"));
            var footer=host.Ui.CurrentPanel.Find("Panel actions");
            Assert.That(footer.GetComponentsInChildren<UnityEngine.UI.Button>()
                .Any(button=>button.name==host.L.Text("report.copy")&&button.isActiveAndEnabled),Is.True);
            Assert.That(host.Simulation.ComputeLogicalHash(),Is.EqualTo(before));
        }

        [UnityTest]
        public IEnumerator HighReplacesAndRestoresLiveLegacyMesh()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();
            host.NewM0DiagnosticGame(4);
            host.SetSpeed(0);
            long gateId=host.State.Buildings.Single(b=>b.Kind==BuildingKind.Gate).Id;
            var gate=host.World.GetComponentsInChildren<EntityIdentity>().Single(obj=>obj.Id==gateId);
            var filter=gate.GetComponentsInChildren<MeshFilter>(true)
                .First(f=>f.sharedMesh!=null&&f.sharedMesh.name.StartsWith("ExternalGate_LOD0_",StringComparison.Ordinal));
            host.Settings.Quality=GraphicsPreset.Medium;
            host.ApplySettings(false);
            var medium=filter.sharedMesh;
            var logical=host.Simulation.ComputeLogicalHash();
            host.CameraController.Target=gate.transform.position;
            host.CameraController.Distance=20;
            host.CameraController.Snap();
            host.Settings.Quality=GraphicsPreset.High;
            host.ApplySettings(false);
            yield return new WaitForSecondsRealtime(.3f);
            Assert.That(filter.sharedMesh,Is.Not.SameAs(medium));
            Assert.That(filter.sharedMesh.GetIndexCount(0),Is.GreaterThan(medium.GetIndexCount(0)));
            host.CameraController.Distance=100;
            host.CameraController.Snap();
            yield return new WaitForSecondsRealtime(.3f);
            Assert.That(filter.sharedMesh,Is.SameAs(medium));
            host.CameraController.Distance=20;
            host.CameraController.Snap();
            yield return new WaitForSecondsRealtime(.3f);
            Assert.That(filter.sharedMesh,Is.Not.SameAs(medium));
            host.Settings.Quality=GraphicsPreset.Medium;
            host.ApplySettings(false);
            Assert.That(filter.sharedMesh,Is.SameAs(medium));
            Assert.That(host.Simulation.ComputeLogicalHash(),Is.EqualTo(logical));
        }
    }
}
