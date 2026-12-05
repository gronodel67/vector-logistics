using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;
namespace VectorLogistics.Tests
{
    public sealed class InterruptedYieldRecoveryTests
    {
        [TestCase(true,true,true)][TestCase(false,true,false)][TestCase(true,false,false)]
        public void ACompletedLoanCanRecoverIfItsTemporaryRetreatBecomesOccupied(bool complete,bool dense,bool recover)
        {
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            void Set(PresentationTraffic.Agent a,string name,object value)=>typeof(PresentationTraffic.Agent).GetField(name,flags).SetValue(a,value);
            bool Short(PresentationTraffic.Agent a)=>(bool)typeof(PresentationTraffic.Agent).GetField("ShortRoadYield",flags).GetValue(a);
            bool Yielding(PresentationTraffic.Agent a)=>(bool)typeof(PresentationTraffic.Agent).GetField("RoadYield",flags).GetValue(a);
            var frame=new GameObject("Interrupted temporary retreat after fulfilled loan");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=dense};
            var roots=new[]{new GameObject("Yielding body A",typeof(VisualGeometry)),new GameObject("Yielding body B",typeof(VisualGeometry))};var starts=new[]{new Vector2(24.5f,65.08f),new Vector2(20,65.08f)};
            try
            {
                traffic.Begin();traffic.Road(new Vector3(0,0,64),new Vector3(100,0,64));
                for(int i=0;i<2;i++){roots[i].transform.SetParent(frame.transform,false);roots[i].GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));traffic.Bind(1+i,roots[i],new Vector3(starts[i].x,0,starts[i].y),Quaternion.Euler(0,270,0),false,false,false,8,pinnedRoute:true);}
                traffic.End(true);var actors=traffic.Agents.OrderBy(a=>a.Id).ToArray();var returns=new[]{starts[1],starts[0]};
                for(int i=0;i<2;i++)
                {
                    var a=actors[i];Assert.That(Vector2.Distance(a.Position,starts[i]),Is.LessThan(.001f));a.Raw=a.Anchor=a.Planned=returns[i];a.Goal=a.Position+Vector2.right*(i==0?-1:1);a.DesiredYaw=a.Yaw;a.Standing=false;a.Waiting=3;
                    Set(a,"RoadYield",true);Set(a,"ShortRoadYield",true);Set(a,"YieldOrigin",a.Position-Vector2.right*.5f);Set(a,"YieldSpot",a.Goal);Set(a,"YieldSpotYaw",a.Yaw);Set(a,"YieldReturn",returns[i]);Set(a,"YieldReturnYaw",270f);Set(a,"YieldBlocker",complete?999L+i:actors[1-i].Id);Set(a,"YieldBlockerOrigin",actors[1-i].Position);Set(a,"TerminalStop",true);
                    Assert.That(a.At(returns[i],270,0).Overlaps(actors[1-i].CurrentBox,.08f),Is.True,"The return is genuinely occupied by the other current body");
                }
                for(int i=0;i<2;i++)Assert.That(actors[i].At(actors[i].Goal,270,0).Overlaps(actors[1-i].CurrentBox,.08f),Is.True,"The unfinished temporary retreat really is occupied");
                Assert.That(actors[0].CurrentBox.Overlaps(actors[1].CurrentBox,.08f),Is.False);
                var paused=actors.Select(a=>a.Position).ToArray();traffic.Tick(1f/60,true,4);Assert.That(actors.Select(a=>a.Position).ToArray(),Is.EqualTo(paused));Assert.That(actors.All(Short),Is.True);
                if(!recover)
                {traffic.Tick(1f/60,false,1);Assert.That(actors.All(Short),Is.True,"An active promise or Legacy state must not be retired");Assert.That(actors.Select(a=>a.Raw).ToArray(),Is.EqualTo(returns));return;}
                for(int step=0;step<10800;step++)
                {
                    var before=actors.Select(a=>a.Position).ToArray();traffic.Tick(1f/60,false,1);
                    for(int i=0;i<2;i++)Assert.That(Vector2.Distance(before[i],actors[i].Position),Is.LessThan(.4f));Assert.That(actors[0].CurrentBox.Overlaps(actors[1].CurrentBox,.08f),Is.False,"Both bodies remain present and separate throughout recovery");
                    if(Enumerable.Range(0,2).All(i=>Vector2.Distance(actors[i].Position,returns[i])<.02f&&Mathf.Abs(Mathf.DeltaAngle(actors[i].Yaw,270))<.1f&&!Short(actors[i])&&!Yielding(actors[i])))break;
                }
                for(int i=0;i<2;i++){Assert.That(Vector2.Distance(actors[i].Position,returns[i]),Is.LessThan(.02f),"Original actual return goal "+actors[i].Id);Assert.That(Mathf.Abs(Mathf.DeltaAngle(actors[i].Yaw,270)),Is.LessThan(.1f));Assert.That(actors[i].Raw,Is.EqualTo(returns[i]));Assert.That(Short(actors[i]),Is.False);Assert.That(Yielding(actors[i]),Is.False);}
            }
            finally{Object.DestroyImmediate(frame);}
        }
    }
}
