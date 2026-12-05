using System.Linq;
using NUnit.Framework;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
namespace VectorLogistics.Tests
{
    public sealed class WorldGenerationTests
    {
        [TestCase(0u)][TestCase(1u)][TestCase(2u)][TestCase(42u)][TestCase(1337u)][TestCase(65535u)][TestCase(20261101u)][TestCase(2147483647u)][TestCase(2147483648u)][TestCase(4294967295u)]
        public void U01_SeedHasAllFeaturesAndProtectedCorridor(uint seed)
        {
            var config=PresetCatalog.Get("m0-test-v1");var sim=new Simulation(config,seed);var state=sim.Capture().State;
            Assert.That(state.Cells.Length,Is.EqualTo(16384));foreach(var feature in new[]{Surface.Water,Surface.Mountain,Surface.Forest})Assert.That(state.Cells.Any(x=>x.Surface==feature),Is.True);
            Assert.That(WalkerPathfinder.Find(state,config,new CellPos(0,16),new CellPos(25,16)),Is.Not.Null);
            foreach(var point in new[]{new[]{1,10,17},new[]{2,10,21},new[]{3,24,17},new[]{4,18,17}})Assert.That(sim.PreviewBuilding((BuildingKind)point[0],new CellPos(point[1],point[2]),0,new CellPos(point[1],point[2]-1)),Is.EqualTo(Reason.None));
            Assert.That(sim.ComputeLogicalHash(),Is.EqualTo(new Simulation(config,seed).ComputeLogicalHash()));
        }
        [Test]public void U01_DifferentSeedsChangeSurroundingTerrain(){uint a,b;Assert.That(CanonicalStateWriter.Hash(WorldGenerator.Generate(1,out a)),Is.Not.EqualTo(CanonicalStateWriter.Hash(WorldGenerator.Generate(2,out b))));}
        [TestCase(-1,17)][TestCase(128,17)][TestCase(10,-1)][TestCase(10,128)]public void U01_OutOfBoundsRejected(int x,int y){Assert.That(TestSessions.Arrived().PreviewBuilding(BuildingKind.Warehouse,new CellPos(x,y),0,new CellPos(10,16)),Is.EqualTo(Reason.InvalidPlacement));}
        [Test]public void U01_MineMustCoverDeposit(){Assert.That(TestSessions.Arrived().PreviewBuilding(BuildingKind.Mine,new CellPos(10,17),0,new CellPos(10,16)),Is.EqualTo(Reason.InvalidPlacement));}
        [TestCase(0)][TestCase(1)][TestCase(2)][TestCase(3)]public void U01_RotationsFitFlatPocket(int rotation){var origin=new CellPos(15,21);int x=0,y=-1;for(int i=0;i<rotation;i++){int old=x;x=-y;y=old;}Assert.That(TestSessions.Arrived().PreviewBuilding(BuildingKind.Warehouse,origin,rotation,new CellPos(origin.X+x,origin.Y+y)),Is.EqualTo(Reason.None));}
    }
}
