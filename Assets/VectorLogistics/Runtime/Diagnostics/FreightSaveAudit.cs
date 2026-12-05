#if UNITY_EDITOR || VL_INTERNAL_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Runtime
{
    public sealed class FreightSaveAudit : MonoBehaviour
    {
        public void Initialize(GameHost host,string output)=>StartCoroutine(Run(host,output));
        private IEnumerator Run(GameHost host,string output)
        {
            var simulation=FreightLoadScenario.Create();
            for(int i=0;i<123;i++)simulation.Step();
            host.InstallSimulation(simulation);
            host.SetSpeed(0);
            var store=new SaveStore(Path.Combine(output,"Saves"),simulation.Config);
            var cycles=new List<object>();
            string failure=null;
            for(int cycle=0;cycle<20;cycle++)
            {
                string expected=CanonicalStateWriter.Hex(simulation.ComputeLogicalHash());
                var write=store.SaveAsync("cycle",simulation.Capture(),new HostMetadata{Calendar=host.Calendar.Capture(simulation.CurrentTick)});
                while(!write.IsCompleted)yield return null;
                if(write.IsFaulted || !write.Result.Success){failure="Save failed";break;}
                var read=store.ValidateLoadAsync("cycle",simulation.Config);
                while(!read.IsCompleted)yield return null;
                if(read.IsFaulted || !read.Result.Success){failure="Load failed";break;}
                simulation=read.Result.Candidate;
                string actual=CanonicalStateWriter.Hex(simulation.ComputeLogicalHash());
                if(actual!=expected){failure="Logical hash changed";break;}
                cycles.Add(new{cycle,hash=actual,tick=simulation.CurrentTick});
                host.InstallSimulation(simulation,read.Result.Host.Calendar);
                host.SetSpeed(0);
                yield return null;
                simulation.Step();
            }
            host.Memory.Export(Path.Combine(output,"memory.csv"));
            File.WriteAllText(Path.Combine(output,"io.json"),SystemJson.Write(new{passed=failure==null && cycles.Count==20,
                failure,cycles,os=SystemInfo.operatingSystem,host.Memory.PeakResident,host.Memory.PeakPrivateWorkingSet,
                host.Memory.PeakPrivateCommit,memoryError=host.Memory.Error,
                scope="Twenty complete save/load cycles of an active 70-agent M1 snapshot; memory on this host only"}));
            Application.Quit(failure==null?0:1);
        }
    }
}
#endif
