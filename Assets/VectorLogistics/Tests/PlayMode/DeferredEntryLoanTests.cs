using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class DeferredEntryLoanTests
    {
        [TestCase(true,true,true,true,false)]
        [TestCase(false,true,true,true,false)]
        [TestCase(true,false,true,true,false)]
        [TestCase(true,true,false,true,false)]
        [TestCase(true,true,true,false,false)]
        [TestCase(true,true,true,true,true)]
        public void AStoppedEntryCanLendFreeSpaceOnlyToItsBlockingYieldsBeneficiary(bool shortYield,bool ownerWaiting,bool rightBeneficiary,bool blocksOwner,bool solidInWay)
        {
            var world=new GameObject("Recorded entry dependency");
            var traffic=new PresentationTraffic(world.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var ids=new long[]{322,325,331};
            var positions=new[]{new Vector3(13.9007f,0,65.9078f),new Vector3(blocksOwner?14.92f:28,0,73.1507f),new Vector3(12.0607f,0,75.9f)};
            var yaws=new[]{126.6256f,180f,90f};var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            void Set(PresentationTraffic.Agent a,string name,object value)=>typeof(PresentationTraffic.Agent).GetField(name,flags).SetValue(a,value);
            try
            {
                traffic.Begin();
                for(int i=0;i<3;i++)
                {
                    var root=new GameObject("Recorded truck "+ids[i],typeof(VisualGeometry));root.transform.SetParent(world.transform,false);
                    root.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
                    traffic.Bind(ids[i],root,positions[i],Quaternion.Euler(0,yaws[i],0),false,false,i==1,8,pinnedRoute:true);
                }
                traffic.End(true);var mover=traffic.Agents.Single(a=>a.Id==322);var yielding=traffic.Agents.Single(a=>a.Id==325);var owner=traffic.Agents.Single(a=>a.Id==331);
                foreach(var a in traffic.Agents)Assert.That(Vector3.Distance(a.Root.position,positions[System.Array.IndexOf(ids,a.Id)]),Is.LessThan(.001f));
                traffic.UpdatePinnedGoal(331,new Vector3(14.92f,0,75.9f),Quaternion.Euler(0,180,0),0,false);owner.Waiting=ownerWaiting?2:0;
                traffic.UpdatePinnedGoal(325,new Vector3(positions[1].x,0,68.23f),Quaternion.Euler(0,180,0),8,true);
                Set(yielding,"RoadYield",true);Set(yielding,"ShortRoadYield",shortYield);Set(yielding,"YieldBlocker",rightBeneficiary?322L:999L);
                Set(yielding,"YieldOrigin",yielding.Position);Set(yielding,"YieldSpot",yielding.Position);Set(yielding,"YieldSpotYaw",180f);
                Set(yielding,"YieldReturn",yielding.Raw);Set(yielding,"YieldReturnYaw",180f);Set(yielding,"YieldBlockerOrigin",mover.Position);yielding.Goal=yielding.Position;
                Assert.That(traffic.ReserveRoadEntry(331,new Vector3(16,0,76),true,roadAxis:Vector3.forward),Is.True);
                var goal=mover.Position-mover.CurrentBox.Forward*.5f;
                traffic.UpdatePinnedGoal(322,new Vector3(goal.x,0,goal.y),Quaternion.Euler(0,yaws[0],0),8,false);
                if(solidInWay)traffic.Solid(new Bounds(new Vector3(goal.x,1.15f,goal.y),new Vector3(.2f,2.3f,.2f)),900);
                var sweep=typeof(PresentationTraffic).GetMethod("Sweep",flags);
                bool clear=(bool)sweep.Invoke(traffic,new object[]{mover,mover.Position,mover.Yaw,goal,mover.Yaw,true});
                bool expected=shortYield&&ownerWaiting&&rightBeneficiary&&blocksOwner&&!solidInWay;
                Assert.That(clear,Is.EqualTo(expected),"Only the actual beneficiary can borrow this physically free part of a dependent entry; body obstacles remain mandatory");
                if(!expected)return;
                for(int step=0;step<180;step++)
                {
                    var before=mover.Position;traffic.Tick(1f/60,false,1);Assert.That(Vector2.Distance(before,mover.Position),Is.LessThan(.4f));
                    foreach(var other in traffic.Agents.Where(a=>a!=mover))Assert.That(mover.CurrentBox.Overlaps(other.CurrentBox,.08f),Is.False);
                }
                Assert.That(Vector2.Distance(mover.Position,goal),Is.LessThan(.02f));Assert.That(Mathf.Abs(Mathf.DeltaAngle(mover.Yaw,yaws[0])),Is.LessThan(.1f));
            }
            finally{Object.DestroyImmediate(world);}
        }
    }
}
