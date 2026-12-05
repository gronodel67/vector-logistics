using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Core;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class YieldReturnTests
    {
        [TestCase(false,false)]
        [TestCase(true,false)]
        [TestCase(false,true)]
        public void SafeReturnWaitsForMovingTrafficRatherThanStoppedFutureGoals(bool onRoad,bool movingNeighbour)
        {
            var frame=new GameObject("Safe return from yield");
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var roots=new[]{new GameObject("Returning truck",typeof(VisualGeometry)),new GameObject("Nearby unfinished queue",typeof(VisualGeometry))};
            var spot=onRoad?new Vector3(24,0,20):new Vector3(20,0,30);float yaw=onRoad?90:0;
            var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            void Set(PresentationTraffic.Agent a,string name,object value)=>typeof(PresentationTraffic.Agent).GetField(name,flags).SetValue(a,value);
            try
            {
                traffic.Begin();traffic.Road(new Vector3(0,0,20),new Vector3(128,0,20));
                for(int i=0;i<2;i++)
                {
                    roots[i].transform.SetParent(frame.transform,false);
                    roots[i].GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
                    traffic.Bind(i+1,roots[i],i==0?spot:new Vector3(30,0,20),Quaternion.Euler(0,i==0?yaw:90,0),false,false,i==0,i==0?8:0,pinnedRoute:true);
                }
                traffic.End(true);
                traffic.UpdatePinnedGoal(1,new Vector3(20,0,20),Quaternion.Euler(0,yaw,0),8,false);
                traffic.UpdatePinnedGoal(2,new Vector3(100,0,20),Quaternion.Euler(0,90,0),0,false);
                var actor=traffic.Agents.Single(a=>a.Id==1);var neighbour=traffic.Agents.Single(a=>a.Id==2);
                Set(actor,"RoadYield",true);Set(actor,"YieldSpot",new Vector2(spot.x,spot.z));Set(actor,"YieldSpotYaw",yaw);
                Set(actor,"YieldOrigin",new Vector2(20,20));Set(actor,"YieldReturn",new Vector2(20,20));Set(actor,"YieldReturnYaw",yaw);
                actor.Goal=new Vector2(spot.x,spot.z);neighbour.Moving=movingNeighbour;
                traffic.Tick(1f/60,false,1);
                bool yielding=(bool)typeof(PresentationTraffic.Agent).GetField("RoadYield",flags).GetValue(actor);
                Assert.That(yielding,Is.EqualTo(movingNeighbour),"A stationary unfinished goal must not hold a disjoint return indefinitely");
                if(movingNeighbour)Assert.That(Vector3.Distance(roots[0].transform.position,spot),Is.LessThan(.001f));
                else Assert.That(Vector3.Distance(roots[0].transform.position,spot),Is.GreaterThan(.1f));
                Assert.That(Vector3.Distance(roots[0].transform.position,spot),Is.LessThan(.4f));
                Assert.That(actor.Raw,Is.EqualTo(new Vector2(20,20)));
                Assert.That(actor.CurrentBox.Overlaps(neighbour.CurrentBox),Is.False);
                Assert.That(traffic.StaticFree(actor),Is.True);
            }
            finally{Object.DestroyImmediate(frame);}
        }
        [Test]
        public void ReturningFromAShoulderFinishesItsPoseBeforeReenteringTheQueue()
        {
            var frame=new GameObject("Recorded terminal shoulder cycle");
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true,AllowTerminalRoadYield=true};
            var points=new[]{new Vector3(45.8119f,0,59.1158f),new Vector3(42.7752f,0,62.92f)};
            var goals=new[]{new Vector3(47.048f,0,62.92f),new Vector3(51.2f,0,62.92f)};
            var roots=new GameObject[2];var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            void Set(PresentationTraffic.Agent a,string name,object value)=>typeof(PresentationTraffic.Agent).GetField(name,flags).SetValue(a,value);
            try
            {
                traffic.Begin();traffic.Road(new Vector3(0,0,64),new Vector3(110,0,64));
                for(int i=0;i<2;i++)
                {
                    roots[i]=new GameObject("Recorded truck "+i,typeof(VisualGeometry));roots[i].transform.SetParent(frame.transform,false);
                    roots[i].GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
                    traffic.Bind(i+163,roots[i],points[i],Quaternion.Euler(0,i==0?198:90,0),false,false,false,8,pinnedRoute:true);
                }
                traffic.End(true);var actors=traffic.Agents.ToArray();var lead=actors[0];
                for(int i=0;i<2;i++)traffic.UpdatePinnedGoal(i+163,goals[i],Quaternion.Euler(0,90,0),8,false,finalRoadStop:i==0);
                Set(lead,"RoadYield",true);Set(lead,"YieldSpot",new Vector2(points[0].x,points[0].z));Set(lead,"YieldSpotYaw",108f);
                Set(lead,"YieldOrigin",lead.Raw);Set(lead,"YieldReturn",lead.Raw);Set(lead,"YieldReturnYaw",90f);lead.Goal=lead.Position;lead.DesiredYaw=108;
                traffic.Tick(1f/60,false,1);
                Assert.That((bool)typeof(PresentationTraffic.Agent).GetField("RoadYield",flags).GetValue(lead),Is.True,"Position alone must not finish a shoulder manoeuvre while its body is still turning");
                Assert.That(Vector2.Distance(lead.Position,new Vector2(points[0].x,points[0].z)),Is.LessThan(.001f));
                for(int step=0;step<7200;step++)
                {
                    var before=actors.Select(a=>a.Position).ToArray();
                    for(int i=0;i<2;i++)traffic.UpdatePinnedGoal(i+163,goals[i],Quaternion.Euler(0,90,0),8,(actors[i].Position-new Vector2(goals[i].x,goals[i].z)).sqrMagnitude<.0004f,finalRoadStop:i==0);
                    traffic.Tick(1f/60,false,1);
                    for(int i=0;i<2;i++)Assert.That(Vector2.Distance(before[i],actors[i].Position),Is.LessThan(.4f));
                    Assert.That(actors[0].CurrentBox.Overlaps(actors[1].CurrentBox,.08f),Is.False);
                    if(actors.All(a=>Vector2.Distance(a.Position,a.Raw)<.02f&&Mathf.Abs(Mathf.DeltaAngle(a.Yaw,90))<.1f))break;
                }
                foreach(var a in actors){Assert.That(Vector2.Distance(a.Position,a.Raw),Is.LessThan(.02f));Assert.That(Mathf.Abs(Mathf.DeltaAngle(a.Yaw,90)),Is.LessThan(.1f));}
                Assert.That((bool)typeof(PresentationTraffic.Agent).GetField("RoadYield",flags).GetValue(lead),Is.False);
            }
            finally{Object.DestroyImmediate(frame);}
        }
        [Test]
        public void TownCompletionWaitsForThePedestrianReturnAfterATemporaryGoal()
        {
            var frame=new GameObject("Temporary pedestrian goal",typeof(WorldView));
            var world=frame.GetComponent<WorldView>();var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var state=new GameState{Town=new TownState()};
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            typeof(WorldView).GetField("state",flags).SetValue(world,state);
            typeof(WorldView).GetField("traffic",flags).SetValue(world,traffic);
            try
            {
                var person=new GameObject("Yielding pedestrian",typeof(VisualGeometry));person.transform.SetParent(frame.transform,false);
                person.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,.9f,0),new Vector3(.5f,1.8f,.5f));
                traffic.Begin();traffic.Bind(1,person,Vector3.zero,Quaternion.identity,true,false,true,1.4f,coherentWalk:true);traffic.End(true);
                var actor=traffic.Agents.Single();actor.Raw=actor.Anchor=new Vector2(2,0);actor.Goal=actor.Position;actor.YieldTime=1;
                var position=actor.Position;
                Assert.That(world.HasPendingTownPresentation,Is.True,"A reached temporary goal must not freeze the remaining pedestrian return");
                traffic.Tick(10,true,1);Assert.That(actor.YieldTime,Is.EqualTo(1));Assert.That(actor.Position,Is.EqualTo(position));
                for(int step=0;step<30;step++){traffic.Tick(1f/60,false,1);Assert.That(world.HasPendingTownPresentation,Is.True);}
                for(int step=0;step<400;step++)traffic.Tick(1f/60,false,1);
                Assert.That(actor.YieldTime,Is.Zero);Assert.That(Vector2.Distance(actor.Position,actor.Raw),Is.LessThan(.1f));
                Assert.That(world.HasPendingTownPresentation,Is.False);Assert.That(state.Tick,Is.Zero);Assert.That(state.Workers,Is.Empty);
            }
            finally{Object.DestroyImmediate(frame);}
        }
    }
}
