using System;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
namespace VectorLogistics.Tests
{
    public sealed class VisualTerrainTests
    {
        [TestCase(0u)][TestCase(1u)][TestCase(2u)][TestCase(42u)][TestCase(1337u)][TestCase(65535u)][TestCase(20261101u)][TestCase(2147483647u)][TestCase(2147483648u)][TestCase(4294967295u)]
        public void TerrainIsTheOnlyLogicalDifferenceFromAcceptedDailyHashes(uint seed)
        {
            var witness=SystemJson.ParseStrings(File.ReadAllText("docs/visual-pass/baseline/terrain-legacy-hashes.json"));var driver=new ScenarioDriver(PresetCatalog.Get("m0-endurance-v2"),seed,"parity");
            var arguments=new object[]{seed,0u};var legacy=(Cell[])typeof(WorldGenerator).GetMethod("Legacy",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,arguments);
            var oldConfig=driver.Simulation.Config;oldConfig.GeneratorVersion=1;string configHash=CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(oldConfig));
            while(driver.Simulation.CurrentTick<18000)
            {
                driver.Step();if(driver.Simulation.CurrentTick%600!=0)continue;var state=driver.Simulation.Capture().State;
                Assert.That(state.WorldRngState,Is.EqualTo((uint)arguments[1]));state.Cells=legacy;state.GeneratorVersion=1;state.ConfigHash=configHash;
                Assert.That(CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(state)),Is.EqualTo(witness[seed+":"+state.Tick]),"Non-terrain difference at seed "+seed+" tick "+state.Tick);
            }
        }
        [TestCase(1)][TestCase(2)]public void LegacySaveFailsWithExplicitVersionReason(int version)
        {
            var error=Assert.Throws<InvalidDataException>(()=>SaveValidator.Validate(File.ReadAllBytes("docs/schemas/valid-arrival-v"+version+".vlsave"),PresetCatalog.Get("m0-test-v2")));
            Assert.That(error.Message,Is.EqualTo("SaveVersionUnsupported"));
        }
        [Test]public void SeedChangesMacroGeographyAndStarterWorldEdge()
        {
            var signatures=new System.Collections.Generic.HashSet<string>();var orientations=new System.Collections.Generic.HashSet<int>();
            for(uint seed=1;seed<=32;seed++)
            {
                uint rng;var cells=WorldGenerator.Generate(seed,out rng);long waterX=0,waterY=0,mountainX=0,mountainY=0;int water=0,mountain=0;
                for(int i=0;i<cells.Length;i++){if(cells[i].Surface==Surface.Water){water++;waterX+=i%128;waterY+=i/128;}if(cells[i].HeightDm>180){mountain++;mountainX+=i%128;mountainY+=i/128;}}
                Assert.That(water,Is.GreaterThan(100));Assert.That(mountain,Is.GreaterThan(100));
                signatures.Add(waterX/water+":"+waterY/water+":"+mountainX/mountain+":"+mountainY/mountain);orientations.Add(WorldGenerator.QuarterTurns(seed));
            }
            Assert.That(signatures.Count,Is.GreaterThanOrEqualTo(28),"Macro feature centroids must move, not only surface noise.");Assert.That(orientations.Count,Is.EqualTo(4));
        }
        [TestCase(1u)][TestCase(42u)][TestCase(20261101u)]public void MultiplePeaksAndGuaranteedStarterPlots(uint seed)
        {
            uint rng;var map=WorldGenerator.Generate(seed,out rng);var maxima=new System.Collections.Generic.List<CellPos>();
            for(int y=2;y<126;y++)for(int x=2;x<126;x++){int h=map[y*128+x].HeightDm;if(h<180)continue;bool peak=true;for(int dy=-2;dy<=2;dy++)for(int dx=-2;dx<=2;dx++)if((dx!=0||dy!=0)&&map[(y+dy)*128+x+dx].HeightDm>h)peak=false;if(peak)maxima.Add(new CellPos(x,y));}
            int peaks=0;while(maxima.Count>0){var connected=new System.Collections.Generic.Queue<CellPos>();connected.Enqueue(maxima[0]);maxima.RemoveAt(0);while(connected.Count>0){var at=connected.Dequeue();foreach(var p in maxima.Where(p=>Math.Abs(p.X-at.X)<=2&&Math.Abs(p.Y-at.Y)<=2).ToArray()){connected.Enqueue(p);maxima.Remove(p);}}peaks++;}
            Assert.That(peaks,Is.GreaterThanOrEqualTo(2));for(int y=12;y<=27;y++)for(int x=0;x<=32;x++){Assert.That(map[y*128+x].HeightDm,Is.EqualTo(20));Assert.That(map[y*128+x].Surface,Is.EqualTo(Surface.Ground));}
        }
    }
}
