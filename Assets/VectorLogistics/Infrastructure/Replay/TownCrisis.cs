using System;
using System.Linq;
using VectorLogistics.Core;

namespace VectorLogistics.Infrastructure
{
    /// <summary>Восстановление услуг и отдельный длительный провал, только штатными командами.</summary>
    public sealed class TownCrisis
    {
        private readonly TownDemo setup;
        public Simulation Simulation {get=>setup.Simulation;set=>setup.Simulation=value;}
        public ReplayDto Recording=>setup.Recording;
        public const long Horizon=27000;
        public TownCrisis(uint seed=20261101){setup=new TownDemo(seed,"m2-endurance-v1");Recording.Scenario="m2-crisis-v1";}
        private void Queue(GameCommand command)
        {
            command.Sequence=Recording.Commands.Max(c=>c.Sequence)+1;command.TargetTick=Simulation.CurrentTick+1;
            if(Simulation.Enqueue(command).Status!=ReceiptStatus.Queued)throw new InvalidOperationException("M2 crisis enqueue");
            Recording.Commands.Add(CanonicalStateWriter.Clone(command));
        }
        public TickResult Step()
        {
            if(Simulation.CurrentTick<14400)return setup.Step();
            long tick=Simulation.CurrentTick;
            if(tick==14400||tick==16200||tick==18600)
            {
                var state=Simulation.Capture().State;bool enabled=tick==16200;
                foreach(var service in state.Buildings.Where(b=>TownRules.ServiceIndex(b.Kind)>=0).OrderBy(b=>b.Id))
                    Queue(new GameCommand{Kind=CommandKind.Town,EntityId=service.Id,Enabled=enabled,Town=new TownCommand{Kind=TownCommandKind.SetServiceEnabled}});
                if(tick==18600)foreach(Profession profession in Enum.GetValues(typeof(Profession)))
                    Queue(new GameCommand{Kind=CommandKind.Town,Town=new TownCommand{Kind=TownCommandKind.SetEmploymentWage,Profession=profession,Wage=1}});
            }
            var result=Simulation.Step();
            if(result.Commands.Any(r=>r.Status!=ReceiptStatus.Accepted))throw new InvalidOperationException("M2 crisis command rejected");
            if(result.DailyHash!=null)Recording.Hashes.Add(new HashSample{Tick=result.Tick,Hash=CanonicalStateWriter.Hex(result.DailyHash)});
            Recording.FinalTick=result.Tick;return result;
        }
    }
}
