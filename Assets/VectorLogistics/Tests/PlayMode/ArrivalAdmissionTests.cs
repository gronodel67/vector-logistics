using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Core;
using VectorLogistics.Runtime;
using Object = UnityEngine.Object;

namespace VectorLogistics.Tests
{
    public sealed class ArrivalAdmissionTests
    {
        [TestCase("blocked",true)]
        [TestCase("committed",false)]
        [TestCase("moving",false)]
        [TestCase("recent",false)]
        [TestCase("other-facility",false)]
        [TestCase("not-held",false)]
        [TestCase("clear-intent",false)]
        [TestCase("manual-yield",false)]
        [TestCase("legacy",false)]
        [TestCase("occupied-bay",false)]
        public void ArrivalAdmissionLetsItsActualHeldBlockerFinishFirst(string condition,bool transfer)
        {
            var frame=new GameObject("Recorded opposing arrival admission",typeof(WorldView));
            var world=frame.GetComponent<WorldView>();var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var state=new GameState{Cells=new Cell[128*128],Town=condition=="legacy"?null:new TownState(),Freight=new FreightNetwork()};
            state.Buildings.Add(new Building{Id=2,Kind=BuildingKind.Gate,Access=new CellPos(4,16),Stage=Stage.Ready});
            state.Buildings.Add(new Building{Id=3,Kind=BuildingKind.Gate,Access=new CellPos(25,25),Stage=Stage.Ready});
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=condition!="legacy"};
            typeof(WorldView).GetField("state",flags).SetValue(world,state);typeof(WorldView).GetField("traffic",flags).SetValue(world,traffic);
            var views=(IDictionary)typeof(WorldView).GetField("freightObjects",flags).GetValue(world);
            var leases=(IDictionary)typeof(WorldView).GetField("stationViewLeases",flags).GetValue(world);
            var viewType=typeof(WorldView).GetNestedType("FreightModelView",BindingFlags.NonPublic);
            var poseType=viewType.GetNestedType("RoadPose",BindingFlags.Public);
            var leaseType=typeof(WorldView).GetNestedType("StationViewLease",BindingFlags.NonPublic);
            void Set(object value,string name,object data)=>value.GetType().GetField(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).SetValue(value,data);
            object Get(object value,string name)=>value.GetType().GetField(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).GetValue(value);
            void Pose(object view,Vector3 position,float yaw,bool bay,long facility,int slot)
            {
                var pose=Activator.CreateInstance(poseType);Set(pose,"Position",position);Set(pose,"Heading",Quaternion.Euler(0,yaw,0));
                Set(pose,"Arrival",true);Set(pose,"Facility",facility);Set(pose,"Bay",bay);Set(pose,"BaySlot",bay?slot:-1);
                var path=Get(view,"RoadPath");path.GetType().GetMethod("Enqueue").Invoke(path,new[]{pose});
            }
            try
            {
                traffic.Begin();
                var ids=new long[]{183,198};var starts=new[]{new Vector3(10.4099f,0,65.025f),new Vector3(20.016f,0,condition=="clear-intent"?75.08f:65.08f)};
                var finals=new[]{new Vector3(28,0,56),new Vector3(24,0,56)};
                for(int i=0;i<2;i++)
                {
                    var root=new GameObject("Recorded truck "+ids[i],typeof(VisualGeometry),typeof(EntityIdentity));root.transform.SetParent(frame.transform,false);root.GetComponent<EntityIdentity>().Id=ids[i];
                    root.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
                    float yaw=i==0?318:270;var view=Activator.CreateInstance(viewType);Set(view,"Root",root);Set(view,"Road",true);Set(view,"Wheels",Array.Empty<Transform>());Set(view,"Target",finals[i]);Set(view,"Heading",Quaternion.Euler(0,180,0));
                    Set(view,"Held",i==1&&condition!="not-held");Set(view,"HeldAt",starts[i]);Set(view,"HeldHeading",Quaternion.Euler(0,yaw,0));Set(view,"WaitingFacility",i==1?2L:0L);Set(view,"WaitOrder",i==1?1L:0L);
                    long facility=i==1&&condition=="other-facility"?3:2;
                    Pose(view,i==0?new Vector3(20,0,65.08f):new Vector3(20.016f,0,59),i==0?270:180,false,facility,i);
                    Pose(view,finals[i],180,true,facility,i);
                    views.Add(ids[i],view);state.Freight.Carriers.Add(new FreightCarrier{Id=ids[i],Class=FreightClass.Truck,Arrived=true,Cell=new CellPos(5,16),Operation=7,Transferred=3});
                    traffic.Bind(ids[i],root,starts[i],Quaternion.Euler(0,yaw,0),false,false,i==1,8,pinnedRoute:true);
                }
                traffic.End(true);var actors=traffic.Agents.ToArray();
                for(int i=0;i<2;i++)Assert.That(Vector3.Distance(actors[i].Root.position,starts[i]),Is.LessThan(.001f),"The recorded spawn must not move during fixture setup");
                Assert.That(actors[0].CurrentBox.Overlaps(actors[1].CurrentBox,.08f),Is.False);
                traffic.UpdatePinnedGoal(183,new Vector3(20,0,65.08f),Quaternion.Euler(0,270,0),8,false);actors[0].Waiting=condition=="recent"?0:2;actors[0].Moving=condition=="moving";
                traffic.UpdatePinnedGoal(198,starts[1],Quaternion.Euler(0,270,0),8,true,admissionHold:condition!="not-held");
                if(condition=="manual-yield")Set(actors[0],"ManualYieldReturn",true);
                if(condition=="occupied-bay")
                {
                    var root=new GameObject("Occupied target bay",typeof(VisualGeometry));root.transform.SetParent(frame.transform,false);root.transform.position=finals[1];
                    var parked=Activator.CreateInstance(viewType);Set(parked,"Root",root);Set(parked,"Road",true);Set(parked,"PhysicalFacility",2L);Set(parked,"PhysicalBay",1);views.Add(300L,parked);
                }
                var lease=Activator.CreateInstance(leaseType);Set(lease,"Carrier",183L);Set(lease,"Arrival",true);Set(lease,"Committed",condition=="committed");leases.Add(2L,lease);
                var schedule=typeof(WorldView).GetMethod("ScheduleStationManoeuvres",flags);schedule.Invoke(world,null);
                Assert.That((long)Get(leases[2L],"Carrier"),Is.EqualTo(transfer?198L:183L),"Only the actual held arrival blocking a stopped, uncommitted owner may take this station's next manoeuvre");
                Assert.That(state.Tick,Is.Zero);Assert.That(state.Freight.Carriers.All(c=>c.Operation==7&&c.Transferred==3),Is.True);
                if(!transfer)return;
                var advance=typeof(WorldView).GetMethod("AdvanceFreightRoadGoals",flags);
                for(int step=0;step<10800;step++)
                {
                    var previous=actors.Select(a=>a.Position).ToArray();advance.Invoke(world,null);traffic.Tick(1f/60,false,1);
                    for(int i=0;i<2;i++)Assert.That(Vector2.Distance(previous[i],actors[i].Position),Is.LessThan(.4f),"Admission must not teleport either body");
                    Assert.That(actors[0].CurrentBox.Overlaps(actors[1].CurrentBox,.08f),Is.False,"A transferred lease never exempts physical bodies");
                    if(actors.All(a=>Vector2.Distance(a.Position,new Vector2(finals[Array.IndexOf(ids,a.Id)].x,finals[Array.IndexOf(ids,a.Id)].z))<.04f&&Mathf.Abs(Mathf.DeltaAngle(a.Yaw,180))<2)&&world.FreightPoseGaps().All(g=>g.RoadPoints==0))break;
                }
                foreach(var a in actors)
                {
                    int i=Array.IndexOf(ids,a.Id);Assert.That(Vector2.Distance(a.Position,new Vector2(finals[i].x,finals[i].z)),Is.LessThan(.04f),"Both queued arrivals must reach their actual final bay");
                    Assert.That(Mathf.Abs(Mathf.DeltaAngle(a.Yaw,180)),Is.LessThan(2));
                }
                Assert.That(world.FreightPoseGaps().Length,Is.EqualTo(2));Assert.That(world.FreightPoseGaps().All(g=>g.RoadPoints==0),Is.True);
                Assert.That(state.Tick,Is.Zero);Assert.That(state.Freight.Carriers.All(c=>c.Operation==7&&c.Transferred==3),Is.True);
            }
            finally{Object.DestroyImmediate(frame);}
        }
    }
}
