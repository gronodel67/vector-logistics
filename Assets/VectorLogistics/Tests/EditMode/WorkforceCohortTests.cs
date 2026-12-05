using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using VectorLogistics.Core;
namespace VectorLogistics.Tests
{
    public sealed class WorkforceCohortTests
    {
        private const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        [TestCase(-1)][TestCase(0)][TestCase(1)][TestCase(2)][TestCase(4)][TestCase(300)]
        public void LiveTaskAndPathChangesKeepTheOriginalAssignmentOrder(int limit)
        {
            var sim=new Simulation(PresetCatalog.Get("m2-town-v1"),42);
            var state=(GameState)typeof(Simulation).GetField("s",Private).GetValue(sim);
            var random=new Random(33893);
            var tasks=new[]{WorkerTask.Build,WorkerTask.Service,WorkerTask.Produce,WorkerTask.Idle,WorkerTask.Pickup};
            for(int i=0;i<300;i++)state.Workers.Add(new Worker{Id=1000+i,TargetId=1+i%7,Task=tasks[i%tasks.Length]});
            var rank=typeof(Simulation).GetMethod("WithinWorkplaceLimit",Private);
            Action verify=()=>
            {
                for(int round=0;round<7;round++)
                {
                    for(int i=state.Workers.Count-1;i>0;i--){int j=random.Next(i+1);var item=state.Workers[i];state.Workers[i]=state.Workers[j];state.Workers[j]=item;}
                    // The workforce phase updates one current worker at a time.
                    // Previously visited peers remain mutable live candidates.
                    foreach(var worker in state.Workers)
                    {
                        worker.TargetId=1+random.Next(13);worker.Task=tasks[random.Next(tasks.Length)];worker.Motion.Path.Clear();
                        if(random.Next(2)==0)worker.Motion.Path.Add(new CellPos(1,1));
                        if(worker.Task!=WorkerTask.Build&&worker.Task!=WorkerTask.Service&&worker.Task!=WorkerTask.Produce)continue;
                        bool expected=state.Workers.Where(w=>w.TargetId==worker.TargetId&&(w.Task==WorkerTask.Build||w.Task==WorkerTask.Service||w.Task==WorkerTask.Produce))
                            .OrderBy(w=>w.Motion.Path.Count==0?0:1).ThenBy(w=>w.Id).Take(limit).Select(w=>w.Id).Contains(worker.Id);
                        Assert.That((bool)rank.Invoke(sim,new object[]{worker,limit}),Is.EqualTo(expected),"round="+round+" worker="+worker.Id);
                    }
                }
            };
            var scope=typeof(Simulation).GetMethod("WithWorkforceLookups",Private);
            if(scope==null)verify();else scope.Invoke(sim,new object[]{verify});
        }
    }
}
