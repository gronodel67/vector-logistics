using System;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
using VectorLogistics.Runtime;
using Object = UnityEngine.Object;

namespace VectorLogistics.Tests
{
    public sealed class MachineLongRouteTests
    {
        [Serializable] private sealed class RecordedWorld {public RecordedBox[] solids;}
        [Serializable] private sealed class RecordedBox
        {public long Owner;public float x,z,hx,hz,Yaw,Bottom,Top;public bool Reservation;}
        [Test]
        public void AConstructionMachineReachesItsRecordedLongGoalThroughTheFullTerrainAndObstacles()
        {
            var frame=new GameObject("Recorded machine route",typeof(WorldView));var root=new GameObject("Recorded construction machine",typeof(VisualGeometry));root.transform.SetParent(frame.transform,false);
            var world=frame.GetComponent<WorldView>();var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var state=TownLoadScenario.Create().Capture().State;var config=PresetCatalog.Get(state.PresetId);
            typeof(WorldView).GetField("state",flags).SetValue(world,state);typeof(WorldView).GetField("presentationConfig",flags).SetValue(world,config);
            typeof(WorldView).GetField("renderedDeck",flags).SetValue(world,FreightSurface.Deck(state));
            var bridges=state.Freight.Links.Where(b=>b.Bridge&&!state.Buildings.Any(s=>s.Id==b.Id&&s.Stage!=Stage.Ready)).ToArray();
            typeof(WorldView).GetField("renderedBridges",flags).SetValue(world,bridges);
            var land=(Func<Vector2,bool>)Delegate.CreateDelegate(typeof(Func<Vector2,bool>),world,typeof(WorldView).GetMethod("Walkable",flags));
            var traffic=new PresentationTraffic(frame.transform,world.GroundHeight,land,p=>land(p)&&!bridges.Any(b=>b.Mode==TransportMode.Rail&&FreightSurface.Interior(b,new CellPos(Mathf.RoundToInt(p.x/4),Mathf.RoundToInt(p.y/4))))){ContinuousActorReservations=true};
            var add=(Action<PresentationTraffic.Box,long,bool>)Delegate.CreateDelegate(typeof(Action<PresentationTraffic.Box,long,bool>),traffic,typeof(PresentationTraffic).GetMethod("SolidLocal",flags));
            var path=Path.Combine(Application.dataPath,"VectorLogistics/Tests/Fixtures/M2MachineLongRoute.json");
            var data=JsonUtility.FromJson<RecordedWorld>(File.ReadAllText(path));
            Assert.That(data.solids.Length,Is.GreaterThan(10000),"Use the complete recorded navigation obstacle set");
            var boxes=data.solids.Select(b=>new PresentationTraffic.Box{Owner=b.Owner,Center=new Vector2(b.x,b.z),Half=new Vector2(b.hx,b.hz),Yaw=b.Yaw,Bottom=b.Bottom,Top=b.Top,Reservation=b.Reservation}).ToArray();
            try
            {
                traffic.Begin();foreach(var box in boxes){Assert.That(box.Yaw,Is.Zero);add(box,box.Owner,box.Reservation);}
                root.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(.0015000105f,1.6244249f,.8375f),new Vector3(1.0485f,1.824425f,2.4875f)*2);
                // Player diagnostics record F4 coordinates. Resolve the recorded rounding interval
                // 40 micrometres east of its centre, preserving the 0.05m body margin.
                var start=new Vector3(27.80004f,0,56.7882f);root.transform.position=start;
                traffic.Bind(26,root,start,Quaternion.Euler(0,180,0),false,true,false,4,preserveSpawn:true);traffic.End(false);
                var actor=traffic.Agents.Single();actor.Position=new Vector2(start.x,start.z);actor.Yaw=180;typeof(PresentationTraffic).GetMethod("Apply",flags).Invoke(traffic,new object[]{actor});actor.Raw=actor.Anchor=new Vector2(131.2f,156);actor.Goal=new Vector2(128.7712f,157.3932f);actor.DesiredYaw=180;actor.Path.Clear();actor.Search=null;
                Assert.That(Vector2.Distance(actor.Position,new Vector2(start.x,start.z)),Is.LessThan(.001f));
                Assert.That(traffic.StaticFree(actor),Is.True,"The recorded starting body must be legal; ground="+world.GroundHeight(start)+",land="+land(actor.Position)+",physicalHits="+traffic.Blockers(actor).Length);
                var clear=typeof(PresentationTraffic).GetMethod("Clear",flags);
                Assert.That((bool)clear.Invoke(traffic,new object[]{actor,actor.Goal,actor.DesiredYaw,false,false,Vector2.zero,false}),Is.True,"Validate the actual chosen Goal, not the separate raw worksite marker");
                typeof(PresentationTraffic).GetMethod("Plan",flags).Invoke(traffic,new object[]{actor,false});var search=actor.Search;int units=0;
                while(search.MoveNext()){units++;Assert.That(units,Is.LessThan(200000),"The static search must terminate within its declared allowance");}
                actor.Search=null;
                Assert.That(actor.Path.Count,Is.GreaterThan(0),"A legal long route needs a full-body path; expanded "+actor.SearchNodes+" nodes, yielded "+units+" units");
                var goal=actor.Goal;
                for(int step=0;step<36000;step++)
                {
                    var before=actor.Position;traffic.Tick(1f/60,false,1);Assert.That(Vector2.Distance(before,actor.Position),Is.LessThan(.2f));
                    foreach(var box in boxes)
                    {
                        if(box.Reservation)continue;float radius=box.Half.magnitude+actor.CurrentBox.Half.magnitude+.03f;var delta=box.Center-actor.CurrentBox.Center;
                        if(Mathf.Abs(delta.x)>radius||Mathf.Abs(delta.y)>radius)continue;
                        Assert.That(actor.CurrentBox.Overlaps(box,.025f),Is.False,"The executed body must keep every recorded physical obstacle clear");
                    }
                    if(Vector2.Distance(actor.Position,goal)<.1f&&actor.Path.Count==0)break;
                }
                Assert.That(Vector2.Distance(actor.Position,goal),Is.LessThan(.1f));Assert.That(actor.Raw,Is.EqualTo(new Vector2(131.2f,156)));Assert.That(state.Tick,Is.EqualTo(310));
            }
            finally{Object.DestroyImmediate(frame);}
        }
    }
}
