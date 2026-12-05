using System;
using System.Linq;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
namespace VectorLogistics.Tests
{
    public static class TestSessions
    {
        public static Simulation Arrived()
        {var sim=new Simulation(PresetCatalog.Get("m0-test-v2"),20261101);while(sim.CurrentTick<130)sim.Step();return sim;}
        public static CommandReceipt Send(Simulation sim,GameCommand command)
        {var s=sim.Capture().State;command.Sequence=s.Receipts.Count==0?1:s.Receipts.Max(x=>x.Sequence)+1;command.TargetTick=s.Tick+1;sim.Enqueue(command);return sim.Step().Commands.Last();}
        private static ScenarioDriver win;
        public static ScenarioDriver Win
        {get{if(win==null){win=new ScenarioDriver(PresetCatalog.Get("m0-test-v2"),20261101,"win");while(win.Simulation.Result==Outcome.Running)win.Step();}return win;}}
    }
}
