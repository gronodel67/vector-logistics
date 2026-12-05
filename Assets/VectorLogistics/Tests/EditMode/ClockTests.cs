using NUnit.Framework;
using VectorLogistics.Core;
namespace VectorLogistics.Tests
{
    public sealed class ClockTests
    {
        [TestCase(15,1,600)][TestCase(30,1,600)][TestCase(60,1,600)][TestCase(144,1,600)][TestCase(60,2,1200)][TestCase(60,4,2400)]
        public void U13_FrameRateAndSpeedOnlyAffectScheduling(int fps,int speed,int expected){var c=new FixedTickClock();c.SetSpeed(speed);int ticks=0;for(int i=0;i<fps*60;i++)c.Advance(1.0/fps,()=>ticks++);Assert.That(ticks,Is.EqualTo(expected).Within(1));}
        [Test]public void U13_PauseFreezesAndDoesNotAccumulate(){var c=new FixedTickClock();c.SetSpeed(0);int ticks=0;c.Advance(600,()=>ticks++);Assert.That(ticks,Is.Zero);Assert.That(c.BacklogSeconds,Is.Zero);c.SetSpeed(1);c.Advance(0.1,()=>ticks++);Assert.That(ticks,Is.EqualTo(1));}
        [Test]public void U13_CatchUpRetainsDebt(){var c=new FixedTickClock();int ticks=0;c.Advance(10,()=>ticks++);Assert.That(ticks,Is.EqualTo(40));Assert.That(c.BacklogSeconds,Is.GreaterThan(5.9));c.Advance(0,()=>ticks++);c.Advance(0,()=>ticks++);Assert.That(ticks,Is.EqualTo(100));}
    }
}
