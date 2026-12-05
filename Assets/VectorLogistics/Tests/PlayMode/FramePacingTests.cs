using System.Collections;
using System.IO;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using VectorLogistics.Infrastructure;
using VectorLogistics.Runtime;
namespace VectorLogistics.Tests
{
    public sealed class FramePacingTests
    {
        [Test]public void MissingLegacyFieldsEnableVSyncWithoutChangingPreferences()
        {
            string root=Path.Combine(Application.temporaryCachePath,"legacy-display-test-"+System.Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
            try
            {
                File.WriteAllText(Path.Combine(root,"settings-v1.json"),"{\"Width\":1920,\"Height\":1080,\"UiScale\":125,\"Music\":31,\"Sfx\":44,\"Fullscreen\":true,\"Medium\":true,\"ReducedMotion\":true,\"DiagnosticTrace\":false}");
                var settings=new SettingsStore(root).Load();Assert.That(settings.VSync,Is.True);Assert.That(settings.FrameLimit,Is.EqualTo(60));Assert.That(settings.Music,Is.EqualTo(31));Assert.That(settings.UiScale,Is.EqualTo(125));Assert.That(settings.Fullscreen,Is.True);
            }
            finally{if(Directory.Exists(root))Directory.Delete(root,true);}
        }
        [UnityTest]public IEnumerator QualitySwitchKeepsVSyncAndFrameCapChoiceAndSimulationHash()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;
            var host=Object.FindFirstObjectByType<GameHost>();host.NewGame(42);host.SetSpeed(0);var hash=host.Simulation.ComputeLogicalHash();
            foreach(bool medium in new[]{false,true,false})
            {
                host.Settings.Quality=medium?GraphicsPreset.Medium:GraphicsPreset.Low;host.Settings.VSync=true;host.Settings.FrameLimit=120;host.ApplySettings();yield return null;
                Assert.That(QualitySettings.vSyncCount,Is.EqualTo(1));Assert.That(Application.targetFrameRate,Is.EqualTo(-1));
                host.Settings.VSync=false;host.Settings.FrameLimit=30;host.ApplySettings();yield return null;
                Assert.That(QualitySettings.vSyncCount,Is.EqualTo(0));Assert.That(Application.targetFrameRate,Is.EqualTo(30));
            }
            host.Settings.FrameLimit=0;host.ApplySettings();Assert.That(Application.targetFrameRate,Is.EqualTo(-1));Assert.That(host.Simulation.ComputeLogicalHash(),Is.EqualTo(hash));
            host.Settings.VSync=true;host.Settings.FrameLimit=60;host.ApplySettings();
        }
        [UnityTest]public IEnumerator CameraAndOverlayWorkWhilePausedWithoutLogicalMutation()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;
            var host=Object.FindFirstObjectByType<GameHost>();host.NewGame(42);host.SetSpeed(0);host.Ui.Close();var hash=host.Simulation.ComputeLogicalHash();
            var camera=host.CameraController;camera.ReducedMotion=false;camera.Yaw=0;camera.Distance=100;camera.Snap();camera.Yaw=90;camera.Distance=40;
            yield return null;yield return null;float first=Quaternion.Angle(camera.transform.rotation,Quaternion.Euler(45,90,0));
            Assert.That(first,Is.GreaterThan(0.01f));yield return new WaitForSecondsRealtime(0.5f);Assert.That(Quaternion.Angle(camera.transform.rotation,Quaternion.Euler(45,90,0)),Is.LessThan(first));
            var overlay=host.GetComponent<FramePacingOverlay>();Assert.That(overlay.Visible,Is.False);overlay.Toggle();yield return null;Assert.That(overlay.Visible,Is.True);
            var diagnostics=overlay.transform.Find("Frame diagnostics");
            var text=diagnostics.GetComponentInChildren<TMP_Text>();
            Assert.That(text.text,Is.Not.Empty);
            Assert.That(text.raycastTarget,Is.False);
            Assert.That(text.outlineWidth,Is.GreaterThan(0));
            Assert.That(text.fontMaterial.IsKeywordEnabled(ShaderUtilities.Keyword_Outline),Is.True);
            Assert.That(text.fontMaterial,Is.Not.SameAs(text.font.material));
            Assert.That(diagnostics.GetComponentInChildren<Image>(true),Is.Null);
            Assert.That(diagnostics.GetComponent<GraphicRaycaster>(),Is.Null);
            overlay.Toggle();Assert.That(overlay.Visible,Is.False);
            Assert.That(host.Simulation.ComputeLogicalHash(),Is.EqualTo(hash));
        }
        [Test]public void FrameChoicesSurviveAtomicSettingsRoundTrip()
        {
            string root=Path.Combine(Application.temporaryCachePath,"display-test-"+System.Guid.NewGuid().ToString("N"));
            try{var store=new SettingsStore(root);store.Save(new HostSettings{VSync=false,FrameLimit=144,Width=2560,Height=1440});var loaded=store.Load();Assert.That(loaded.VSync,Is.False);Assert.That(loaded.FrameLimit,Is.EqualTo(144));Assert.That(loaded.Width,Is.EqualTo(2560));}
            finally{if(Directory.Exists(root))Directory.Delete(root,true);}
        }
    }
}
