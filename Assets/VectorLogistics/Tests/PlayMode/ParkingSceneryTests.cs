using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class ParkingSceneryTests
    {
        [UnityTest]
        public IEnumerator BuiltParkingClearanceIsStableWhenLogicalOccupantsDepart()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;
            var host=Object.FindFirstObjectByType<GameHost>();host.InstallSimulation(TownLoadScenario.Create());host.SetSpeed(0);
            var world=host.World;world.ManualPresentation=true;world.Paused=true;
            var snapshot=host.Simulation.Capture().State;var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var mask=typeof(WorldView).GetField("freightOccupied",flags);var signature=typeof(WorldView).GetField("freightParkingSignature",flags);
            world.Present(snapshot);
            var before=new HashSet<CellPos>((HashSet<CellPos>)mask.GetValue(world));var layout=(string)signature.GetValue(world);
            int occupied=snapshot.Freight.Carriers.Count(c=>c.Class!=FreightClass.Train&&c.RoadBerth!=0);
            Assert.That(occupied,Is.GreaterThan(0),"The real fixture must include parked road carriers");
            foreach(var carrier in snapshot.Freight.Carriers.Where(c=>c.Class!=FreightClass.Train))carrier.RoadBerth=0;
            snapshot.Tick++;world.Present(snapshot);
            Assert.That((string)signature.GetValue(world),Is.EqualTo(layout),"Only logical occupancy changed; the built parking layout stays the same");
            var after=(HashSet<CellPos>)mask.GetValue(world);
            Assert.That(after.SetEquals(before),Is.True,"Built parking must not grow or respawn scenery as logical occupants depart; missing "+string.Join(",",before.Except(after).Select(c=>c.ToString())));
        }
    }
}
