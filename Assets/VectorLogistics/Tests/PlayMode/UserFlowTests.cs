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
    public sealed class UserFlowTests
    {
        [UnityTest]public IEnumerator I07_MapPreviewKeepsUnsavedDraftAndPermitsPausedCamera()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;
            var host=Object.FindFirstObjectByType<GameHost>();host.NewM0DiagnosticGame(20261101);host.SetSpeed(0);host.Ui.Show("route");yield return null;
            for(int i=0;i<2;i++){Object.FindObjectsByType<Button>(FindObjectsSortMode.None).Single(x=>x.IsInteractable()&&x.name==host.L.Text("route.addStop")).onClick.Invoke();yield return null;}
            host.Ui.CurrentPanel.GetComponentsInChildren<TMPro.TMP_InputField>().Single(x=>x.characterLimit==64).text="Route preview draft";
            var hash=host.Simulation.ComputeLogicalHash();host.Ui.ShowRouteMap();yield return null;Assert.That(host.Ui.Page,Is.EqualTo("route-map"));Assert.That(host.CameraController.InputBlocked,Is.False);
            host.Ui.Show("route");yield return null;Assert.That(host.Ui.CurrentPanel.GetComponentsInChildren<TMPro.TMP_InputField>().Single(x=>x.characterLimit==64).text,Is.EqualTo("Route preview draft"));Assert.That(host.Simulation.ComputeLogicalHash(),Is.EqualTo(hash));
        }
        [UnityTest]public IEnumerator I07_MenuNewPauseAndAllScreensRender()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;
            var host=Object.FindFirstObjectByType<GameHost>();Assert.That(host,Is.Not.Null);host.NewM0DiagnosticGame(20261101);host.SetSpeed(0);long tick=host.Simulation.CurrentTick;
            foreach(string page in new[]{"build","route","market","hire","contract","ledger","save","settings","credits","menu"}){host.Ui.Show(page);yield return null;Assert.That(Selectable.allSelectablesArray.Any(x=>x.IsActive()),Is.True,page);}
            Assert.That(host.Simulation.CurrentTick,Is.EqualTo(tick));
        }
        [UnityTest]public IEnumerator I07_NoKeyIsMissingAndCriticalTextHasMesh()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;var labels=Object.FindObjectsByType<TMPro.TMP_Text>(FindObjectsSortMode.None);Assert.That(labels.Length,Is.GreaterThan(5));foreach(var label in labels.Where(x=>x.gameObject.activeInHierarchy&&!string.IsNullOrEmpty(x.text))){label.ForceMeshUpdate();Assert.That(label.textInfo.characterCount,Is.GreaterThan(0));}
        }
    }
}
