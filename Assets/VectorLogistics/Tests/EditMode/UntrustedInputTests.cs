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
    public sealed class UntrustedInputTests
    {
        private static byte[] Wrap(string json)
        {byte[] payload=Encoding.UTF8.GetBytes(json);using(var stream=new MemoryStream())using(var writer=new BinaryWriter(stream))using(var sha=SHA256.Create()){writer.Write(Encoding.ASCII.GetBytes("VLM0SAVE"));writer.Write((uint)SaveValidator.FormatVersion);writer.Write((uint)payload.Length);writer.Write(sha.ComputeHash(payload));writer.Write(payload);return stream.ToArray();}}
        [TestCase(1)][TestCase(2)][TestCase(3)][TestCase(4)][TestCase(5)][TestCase(6)][TestCase(7)][TestCase(8)][TestCase(9)][TestCase(10)][TestCase(11)][TestCase(12)][TestCase(13)][TestCase(14)][TestCase(15)][TestCase(16)][TestCase(17)][TestCase(18)][TestCase(19)]
        public void U15_HostileInputNeverMutatesLiveState(int sample)
        {
            var sim=TestSessions.Arrived();var state=sim.Capture().State;var hash=sim.ComputeLogicalHash();var dto=new SnapshotDto{Config=sim.Config,State=state,LogicalHash=CanonicalStateWriter.Hex(hash)};byte[] good=SaveValidator.Envelope(dto),bad=(byte[])good.Clone();string json=Encoding.UTF8.GetString(StrictJson.Encode(dto));
            switch(sample)
            {
                case 1:bad=new byte[0];break;case 2:bad=bad.Take(20).ToArray();break;case 3:bad[0]=0;break;case 4:bad[8]=(byte)(SaveValidator.FormatVersion+1);break;case 5:bad[16]^=1;break;case 6:bad[15]=127;break;case 7:bad=bad.Take(bad.Length-1).ToArray();break;case 8:bad=bad.Concat(new byte[]{0}).ToArray();break;case 9:bad=Wrap("{");break;
                case 10:bad=Wrap(new string('[',34)+"0"+new string(']',34));break;
                case 11:bad=Wrap(json.Replace("\"Speed\":1","\"Speed\":1,\"Speed\":1"));break;
                case 12:while(dto.State.Workers.Count<21)dto.State.Workers.Add(CanonicalStateWriter.Clone(dto.State.Workers[0]));bad=SaveValidator.Envelope(dto);break;
                case 13:while(dto.State.Lots.Count<16385)dto.State.Lots.Add(CanonicalStateWriter.Clone(dto.State.Lots[0]));bad=SaveValidator.Envelope(dto);break;
                case 14:dto.State.Lots[0].Quantity=-1;bad=SaveValidator.Envelope(dto);break;
                case 15:bad=Wrap(json.Replace("\"Cash\":700000","\"Cash\":9223372036854775808"));break;
                case 16:dto.State.Workers[0].Id=dto.State.Workers[1].Id;bad=SaveValidator.Envelope(dto);break;
                case 17:dto.State.Workers[0].HousingId=999999;bad=SaveValidator.Envelope(dto);break;
                case 18:dto.State.Lots[0].Origin=Origin.OwnProduced;dto.State.Lots[0].ProductionId=99999;bad=SaveValidator.Envelope(dto);break;
                case 19:dto.State.Vehicles[0].Motion.Cell=new CellPos(128,0);bad=SaveValidator.Envelope(dto);break;
            }
            if(new[]{12,13,14,16,17,18,19}.Contains(sample)){dto.LogicalHash=CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(dto.State));bad=SaveValidator.Envelope(dto);}
            Assert.That(()=>SaveValidator.Validate(bad,sim.Config),Throws.Exception);Assert.That(sim.ComputeLogicalHash(),Is.EqualTo(hash));
        }
        [TestCase("../escape")][TestCase("..\\escape")][TestCase("C:\\escape")][TestCase("a/b")][TestCase("")][TestCase("nul.")]
        public void U15_SlotTraversalIsRejected(string slot){var policy=new SavePathPolicy(Path.Combine(Path.GetTempPath(),"vl-m0-path"));Assert.Throws<InvalidDataException>(()=>policy.Slot(slot));}
        [TestCase("{\"x\":1.0}")][TestCase("{\"x\":NaN}")][TestCase("{\"$type\":\"System.Object\"}")][TestCase("{\"x\":null}")][TestCase("{/*x*/\"x\":1}")]
        public void U15_ForbiddenJsonTokensRejectBeforeBinding(string json){Assert.That(()=>StrictJson.Decode<GameState>(Encoding.UTF8.GetBytes(json)),Throws.Exception);}
        [TestCase("\"700000\"")][TestCase("true")][TestCase("700000.0")]
        public void U15_NumericCoercionIsRejected(string value)
        {var dto=new SnapshotDto();var text=StrictJson.Pretty(dto).Replace("\"Cash\": 0","\"Cash\": "+value);Assert.That(()=>StrictJson.Decode<SnapshotDto>(Encoding.UTF8.GetBytes(text)),Throws.Exception);}

        [Test]
        public void AChecksummedMalformedPrimaryDoesNotReplaceTheBackup()
        {
            string root = Path.Combine(Path.GetTempPath(), "vl-save-tests", Guid.NewGuid().ToString("N"));
            var sim = TestSessions.Arrived();
            var store = new SaveStore(root, sim.Config);
            var paths = new SavePathPolicy(root);
            Assert.That(store.SaveAsync("slot", sim.Capture()).Result.Success, Is.True);
            sim.Step();
            Assert.That(store.SaveAsync("slot", sim.Capture()).Result.Success, Is.True);
            byte[] backup = File.ReadAllBytes(paths.Slot("slot", true));
            File.WriteAllBytes(paths.Slot("slot"), Wrap("{\"SchemaVersion\":4,"));

            Assert.That(store.ValidateLoadAsync("slot", sim.Config).Result.Reason, Is.EqualTo(Reason.SaveInvariantFailed));
            sim.Step();
            Assert.That(store.SaveAsync("slot", sim.Capture()).Result.Success, Is.True);
            Assert.That(File.ReadAllBytes(paths.Slot("slot", true)), Is.EqualTo(backup));
            Assert.That(store.ValidateLoadAsync("slot", sim.Config).Result.Candidate.ComputeLogicalHash(),
                Is.EqualTo(sim.ComputeLogicalHash()));

            byte[] primary = File.ReadAllBytes(paths.Slot("slot"));
            var oversized = store.SaveAsync("slot", sim.Capture(), new HostMetadata { Label = new string('x', 257) }).Result;
            Assert.That(oversized.Reason, Is.EqualTo(Reason.SaveLimitsExceeded));
            Assert.That(File.ReadAllBytes(paths.Slot("slot")), Is.EqualTo(primary));
            Assert.That(File.ReadAllBytes(paths.Slot("slot", true)), Is.EqualTo(backup));
        }
    }
}
