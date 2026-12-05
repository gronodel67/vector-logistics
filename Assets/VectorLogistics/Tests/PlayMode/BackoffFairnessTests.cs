using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class BackoffFairnessTests
    {
        private static IEnumerator BusyPlanner(){while(true)yield return null;}
        [UnityTest]
        public IEnumerator UnrelatedYieldingTrafficCannotStarveBlockedTurns()
        {
            var frame=new GameObject("Backoff service fairness");
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true,AllowTerminalRoadYield=true};
            var ids=new long[]{155,322,158,325,999};
            var positions=new[]{new Vector3(17.08f,0,64.064f),new Vector3(14.92f,0,63.7074f),new Vector3(17.08f,0,54.8495f),new Vector3(14.92f,0,73.1507f),new Vector3(60,0,60)};
            var goals=new[]{new Vector3(14.08f,0,65.08f),new Vector3(17.92f,0,62.92f),positions[2],positions[3],new Vector3(60,0,48)};
            var yaws=new[]{339f,162f,0f,180f,0f};var endYaws=new[]{270f,90f,0f,180f,0f};
            var roots=ids.Select(id=>new GameObject("Road body "+id,typeof(VisualGeometry))).ToArray();
            var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            void Set(PresentationTraffic.Agent a,string field,object value)=>typeof(PresentationTraffic.Agent).GetField(field,flags).SetValue(a,value);
            try
            {
                traffic.Begin();
                traffic.Road(new Vector3(16,0,40),new Vector3(16,0,64));traffic.Road(new Vector3(16,0,64),new Vector3(16,0,88));
                traffic.Road(new Vector3(0,0,64),new Vector3(16,0,64));traffic.Road(new Vector3(16,0,64),new Vector3(32,0,64));
                traffic.Road(new Vector3(60,0,0),new Vector3(60,0,512));
                traffic.Solid(new Bounds(new Vector3(10,1.5f,64),new Vector3(3,3,40)),900);
                traffic.Solid(new Bounds(new Vector3(22,1.5f,64),new Vector3(3,3,40)),901);
                traffic.Solid(new Bounds(new Vector3(55,1.5f,256),new Vector3(3,3,540)),902);
                traffic.Solid(new Bounds(new Vector3(65,1.5f,256),new Vector3(3,3,540)),903);
                for(int i=0;i<ids.Length;i++)
                {
                    roots[i].transform.SetParent(frame.transform,false);
                    roots[i].GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
                    traffic.Bind(ids[i],roots[i],positions[i],Quaternion.Euler(0,yaws[i],0),false,false,i>=2,8,pinnedRoute:true);
                }
                traffic.End(true);
                var leaders=traffic.Agents.Where(a=>a.Id==155||a.Id==322).ToArray();
                // A busy route search must not prevent the existing physical
                // fallback from receiving service while unrelated traffic yields.
                for(int i=0;i<2;i++)
                {
                    traffic.UpdatePinnedGoal(ids[i],goals[i],Quaternion.Euler(0,endYaws[i],0),8,false);
                    var a=traffic.Agents.Single(x=>x.Id==ids[i]);a.Planned=a.Raw;a.Search=BusyPlanner();a.Detour=true;
                }
                var shuttle=traffic.Agents.Single(a=>a.Id==999);Set(shuttle,"RoadYield",true);
                Set(shuttle,"YieldSpot",new Vector2(60,60));Set(shuttle,"YieldOrigin",new Vector2(60,60));
                Set(shuttle,"YieldReturn",new Vector2(60,48));Set(shuttle,"YieldReturnYaw",0f);Set(shuttle,"YieldSpotYaw",0f);
                for(int step=0;step<3600;step++)
                {
                    var before=roots.Select(o=>o.transform.position).ToArray();
                    for(int i=0;i<ids.Length;i++)traffic.UpdatePinnedGoal(ids[i],goals[i],Quaternion.Euler(0,endYaws[i],0),8,i>=2||Vector3.Distance(roots[i].transform.position,goals[i])<.02f,finalRoadStop:i<2&&Vector3.Distance(roots[i].transform.position,goals[i])<.02f);
                    traffic.Tick(1f/60,false,1);var actors=traffic.Agents.ToArray();
                    for(int i=0;i<actors.Length;i++)
                    {
                        Assert.That(Vector3.Distance(before[i],roots[i].transform.position),Is.LessThan(.4f));
                        for(int k=i+1;k<actors.Length;k++)Assert.That(actors[i].CurrentBox.Overlaps(actors[k].CurrentBox),Is.False);
                    }
                    if(step%60==0)yield return null;
                    if(leaders.All(a=>(a.Position-a.Raw).sqrMagnitude<.01f&&Mathf.Abs(Mathf.DeltaAngle(a.Yaw,a.DesiredYaw))<.5f))break;
                }
                for(int i=0;i<2;i++)
                {
                    var a=traffic.Agents.Single(x=>x.Id==ids[i]);
                    Assert.That((int)typeof(PresentationTraffic.Agent).GetField("BackoffVisits",flags).GetValue(a),Is.Positive,"A blocked turn must receive fallback service despite unrelated yielding traffic");
                    Assert.That(Vector3.Distance(roots[i].transform.position,goals[i]),Is.LessThan(.1f));
                    Assert.That(Quaternion.Angle(roots[i].transform.rotation,Quaternion.Euler(0,endYaws[i],0)),Is.LessThan(.5f));
                }
            }
            finally{Object.Destroy(frame);}
        }
    }
}
