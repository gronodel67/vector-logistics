using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;

namespace VectorLogistics.Tests
{
    public sealed class ShortYieldDestinationTests
    {
        private static IEnumerator BusyPlanner(){while(true)yield return null;}
        [TestCase("cycle",true)]
        [TestCase("return-blocks-goal",false)]
        [TestCase("not-blocking-goal",false)]
        [TestCase("recent",false)]
        [TestCase("legacy",false)]
        public void AShortRetreatCanReturnWhenItsWaitingBeneficiaryNeedsTheSpaceItNowOccupies(string condition,bool release)
        {
            var frame=new GameObject("Recorded short-retreat destination cycle");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=condition!="legacy"};
            var roots=new[]{new GameObject("Yielded admission owner",typeof(VisualGeometry)),new GameObject("Beneficiary",typeof(VisualGeometry))};
            var flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
            void Set(object value,string name,object data)=>value.GetType().GetField(name,flags).SetValue(value,data);
            try
            {
                traffic.Begin();traffic.Road(new Vector3(0,0,64),new Vector3(100,0,64));
                var starts=new[]{new Vector3(16.6919518f,0,64.82807f),new Vector3(10.6091223f,0,69.053566f)};var angles=new[]{-86.5546951f,129.995392f};
                for(int i=0;i<2;i++)
                {roots[i].transform.SetParent(frame.transform,false);roots[i].GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));traffic.Bind(i==0?161:322,roots[i],starts[i],Quaternion.Euler(0,angles[i],0),false,false,false,8,pinnedRoute:true);}
                traffic.End(true);var owner=traffic.Agents.Single(a=>a.Id==161);var beneficiary=traffic.Agents.Single(a=>a.Id==322);
                for(int i=0;i<2;i++)Assert.That(Vector3.Distance(roots[i].transform.position,starts[i]),Is.LessThan(.001f));Assert.That(owner.CurrentBox.Overlaps(beneficiary.CurrentBox,.08f),Is.False);
                var returnPoint=new Vector2(14.0799809f,65.07999f);var goal=condition=="return-blocks-goal"?returnPoint:condition=="not-blocking-goal"?new Vector2(20,55):new Vector2(17.9200077f,62.9200134f);
                traffic.UpdatePinnedGoal(322,new Vector3(goal.x,0,goal.y),Quaternion.Euler(0,90,0),8,false);beneficiary.Planned=beneficiary.Raw;beneficiary.Search=BusyPlanner();beneficiary.Detour=true;beneficiary.Waiting=condition=="recent"?0:9;
                owner.Raw=owner.Anchor=owner.Planned=returnPoint;owner.Goal=owner.Position;owner.DesiredYaw=owner.Yaw;
                Set(owner,"RoadYield",true);Set(owner,"ShortRoadYield",true);Set(owner,"YieldOrigin",returnPoint);Set(owner,"YieldReturn",returnPoint);Set(owner,"YieldReturnYaw",270f);Set(owner,"YieldSpot",owner.Position);Set(owner,"YieldSpotYaw",owner.Yaw);Set(owner,"YieldBlocker",322L);Set(owner,"YieldBlockerOrigin",beneficiary.Position);
                if(condition=="cycle")
                {
                    var destination=beneficiary.At(goal,90,0);Assert.That(owner.CurrentBox.Overlaps(destination,.08f),Is.True,"Validate that the retreat actually blocks the beneficiary's final pose");Assert.That(owner.At(returnPoint,270,0).Overlaps(destination,.08f),Is.False,"The exact original return pose must free that destination");
                    Assert.That((bool)typeof(PresentationTraffic).GetMethod("Sweep",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(traffic,new object[]{owner,owner.Position,owner.Yaw,returnPoint,270f,true}),Is.True,"The complete return curve must be physically clear");
                }
                traffic.Tick(1f/60,false,1);Assert.That((bool)typeof(PresentationTraffic.Agent).GetField("RoadYield",flags).GetValue(owner),Is.EqualTo(!release),"Only a stalled destination cycle with a clear safe return can release the short-retreat wait");
                if(!release)return;
                beneficiary.Search=null;beneficiary.Replan=0;
                for(int step=0;step<10800;step++)
                {
                    var before=new[]{owner.Position,beneficiary.Position};traffic.Tick(1f/60,false,1);Assert.That(Vector2.Distance(before[0],owner.Position),Is.LessThan(.4f));Assert.That(Vector2.Distance(before[1],beneficiary.Position),Is.LessThan(.4f));Assert.That(owner.CurrentBox.Overlaps(beneficiary.CurrentBox,.08f),Is.False);
                    if(Vector2.Distance(owner.Position,returnPoint)<.1f&&Vector2.Distance(beneficiary.Position,goal)<.1f&&Mathf.Abs(Mathf.DeltaAngle(owner.Yaw,270))<.1f&&Mathf.Abs(Mathf.DeltaAngle(beneficiary.Yaw,90))<.1f)break;
                }
                Assert.That(Vector2.Distance(owner.Position,returnPoint),Is.LessThan(.1f));Assert.That(Vector2.Distance(beneficiary.Position,goal),Is.LessThan(.1f));Assert.That(Mathf.Abs(Mathf.DeltaAngle(owner.Yaw,270)),Is.LessThan(.1f));Assert.That(Mathf.Abs(Mathf.DeltaAngle(beneficiary.Yaw,90)),Is.LessThan(.1f));Assert.That(owner.Raw,Is.EqualTo(returnPoint));Assert.That(beneficiary.Raw,Is.EqualTo(goal));
            }
            finally{Object.DestroyImmediate(frame);}
        }
    }
}
