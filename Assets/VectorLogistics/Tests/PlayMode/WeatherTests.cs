using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class WeatherTests
    {
        [Test]
        public void WeatherlessProfileKeepsItsSettingsAndDefaultsToOn()
        {
            string folder=Path.Combine(Path.GetTempPath(),"vl-weather-"+Guid.NewGuid().ToString("N"));
            try
            {
                var store=new SettingsStore(folder);
                File.WriteAllText(Path.Combine(folder,"settings-v2.json"),
                    "{\"Width\":1920,\"Height\":1080,\"Fullscreen\":false,\"Medium\":true,\"ReducedMotion\":false,"+
                    "\"DiagnosticTrace\":true,\"UiScale\":125,\"Music\":24,\"Sfx\":53,\"VSync\":false,\"FrameLimit\":120,\"Language\":\"en\",\"Animations\":0}");
                var settings=store.Load();
                Assert.That(settings.Weather,Is.True);
                Assert.That(settings.Width,Is.EqualTo(1920));
                Assert.That(settings.Quality==GraphicsPreset.Medium&&settings.DiagnosticTrace&&!settings.VSync,Is.True);
                Assert.That(settings.Language,Is.EqualTo("en"));
                Assert.That(settings.Sfx,Is.EqualTo(53));
                settings.Weather=false;
                store.Save(settings);
                Assert.That(store.Load().Weather,Is.False);
                Assert.That(store.Load().UiScale,Is.EqualTo(125));
            }
            finally
            {
                Directory.Delete(folder,true);
            }
        }

        [Test]
        public void WeatherSequenceReconstructsAllFrontsAndKeepsStrikesApart()
        {
            foreach(uint seed in new[]{0u,42u,20261101u,uint.MaxValue})
            {
                var kinds=new HashSet<WeatherKind>();
                long last=0;
                int previousStrikeTick=-1000;
                var onsets=new List<int>();var previousKind=WeatherKind.Clear;
                for(int tick=0;tick<9600;tick++)
                {
                    var weather=WeatherTimeline.At(seed,tick);
                    var restored=WeatherTimeline.At(seed,tick);
                    kinds.Add(weather.Kind);
                    if(previousKind==WeatherKind.Clear&&weather.Kind!=WeatherKind.Clear)onsets.Add(tick);
                    previousKind=weather.Kind;
                    Assert.That(weather.Strength,Is.InRange(0,1));
                    Assert.That(weather.Strike,Is.EqualTo(restored.Strike));
                    if(weather.Strike==0||weather.Strike==last)continue;
                    Assert.That(weather.Kind,Is.EqualTo(WeatherKind.Storm));
                    Assert.That(tick-previousStrikeTick,Is.GreaterThan(760));
                    previousStrikeTick=tick;
                    last=weather.Strike;
                }
                Assert.That(kinds,Is.EquivalentTo(new[]{WeatherKind.Clear,WeatherKind.Rain,WeatherKind.Snow,WeatherKind.Storm}));
                Assert.That(last,Is.Not.Zero);
                Assert.That(onsets[0],Is.InRange(512,665));
                for(int i=1;i<onsets.Count;i++)Assert.That(onsets[i]-onsets[i-1],Is.InRange(2728,3032));
            }
        }

        [UnityTest]
        public IEnumerator ProfilesAndOffSwitchAffectPresentationWithoutChangingTheWorld()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=UnityEngine.Object.FindFirstObjectByType<GameHost>();
            host.HarnessMode=true;
            host.NewGame(20261101);
            host.SetSpeed(0);
            var world=host.World;
            var hash=host.Simulation.ComputeLogicalHash();
            bool originalWeather=host.Settings.Weather;
            var originalQuality=host.Settings.Quality;
            try
            {
                host.Weather.DiagnosticMotion=0;
                host.Weather.DiagnosticFrame=new WeatherFrame(WeatherKind.Rain,.8f);
                host.Settings.Weather=true;
                host.Settings.Quality=GraphicsPreset.Low;
                host.ApplySettings();
                yield return null;
                Assert.That(host.Weather.VisibleParticles,Is.EqualTo(WorldWeather.LowParticles));
                Assert.That(Shader.GetGlobalVector("_VLWeather").x,Is.EqualTo(.8f));
                var particles=host.Weather.GetComponentInChildren<MeshRenderer>();
                var weatherBlock=new MaterialPropertyBlock();
                particles.GetPropertyBlock(weatherBlock);
                float height=weatherBlock.GetVector("_WeatherVolume").y;
                float travel=weatherBlock.GetVector("_WeatherMotion").w;
                host.CameraController.Distance=120;
                host.CameraController.Snap();
                yield return null;
                particles.GetPropertyBlock(weatherBlock);
                Assert.That(weatherBlock.GetVector("_WeatherVolume").y,Is.EqualTo(height),
                    "Zoom must leave the vertical rain period unchanged.");
                float advance=Mathf.Repeat(weatherBlock.GetVector("_WeatherMotion").w-travel,height);
                Assert.That(advance,Is.InRange(0,1.051f),"One rendered frame advances rain downwards by at most 1.05 m.");
                host.Settings.Quality=GraphicsPreset.Medium;
                host.ApplySettings();
                host.Weather.DiagnosticFrame=new WeatherFrame(WeatherKind.Storm,1,41);
                yield return null;
                Assert.That(host.Weather.VisibleParticles,Is.EqualTo(WorldWeather.MediumParticles));
                Assert.That(host.Weather.BoltVisible,Is.True);
                host.Weather.DiagnosticMotion=1;
                yield return null;
                Assert.That(host.Weather.VisibleParticles,Is.EqualTo(WorldWeather.MediumParticles/2));
                Assert.That(host.Weather.BoltVisible,Is.False);
                Assert.That(host.Weather.Current.Flash,Is.Zero);
                host.Settings.Weather=false;
                host.ApplySettings();
                yield return null;
                Assert.That(host.Weather.VisibleParticles,Is.Zero);
                Assert.That(host.Weather.Current.Kind,Is.EqualTo(WeatherKind.Clear));
                var shader=Shader.GetGlobalVector("_VLWeather");
                Assert.That(new Vector3(shader.x,shader.y,shader.z),Is.EqualTo(Vector3.zero));
                Assert.That(host.World,Is.SameAs(world));
                CollectionAssert.AreEqual(hash,host.Simulation.ComputeLogicalHash());
            }
            finally
            {
                host.Weather.DiagnosticFrame=null;
                host.Weather.DiagnosticMotion=null;
                host.Settings.Weather=originalWeather;
                host.Settings.Quality=originalQuality;
                host.ApplySettings();
            }
        }
    }
}
