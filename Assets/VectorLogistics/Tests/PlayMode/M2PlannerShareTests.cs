using System.Collections;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;

namespace VectorLogistics.Tests
{
    public sealed class M2PlannerShareTests
    {
        private static IEnumerator ExpensivePeer(System.Action count)
        {
            while(true){var watch=Stopwatch.StartNew();while(watch.Elapsed.TotalMilliseconds<2){}count();yield return null;}
        }
        private static IEnumerator MachineWork(System.Action count){while(true){count();yield return null;}}
        [Test]
        public void ADensePlannerGivesTheConstructionMachineProgressWithoutStarvingPeers()
        {
            var frame=new GameObject("Dense planner share");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var roots=Enumerable.Range(0,17).Select(i=>new GameObject("Search "+i,typeof(VisualGeometry))).ToArray();int machine=0;var peers=new int[16];
            try
            {
                traffic.Begin();
                for(int i=0;i<roots.Length;i++)
                {roots[i].transform.SetParent(frame.transform,false);roots[i].GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1,0),new Vector3(.5f,2,.5f));traffic.Bind(i+1,roots[i],new Vector3(20+i*4,0,20),Quaternion.identity,i>0,i==0,false,1);}
                traffic.End(true);
                foreach(var a in traffic.Agents)
                {
                    a.Raw=a.Goal=a.Position+Vector2.up*20;a.Planned=a.Raw;
                    if(a.Machine)a.Search=MachineWork(()=>machine++);
                    else{int index=(int)a.Id-2;a.Search=ExpensivePeer(()=>peers[index]++);}
                }
                for(int frameIndex=0;frameIndex<20;frameIndex++)traffic.Tick(1f/60,false,1);
                Assert.That(machine,Is.GreaterThanOrEqualTo(20),"A long machine route must advance while expensive crowd searches occupy the shared planner");
                Assert.That(peers.All(n=>n>0),Is.True,"The machine share must retain service for every peer");
            }
            finally{Object.DestroyImmediate(frame);}
        }
    }
}
