using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using VectorLogistics.Infrastructure;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class OnlineContentTests
    {
        [UnityTest]
        public IEnumerator FirstOfflineLaunchOpensBundledArticlesInBothLanguages()
        {
            string previousEndpoint = Environment.GetEnvironmentVariable("VL_ONLINE_URL");
            Environment.SetEnvironmentVariable("VL_ONLINE_URL", null);
            try
            {
                yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
                yield return null;
                var host = UnityEngine.Object.FindFirstObjectByType<GameHost>();
                Assert.That(host.Simulation, Is.Null);

                foreach (string locale in new[] { "ru", "en" })
                {
                    host.SetLanguage(locale);
                    host.Ui.Show("menu");
                    Click(host, host.L.Text("ui.help"));
                    Assert.That(host.Ui.Page, Is.EqualTo("help"));
                    Assert.That(Labels(host).Any(label => label.text == host.L.Text("online.bundled")), Is.True);
                    var asset = Resources.Load<TextAsset>("OnlineHelp/" + locale);
                    var edition = ContentEdition.Read(asset.text, locale);
                    var first = edition.Articles.Single(article => article.Key == "first-contract");
                    var route = edition.Articles.Single(article => article.Key == "road-route");
                    var station = edition.Articles.Single(article => article.Key == "station-yard");
                    Assert.That(edition.Articles.Length, Is.GreaterThan(43));
                    Click(host, first.Title);
                    Assert.That(host.Ui.Page, Is.EqualTo("onlineArticle"));
                    Click(host, locale == "ru" ? "маршруты" : "road routes");
                    Assert.That(Labels(host).Any(label => label.text == route.Title), Is.True);
                    Assert.That(Labels(host).Single(label => label.text == route.Title).richText, Is.False);
                    host.Ui.Show("help");
                    Click(host, station.Title);
                    var picture = station.Blocks.Single(block => block.Type == "image");
                    Assert.That(Resources.Load<Texture2D>("OnlineHelp/" + picture.MediaId), Is.Not.Null);
                    Assert.That(Labels(host).Any(label => label.text == picture.Alt), Is.True);
                    Assert.That(host.Ui.CurrentPanel.GetComponentsInChildren<RawImage>().Any(image => image.texture != null), Is.True);
                }
                host.Ui.Show("menu");
                Click(host, host.L.Text("online.news"));
                yield return null;
                Assert.That(Labels(host).Any(label => label.text == host.L.Text("online.offline")), Is.True);
            }
            finally
            {
                Environment.SetEnvironmentVariable("VL_ONLINE_URL", previousEndpoint);
            }
        }

        [UnityTest]
        public IEnumerator ConfiguredStagingNewsOpensPublishedHelpAsGuest()
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("VL_ONLINE_URL")))
                Assert.Ignore("The closed-stage HTTPS endpoint was not configured for this run.");

            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host = UnityEngine.Object.FindFirstObjectByType<GameHost>();

            foreach (string locale in new[] { "ru", "en" })
            {
                host.SetLanguage(locale);
                host.Ui.Show("menu");
                Click(host, host.L.Text("online.news"));
                string headline = locale == "ru" ? "Справка на стенде" : "Help on staging";
                yield return WaitForButton(host, headline);
                Click(host, headline);
                string link = locale == "ru" ? "первый контракт" : "first contract guide";
                yield return WaitForButton(host, link);
                Click(host, link);
                Assert.That(Labels(host).Any(label => label.text == (locale == "ru" ? "Первая поставка" : "First delivery")), Is.True);

                host.Ui.Show("help");
                string editionLabel = host.L.Text("online.edition", "").TrimEnd();
                float deadline = Time.realtimeSinceStartup + 45;
                while (Time.realtimeSinceStartup < deadline &&
                       !Labels(host).Any(label => label.text.StartsWith(editionLabel, StringComparison.Ordinal)))
                    yield return null;
                Assert.That(Labels(host).Any(label => label.text.StartsWith(editionLabel, StringComparison.Ordinal)), Is.True);
                var asset = Resources.Load<TextAsset>("OnlineHelp/" + locale);
                var station = ContentEdition.Read(asset.text, locale).Articles.Single(article => article.Key == "station-yard");
                Click(host, station.Title);
                Assert.That(Labels(host).Any(label => label.text == station.Blocks.First(block => block.Type == "heading").PlainText()), Is.True);
            }
        }

        [UnityTest]
        public IEnumerator UnreachableServiceLeavesOpenContractSaveAndLoadAvailable()
        {
            string previousEndpoint = Environment.GetEnvironmentVariable("VL_ONLINE_URL");
            string slot = "offline-" + Guid.NewGuid().ToString("N").Substring(0, 20);
            string file = null;
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            Environment.SetEnvironmentVariable("VL_ONLINE_URL", "https://127.0.0.1:" + port);
            try
            {
                yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
                yield return null;
                var host = UnityEngine.Object.FindFirstObjectByType<GameHost>();
                host.HarnessMode = true;
                host.NewM0DiagnosticGame(20261101);
                host.SetSpeed(0);
                var original = host.Simulation.ComputeLogicalHash();
                file = Path.Combine(host.LocalSaveDirectory, slot + ".vlsave");

                host.Ui.Show("menu");
                Click(host, host.L.Text("online.news"));
                yield return WaitForButton(host, host.L.Text("online.retry"), 25);
                Assert.That(Labels(host).Any(label => label.text == host.L.Text("online.offline")), Is.True);
                Assert.That(host.Simulation.ComputeLogicalHash(), Is.EqualTo(original));

                host.Save(slot);
                yield return WaitForLocalIo(host);
                Assert.That(host.SaveSlots(), Does.Contain(slot));
                Assert.That(File.Exists(file), Is.True);
                host.NewM0DiagnosticGame(20261102);
                host.SetSpeed(0);
                Assert.That(host.Simulation.ComputeLogicalHash(), Is.Not.EqualTo(original));
                host.Load(slot);
                yield return WaitForLocalIo(host);
                Assert.That(host.Simulation.ComputeLogicalHash(), Is.EqualTo(original));
            }
            finally
            {
                Environment.SetEnvironmentVariable("VL_ONLINE_URL", previousEndpoint);
                if (file != null) File.Delete(file);
            }
        }

        private static IEnumerator WaitForLocalIo(GameHost host)
        {
            float deadline = Time.realtimeSinceStartup + 15;
            while (host.IoBusy && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(host.IoBusy, Is.False, "Timed out waiting for local save I/O.");
        }

        private static IEnumerator WaitForButton(GameHost host, string title, float timeout = 10)
        {
            float deadline = Time.realtimeSinceStartup + timeout;
            while (Time.realtimeSinceStartup < deadline)
            {
                if (host.Ui.CurrentPanel.GetComponentsInChildren<Button>().Any(button => HasTitle(button, title)))
                    yield break;
                yield return null;
            }
            Assert.Fail("Timed out waiting for " + title + ": " + string.Join(" / ", Labels(host).Select(label => label.text)));
        }

        private static TMP_Text[] Labels(GameHost host) => host.Ui.CurrentPanel.GetComponentsInChildren<TMP_Text>();

        private static void Click(GameHost host, string title)
        {
            var button = host.Ui.CurrentPanel.GetComponentsInChildren<Button>().SingleOrDefault(item => HasTitle(item, title))
                ?? host.Ui.Canvas.GetComponentsInChildren<Button>().Single(item => HasTitle(item, title) && item.IsInteractable());
            button.onClick.Invoke();
        }

        private static bool HasTitle(Button button,string title)=>
            button.name==title||button.GetComponentInChildren<TMP_Text>(true)?.text==title;
    }
}
