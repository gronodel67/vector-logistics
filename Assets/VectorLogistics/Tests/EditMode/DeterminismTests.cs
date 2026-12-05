using System;
using System.Linq;
using NUnit.Framework;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
namespace VectorLogistics.Tests
{
    public sealed class DeterminismTests
    {
        [TestCase(0u)][TestCase(1u)][TestCase(2u)][TestCase(42u)][TestCase(1337u)][TestCase(65535u)][TestCase(20261101u)][TestCase(2147483647u)][TestCase(2147483648u)][TestCase(4294967295u)]
        public void U16_I04_TenSeedsThirtyDaysReplayAndRestoreHaveEqualDailyHashes(uint seed)
        {
            var config=PresetCatalog.Get("m0-endurance-v2");var original=new ScenarioDriver(config,seed,"parity");while(original.Simulation.CurrentTick<18000)original.Step();
            var replay=new Simulation(config,seed);int cursor=0;
            while(replay.CurrentTick<18000)
            {
                while(cursor<original.Recording.Commands.Count && original.Recording.Commands[cursor].TargetTick==replay.CurrentTick+1)replay.Enqueue(original.Recording.Commands[cursor++]);
                var tick=replay.Step();if(tick.Tick==7777){var snapshot=replay.Capture();snapshot.State.Buildings.Reverse();snapshot.State.Lots.Reverse();snapshot.State.Vehicles.Reverse();snapshot.State.Workers.Reverse();snapshot.State.Roads.Reverse();replay=Simulation.Restore(config,snapshot);}
                if(tick.DailyHash!=null)Assert.That(CanonicalStateWriter.Hex(tick.DailyHash),Is.EqualTo(original.Recording.Hashes.Single(x=>x.Tick==tick.Tick).Hash),"Seed "+seed+", tick "+tick.Tick);
            }
            var s=replay.Capture().State;Assert.That(s.Workers.Count(x=>x.Employed),Is.EqualTo(20));Assert.That(s.Vehicles.Count(x=>x.Kind==VehicleKind.Truck),Is.EqualTo(5));Assert.That(s.Delivered,Is.GreaterThan(200));Assert.That(s.Outcome,Is.EqualTo(Outcome.Running));InvariantChecker.Validate(config,s,true);
        }
        [Test]public void U16_XorshiftKnownSequence(){var random=new DeterministicRandom(1);Assert.That(random.Next(),Is.EqualTo(270369u));Assert.That(random.Next(),Is.EqualTo(67634689u));Assert.That(random.Next(),Is.EqualTo(2647435461u));}
    }
}
