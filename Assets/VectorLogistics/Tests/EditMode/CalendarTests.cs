using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Tests
{
    public sealed class CalendarTests
    {
        private static CalendarMetadata Start()=>CalendarMetadata.FromStart(new DateTimeOffset(2026,11,3,14,52,0,TimeSpan.FromHours(7)),CalendarOrigin.TestClock);
        [TestCase(0,"2026-11-03 14:52:00")][TestCase(1,"2026-11-03 14:54:24")][TestCase(5,"2026-11-03 15:04:00")]
        [TestCase(225,"2026-11-03 23:52:00")][TestCase(229,"2026-11-04 00:01:36")][TestCase(600,"2026-11-04 14:52:00")][TestCase(7750,"2026-11-16 12:52:00")]
        public void LegacyCalendarKeepsItsExactDayScale(long tick,string expected)
        {var metadata=Start();metadata.CalendarVersion=CalendarMetadata.LegacyVersion;
            Assert.That(new SessionCalendar(metadata).At(tick).ToString("yyyy-MM-dd HH:mm:ss"),Is.EqualTo(expected));}

        [Test]
        public void UpgradingCalendarKeepsTheVisibleTimeAndUsesTheNewPaceAfterLoading()
        {
            const long tick=7750;
            var metadata=Start();metadata.CalendarVersion=CalendarMetadata.LegacyVersion;metadata.RenderLagMicros=37500;
            var before=new SessionCalendar(metadata,tick);
            var updated=metadata.WithCurrentPace(tick);updated.Validate(9000,tick);
            var after=new SessionCalendar(StrictJson.Decode<CalendarMetadata>(StrictJson.Encode(updated)),tick);
            Assert.That(after.Metadata.CalendarVersion,Is.EqualTo(CalendarMetadata.CurrentVersion));
            Assert.That(after.At(tick),Is.EqualTo(before.At(tick)));
            Assert.That(after.RenderTick,Is.EqualTo(before.RenderTick));
            // The same sub-tick offset now spans 36 rather than 144 game seconds.
            Assert.That(after.PhaseAt(after.RenderTick),Is.EqualTo(before.PhaseAt(before.RenderTick)).Within((144d-36)/86400));
            Assert.That(after.At(tick+2400)-after.At(tick),Is.EqualTo(TimeSpan.FromDays(1)));
            Assert.That(after.Metadata.WithCurrentPace(tick+1).StartUtcUnixSeconds,Is.EqualTo(updated.StartUtcUnixSeconds));
        }

        [TestCase(30,1)][TestCase(30,2)][TestCase(30,4)][TestCase(60,1)][TestCase(60,2)][TestCase(60,4)]
        [TestCase(120,1)][TestCase(120,2)][TestCase(120,4)][TestCase(144,1)][TestCase(144,2)][TestCase(144,4)]
        public void FrameSchedulingPauseAndSpeedNeverMultiplyCalendarTwice(int fps,int speed)
        {
            var clock=new FixedTickClock();clock.SetSpeed(speed);var calendar=new SessionCalendar(Start());long tick=0;
            for(int frame=0;frame<fps*60;frame++){clock.Advance(1.0/fps,()=>tick++);calendar.Advance(tick,clock.BacklogSeconds,true);}
            Assert.That(tick,Is.EqualTo(600*speed).Within(1));Assert.That(calendar.At(600*speed)-calendar.At(0),Is.EqualTo(TimeSpan.FromHours(6*speed)));
            double frozen=calendar.RenderTick;clock.SetSpeed(0);clock.Advance(600,()=>tick++);calendar.Advance(tick,clock.BacklogSeconds,false);Assert.That(calendar.RenderTick,Is.EqualTo(frozen));
        }
        [Test]public void DebtAndSpeedChangesCannotExtrapolateOrRewindLight()
        {
            var calendar=new SessionCalendar(Start());calendar.Advance(40,6,true);Assert.That(calendar.RenderTick,Is.EqualTo(40));
            calendar.Advance(40,0,true);Assert.That(calendar.RenderTick,Is.EqualTo(40));calendar.Advance(41,.035,true);Assert.That(calendar.RenderTick,Is.InRange(40d,41d));
            var restored=new SessionCalendar(calendar.Capture(41),41);Assert.That(restored.RenderTick,Is.EqualTo(calendar.RenderTick).Within(.00001));
        }
        [TestCase("2024-02-28T22:10:00+14:00","2024-02-29")][TestCase("2025-02-28T22:10:00-12:00","2025-03-01")]
        [TestCase("2026-12-31T22:10:00+07:00","2027-01-01")][TestCase("2026-04-30T22:10:00+00:00","2026-05-01")]
        public void CalendarCrossesCivilBoundariesWithFixedOffset(string start,string next)
        {var calendar=new SessionCalendar(CalendarMetadata.FromStart(DateTimeOffset.Parse(start)));Assert.That(calendar.At(600).ToString("yyyy-MM-dd"),Is.EqualTo(next));Assert.That(calendar.At(600).Offset,Is.EqualTo(DateTimeOffset.Parse(start).Offset));}

        [Test]public void InvalidCalendarIsRejectedBeforeInstallingAnyState()
        {
            foreach(int offset in new[]{-841,841}){var metadata=Start();metadata.StartOffsetMinutes=offset;Assert.Throws<InvalidDataException>(()=>metadata.Validate(9000,1));}
            var extreme=Start();extreme.StartUtcUnixSeconds=long.MaxValue;Assert.Throws<InvalidDataException>(()=>extreme.Validate(9000,1));
            extreme=Start();extreme.OriginKind=(CalendarOrigin)99;Assert.Throws<InvalidDataException>(()=>extreme.Validate(9000,1));
            extreme=Start();extreme.RenderLagMicros=100001;Assert.Throws<InvalidDataException>(()=>extreme.Validate(9000,1));
        }
        internal static byte[] LegacyFile(Simulation simulation,string timestamp)
        {
            var dto=new LegacySnapshotDto{Config=simulation.Config,State=simulation.Capture().State,LogicalHash=CanonicalStateWriter.Hex(simulation.ComputeLogicalHash()),Host=new LegacyHostMetadata{SavedAtUtc=timestamp}};
            byte[] payload=StrictJson.Encode(dto);
            using(var stream=new MemoryStream())using(var writer=new BinaryWriter(stream))using(var sha=SHA256.Create())
            {writer.Write(Encoding.ASCII.GetBytes("VLM0SAVE"));writer.Write((uint)3);writer.Write((uint)payload.Length);writer.Write(sha.ComputeHash(payload));writer.Write(payload);return stream.ToArray();}
        }
        [TestCase(0)][TestCase(130)][TestCase(600)]
        public void LegacyTimestampMigrationPreservesLogicAndStabilizesEpoch(int tick)
        {
            var simulation=new Simulation(PresetCatalog.Get("m0-test-v2"),20261101);while(simulation.CurrentTick<tick)simulation.Step();
            var dto=SaveValidator.Validate(LegacyFile(simulation,"2026-11-03T14:52:00.1234567Z"),simulation.Config);
            Assert.That(dto.Host.Calendar.OriginKind,Is.EqualTo(CalendarOrigin.LegacyTimestamp));Assert.That(new SessionCalendar(dto.Host.Calendar).At(tick).ToString("yyyy-MM-dd HH:mm:ss"),Is.EqualTo("2026-11-03 14:52:00"));
            var loaded=SaveValidator.Validate(SaveValidator.Envelope(dto),simulation.Config);Assert.That(loaded.Host.Calendar.StartUtcUnixSeconds,Is.EqualTo(dto.Host.Calendar.StartUtcUnixSeconds));Assert.That(loaded.LogicalHash,Is.EqualTo(CanonicalStateWriter.Hex(simulation.ComputeLogicalHash())));
        }
        [TestCase("")][TestCase("yesterday")][TestCase("2026-11-03T14:52:00")][TestCase("0001-01-01T00:00:00Z")]
        public void LegacyFallbackDoesNotConsultCurrentSystemDate(string timestamp)
        {
            var metadata=CalendarMetadata.FromLegacy(timestamp,130);Assert.That(metadata.OriginKind,Is.EqualTo(CalendarOrigin.LegacyFallback));Assert.That(metadata.StartUtcUnixSeconds,Is.EqualTo(1793692800));
        }
        [TestCase(0)][TestCase(6)][TestCase(12)][TestCase(18)]
        public void EnvelopeRestoresExactSavedLightingSample(int hour)
        {
            var sim=new Simulation(PresetCatalog.Get("m0-test-v2"),42);while(sim.CurrentTick<229)sim.Step();
            var metadata=CalendarMetadata.FromStart(new DateTimeOffset(2026,11,3,hour,0,0,TimeSpan.FromHours(7)).AddSeconds(-229*CalendarMetadata.SecondsPerTick));metadata.RenderLagMicros=37500;
            var dto=new SnapshotDto{Config=sim.Config,State=sim.Capture().State,Host=new HostMetadata{Calendar=metadata,Speed=0},LogicalHash=CanonicalStateWriter.Hex(sim.ComputeLogicalHash())};
            var restored=SaveValidator.Validate(SaveValidator.Envelope(dto),sim.Config);
            var before=new SessionCalendar(metadata,229);var after=new SessionCalendar(restored.Host.Calendar,229);
            Assert.That(after.At(229),Is.EqualTo(before.At(229)));Assert.That(after.RenderTick,Is.EqualTo(before.RenderTick));Assert.That(after.PhaseAt(after.RenderTick),Is.EqualTo(before.PhaseAt(before.RenderTick)));Assert.That(restored.Host.Speed,Is.Zero);
        }
        [Test]public void OriginalFormat3FixtureAndBackupKeepTheirHistoricalBytes()
        {
            byte[] original=File.ReadAllBytes("docs/schemas/valid-arrival-v3.vlsave");
            using(var sha=SHA256.Create())Assert.That(CanonicalStateWriter.Hex(sha.ComputeHash(original)),Is.EqualTo("a4a0d5683012d24c607abd2b90d5c4fb68c3d2705f4f9d6abe40fa58d96bb4e8"));
            var dto=SaveValidator.Validate(original,PresetCatalog.Get("m0-test-v2"));
            string root=Path.Combine(Path.GetTempPath(),"vl-calendar-original",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);File.WriteAllBytes(Path.Combine(root,"slot.vlsave"),original);
            var sim=Simulation.Restore(dto.Config,new LogicalSnapshot{State=dto.State});var store=new SaveStore(root,dto.Config);
            Assert.That(store.SaveAsync("slot",sim.Capture(),dto.Host).Result.Success,Is.True);Assert.That(File.ReadAllBytes(Path.Combine(root,"slot.bak")),Is.EqualTo(original));
            Assert.That(store.ValidateLoadAsync("slot",dto.Config).Result.Candidate.ComputeLogicalHash(),Is.EqualTo(store.ValidateLoadAsync("slot",dto.Config,true).Result.Candidate.ComputeLogicalHash()));
        }
        [TestCase("legacy8")][TestCase("legacy9")]
        public void RealLegacyPlayerFilesUpgradeWithoutChangingLogicOrBackup(string name)
        {
            byte[] bytes=File.ReadAllBytes("docs/visual-pass/world-presentation-20261104/compatibility/"+name+".vlsave");
            var dto=SaveValidator.Validate(bytes,null);var sim=Simulation.Restore(dto.Config,new LogicalSnapshot{State=dto.State});
            string root=Path.Combine(Path.GetTempPath(),"vl-real-legacy",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);File.WriteAllBytes(Path.Combine(root,"slot.vlsave"),bytes);
            var store=new SaveStore(root,dto.Config);Assert.That(store.SaveAsync("slot",sim.Capture(),dto.Host).Result.Success,Is.True);
            var loaded=store.ValidateLoadAsync("slot",dto.Config).Result;Assert.That(loaded.Success,Is.True);Assert.That(File.ReadAllBytes(Path.Combine(root,"slot.bak")),Is.EqualTo(bytes));
            Assert.That(loaded.Candidate.ComputeLogicalHash(),Is.EqualTo(sim.ComputeLogicalHash()));Assert.That(loaded.Host.Calendar.StartUtcUnixSeconds,Is.EqualTo(dto.Host.Calendar.StartUtcUnixSeconds));
            for(int i=0;i<100;i++){sim.Step();loaded.Candidate.Step();}Assert.That(loaded.Candidate.ComputeLogicalHash(),Is.EqualTo(sim.ComputeLogicalHash()));
        }
        [TestCase(1)][TestCase(2)][TestCase(3)][TestCase(4)][TestCase(5)][TestCase(6)][TestCase(7)][TestCase(8)][TestCase(9)][TestCase(10)]
        [TestCase(11)][TestCase(12)][TestCase(13)][TestCase(14)][TestCase(15)][TestCase(16)][TestCase(17)][TestCase(18)][TestCase(19)][TestCase(20)]
        public void MixedVersionBackupSurvivesInterruptedUpgrade(int fault)
        {
            string root=Path.Combine(Path.GetTempPath(),"vl-calendar-tests",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
            var simulation=new Simulation(PresetCatalog.Get("m0-test-v2"),42);var original=LegacyFile(simulation,"");File.WriteAllBytes(Path.Combine(root,"slot.vlsave"),original);
            var store=new SaveStore(root,simulation.Config);SaveResult saved;
            if(fault==19)
            {
                var dto=new SnapshotDto{Config=simulation.Config,State=simulation.Capture().State,LogicalHash=CanonicalStateWriter.Hex(simulation.ComputeLogicalHash()),Host=new HostMetadata{Calendar=Start()}};
                Assert.Throws<InvalidDataException>(()=>AtomicFileWriter.Write(Path.Combine(root,"slot.vlsave"),Path.Combine(root,"slot.bak"),SaveValidator.Envelope(dto),_=>{throw new InvalidDataException("Injected readback validation failure");}));
                saved=new SaveResult{Success=false};
            }
            else saved=store.SaveAsync("slot",simulation.Capture(),new HostMetadata{Calendar=Start()},checkpoint=>{if(checkpoint==fault)throw new IOException("Fault");}).Result;
            Assert.That(saved.Success,Is.False);
            Assert.That(store.ValidateLoadAsync("slot",simulation.Config).Result.Success,Is.True);
            if(File.Exists(Path.Combine(root,"slot.bak")))Assert.That(store.ValidateLoadAsync("slot",simulation.Config,true).Result.Success,Is.True);
            if(saved.Success){Assert.That(store.ValidateLoadAsync("slot",simulation.Config).Result.Host.Calendar.OriginKind,Is.EqualTo(CalendarOrigin.TestClock));Assert.That(store.ValidateLoadAsync("slot",simulation.Config,true).Result.Success,Is.True);}
        }
    }
}
