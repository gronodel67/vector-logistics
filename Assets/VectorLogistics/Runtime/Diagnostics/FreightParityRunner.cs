#if UNITY_EDITOR || VL_INTERNAL_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Runtime
{
    public sealed class FreightParityRunner : MonoBehaviour
    {
        public void Initialize(GameHost host,string output)=>StartCoroutine(Run(host,output));
        private IEnumerator Run(GameHost host,string output)
        {
            var runs=new List<object>();
            string failure=null;
            bool clockVariant=Environment.GetCommandLineArgs().Contains("--m1-clock-variant");
            foreach(uint seed in ScenarioCommands.Seeds)
            {
                var simulation=FreightLoadScenario.Create(seed);
                host.InstallSimulation(simulation);
                host.World.ManualPresentation=true;
                host.SetSpeed(1);
                long start=simulation.CurrentTick;
                var hashes=new List<object>();
                bool restored=false;
                var clock=new FixedTickClock();
                int virtualFrame=0;
                while(simulation.CurrentTick<start+FreightLoadScenario.Ticks && failure==null)
                {
                    for(int step=0;step<100 && simulation.CurrentTick<start+FreightLoadScenario.Ticks;step++)
                    {
                        void Advance()
                        {
                        if(failure!=null || simulation.CurrentTick>=start+FreightLoadScenario.Ticks)return;
                        try
                        {
                            var result=simulation.Step();
                            if(!result.Advanced)throw new InvalidOperationException("Early terminal state");
                            if(result.Tick==start+7777)
                            {
                                var dto=new SnapshotDto{Config=simulation.Config,State=simulation.Capture().State,
                                    LogicalHash=CanonicalStateWriter.Hex(simulation.ComputeLogicalHash())};
                                var loaded=SaveValidator.Validate(SaveValidator.Envelope(dto),simulation.Config);
                                simulation=Simulation.Restore(loaded.Config,new LogicalSnapshot{State=loaded.State});
                                host.InstallHarnessReference(simulation);
                                restored=true;
                            }
                            if(result.Tick%600==0)
                            {
                                InvariantChecker.Validate(simulation.Config,simulation.Capture().State,true);
                                hashes.Add(new{tick=result.Tick,hash=CanonicalStateWriter.Hex(simulation.ComputeLogicalHash())});
                                File.WriteAllText(Path.Combine(output,"progress.json"),SystemJson.Write(new{seed,tick=result.Tick,completed=runs.Count,clockVariant}));
                            }
                        }
                        catch(Exception exception){failure=exception.ToString();}
                        }
                        if(clockVariant)
                        {
                            int phase=(int)((simulation.CurrentTick-start)/1000);
                            clock.SetSpeed(virtualFrame>=100 && virtualFrame<110?0:new[]{1,2,4}[phase%3]);
                            clock.Advance(1.0/new[]{15,30,60,144}[phase%4],Advance);
                            virtualFrame++;
                        }
                        else Advance();
                        if(failure!=null)break;
                    }
                    yield return null;
                }
                var state=simulation.Capture().State;
                if(failure==null && state.Freight.Carriers.Any(x=>x.Steps==0 || x.Deliveries==0))failure="No progress for an assigned carrier";
                runs.Add(new{seed,startTick=start,endTick=state.Tick,restored,hashes,finalHash=CanonicalStateWriter.Hex(simulation.ComputeLogicalHash()),
                    agents=state.Freight.Carriers.Select(x=>new{x.Id,x.Class,x.Steps,x.Deliveries}).ToArray()});
                File.WriteAllText(Path.Combine(output,"parity.json"),SystemJson.Write(new{passed=failure==null && runs.Count==ScenarioCommands.Seeds.Length,
                    completed=runs.Count,failure,scenario=FreightLoadScenario.Version,clockVariant,virtualFrameProtocol=clockVariant?"15/30/60/144 FPS; x1/x2/x4; pause; restore 7777":"direct tick; restore 7777",
                    os=SystemInfo.operatingSystem,graphics=SystemInfo.graphicsDeviceType.ToString(),runs}));
                if(failure!=null)break;
            }
            Application.Quit(failure==null?0:1);
        }
    }
}
#endif
