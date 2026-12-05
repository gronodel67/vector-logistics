using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using VectorLogistics.Core;

namespace VectorLogistics.Infrastructure
{
    public static class TownSaveDiagnostics
    {
        public static object Run(Simulation simulation,string directory)
        {
            Directory.CreateDirectory(directory);var cfg=simulation.Config;var store=new SaveStore(directory,cfg);var cycles=new List<object>();var faults=new List<object>();var invalid=new List<object>();
            for(int i=0;i<20;i++)
            {
                string expected=CanonicalStateWriter.Hex(simulation.ComputeLogicalHash());var timer=Stopwatch.StartNew();var write=store.SaveAsync("cycle",simulation.Capture()).GetAwaiter().GetResult();double save=timer.Elapsed.TotalMilliseconds;timer.Restart();var read=store.ValidateLoadAsync("cycle",cfg).GetAwaiter().GetResult();
                if(!write.Success||!read.Success||CanonicalStateWriter.Hex(read.Candidate.ComputeLogicalHash())!=expected)throw new InvalidOperationException("M2 save/load cycle "+i);
                cycles.Add(new{cycle=i,hash=expected,saveMilliseconds=save,loadMilliseconds=timer.Elapsed.TotalMilliseconds});simulation=read.Candidate;simulation.Step();
            }
            for(int i=1;i<=20;i++)
            {
                var snapshot=simulation.Capture();if(!store.SaveAsync("fault",snapshot).Result.Success||!store.SaveAsync("fault",snapshot).Result.Success)throw new IOException("M2 fault preparation");
                byte[] before=File.ReadAllBytes(Path.Combine(directory,"fault.vlsave"));simulation.Step();string newHash=CanonicalStateWriter.Hex(simulation.ComputeLogicalHash());
                int checkpoint=i==19?11:i;var failed=store.SaveAsync("fault",simulation.Capture(),new HostMetadata(),point=>{if(point==checkpoint){if(i==19)throw new UnauthorizedAccessException("Injected permission failure");throw new IOException("Injected write failure "+i);}}).Result;
                var actual=store.ValidateLoadAsync("fault",cfg).Result;var backup=store.ValidateLoadAsync("fault",cfg,true).Result;
                string oldHash=CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(snapshot.State));string current=actual.Success?CanonicalStateWriter.Hex(actual.Candidate.ComputeLogicalHash()):"";
                if(failed.Success||!actual.Success||!backup.Success||(current!=oldHash&&current!=newHash))throw new InvalidOperationException("M2 atomic fault "+i);
                bool bytesPreserved=File.ReadAllBytes(Path.Combine(directory,"fault.vlsave")).SequenceEqual(before);
                if(checkpoint!=12&&checkpoint!=14&&!bytesPreserved)throw new InvalidOperationException("M2 old save bytes changed");
                faults.Add(new{caseId=i,checkpoint,reason=failed.Reason.ToString(),bytesPreserved,hash=current,backupHash=CanonicalStateWriter.Hex(backup.Candidate.ComputeLogicalHash())});
            }
            for(int i=0;i<20;i++)
            {
                var state=simulation.Capture().State;var p=state.Town.People[0];var w=state.Workers.Single(x=>x.Id==p.WorkerId);
                switch(i)
                {
                    case 0:state.Town.People.Add(CanonicalStateWriter.Clone(p));break;
                    case 1:p.WorkerId=state.NextId+1;break;
                    case 2:w.Profession=(Profession)99;break;
                    case 3:w.Mood=101;break;
                    case 4:w.Wage=0;break;
                    case 5:p.WageNumerator=-1;break;
                    case 6:p.LowDays=4;break;
                    case 7:p.SettlementDays=4;break;
                    case 8:p.SettlementHouse=state.NextId+1;break;
                    case 9:state.Town.LastServiceDay++;break;
                    case 10:state.Town.LastMoodDay++;break;
                    case 11:state.Town.NextCandidateTick=new long[2];break;
                    case 12:state.Town.WageOffers[0]=-1;break;
                    case 13:state.Town.ServiceConsumed[0]++;break;
                    case 14:state.Inventories[0].ResourceCaps=new long[4];break;
                    case 15:state.Resources=state.Resources.Take(4).ToArray();break;
                    case 16:state.Town.Houses[0].ResidentSlots.Add(-1);break;
                    case 17:state.Town.Passengers.Add(new PassengerGroup{Id=state.NextId++,WorkerIds={state.NextId+1}});break;
                    case 18:state.Town.Attraction=-1;break;
                    case 19:state.Freight=null;break;
                }
                var dto=new SnapshotDto{Config=cfg,State=state,LogicalHash=CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(state))};bool rejected=false;
                try{SaveValidator.Validate(SaveValidator.Envelope(dto),cfg);}catch(Exception e) when(e is InvalidDataException||e is InvalidOperationException){rejected=true;}
                if(!rejected)throw new InvalidOperationException("M2 corrupt save accepted: "+i);invalid.Add(new{caseId=i,rejected});
            }
            return new{passed=true,cycles,faults,invalid};
        }
    }
}
