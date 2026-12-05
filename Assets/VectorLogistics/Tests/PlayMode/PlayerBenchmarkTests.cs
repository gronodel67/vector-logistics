using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class PlayerBenchmarkTests
    {
        [UnityTest]
        public IEnumerator SettingsLaunchAndCancelRestoresTheCurrentGame()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=Object.FindFirstObjectByType<GameHost>();
            var menu=host.World;
            host.Ui.ShowSettingsTab(0);
            Click("benchmark.title");
            Click("benchmark.start");
            yield return null;
            Assert.That(host.Ui.Page,Is.EqualTo("benchmarkRun"));
            Assert.That(host.Simulation,Is.Null);
            Click("benchmark.stop");
            Assert.That(host.World,Is.SameAs(menu));

            host.NewGame(31);
            host.SetSpeed(0);
            yield return null;
            var game=host.Simulation;
            var world=host.World;
            var rival=host.Rival;
            var camera=host.CameraController.Target;
            var hash=game.ComputeLogicalHash();
            host.Ui.ShowSettingsTab(0);

            Click("benchmark.title");
            Assert.That(host.Ui.Page,Is.EqualTo("benchmarkSetup"));
            Click("benchmark.start");
            yield return null;
            Assert.That(host.Ui.Page,Is.EqualTo("benchmarkRun"));
            Assert.That(host.World,Is.Not.SameAs(world));
            Assert.That(world.gameObject.activeSelf,Is.False);
            Assert.That(host.Simulation,Is.SameAs(game));
            Assert.That(host.Rival,Is.SameAs(rival));
            Click("benchmark.stop");
            yield return null;

            Assert.That(host.Ui.Page,Is.EqualTo("settings"));
            Assert.That(host.World,Is.SameAs(world));
            Assert.That(host.World.gameObject.activeSelf,Is.True);
            Assert.That(host.CameraController.Target,Is.EqualTo(camera));
            Assert.That(host.Clock.Speed,Is.Zero);
            Assert.That(game.ComputeLogicalHash(),Is.EqualTo(hash));

            void Click(string key)=>host.Ui.CurrentPanel.GetComponentsInChildren<Button>()
                .Single(button=>button.name==host.L.Text(key)).onClick.Invoke();
        }
    }
}
