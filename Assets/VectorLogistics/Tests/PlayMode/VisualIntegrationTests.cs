using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using VectorLogistics.Infrastructure;
using VectorLogistics.Core;
using VectorLogistics.Runtime;
namespace VectorLogistics.Tests
{
    public sealed class VisualIntegrationTests
    {
        [Test]
        public void RoadPoseRetainsClearanceAtATangentTurnBeyondTheLegacyBoundary()
        {
            var frame = new GameObject("Expanded district");
            try
            {
                var truck = new GameObject("Truck", typeof(VisualGeometry));
                truck.transform.SetParent(frame.transform, false);
                truck.GetComponent<VisualGeometry>().Body = new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
                var traffic = new PresentationTraffic(frame.transform, _ => 0, _ => true, mapSize: 256) { ContinuousActorReservations = true };
                traffic.Begin();
                traffic.Solid(new Bounds(new Vector3(528,1.5f,72),new Vector3(3.8f,3,5.8f)),7);
                traffic.Bind(1, truck, new Vector3(525.055f,0,78), Quaternion.identity,false,false,false,8,pinnedRoute:true);
                traffic.End(true);
                var requested = new Vector3(525.08f,0,76.064f);
                traffic.UpdatePinnedGoal(1,requested,Quaternion.identity,8);
                var actor = traffic.Agents.Single();
                Assert.That(actor.Goal.x, Is.LessThan(requested.x-.02f));
                for (int frameIndex=0;frameIndex<240;frameIndex++)
                {
                    traffic.Tick(1f/60,false,1);
                    Assert.That(traffic.StaticFree(actor),Is.True);
                }
                Assert.That(Vector3.Distance(truck.transform.position,requested),Is.LessThan(.04f));
            }
            finally { Object.DestroyImmediate(frame); }
        }

