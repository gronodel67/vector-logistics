using System;
using System.Linq;
using VectorLogistics.Core;
namespace VectorLogistics.Infrastructure
{
    // Trusted built-in acceptance driver. Every economic action uses the public
    // command protocol; the resulting exact-tick command list is replayable data.
    public sealed class ScenarioDriver
    {
        public Simulation Simulation;
        public readonly ReplayDto Recording;
        private ulong sequence;
        private bool routed,hired;
        private int workBatch;
        public long NominalStartTick,StartDelayTicks;
        public bool ScheduleRoadWork=true;
        private readonly bool nominal;
        public ScenarioDriver(GameConfig config,uint seed,string scenario)
        {
            Simulation=new Simulation(config,seed);nominal=scenario=="endurance"||scenario=="parity"||scenario=="nominal";
            Recording=new ReplayDto{Scenario=scenario,PresetId=config.PresetId,ConfigHash=CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(config)),Seed=seed};
        }
        public void Send(GameCommand command)
        {
            command.Sequence=++sequence;command.TargetTick=Simulation.CurrentTick+1;
            var receipt=Simulation.Enqueue(command);if(receipt.Status==ReceiptStatus.Rejected)throw new InvalidOperationException("Scenario enqueue: "+receipt.Reason);
            Recording.Commands.Add(CanonicalStateWriter.Clone(command));
        }
        public TickResult Step()
        {
            long tick=Simulation.CurrentTick;
            if(tick==130+StartDelayTicks)
            {
                if(Recording.Scenario=="insolvency")foreach(var command in ScenarioCommands.Insolvency())Send(command);
                else if(Recording.Scenario!="deadline")foreach(var command in ScenarioCommands.Setup(nominal))Send(command);
            }
            if(tick>130+StartDelayTicks && tick%10==0 && Recording.Scenario!="deadline" && Recording.Scenario!="insolvency")
            {
                var state=Simulation.Capture().State;
                if(nominal && !hired && state.Buildings.Any(x=>x.Kind==BuildingKind.Bunkhouse && x.Stage==Stage.Ready))
                {Send(new GameCommand{Kind=CommandKind.Recruit,Quantity=12});hired=true;}
                if(!routed && state.Buildings.All(x=>x.Stage>=Stage.Ready) && state.Roads.Count>=24)
                {
                    var route=ScenarioCommands.CanonicalRoute(state);
                    if(nominal)
                    {
                        // A five-truck visit carries one recipe batch. This avoids
                        // saturating all bays with coal before any ore can unload.
                        route.Stops[0].Operations[0].Quantity=1;
                        route.Stops[2].Operations[0].Quantity=2;
                        route.Stops[3].Operations[1].Quantity=1;
                        route.Stops[5].Operations[0].Quantity=1;
                    }
                    Send(new GameCommand{Kind=CommandKind.ReplaceRoute,Route=route});
                    foreach(var truck in state.Vehicles.Where(x=>x.Kind==VehicleKind.Truck).OrderBy(x=>x.Id))Send(new GameCommand{Kind=CommandKind.AssignTruck,EntityId=truck.Id});
                    Send(new GameCommand{Kind=CommandKind.SetRouteEnabled,Enabled=true});routed=true;
                }
                if(nominal && routed && NominalStartTick==0 && state.Workers.Count(x=>x.Employed)==20 && state.Vehicles.Count(x=>x.Kind==VehicleKind.Truck)==5)NominalStartTick=tick;
                if(ScheduleRoadWork && NominalStartTick>0 && workBatch<7 && tick>=NominalStartTick+workBatch*600)
                {
                    foreach(var edge in ScenarioCommands.RoadWorkBatches().Skip(workBatch*10).Take(10))Send(new GameCommand{Kind=CommandKind.PlaceRoadPolyline,Cells=edge.ToList()});workBatch++;
                }
            }
            var result=Simulation.Step();
            foreach(var receipt in result.Commands)if(receipt.Status==ReceiptStatus.Rejected)throw new InvalidOperationException("Scenario command "+receipt.Sequence+": "+receipt.Reason);
            if(result.DailyHash!=null)Recording.Hashes.Add(new HashSample{Tick=result.Tick,Hash=CanonicalStateWriter.Hex(result.DailyHash)});
            Recording.FinalTick=Simulation.CurrentTick;return result;
        }
        public void RestoreCheckpoint(GameConfig config,LogicalSnapshot snapshot)
        {
            Simulation=Simulation.Restore(config,snapshot);sequence=snapshot.State.Receipts.Max(x=>x.Sequence);routed=true;hired=true;workBatch=0;NominalStartTick=Simulation.CurrentTick;
        }
    }
}
