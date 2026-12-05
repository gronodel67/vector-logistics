using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
namespace VectorLogistics.Tests
{
    public sealed class TownReadOnlyIndexTests
    {
        private static readonly Lazy<Simulation> Baseline=new Lazy<Simulation>(()=>TownLoadScenario.Create());
        private const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        [TestCase(false)][TestCase(true)]
        public void ValidationRemainsReadOnlyAndSeesEveryResidentAndPaidWorker(bool thorough)
        {
            var state=Baseline.Value.Capture().State;var config=Baseline.Value.Config;var hash=CanonicalStateWriter.Hash(state);
            InvariantChecker.Validate(config,state,thorough);InvariantChecker.Validate(config,state,thorough);
            Assert.That(CanonicalStateWriter.Hash(state),Is.EqualTo(hash));
            Assert.That(state.Workers.Count,Is.EqualTo(300));Assert.That(TownPopulation.Total(state),Is.EqualTo(1000));
        }
        [TestCase(false,0)][TestCase(true,0)][TestCase(false,1)][TestCase(true,1)]
        [TestCase(false,2)][TestCase(true,2)][TestCase(false,3)][TestCase(true,3)]
        public void SlotAndPaidSeatCorruptionIsRejectedAfterAPreviousValidCheck(bool thorough,int corruption)
        {
            var state=Baseline.Value.Capture().State;var config=Baseline.Value.Config;
            InvariantChecker.Validate(config,state,thorough);
            if(corruption==0)
            {
                var house=state.Town.Houses.First(h=>h.ResidentSlots.Count>=2);house.ResidentSlots[1]=house.ResidentSlots[0];
            }
            else if(corruption==1)
            {
                var house=state.Town.Houses.First(h=>h.ResidentSlots.Count>0&&state.Workers.Any(w=>w.HousingId==h.HouseId));
                house.ResidentSlots[0]=state.Workers.First(w=>w.HousingId==house.HouseId).BedSlot;
            }
            else if(corruption==2)
            {
                var person=state.Town.People.First(p=>p.OrderId!=0);var worker=state.Workers.Single(w=>w.Id==person.WorkerId);
                person.OrderId=state.Town.Recruitment.First(o=>o.Profession!=worker.Profession).Id;
            }
            else
            {
                var person=state.Town.People.First(p=>p.OrderId!=0);var order=state.Town.Recruitment.Single(o=>o.Id==person.OrderId);
                order.Seats.Single(s=>s.WorkerId==person.WorkerId).WorkerId=order.Seats.First(s=>s.WorkerId!=person.WorkerId&&s.WorkerId!=0).WorkerId;
            }
            var error=Assert.Throws<InvalidOperationException>(()=>InvariantChecker.Validate(config,state,thorough));
            Assert.That(error.Message,Does.Contain("SaveInvariantFailed"));
        }
        [TestCase(false)][TestCase(true)]
        public void AllocationLookupObjectsNeverEscapeThePhase(bool fail)
        {
            var sim=Simulation.Restore(Baseline.Value.Config,Baseline.Value.Capture());
            var state=(GameState)typeof(Simulation).GetField("s",Private).GetValue(sim);
            if(fail)state.Town.People.Clear();
            var allocate=typeof(Simulation).GetMethod("AllocateWorkers",Private);
            if(fail)Assert.Throws<TargetInvocationException>(()=>allocate.Invoke(sim,null));else allocate.Invoke(sim,null);
            var old=state.Inventories[0];var replacement=CanonicalStateWriter.Clone(old);state.Inventories[0]=replacement;
            Assert.That(typeof(Simulation).GetMethod("Inventory",Private).Invoke(sim,new object[]{replacement.Id}),Is.SameAs(replacement));
        }
    }
}
