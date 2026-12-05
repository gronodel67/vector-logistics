using System.Linq;
using NUnit.Framework;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Tests
{
    public sealed class FreightTopologyTests
    {
        [Test]
        public void ClosingAnOccupiedBridgeRestoresItsPermitAndLetsTheWholeTrainClear()
        {
            var sim=FreightLoadScenario.Create();
            var state=sim.Capture().State;
            var bridge=state.Freight.Links.Single(x=>x.Bridge);
            FreightCarrier moving=null;
            for(int i=0;i<6000 && moving==null;i+=5)
            {
                for(int n=0;n<5;n++)sim.Step();
                state=sim.Capture().State;
                moving=state.Freight.Carriers.FirstOrDefault(x=>x.TraversedLink==bridge.Id && x.Progress>0 && x.Progress<bridge.Length-1800);
            }
            Assert.That(moving,Is.Not.Null);
            var receipt=TestSessions.Send(sim,new GameCommand{Kind=CommandKind.Freight,EntityId=bridge.Id,
                Freight=new FreightCommand{Kind=FreightCommandKind.CloseLink}});
            Assert.That(receipt.Status,Is.EqualTo(ReceiptStatus.Accepted));
            state=sim.Capture().State;
            Assert.That(state.Freight.Links.Single(x=>x.Id==bridge.Id).Closing,Is.True);
            Assert.That(new FreightGraph(state).At(TransportMode.Rail,bridge.A).Any(x=>x.Id==bridge.Id),Is.False);
            foreach(var route in state.Freight.Routes)route.Enabled=false;
            var snapshot=new SnapshotDto{Config=sim.Config,State=state,LogicalHash=CanonicalStateWriter.Hex(CanonicalStateWriter.Hash(state))};
            var loaded=SaveValidator.Validate(SaveValidator.Envelope(snapshot),sim.Config);
            sim=Simulation.Restore(sim.Config,new LogicalSnapshot{State=loaded.State});
            long quantity=state.Lots.Sum(x=>x.Quantity);
            for(int i=0;i<1200;i++)sim.Step();
            var end=sim.Capture().State;
            Assert.That(end.Freight.Links.Any(x=>x.Id==bridge.Id),Is.False);
            var train=end.Freight.Carriers.Single(x=>x.Id==moving.Id);
            Assert.That(train.TraversedLink,Is.Zero);
            Assert.That(train.Steps,Is.GreaterThan(moving.Steps));
            Assert.That(train.BridgeCrossings,Is.GreaterThan(moving.BridgeCrossings));
            Assert.That(end.Lots.Sum(x=>x.Quantity),Is.EqualTo(quantity));
            InvariantChecker.Validate(sim.Config,end,true);
        }

        [Test]
        public void DumpTruckRejectsSteelAndShortSidingHasAUsefulReason()
        {
            var sim=FreightLoadScenario.Create();
            var state=sim.Capture().State;
            var truck=state.Freight.Carriers.First(x=>x.Class==FreightClass.DumpTruck);
            var route=state.Freight.Routes.Single(x=>x.Id==truck.RouteId);
            var replacement=CanonicalStateWriter.Clone(route);
            foreach(var operation in replacement.Stops.SelectMany(x=>x.Operations))operation.Resource=Resource.Steel;
            var receipt=TestSessions.Send(sim,new GameCommand{Kind=CommandKind.Freight,ExpectedRevision=route.Revision,
                Freight=new FreightCommand{Kind=FreightCommandKind.Route,Route=replacement}});
            Assert.That(receipt.Reason,Is.EqualTo(Reason.FreightIncompatible));
            Assert.That(sim.Capture().State.Freight.Routes.Single(x=>x.Id==route.Id).Revision,Is.EqualTo(route.Revision));
            var graph=new FreightGraph(state);
            var junction=state.Freight.Links.SelectMany(x=>new[]{x.A,x.B}).First(x=>graph.At(TransportMode.Rail,x).Count>2);
            receipt=TestSessions.Send(sim,new GameCommand{Kind=CommandKind.Freight,Origin=junction,
                Freight=new FreightCommand{Kind=FreightCommandKind.Siding}});
            Assert.That(receipt.Reason,Is.EqualTo(Reason.BerthTooShort));
        }
    }
}
