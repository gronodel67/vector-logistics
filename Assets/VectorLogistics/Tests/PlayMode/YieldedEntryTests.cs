using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class YieldedEntryTests
    {
        [TestCase(true,true,true,false,true,TestName="SettledShortYieldAllowsItsBeneficiaryThroughPhysicallyFreeEntry")]
        [TestCase(false,true,true,false,false,TestName="EntryStillExcludesAnUnrelatedVehicle")]
        [TestCase(true,false,true,false,false,TestName="EntryRemainsProtectedUntilItsOwnerHasReachedTheYieldSpot")]
        [TestCase(true,true,false,false,false,TestName="NormalYieldDoesNotLendTheStationEntry")]
        [TestCase(true,true,true,true,false,TestName="LentEntryStillChecksTheWholeBodyAgainstPhysicalObstacles")]
        public void StationEntryRetreat(bool beneficiary,bool settled,bool shortYield,bool wall,bool expected)
        {
            var world=new GameObject("Restored station entry 331");
            var traffic=new PresentationTraffic(world.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var roots=new[]{new GameObject("Road322",typeof(VisualGeometry)),new GameObject("Road331",typeof(VisualGeometry))};
            var positions=new[]{new Vector3(13.9007f,0,65.9078f),new Vector3(12.7607f,0,72.5508f)};
            var yaws=new[]{126.625534f,183f};
            var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            try
            {
                traffic.Begin();
                for(int i=0;i<2;i++)
                {
                    roots[i].transform.SetParent(world.transform,false);
                    roots[i].GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
                    traffic.Bind(i==0?322:331,roots[i],positions[i],Quaternion.Euler(0,yaws[i],0),false,false,true,8,pinnedRoute:true);
                }
                traffic.End(true);
                var mover=traffic.Agents.Single(a=>a.Id==322);
                var owner=traffic.Agents.Single(a=>a.Id==331);
                var end=mover.Position-mover.CurrentBox.Forward;
                if(wall)
                {
                    var at=end-mover.CurrentBox.Forward*1.7f;
                    traffic.Solid(new Bounds(new Vector3(at.x,1,at.y),new Vector3(.2f,2,.2f)),900);
                }
                Assert.That(traffic.ReserveRoadEntry(331,new Vector3(16,0,76),existing:true,roadAxis:Vector3.forward),Is.True);
                void Set(string field,object value)=>typeof(PresentationTraffic.Agent).GetField(field,flags).SetValue(owner,value);
                Set("RoadYield",true);Set("ShortRoadYield",shortYield);Set("YieldBlocker",beneficiary?322L:999L);
                Set("YieldSpot",owner.Position+(settled?Vector2.zero:Vector2.up));
                Assert.That(mover.CurrentBox.Overlaps(owner.CurrentBox),Is.False,"Recorded bodies begin apart");
                var sweep=typeof(PresentationTraffic).GetMethod("Sweep",flags);
                Assert.That((bool)sweep.Invoke(traffic,new object[]{mover,mover.Position,mover.Yaw,end,mover.Yaw,true}),Is.EqualTo(expected),"One metre retreat from the .71 dense queue");
                Assert.That(roots[0].transform.position,Is.EqualTo(positions[0]),"A permission query must not move either body");
                Assert.That(roots[1].transform.position,Is.EqualTo(positions[1]));
            }
            finally{Object.DestroyImmediate(world);}
        }
    }
}
