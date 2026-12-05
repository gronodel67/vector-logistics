using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;
namespace VectorLogistics.Tests
{
    public sealed class ParkingRailTests
    {
        private static PresentationTraffic RailSensor(Transform frame,GameState state)
        {
            var traffic=new PresentationTraffic(frame,_=>0,_=>true){ContinuousActorReservations=true};
            traffic.Begin();var graph=new FreightGraph(state);
            Vector3 Point(CellPos p)=>frame.TransformPoint(new Vector3(p.X*4,0,p.Y*4));
            foreach(var link in state.Freight.Links.Where(l=>l.Mode==TransportMode.Rail&&!state.Buildings.Any(b=>b.Id==l.Id&&b.Stage!=Stage.Ready)))
            {
                traffic.RailCorridor(Point(link.A),Point(link.B),false);
                foreach(var node in new[]{link.A,link.B})
                {
                    var neighbours=graph.At(TransportMode.Rail,node);
                    if(neighbours.Count>1&&neighbours.Any(l=>l.A.X!=l.B.X)!=neighbours.All(l=>l.A.X!=l.B.X))traffic.RailCorridor(Point(node),Point(node),true);
                }
            }
            return traffic;
        }
        private static PresentationTraffic.Agent Truck()=>new PresentationTraffic.Agent{Id=100000,Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f))};
        [TestCase(0)] [TestCase(90)]
        public void LoadParkingAndEntireStraightApproachClearActualRailSensor(int rotation)
        {
            var frame=new GameObject("Parking against actual rail sensor");
            try
            {
                frame.transform.SetPositionAndRotation(new Vector3(13,0,-9),Quaternion.Euler(0,rotation,0));
                var sim=TownLoadScenario.Create();var state=sim.Capture().State;var plan=TownLoadParking.Create(state,sim.Config);
                Assert.That(plan.Missing,Is.Empty);var traffic=RailSensor(frame.transform,state);var truck=Truck();int checkedBays=0;
                foreach(var pair in plan.Layouts)
                {
                    var site=state.Buildings.Single(b=>b.Id==pair.Key);var layout=pair.Value;
                    var outward=new Vector2(layout.Outward.X,layout.Outward.Y);var side=new Vector2(layout.Side.X,layout.Side.Y);
                    truck.Yaw=Mathf.Atan2(outward.x,outward.y)*Mathf.Rad2Deg;
                    for(int slot=0;slot<FreightRules.RoadBays;slot++)
                    {
                        var end=new Vector2(site.Access.X*4,site.Access.Y*4)+side*(5+slot*2.25f)+outward*(layout.RowMillimeters*.001f);
                        float approach=site.Kind==BuildingKind.FreightStation?3.5f:4;
                        for(int step=0;step<=40;step++)
                        {
                            truck.Position=end-outward*(approach*step/40);Assert.That(traffic.StaticFree(truck),Is.True,"site "+site.Id+" bay "+slot+" approach "+step);
                        }
                        checkedBays++;
                    }
                }
                Assert.That(checkedBays,Is.EqualTo(175));
            }
            finally{Object.DestroyImmediate(frame);}
        }
        [Test]
        public void RecordedV4CanteenGoalIsRejectedByUnchangedRailSensor()
        {
            var frame=new GameObject("Recorded inaccessible V4 parking goal");
            try
            {
                var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true);traffic.Begin();
                traffic.RailCorridor(new Vector3(8,0,92),new Vector3(8,0,96),false);
                var truck=Truck();truck.Position=new Vector2(8.999991f,96);truck.Yaw=180;
                Assert.That(traffic.StaticFree(truck),Is.False,"The original blocked goal must still be rejected");
                truck.Position=new Vector2(12,96);Assert.That(traffic.StaticFree(truck),Is.True,"Control must distinguish the clear position");
            }
            finally{Object.DestroyImmediate(frame);}
        }
        [Test]
        public void AddingRailReplansM2ParkingWithoutChangingAnyBuilding()
        {
            var frame=new GameObject("Parking graph invalidation",typeof(WorldView));
            try
            {
                var sim=TownLoadScenario.Create();var state=sim.Capture().State;var world=frame.GetComponent<WorldView>();var flags=BindingFlags.NonPublic|BindingFlags.Instance;
                typeof(WorldView).GetField("state",flags).SetValue(world,state);typeof(WorldView).GetField("presentationConfig",flags).SetValue(world,sim.Config);
                var refresh=typeof(WorldView).GetMethod("RefreshFreightParking",flags);refresh.Invoke(world,null);
                var signature=typeof(WorldView).GetField("freightParkingSignature",flags);var before=(string)signature.GetValue(world);
                var plan=TownLoadParking.Create(state,sim.Config);var site=state.Buildings.First(b=>b.Kind==BuildingKind.Canteen&&plan.Layouts.ContainsKey(b.Id));var layout=plan.Layouts[site.Id];
                int x=site.Access.X*4000+layout.Side.X*5000+layout.Outward.X*layout.RowMillimeters,y=site.Access.Y*4000+layout.Side.Y*5000+layout.Outward.Y*layout.RowMillimeters;
                var a=new CellPos((int)Math.Round(x/4000.0),(int)Math.Round(y/4000.0));
                state.Freight.Links.Add(new FreightLink{Id=state.NextId++,Mode=TransportMode.Rail,A=a,B=new CellPos(a.X+1,a.Y),Length=4000});state.GraphVersion++;
                refresh.Invoke(world,null);Assert.That((string)signature.GetValue(world),Is.Not.EqualTo(before),"Rail topology changed while building IDs, access and rotations stayed unchanged");
                var updated=TownLoadParking.Create(state,sim.Config);Assert.That(updated.Missing,Is.Empty);var replacement=updated.Layouts[site.Id];
                Assert.That(replacement.RowMillimeters!=layout.RowMillimeters||!replacement.Side.Equals(layout.Side)||!replacement.Outward.Equals(layout.Outward),Is.True,"The newly blocked row must move");
            }
            finally{Object.DestroyImmediate(frame);}
        }
    }
}
