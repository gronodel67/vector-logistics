using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using VectorLogistics.Runtime;
namespace VectorLogistics.Tests
{
    public sealed class AccessibilityTests
    {
        [UnityTest]public IEnumerator I07_SixScaleResolutionCombinationsKeepSaveAndSettingsReachable()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;var host=Object.FindFirstObjectByType<GameHost>();host.NewGame(1);host.SetSpeed(0);
            foreach(int width in new[]{1280,1920})foreach(int scale in new[]{100,125,150}){host.Settings.Width=width;host.Settings.Height=width==1280?720:1080;host.Settings.UiScale=scale;host.Settings.ReducedMotion=true;host.ApplySettings();host.Ui.Show("save");yield return null;Assert.That(host.Ui.Page,Is.EqualTo("save"));host.Ui.Show("settings");yield return null;Assert.That(host.Ui.Page,Is.EqualTo("settings"));}
            host.Settings.Width=1280;host.Settings.Height=720;host.Settings.UiScale=100;host.ApplySettings();
        }
    }
}