        [UnityTest]public IEnumerator TerrainChunkSeamsMatchInHeightNormalAndColour()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;var host=Object.FindFirstObjectByType<GameHost>();host.NewGame(42);host.SetSpeed(0);
            var chunks=host.World.GetComponentsInChildren<MeshFilter>().Where(x=>x.sharedMesh.name.StartsWith("Smooth terrain ")).ToArray();Assert.That(chunks.Length,Is.EqualTo(256));
            var samples=new System.Collections.Generic.Dictionary<Vector2,(float height,Vector3 normal,Color colour)>();int shared=0;
            foreach(var chunk in chunks){var mesh=chunk.sharedMesh;var vertices=mesh.vertices;var normals=mesh.normals;var colours=mesh.colors;for(int i=0;i<vertices.Length;i++){var key=new Vector2(vertices[i].x,vertices[i].z);if(samples.TryGetValue(key,out var prior)){Assert.That(vertices[i].y,Is.EqualTo(prior.height));Assert.That(normals[i],Is.EqualTo(prior.normal));Assert.That(colours[i],Is.EqualTo(prior.colour));shared++;}else samples[key]=(vertices[i].y,normals[i],colours[i]);}}
            Assert.That(samples.Count,Is.EqualTo(257*257));Assert.That(shared,Is.GreaterThan(1000));
        }
        [UnityTest]public IEnumerator MenuStartsTheContractShownForTheEnteredSeed()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=Object.FindFirstObjectByType<GameHost>();
            host.HarnessMode=true;
            host.Ui.Show("new");
            var seed=host.Ui.CurrentPanel.GetComponentInChildren<TMPro.TMP_InputField>();
            string supplied=uint.MaxValue.ToString(System.Globalization.CultureInfo.InvariantCulture);
            seed.text=supplied;
            var preview=IndustryRules.NewGame(IndustryDifficulty.Normal,uint.MaxValue);
            string product=host.L.Text("resource."+preview.Product);
            Assert.That(host.Ui.CurrentPanel.GetComponentsInChildren<TMPro.TMP_Text>().Any(t=>t.text==product),Is.True);
            host.SetLanguage("en");
            Assert.That(host.Ui.CurrentPanel.GetComponentInChildren<TMPro.TMP_InputField>().text,Is.EqualTo(supplied));
            var start=host.Ui.CurrentPanel.GetComponentsInChildren<Button>().Single(b=>b.name==host.L.Text("new.start"));
            start.onClick.Invoke();
            Assert.That(host.State.Seed,Is.EqualTo(uint.MaxValue));
            Assert.That(host.State.Industry.Product,Is.EqualTo(preview.Product));
            Assert.That(host.State.Industry.DeliveryTarget,Is.EqualTo(preview.Quantity));
            Assert.That(host.State.Industry.Deposits.Count(d=>d.Revealed),Is.EqualTo(1));
        }

        [UnityTest]public IEnumerator IndustrialConstructionShowsItsModelAndProgressAfterLoad()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=Object.FindFirstObjectByType<GameHost>();
            host.HarnessMode=true;
            var demo=new IndustryDemo(IndustryDifficulty.Easy,6);
            while(demo.Simulation.CurrentTick<131)demo.Step();
            host.InstallSimulation(demo.Simulation);
            host.SetSpeed(0);
            yield return null;
            var factory=host.State.Buildings.First(b=>b.Kind==BuildingKind.FurnitureFactory);
            var entity=host.World.GetComponentsInChildren<EntityIdentity>().First(e=>e.Id==factory.Id);
            Assert.That(entity.GetComponent<VisualGeometry>(),Is.Not.Null);
            Assert.That(entity.GetComponentInChildren<MeshRenderer>(),Is.Not.Null);
            Assert.That(host.World.GetComponentsInChildren<SpriteRenderer>().Any(r=>r.name=="Status "+factory.Id),Is.True);
        }

        [UnityTest]public IEnumerator LocaleAndMotionChangesPreserveTheRunningSimulation()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;
            var host=Object.FindFirstObjectByType<GameHost>();host.NewGame(42);host.SetSpeed(0);var hash=host.Simulation.ComputeLogicalHash();
            foreach(string language in new[]{"en","ru"})foreach(int mode in new[]{0,1,2}){host.Settings.Animations=mode;host.SetLanguage(language);host.Ui.Show("route");yield return null;Assert.That(host.Simulation.ComputeLogicalHash(),Is.EqualTo(hash));Assert.That(UiTheme.Duration(.24f),Is.LessThanOrEqualTo(.24f));if(mode==2)Assert.That(UiTheme.Duration(.24f),Is.Zero);}
            host.Settings.Animations=0;host.ApplySettings();
        }
        [UnityTest]public IEnumerator WheelAndScrollbarReachTheWholeBuildList()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;var host=Object.FindFirstObjectByType<GameHost>();host.NewGame(1);host.SetSpeed(0);UiTheme.MotionMode=0;host.Ui.Show("build");yield return null;Canvas.ForceUpdateCanvases();
            var scroll=Object.FindObjectsByType<SmoothUiScroll>(FindObjectsSortMode.None).Single(x=>x.gameObject.activeInHierarchy&&x.content.rect.height>x.viewport.rect.height+1);
            Assert.That(scroll.verticalScrollbar,Is.Not.Null);Assert.That(scroll.verticalScrollbar.gameObject.activeInHierarchy,Is.True);float start=scroll.content.anchoredPosition.y;
            scroll.OnScroll(new PointerEventData(EventSystem.current){scrollDelta=new Vector2(0,-3)});yield return null;Assert.That(scroll.content.anchoredPosition.y,Is.GreaterThan(start));
            yield return new WaitForSecondsRealtime(.6f);scroll.StopWheel();scroll.verticalScrollbar.value=0;yield return null;Assert.That(scroll.verticalNormalizedPosition,Is.LessThan(.01f));
            scroll.verticalScrollbar.value=1;yield return null;Assert.That(scroll.verticalNormalizedPosition,Is.GreaterThan(.99f));UiTheme.MotionMode=2;scroll.OnScroll(new PointerEventData(EventSystem.current){scrollDelta=new Vector2(0,-1)});Assert.That(scroll.content.anchoredPosition.y,Is.GreaterThan(40));
        }
        [UnityTest]public IEnumerator AllActionButtonsHaveIconsAndBothCataloguesHaveFontCoverage()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;var host=Object.FindFirstObjectByType<GameHost>();host.NewGame(1);host.SetSpeed(0);
            var ru=SystemJson.ParseStrings(host.Content.Russian.text);var en=SystemJson.ParseStrings(host.Content.English.text);Assert.That(en.Keys.OrderBy(x=>x),Is.EqualTo(ru.Keys.OrderBy(x=>x)));Assert.That(host.Content.ActionIcons.Length,Is.EqualTo((int)UiIcon.Auto));
            foreach(var text in ru.Values.Concat(en.Values))foreach(char c in text.Where(x=>!char.IsControl(x)))Assert.That(host.Content.Font.HasCharacter(c),Is.True,"Missing font glyph "+c);
            foreach(string page in new[]{"menu","build","route","market","hire","contract","ledger","save","settings","credits","survey"}){host.Ui.Show(page);yield return null;foreach(var button in Object.FindObjectsByType<Button>(FindObjectsSortMode.None).Where(x=>x.IsInteractable()))Assert.That(button.GetComponentsInChildren<Image>().Any(x=>x!=button.image&&x.sprite!=null),Is.True,page+" / "+button.name);}
        }
    }
}
