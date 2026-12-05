using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class RoadYieldTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void SnapshotRouteChangeCancelsEveryManualParkingYieldFlag(bool directGoalUpdate)
        {
            var frame=new GameObject("Cancelled parking yield");
            var truck=new GameObject("Truck",typeof(VisualGeometry));truck.transform.SetParent(frame.transform,false);
            truck.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true,AllowTerminalRoadYield=true};
            var heading=Quaternion.Euler(0,90,0);
            try
            {
                traffic.Begin();traffic.Bind(1,truck,new Vector3(20,0,20),heading,false,false,true,8,pinnedRoute:true);traffic.End(true);
                traffic.UpdatePinnedGoal(1,new Vector3(20,0,20),heading,8,true,finalRoadStop:true);
                Assert.That(traffic.TryTerminalParkingYield(1,new Vector3(20,0,24)),Is.True);
                var actor=traffic.Agents.Single();var position=actor.Position;
                bool Flag(string name)=>(bool)typeof(PresentationTraffic.Agent).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(actor);
                Assert.That(Flag("ManualYieldReturn"),Is.True);
                if(directGoalUpdate)traffic.UpdatePinnedGoal(1,new Vector3(28,0,20),heading,8,false);
                else{traffic.Begin();traffic.Bind(1,truck,new Vector3(28,0,20),heading,false,false,false,8,pinnedRoute:true);traffic.End(false);}
                Assert.That(Flag("RoadYield"),Is.False);
                Assert.That(Flag("ManualYieldReturn"),Is.False,"A cancelled parking manoeuvre must not suppress future cooperative backoff");
                Assert.That(Flag("ShortRoadYield"),Is.False);
                Assert.That(actor.Search,Is.Null);Assert.That(actor.Path,Is.Empty);
                Assert.That(actor.Raw,Is.EqualTo(new Vector2(28,20)));Assert.That(actor.Goal,Is.EqualTo(actor.Raw));
                Assert.That(actor.Position,Is.EqualTo(position),"Cancelling a manoeuvre must not move its body");
            }
            finally{Object.DestroyImmediate(frame);}
        }
    }
}
