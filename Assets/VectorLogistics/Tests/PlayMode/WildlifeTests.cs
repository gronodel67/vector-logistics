using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using VectorLogistics.Infrastructure;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class WildlifeTests
    {
        [UnityTest]
        public IEnumerator GroundDetourReachesItsGoalAndPauseHoldsThePose()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");
            yield return null;
            var host=Object.FindFirstObjectByType<GameHost>();
            host.HarnessMode=true;
            host.NewGame(20261101);
            host.SetSpeed(0);
            host.Ui.Close();
            var world=host.World;
            world.ManualPresentation=true;
            var wildlife=world.Wildlife;
            Assert.That(wildlife,Is.Not.Null);
            Assert.That(wildlife.Ready,Is.True);
            Assert.That(WildlifePresentation.PositiveControl(),Is.True);
            Assert.That(wildlife.StartDetourFixture(),Is.True);
            for(int i=0;i<30;i++)
            {
                world.Paused=false;
                world.StepPresentationFrame(.05f);
            }
            var before=SystemJson.Write(wildlife.Sample());
            world.Paused=true;
            world.StepPresentationFrame(.2f);
            Assert.That(SystemJson.Write(wildlife.Sample()),Is.EqualTo(before));
            for(int i=0;i<320&&wildlife.Reached==0;i++)
            {
                world.Paused=false;
                world.StepPresentationFrame(.05f);
            }
            Assert.That(wildlife.Detoured,Is.GreaterThan(0));
            Assert.That(wildlife.Reached,Is.EqualTo(1));
            Assert.That(wildlife.Intersections,Is.Zero);
            Assert.That(wildlife.Removed,Is.Zero);
        }
    }
}
