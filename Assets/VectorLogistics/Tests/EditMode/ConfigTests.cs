using System;
using System.Linq;
using NUnit.Framework;
using VectorLogistics.Core;
namespace VectorLogistics.Tests
{
    public sealed class ConfigTests
    {
        [Test]public void U02_PresetV1DefaultsAndBundleAreExact(){var c=new GameConfig();Assert.That(c.WorkerSpeed,Is.EqualTo(150));Assert.That(c.Advance-c.StarterCharge,Is.EqualTo(700000));Assert.That(40*c.ImportPrices[0]+24*c.ImportPrices[1]+40*c.ImportPrices[3]+c.GoodsShippingBase+104*c.GoodsShippingUnit,Is.EqualTo(120400));Assert.That(c.Buildings.Where(x=>x.Kind>=BuildingKind.Warehouse&&x.Kind<=BuildingKind.Mine).Sum(x=>x.Boards),Is.EqualTo(20));}
        [Test]public void U02_V2OnlyTunesWorkerSpeed(){var v1=new GameConfig();v1.PresetId="m0-test-v2";v1.WorkerSpeed=400;Assert.That(CanonicalStateWriter.Hash(v1),Is.EqualTo(CanonicalStateWriter.Hash(PresetCatalog.Get("m0-test-v2"))));}
        [TestCase(0)][TestCase(127)][TestCase(256)]public void U02_InvalidDimensions(int size){var c=new GameConfig{WorldSize=size};Assert.Throws<InvalidOperationException>(()=>c.Validate());}
        [Test]public void U02_RejectsNegativePrices(){var c=new GameConfig();c.ImportPrices[3]=-1;Assert.Throws<InvalidOperationException>(()=>c.Validate());}
        [Test]public void U02_OreCannotBeBought(){var c=new GameConfig();c.ImportPrices[2]=1;Assert.Throws<InvalidOperationException>(()=>c.Validate());}
        [Test]public void U02_SeparateEnduranceAdvance(){var c=PresetCatalog.Get("m0-endurance-v2");Assert.That(c.Advance,Is.EqualTo(5000000));Assert.That(c.DeadlineTicks,Is.EqualTo(36000));Assert.That(c.TargetSteel,Is.EqualTo(100000));}
    }
}
