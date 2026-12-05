using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
namespace VectorLogistics.Runtime
{
    public sealed class PersistenceQualification : MonoBehaviour
    {
        public void Initialize(GameHost host,string output){StartCoroutine(Run(host,output));}
        private static byte[] Wrap(string json)
        {byte[] payload=Encoding.UTF8.GetBytes(json);using(var stream=new MemoryStream())using(var writer=new BinaryWriter(stream))using(var sha=SHA256.Create()){writer.Write(Encoding.ASCII.GetBytes("VLM0SAVE"));writer.Write((uint)SaveValidator.FormatVersion);writer.Write((uint)payload.Length);writer.Write(sha.ComputeHash(payload));writer.Write(payload);return stream.ToArray();}}
        private IEnumerator Run(GameHost host,string output)
        {
            host.HarnessMode=true;var cfg=PresetCatalog.Get("m0-test-v2");var sim=new Simulation(cfg,20261101);while(sim.CurrentTick<130)sim.Step();host.InstallSimulation(sim);var failures=new List<object>();bool passed=true;
            var arguments=Environment.GetCommandLineArgs();
            if(arguments.Contains("--m0-kill-save") || arguments.Contains("--m0-verify-kill"))
            {
                string killRoot=Path.Combine(Application.persistentDataPath,"VectorLogistics","Saves","kill-"+CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(output)).Substring(0,16));var killStore=new SaveStore(killRoot,cfg);
                if(arguments.Contains("--m0-verify-kill"))
                {
                    var target=killStore.ValidateLoadAsync("slot",cfg);var backup=killStore.ValidateLoadAsync("slot",cfg,true);while(!target.IsCompleted||!backup.IsCompleted)yield return null;
                    bool valid=target.Result.Success&&backup.Result.Success&&target.Result.Candidate.ComputeLogicalHash().SequenceEqual(sim.ComputeLogicalHash())&&backup.Result.Candidate.ComputeLogicalHash().SequenceEqual(sim.ComputeLogicalHash());
                    File.WriteAllText(Path.Combine(output,"process-termination.json"),SystemJson.Write(new{caseId=20,passed=valid,platform=Application.platform.ToString(),method="native Unity writer killed at pre-replace checkpoint; fresh native player validates target and backup"}));Application.Quit(valid?0:1);yield break;
                }
                for(int i=0;i<2;i++){var baseline=killStore.SaveAsync("slot",sim.Capture());while(!baseline.IsCompleted)yield return null;if(!baseline.Result.Success)throw new IOException("Kill baseline failed");}
                sim.Step();var blocked=killStore.SaveAsync("slot",sim.Capture(),new HostMetadata(),point=>{if(point==20){File.WriteAllText(Path.Combine(output,"pre-replace.ready"),"native writer ready");System.Threading.Thread.Sleep(System.Threading.Timeout.Infinite);}});while(!blocked.IsCompleted)yield return null;throw new IOException("Writer was not externally terminated");
            }
            string root=Path.Combine(Application.persistentDataPath,"VectorLogistics","Saves","qualification-"+Guid.NewGuid().ToString("N"));var store=new SaveStore(root,cfg);
            for(int point=1;point<=20;point++)
            {
                string slot="fault"+point;var old=sim.Capture();var prepare=store.SaveAsync(slot,old);while(!prepare.IsCompleted)yield return null;if(!prepare.Result.Success)throw new IOException("Fault baseline save failed");
                prepare=store.SaveAsync(slot,old);while(!prepare.IsCompleted)yield return null;if(!prepare.Result.Success)throw new IOException("Fault backup preparation failed");
                var candidate=Simulation.Restore(cfg,old);candidate.Step();int fault=point;bool saveFailed;
                if(point==19){var one=store.SaveAsync(slot,old);var two=store.SaveAsync(slot,candidate.Capture());while(!one.IsCompleted||!two.IsCompleted)yield return null;saveFailed=false;passed&=one.Result.Success&&two.Result.Success;}
                else{var attempt=store.SaveAsync(slot,candidate.Capture(),new HostMetadata(),checkpoint=>{if(checkpoint!=fault)return;if(fault==17||fault==18)throw new UnauthorizedAccessException("Injected access failure");if(fault==15||fault==16)throw new IOException("Injected disk full",unchecked((int)0x80070070));throw new IOException("Injected write phase failure");});while(!attempt.IsCompleted)yield return null;saveFailed=!attempt.Result.Success;passed&=saveFailed;}
                var load=store.ValidateLoadAsync(slot,cfg);var backup=store.ValidateLoadAsync(slot,cfg,true);while(!load.IsCompleted||!backup.IsCompleted)yield return null;
                bool valid=load.Result.Success&&backup.Result.Success&&(load.Result.Candidate.ComputeLogicalHash().SequenceEqual(sim.ComputeLogicalHash())||load.Result.Candidate.ComputeLogicalHash().SequenceEqual(candidate.ComputeLogicalHash()));passed&=valid;failures.Add(new{caseId=point,passed=valid,saveFailed,method=point==19?"competing requests":point==20?"pre-replace I/O injection; separate process-kill evidence required":"injected I/O phase failure"});
            }
            File.WriteAllText(Path.Combine(output,"save-faults.json"),SystemJson.Write(new{platform=Application.platform.ToString(),passed,cases=failures}));
            var hostile=new List<object>();var original=sim.ComputeLogicalHash();
            for(int sample=1;sample<=20;sample++)
            {
                var dto=new SnapshotDto{Config=cfg,State=sim.Capture().State,LogicalHash=CanonicalStateWriter.Hex(original)};byte[] good=SaveValidator.Envelope(dto),bad=(byte[])good.Clone();string json=Encoding.UTF8.GetString(StrictJson.Encode(dto));bool rejected=false;
                switch(sample)
                {
                    case 1:bad=new byte[0];break;case 2:bad=bad.Take(20).ToArray();break;case 3:bad[0]=0;break;case 4:bad[8]=(byte)(SaveValidator.FormatVersion+1);break;case 5:bad[16]^=1;break;case 6:bad[15]=127;break;case 7:bad=bad.Take(bad.Length-1).ToArray();break;case 8:bad=bad.Concat(new byte[]{0}).ToArray();break;case 9:bad=Wrap("{");break;
                    case 10:bad=Wrap(new string('[',34)+"0"+new string(']',34));break;case 11:bad=Wrap(json.Replace("\"Speed\":1","\"Speed\":1,\"Speed\":1"));break;
                    case 12:while(dto.State.Workers.Count<21)dto.State.Workers.Add(CanonicalStateWriter.Clone(dto.State.Workers[0]));break;case 13:while(dto.State.Lots.Count<16385)dto.State.Lots.Add(CanonicalStateWriter.Clone(dto.State.Lots[0]));break;
                    case 14:dto.State.Lots[0].Quantity=-1;break;case 15:bad=Wrap(json.Replace("\"Cash\":700000","\"Cash\":9223372036854775808"));break;case 16:dto.State.Workers[0].Id=dto.State.Workers[1].Id;break;case 17:dto.State.Workers[0].HousingId=999999;break;case 18:dto.State.Lots[0].Origin=Origin.OwnProduced;dto.State.Lots[0].ProductionId=999999;break;case 19:dto.State.Vehicles[0].Motion.Cell=new CellPos(128,0);break;
                    case 20:try{new SavePathPolicy(root).Slot("../escape");}catch{rejected=true;}break;
                }
                if(new[]{12,13,14,16,17,18,19}.Contains(sample)){dto.LogicalHash=CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(dto.State));bad=SaveValidator.Envelope(dto);}
                if(sample!=20)try{SaveValidator.Validate(bad,cfg);}catch{rejected=true;}
                bool unchanged=original.SequenceEqual(sim.ComputeLogicalHash());passed&=rejected&&unchanged;hostile.Add(new{caseId=sample,passed=rejected&&unchanged,rejected,liveUnchanged=unchanged});yield return null;
            }
            File.WriteAllText(Path.Combine(output,"invalid-inputs.json"),SystemJson.Write(new{platform=Application.platform.ToString(),passed,cases=hostile}));host.Memory.Export(Path.Combine(output,"memory-samples.csv"));Application.Quit(passed?0:1);
        }
    }
}
