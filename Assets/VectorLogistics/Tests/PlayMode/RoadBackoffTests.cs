using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VectorLogistics.Infrastructure;
using VectorLogistics.Runtime;
namespace VectorLogistics.Tests {public sealed class RoadBackoffTests {
        [UnityTest]
        public IEnumerator AlreadyYieldingRearQueuesCanExtendTheirRetreatToReleaseBothTurns()
        {
            var frame=new GameObject("Restored turn gaps");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true,AllowTerminalRoadYield=true};
            try
            {
                var ids=new long[]{155,322,158,325};var positions=new[]{new Vector3(17.08f,0,64.064f),new Vector3(14.92f,0,63.7074f),new Vector3(17.08f,0,57.8659f),new Vector3(14.92f,0,70.1476f)};
                var yaws=new[]{339f,162f,0f,180f};var goals=new[]{new Vector3(14.08f,0,65.08f),new Vector3(17.92f,0,62.92f),positions[2],positions[3]};var endYaws=new[]{270f,90f,0f,180f};
                var roots=ids.Select(id=>new GameObject("Road body "+id,typeof(VisualGeometry))).ToArray();
                traffic.Begin();traffic.Road(new Vector3(16,0,40),new Vector3(16,0,64));traffic.Road(new Vector3(16,0,64),new Vector3(16,0,88));traffic.Road(new Vector3(0,0,64),new Vector3(16,0,64));traffic.Road(new Vector3(16,0,64),new Vector3(32,0,64));
                traffic.Solid(new Bounds(new Vector3(10,1.5f,64),new Vector3(3,3,40)),900);traffic.Solid(new Bounds(new Vector3(22,1.5f,64),new Vector3(3,3,40)),901);
                for(int i=0;i<ids.Length;i++){roots[i].transform.SetParent(frame.transform,false);roots[i].GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));traffic.Bind(ids[i],roots[i],positions[i],Quaternion.Euler(0,yaws[i],0),false,false,i>=2,8,pinnedRoute:true);}
                traffic.End(true);
                var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
                void Set(PresentationTraffic.Agent actor,string field,object value)=>typeof(PresentationTraffic.Agent).GetField(field,flags).SetValue(actor,value);
                var tailGoals=new[]{new Vector2(17.08f,59.52f),new Vector2(14.92f,68.23f)};
                for(int i=2;i<4;i++)
                {
                    var actor=traffic.Agents.Single(a=>a.Id==ids[i]);var spot=new Vector2(positions[i].x,positions[i].z);
                    Set(actor,"RoadYield",true);Set(actor,"ShortRoadYield",true);Set(actor,"YieldBlocker",ids[i-2]);
                    Set(actor,"YieldBlockerOrigin",new Vector2(positions[i-2].x,positions[i-2].z));
                    Set(actor,"YieldOrigin",spot+actor.CurrentBox.Forward);Set(actor,"YieldReturn",tailGoals[i-2]);Set(actor,"YieldReturnYaw",yaws[i]);Set(actor,"YieldSpot",spot);Set(actor,"YieldSpotYaw",yaws[i]);
                    goals[i]=new Vector3(tailGoals[i-2].x,0,tailGoals[i-2].y);
                }
                for(int step=0;step<7200;step++)
                {
                    var before=roots.Select(o=>o.transform.position).ToArray();
                    for(int i=0;i<ids.Length;i++)traffic.UpdatePinnedGoal(ids[i],goals[i],Quaternion.Euler(0,endYaws[i],0),8,i>=2||Vector3.Distance(roots[i].transform.position,goals[i])<.02f,finalRoadStop:i<2&&Vector3.Distance(roots[i].transform.position,goals[i])<.02f);
                    traffic.Tick(1f/60,false,1);var actors=traffic.Agents.ToArray();
                    for(int i=0;i<actors.Length;i++){Assert.That(Vector3.Distance(before[i],roots[i].transform.position),Is.LessThan(.4f));for(int j=i+1;j<actors.Length;j++)Assert.That(actors[i].CurrentBox.Overlaps(actors[j].CurrentBox),Is.False,"Body intersection");}
                    if(step%60==0)yield return null;
                }
                string diagnostic=SystemJson.Write(traffic.Agents.Select(a=>traffic.Describe(a)).ToArray());
                for(int i=0;i<ids.Length;i++){Assert.That(Vector3.Distance(roots[i].transform.position,goals[i]),Is.LessThan(.1f),diagnostic);Assert.That(Quaternion.Angle(roots[i].transform.rotation,Quaternion.Euler(0,endYaws[i],0)),Is.LessThan(.5f),diagnostic);}
                Assert.That(traffic.HasRoadYield,Is.False,diagnostic);
            }finally{Object.Destroy(frame);}
        }
}}
