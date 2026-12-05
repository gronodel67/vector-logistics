using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Tests
{
    public sealed class WorkforceLookupTests
    {
        private const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        private static GameState State(Simulation sim)=>(GameState)typeof(Simulation).GetField("s",Private).GetValue(sim);
        private static object Invoke(Simulation sim,string name,params object[] args)=>typeof(Simulation).GetMethod(name,Private).Invoke(sim,args);

        [TestCase(-1)] [TestCase(0)] [TestCase(1)] [TestCase(2)] [TestCase(4)] [TestCase(300)]
        public void WorkplaceRankMatchesStableSelectionAfterLiveTaskChanges(int limit)
        {
            var sim=new Simulation(PresetCatalog.Get("m2-town-v1"),42);var state=State(sim);
            var random=new Random(19417);
            for(int i=0;i<300;i++)
            {
                var worker=new Worker{Id=1000+i,TargetId=1+i%7,Task=new[]{WorkerTask.Build,WorkerTask.Service,WorkerTask.Produce,WorkerTask.Pickup,WorkerTask.Idle}[i%5]};
                if(i%3==0)worker.Motion.Path.Add(new CellPos(1,1));state.Workers.Add(worker);
            }
            // Storage order and path/task membership change between queries.
            for(int round=0;round<8;round++)
            {
                for(int i=state.Workers.Count-1;i>0;i--){int j=random.Next(i+1);var worker=state.Workers[i];state.Workers[i]=state.Workers[j];state.Workers[j]=worker;}
                foreach(var worker in state.Workers.Where(w=>w.Task==WorkerTask.Build||w.Task==WorkerTask.Service||w.Task==WorkerTask.Produce))
                {
                    bool expected=state.Workers.Where(w=>w.TargetId==worker.TargetId&&(w.Task==WorkerTask.Build||w.Task==WorkerTask.Service||w.Task==WorkerTask.Produce))
                        .OrderBy(w=>w.Motion.Path.Count==0?0:1).ThenBy(w=>w.Id).Take(limit).Select(w=>w.Id).Contains(worker.Id);
                    Assert.That((bool)Invoke(sim,"WithinWorkplaceLimit",worker,limit),Is.EqualTo(expected),"round="+round+" id="+worker.Id);
                }
                var changed=state.Workers[round];changed.Task=WorkerTask.Idle;changed.TargetId=0;changed.Motion.Path.Clear();
                var joined=state.Workers[299-round];joined.Task=WorkerTask.Service;joined.TargetId=3;joined.Motion.Path.Clear();
            }
        }

        [Test]
        public void WorkforceScopeDoesNotRetainSameCountReplacementObjects()
        {
            var sim=TownLoadScenario.Create();sim.Step();var state=State(sim);
            Invoke(sim,"PrepareTownWorkforce");
            var original=state.Buildings.First(b=>b.Kind==BuildingKind.Steelworks&&state.Town.People.Any(p=>p.WorkplaceId==b.Id));int index=state.Buildings.IndexOf(original);
            var replacement=CanonicalStateWriter.Clone(original);state.Buildings[index]=replacement;
            var policy=state.Town.Workplaces.First(p=>p.BuildingId==original.Id);int policyIndex=state.Town.Workplaces.IndexOf(policy);
            var replacementPolicy=CanonicalStateWriter.Clone(policy);replacementPolicy.Enabled=false;state.Town.Workplaces[policyIndex]=replacementPolicy;
            Assert.That(Invoke(sim,"Building",original.Id),Is.SameAs(replacement));
            Assert.That(Invoke(sim,"Policy",replacement),Is.SameAs(replacementPolicy));
            Invoke(sim,"PrepareTownWorkforce");
            Assert.That(state.Town.People.Where(p=>p.WorkplaceId==original.Id),Is.Empty);
            Assert.That(Invoke(sim,"Building",original.Id),Is.SameAs(replacement));
        }

        [Test]
        public void WorkforceScopeIsReleasedWhenAnInvalidStateThrows()
        {
            var sim=TownLoadScenario.Create();var state=State(sim);state.Town.People.Clear();
            Assert.Throws<TargetInvocationException>(()=>Invoke(sim,"PrepareTownWorkforce"));
            var original=state.Buildings[0];var replacement=CanonicalStateWriter.Clone(original);state.Buildings[0]=replacement;
            Assert.That(Invoke(sim,"Building",original.Id),Is.SameAs(replacement),"No cached object may escape a failed phase");
            Assert.That((bool)typeof(Simulation).GetField("workforceLookupsActive",Private).GetValue(sim),Is.False);
        }

        [Test]
        public void RestoredWorkforceStartsWithFreshLookupsAndKeepsExactState()
        {
            var sim=TownLoadScenario.Create();Invoke(sim,"PrepareTownWorkforce");
            var restored=Simulation.Restore(sim.Config,sim.Capture());
            for(int i=0;i<35;i++)
            {
                var a=sim.Step();var b=restored.Step();
                Assert.That(a.Events.Select(e=>e.Code+":"+e.Id+":"+e.EntityId),Is.EqualTo(b.Events.Select(e=>e.Code+":"+e.Id+":"+e.EntityId)));
                Assert.That(restored.ComputeLogicalHash(),Is.EqualTo(sim.ComputeLogicalHash()));
            }
        }
    }
}
