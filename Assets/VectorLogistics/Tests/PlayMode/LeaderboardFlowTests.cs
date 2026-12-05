using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class LeaderboardFlowTests
    {
        [UnityTest, Timeout(45000)]
        public IEnumerator LabelsRenderEmojiAndKeepOriginalProfileText()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host = UnityEngine.Object.FindFirstObjectByType<GameHost>();
            var canvas = UnityEngine.Object.FindFirstObjectByType<Canvas>();
            var factory = new UiFactory(host.Content.Font);
            const string profile = "Демо 🚂 🙂 ❤️ 👍🏽 👩‍🔧 🇷🇺";
            var label = factory.Label(canvas.transform, profile);
            label.rectTransform.sizeDelta = new Vector2(700, 40);
            label.ForceMeshUpdate();

            var visible = label.textInfo.characterInfo.Take(label.textInfo.characterCount)
                .Where(character => character.isVisible).ToArray();
            Assert.That(label.text, Is.EqualTo(profile));
            Assert.That(visible.Select(character => character.textElement.unicode).Take(4),
                Is.EqualTo("Демо".Select(character => (uint)character)));
            Assert.That(visible.Skip(4).Select(character => character.fontAsset.name),
                Is.EqualTo(Enumerable.Repeat("Vector Emoji Fallback", 6)));
            Assert.That(visible.Skip(4).Select(character => character.textElement.unicode).Distinct().Count(),
                Is.EqualTo(6));
            UnityEngine.Object.Destroy(label.gameObject);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator StagingDemoShowsEmojiAndOpensRankedProfile()
        {
            string input = Environment.GetEnvironmentVariable("VL_STAGING_EMOJI");
            if (string.IsNullOrEmpty(input)) Assert.Ignore("Requires the closed staging demo account.");
            var test = JsonUtility.FromJson<Fixture>(File.ReadAllText(input));
            Directory.CreateDirectory(test.Output);
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host = UnityEngine.Object.FindFirstObjectByType<GameHost>();
            host.HarnessMode = true;
            host.SetLanguage("ru");
            var client = new GameAccountClient(test.Url);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            var login = client.SignIn(test.Email, test.GameCode, "Staging emoji check · Unity", "ru", timeout.Token);
            yield return Wait(login);
            Assert.That(login.Result.Verified, Is.True);
            Field(host.Ui, "accounts", client);
            Field(host.Ui, "account", login.Result);
            Field(host.Ui, "rankedLevel", 1);
            Field(host.Ui, "rankedView", "global");
            var global = client.Authenticated<LeaderboardPage>("GET", "leaderboard?view=global&difficulty=normal",
                null, "ru", timeout.Token);
            yield return Wait(global);
            Assert.That(global.Result.TotalRanked, Is.GreaterThan(100));
            var row = global.Result.Rows.First(item => item.DisplayName.StartsWith("Демо · ", StringComparison.Ordinal));
            host.Ui.Show("leaderboard");
            var entry = AwaitButton(host, row.DisplayName);
            yield return entry;
            entry.Result.Select();
            yield return null;
            Capture(host, test.Output, "unity-global-ru");
            entry.Result.onClick.Invoke();
            TMP_Text name = null;
            var deadline = DateTime.UtcNow.AddSeconds(12);
            while (name == null && DateTime.UtcNow < deadline)
            {
                name = host.Ui.CurrentPanel.GetComponentsInChildren<TMP_Text>().FirstOrDefault(label => label.text == row.DisplayName);
                yield return null;
            }
            Assert.That(name, Is.Not.Null);
            name.ForceMeshUpdate();
            Assert.That(name.textInfo.characterInfo.Take(name.textInfo.characterCount)
                .Any(character => character.isVisible && character.fontAsset.name == "Vector Emoji Fallback"), Is.True);
            Capture(host, test.Output, "unity-profile-ru");
            host.Ui.Close();
            yield return null;
            deadline = DateTime.UtcNow.AddSeconds(10);
            while (EventSystem.current.currentSelectedGameObject?.name != row.DisplayName && DateTime.UtcNow < deadline)
                yield return null;
            Assert.That(EventSystem.current.currentSelectedGameObject?.name, Is.EqualTo(row.DisplayName));
            yield return Wait(client.SignOut("ru"));
        }

        [UnityTest, Timeout(45000)]
        public IEnumerator PasswordChallengeShowsGameCodeAndCompletesSignIn()
        {
            string input = Environment.GetEnvironmentVariable("VL_LEADERBOARD_E2E");
            if (string.IsNullOrEmpty(input)) Assert.Ignore("Requires the isolated account service.");
            var test = JsonUtility.FromJson<Fixture>(File.ReadAllText(input));
            if (string.IsNullOrEmpty(test.Password)) Assert.Ignore("Requires the isolated account password.");
            Directory.CreateDirectory(test.Output);
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host = UnityEngine.Object.FindFirstObjectByType<GameHost>();
            host.HarnessMode = true;
            host.SetLanguage("en");
            var client = new GameAccountClient(test.Url);
            Field(host.Ui, "accounts", client);
            host.Ui.Show("profile");
            var login = AwaitButton(host, host.L.Text("online.login"));
            yield return login;
            var fields = host.Ui.CurrentPanel.GetComponentsInChildren<TMP_InputField>();
            var email = fields.Single(field => ((TMP_Text)field.placeholder).text == host.L.Text("online.email"));
            var secret = fields.Single(field => ((TMP_Text)field.placeholder).text == host.L.Text("online.passwordOrGameCode"));
            email.text = test.Email;
            secret.text = test.Password;
            login.Result.onClick.Invoke();
            var deadline = DateTime.UtcNow.AddSeconds(12);
            string prompt = host.L.Text("online.gameCodeRequired");
            while (!host.Ui.CurrentPanel.GetComponentsInChildren<TMP_Text>().Any(label => label.text == prompt) && DateTime.UtcNow < deadline)
                yield return null;
            Assert.That(host.Ui.CurrentPanel.GetComponentsInChildren<TMP_Text>().Any(label => label.text == prompt), Is.True);
            Assert.That(((TMP_Text)secret.placeholder).text, Is.EqualTo(host.L.Text("online.gameCode")));
            Assert.That(email.text, Is.EqualTo(test.Email));
            Assert.That(secret.text, Is.Empty);
            Assert.That(client.SignedIn, Is.False);
            Capture(host, test.Output, "windows-game-code-challenge");
            secret.text = test.GameCode;
            login.Result.onClick.Invoke();
            deadline = DateTime.UtcNow.AddSeconds(12);
            while (!client.SignedIn && DateTime.UtcNow < deadline) yield return null;
            Assert.That(client.SignedIn, Is.True);
            yield return Wait(client.SignOut("en"));
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator VerifiedAccountStartsSavesResumesAndSubmitsAWinningContract()
        {
            string input = Environment.GetEnvironmentVariable("VL_LEADERBOARD_E2E");
            if (string.IsNullOrEmpty(input)) Assert.Ignore("Requires the isolated leaderboard service and account.");
            var test = JsonUtility.FromJson<Fixture>(File.ReadAllText(input));
            Directory.CreateDirectory(test.Output);
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host = UnityEngine.Object.FindFirstObjectByType<GameHost>();
            host.HarnessMode = true;
            string local = Path.Combine(test.Output, "Local");
            Field(host, "dataRoot", local);
            Field(host, "saves", new SaveStore(Path.Combine(local, "Saves"), PresetCatalog.Get("m4-easy-v1")));
            var client = new GameAccountClient(test.Url);
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            var login = client.SignIn(test.Email, test.GameCode, "Leaderboard verification", "en", timeout.Token);
            yield return Wait(login);
            var account = login.Result;
            Assert.That(account.Verified, Is.True);
            Field(host.Ui, "accounts", client);
            Field(host.Ui, "account", account);
            Assert.That(host.Ui.RankedOwner, Is.Not.Null);
            host.SetLanguage("en");
            var consent = client.Authenticated<LeaderboardParticipation>("PUT", "me/leaderboard/participation",
                new { enabled = true, consentVersion = 1 }, "en", timeout.Token);
            yield return Wait(consent);
            Assert.That(consent.Result.Enabled, Is.True);
            Field(host.Ui, "rankedLevel", 0);
            host.Ui.Show("rankedContracts");
            var start = AwaitButton(host, "m4-rival-easy-v1-furniture-1");
            yield return start;
            var beforeStart = host.Simulation;
            start.Result.onClick.Invoke();
            var startLimit = DateTime.UtcNow.AddSeconds(15);
            bool confirmed = false;
            while (host.Simulation == beforeStart && DateTime.UtcNow < startLimit)
            {
                var confirm = confirmed ? null : FindButton(host, host.L.Text("leaderboard.start"));
                if (confirm != null)
                {
                    confirm.onClick.Invoke();
                    confirmed = true;
                }
                yield return null;
            }
            Assert.That(host.Simulation, Is.Not.SameAs(beforeStart), "Ranked start did not install a new session.");
            Assert.That(host.Simulation.CurrentTick, Is.Zero);
            Assert.That(host.Rival, Is.Not.Null);
            var fixture = RivalReplayStore.Read(test.Replay, out _);
            var actions = fixture.Player.Decisions.ToLookup(record => record.ObservationTick);
            const int saveTick = 1200;
            bool saved = false;
            while (host.Simulation.Result == Outcome.Running)
            {
                for (int batch = 0; batch < 120 && host.Simulation.Result == Outcome.Running; batch++)
                {
                    if (!saved && host.Simulation.CurrentTick == saveTick)
                    {
                        var save = host.SaveSlot("ranked-e2e");
                        yield return Wait(save);
                        Assert.That(save.Result, Is.EqualTo(Reason.None));
                        var old = host.Simulation;
                        host.Load("ranked-e2e");
                        while (host.IoBusy) yield return null;
                        Assert.That(host.Simulation, Is.Not.SameAs(old));
                        Assert.That(host.Simulation.CurrentTick, Is.EqualTo(saveTick));
                        saved = true;
                    }
                    foreach (var action in actions[host.Simulation.CurrentTick])
                        host.Submit(CanonicalStateWriter.Clone(action.Command));
                    host.Observe(host.Simulation.Step());
                }
                yield return null;
            }
            Assert.That(host.State.Outcome, Is.EqualTo(Outcome.Won));
            Assert.That(saved && host.HasRankedResult, Is.True);
            Assert.That(host.Ui.Page, Is.EqualTo("outcome"));
            var submit = AwaitButton(host, host.L.Text("leaderboard.send"));
            yield return submit;
            submit.Result.Select();
            yield return null;
            Capture(host, test.Output, "unity-result");
            submit.Result.onClick.Invoke();
            var until = DateTime.UtcNow.AddSeconds(65);
            string verify = host.L.Text("leaderboard.attempt.verified_win");
            bool verified = false;
            while (!verified && DateTime.UtcNow < until)
            {
                yield return new WaitForSecondsRealtime(1);
                verified = host.Ui.Canvas.GetComponentsInChildren<TMP_Text>().Any(label => label.text == verify);
                if (!verified && submit.Result.GetComponentInChildren<TMP_Text>().text == host.L.Text("online.check"))
                    submit.Result.onClick.Invoke();
            }
            Assert.That(verified, Is.True, "Outcome never showed the verified server status.");
            var ranking = client.Authenticated<LeaderboardPage>("GET", "leaderboard?view=global&difficulty=easy", null, "en", timeout.Token);
            yield return Wait(ranking);
            Assert.That(ranking.Result.Me.Metrics.Wins, Is.EqualTo(1));
            Assert.That(ranking.Result.Me.GlobalRank, Is.Not.Null);
            Assert.That(ranking.Result.Me.Metrics.BestTicks, Is.EqualTo(host.State.TerminalTick));
            Assert.That(ranking.Result.Me.Metrics.DeliveredUnits, Is.EqualTo(host.State.Delivered));

            Field(host.Ui, "rankedLevel", 0);
            Field(host.Ui, "rankedView", "global");
            host.Ui.Show("leaderboard");
            Button other = null;
            foreach (var row in ranking.Result.Rows.Where(row => !row.IsMe))
            {
                for (int frame = 0; frame < 360 && other == null; frame++)
                {
                    other = host.Ui.CurrentPanel.GetComponentsInChildren<Button>().FirstOrDefault(button => button.name == row.DisplayName);
                    if (other == null) yield return null;
                }
                if (other != null) break;
            }
            Assert.That(other, Is.Not.Null);
            other.Select();
            Capture(host, test.Output, "unity-global");
            yield return null;
            string targetName = other.name;
            other.onClick.Invoke();
            for (int frame = 0; frame < 360 && !host.Ui.CurrentPanel.GetComponentsInChildren<TMP_Text>().Any(label => label.text == targetName); frame++)
                yield return null;
            Assert.That(host.Ui.Page, Is.EqualTo("rankedProfile"));
            Assert.That(host.Ui.CurrentPanel.GetComponentsInChildren<TMP_Text>().Any(label => label.text == targetName), Is.True);
            Capture(host, test.Output, "unity-profile");
            yield return null;
            host.Ui.Close();
            Assert.That(host.Ui.Page, Is.EqualTo("leaderboard"));
            for (int frame = 0; frame < 360 && EventSystem.current.currentSelectedGameObject?.name != targetName; frame++)
                yield return null;
            Assert.That(EventSystem.current.currentSelectedGameObject?.name, Is.EqualTo(targetName));
            long finalTick = host.State.TerminalTick;
            long delivered = host.State.Delivered;
            host.Load("ranked-e2e");
            while (host.IoBusy) yield return null;
            Assert.That(host.Simulation.CurrentTick, Is.EqualTo(saveTick));
            Assert.That(host.HasRankedResult, Is.False);
            File.WriteAllText(Path.Combine(test.Output, "unity-flow.json"), JsonUtility.ToJson(new Evidence {
                passed = true, board = ranking.Result.BoardId, rank = ranking.Result.Me.GlobalRank.Value,
                wins = ranking.Result.Me.Metrics.Wins, tick = finalTick, delivered = delivered,
                saveTick = saveTick, screenWidth = Screen.width, screenHeight = Screen.height
            }, true));
            yield return Wait(client.SignOut("en"));
        }

        private static IEnumerator Wait(Task task)
        {
            while (!task.IsCompleted) yield return null;
            task.GetAwaiter().GetResult();
        }

        private static ButtonWait AwaitButton(GameHost host, string exactName) => new ButtonWait(host, exactName);

        private static Button FindButton(GameHost host, string name) =>
            host.Ui.Canvas.GetComponentsInChildren<Button>().LastOrDefault(button => button.name == name);

        private sealed class ButtonWait : CustomYieldInstruction
        {
            private readonly GameHost host;
            private readonly string name;
            private readonly DateTime limit = DateTime.UtcNow.AddSeconds(10);
            public Button Result { get; private set; }
            public ButtonWait(GameHost host, string name) { this.host = host; this.name = name; }
            public override bool keepWaiting
            {
                get
                {
                    Result = FindButton(host, name);
                    if (Result != null) return false;
                    Assert.That(DateTime.UtcNow, Is.LessThan(limit), "Button not found: " + name);
                    return true;
                }
            }
        }

        private static void Capture(GameHost host, string directory, string name)
        {
            const int width = 1280, height = 720;
            var camera = Camera.main;
            var canvas = host.Ui.Canvas;
            var oldTarget = camera.targetTexture;
            var oldMode = canvas.renderMode;
            var oldCamera = canvas.worldCamera;
            float oldPlane = canvas.planeDistance;
            var oldActive = RenderTexture.active;
            var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            var pixels = new Texture2D(width, height, TextureFormat.RGBA32, false);
            try
            {
                camera.targetTexture = target;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = .5f;
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                pixels.Apply();
                File.WriteAllBytes(Path.Combine(directory, name + ".png"), pixels.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = oldActive;
                camera.targetTexture = oldTarget;
                canvas.renderMode = oldMode;
                canvas.worldCamera = oldCamera;
                canvas.planeDistance = oldPlane;
                UnityEngine.Object.Destroy(pixels);
                RenderTexture.ReleaseTemporary(target);
            }
        }

        private static void Field(object target, string name, object value) =>
            target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);

        [Serializable]
        private sealed class Fixture
        {
            public string Url, Email, Password, GameCode, Replay, Output;
        }

        [Serializable]
        private sealed class Evidence
        {
            public bool passed;
            public string board;
            public int rank, wins, saveTick, screenWidth, screenHeight;
            public long tick, delivered;
        }
    }
}
