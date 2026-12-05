#if UNITY_EDITOR || VL_INTERNAL_BUILD
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Runtime
{
    internal static class IndustrySaveAudit
    {
        public static bool RunLargeSnapshot(string output, string input)
        {
            var bytes = AtomicFileWriter.ReadBounded(input);
            var snapshot = SaveValidator.Validate(bytes, null);
            if (snapshot.SchemaVersion != SaveValidator.EventFormatVersion)
                throw new InvalidDataException("The large snapshot audit requires format 8.");
            var directory = Path.Combine(output, "saves");
            var store = new SaveStore(directory, snapshot.Config);
            var paths = new SavePathPolicy(directory);
            var logical = new LogicalSnapshot { State = snapshot.State };
            var cycles = new List<object>();
            bool passed = true;
            const string slot = "large";
            for (int index = 0; index < 3; index++)
            {
                var timer = Stopwatch.StartNew();
                var write = store.SaveAsync(slot, logical, snapshot.Host).GetAwaiter().GetResult();
                double writeMs = timer.Elapsed.TotalMilliseconds;
                timer.Restart();
                var read = store.ValidateLoadAsync(slot, snapshot.Config).GetAwaiter().GetResult();
                double loadMs = timer.Elapsed.TotalMilliseconds;
                bool exact = write.Success && AtomicFileWriter.ReadBounded(paths.Slot(slot)).SequenceEqual(bytes);
                bool same = read.Success && CanonicalStateWriter.Hex(read.Candidate.ComputeLogicalHash()) == snapshot.LogicalHash;
                string backupPath = paths.Slot(slot, true);
                bool backup = index == 0 || File.Exists(backupPath) && AtomicFileWriter.ReadBounded(backupPath).SequenceEqual(bytes);
                passed &= exact && same && backup;
                cycles.Add(new { index, exact, same, backup, writeMs, loadMs, write = write.Reason, load = read.Reason });
            }
            File.WriteAllText(Path.Combine(output, "snapshot.json"), SystemJson.Write(new {
                passed, snapshot.State.Tick, snapshot.LogicalHash, bytes = bytes.Length, cycles
            }));
            return passed;
        }

        public static bool Run(string output,string compatibilityInput=null,bool m4=false)
        {
            var demo=new IndustryDemo(IndustryDifficulty.Normal,20261101,false,m4?PresetCatalog.Get(EventRules.ControlPreset):null);
            var sim=demo.Simulation;
            var config=sim.Config;
            for(int i=0;i<1329;i++)demo.Step();
            var store=new SaveStore(Path.Combine(output,"saves"),config);
            var cycles=new List<object>();
            var faults=new List<object>();
            var invalid=new List<object>();
            bool passed=true;
            for(int i=0;i<20;i++)
            {
                var expected=CanonicalStateWriter.Hex(sim.ComputeLogicalHash());
                var save=store.SaveAsync("audit",sim.Capture()).GetAwaiter().GetResult();
                var load=store.ValidateLoadAsync("audit",null).GetAwaiter().GetResult();
                bool same=save.Success&&load.Success&&CanonicalStateWriter.Hex(load.Candidate.ComputeLogicalHash())==expected;
                if(same)
                {
                    sim.Step();
                    load.Candidate.Step();
                    same=sim.ComputeLogicalHash().SequenceEqual(load.Candidate.ComputeLogicalHash());
                    demo.Simulation=sim=load.Candidate;
                }
                passed&=same;
                cycles.Add(new{index=i,passed=same,sim.CurrentTick,hash=expected,save=save.Reason,load=load.Reason});
                if(!same)break;
            }

            var directory=Path.Combine(output,"saves");
            string target=Path.Combine(directory,"audit.vlsave");
            if(File.Exists(target))
            {
                var old=File.ReadAllBytes(target);
                var oldDto=SaveValidator.Validate(old,config);
                var newState=sim.Capture();
                var newHash=CanonicalStateWriter.Hex(sim.ComputeLogicalHash());
                var candidate=SaveValidator.Envelope(new SnapshotDto {Config=config,State=newState.State,LogicalHash=newHash});
                // Cover every hook, and a second fault with a distinct exception class.
                int[] points={1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,16,17,18,20,6};
                for(int i=0;i<points.Length;i++)
                {
                    string faultTarget=Path.Combine(directory,"fault.vlsave"), backup=faultTarget+".bak";
                    File.WriteAllBytes(faultTarget,old);
                    File.WriteAllBytes(backup,old);
                    int point=points[i];
                    bool reached=false;
                    try
                    {
                        AtomicFileWriter.Write(faultTarget,backup,candidate,bytes=>SaveValidator.Validate(bytes,config),
                            stage=>{
                                if(stage!=point)return;
                                reached=true;
                                if(i==19)throw new UnauthorizedAccessException("injected");
                                throw new IOException("injected");
                            });
                    }
                    catch(Exception e) when(e is IOException || e is UnauthorizedAccessException){}
                    var primary=SaveValidator.Validate(File.ReadAllBytes(faultTarget),config);
                    var retained=SaveValidator.Validate(File.ReadAllBytes(backup),config);
                    bool ok=reached&&retained.LogicalHash==oldDto.LogicalHash&&
                        primary.LogicalHash==(point==12||point==14?newHash:oldDto.LogicalHash);
                    passed&=ok;faults.Add(new{index=i,point,passed=ok});
                }

                for(int i=0;i<20;i++)
                {
                    byte[] malformed;
                    if(i<8)
                    {
                        malformed=(byte[])candidate.Clone();
                        switch(i)
                        {
                            case 0: malformed=malformed.Take(20).ToArray();break;
                            case 1: malformed[0]=0;break;
                            case 2: malformed[8]=2;break;
                            case 3: malformed[8]=255;break;
                            case 4: malformed[12]^=1;break;
                            case 5: malformed[16]^=1;break;
                            case 6: malformed=malformed.Take(malformed.Length-1).ToArray();break;
                            case 7: malformed=malformed.Concat(new byte[]{0}).ToArray();break;
                        }
                    }
                    else
                    {
                        var state=CanonicalStateWriter.Clone(newState.State);
                        switch(i)
                        {
                            case 8: state.Industry.DeliveryTarget++;break;
                            case 9: state.Delivered++;break;
                            case 10: state.Industry.Pressure[0].Value=-1;break;
                            case 11: state.Industry.Pressure[0].Tick=state.Tick+1;break;
                            case 12: state.Industry.Deposits[0].Remaining++;break;
                            case 13: state.Industry.Deposits[1].Revealed=!state.Industry.Deposits[1].Revealed;break;
                            case 14: state.Industry.Sectors[0].Pads[0]=new CellPos(-1,0);break;
                            case 15: state.Industry.Surveys[0].FinishTick++;break;
                            case 16: state.Industry.Deposits[0].Access=new CellPos(255,255);break;
                            case 17: if(m4)state.Events.Crisis.StartTick++;else state.GeneratorVersion=3;break;
                            case 18: state.Cells=state.Cells.Take(16384).ToArray();break;
                            case 19: state.Inventories[0].ResourceCaps=new long[6];break;
                        }
                        malformed=SaveValidator.Envelope(new SnapshotDto {Config=config,State=state,
                            LogicalHash=CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(state))});
                    }
                    string badTarget=Path.Combine(directory,"invalid.vlsave");
                    File.WriteAllBytes(badTarget,malformed);
                    var rejected=store.ValidateLoadAsync("invalid",null).GetAwaiter().GetResult();
                    bool ok=!rejected.Success&&old.SequenceEqual(File.ReadAllBytes(target))&&newHash==CanonicalStateWriter.Hex(sim.ComputeLogicalHash());
                    passed&=ok;invalid.Add(new{index=i,passed=ok,rejected.Reason});
                }
            }
            passed&=cycles.Count==20&&faults.Count==20&&invalid.Count==20;
            var compatibility=new List<object>();
            if(compatibilityInput!=null)
            {
                var migration=new SavePathPolicy(Path.Combine(output,"compatibility"));
                for(int format=3;format<=(m4?7:6);format++)
                {
                    string slot="format-"+format;
                    var original=File.ReadAllBytes(Path.Combine(compatibilityInput,slot+".vlsave"));
                    File.WriteAllBytes(migration.Slot(slot),original);
                    var compatibleStore=new SaveStore(migration.Root,config);
                    var candidateLoad=compatibleStore.ValidateLoadAsync(slot,null).GetAwaiter().GetResult();
                    if(!candidateLoad.Success)throw new InvalidDataException(slot+" "+candidateLoad.Reason);
                    var restored=candidateLoad.Candidate;
                    var writer=new SaveStore(migration.Root,restored.Config);
                    var saved=writer.SaveAsync(slot,restored.Capture(),candidateLoad.Host).GetAwaiter().GetResult();
                    var after=File.ReadAllBytes(migration.Slot(slot));
                    int actual=BitConverter.ToInt32(after,8);
                    var check=writer.ValidateLoadAsync(slot,null).GetAwaiter().GetResult();
                    bool backup=File.ReadAllBytes(migration.Slot(slot,true)).SequenceEqual(original);
                    bool ok=BitConverter.ToInt32(original,8)==format&&actual==Math.Max(4,format)&&saved.Success&&
                        check.Success&&backup&&check.Candidate.ComputeLogicalHash().SequenceEqual(restored.ComputeLogicalHash());
                    passed&=ok;
                    compatibility.Add(new{read=format,write=actual,passed=ok,backup,restored.CurrentTick,preset=restored.Config.PresetId});
                }
            }
            File.WriteAllText(Path.Combine(output,"io.json"),SystemJson.Write(new{passed,cycles,faults,invalid,compatibility,
                snapshotBytes=File.Exists(target)?new FileInfo(target).Length:0}));
            return passed;
        }
    }
}
#endif
