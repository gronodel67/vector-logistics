using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class LogicalArrivalWalkerTests
    {
        private static IEnumerator BusyPlanner(){while(true)yield return null;}
        [UnityTest]
        public IEnumerator ALogicallyArrivedButVisuallyWaitingWalkerYieldsAndAllBodiesReachTheirTargets()
        {
            var frame=new GameObject("Recorded reverse conflict under overhangs");
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var ids=new long[]{325,331,1884};
            var starts=new[]{new Vector3(14.92f,0,73.1507f),new Vector3(12.0607f,0,75.9f),new Vector3(9.3669f,0,75.4127f)};
            var roots=ids.Select(id=>new GameObject("Body "+id,typeof(VisualGeometry))).ToArray();
            var ceilings=new[]{new PresentationTraffic.Box{Center=new Vector2(6,60),Half=new Vector2(5.5f,14.8f),Bottom=2.1f,Top=3.1f},
                new PresentationTraffic.Box{Center=new Vector2(6,90),Half=new Vector2(5.5f,13),Bottom=2.1f,Top=3.1f}};
            try
            {
                traffic.Begin();traffic.Road(new Vector3(0,0,80),new Vector3(40,0,80));
                foreach(var c in ceilings)traffic.Solid(new Bounds(new Vector3(c.Center.x,(c.Bottom+c.Top)/2,c.Center.y),new Vector3(c.Half.x*2,c.Top-c.Bottom,c.Half.y*2)),900);
                for(int i=0;i<3;i++)
                {
                    roots[i].transform.SetParent(frame.transform,false);
                    roots[i].transform.position=starts[i];
                    roots[i].GetComponent<VisualGeometry>().Body=i==2?new Bounds(new Vector3(0,1.01f,0),new Vector3(1.04f,2.02f,1.025f)):
                        new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
                    var initialGoal=i==1?new Vector3(14.92f,0,75.9f):starts[i];
                    traffic.Bind(ids[i],roots[i],initialGoal,Quaternion.Euler(0,i==0?180:90,0),i==2,false,i==0,i==2?4:8,
                        designatedBay:i==0,pinnedRoute:i<2,coherentWalk:i==2,trackWalking:i==2,preserveSpawn:i==1);
                }
                traffic.End(false);var actors=ids.Select(id=>traffic.Agents.Single(a=>a.Id==id)).ToArray();
                for(int i=0;i<3;i++)Assert.That(Vector3.Distance(roots[i].transform.position,starts[i]),Is.LessThan(.001f),"The recorded starting pose must be preserved");
                traffic.UpdatePinnedGoal(331,new Vector3(14.92f,0,75.9f),Quaternion.Euler(0,180,0),8,false);
                var driver=actors[1];var walker=actors[2];walker.Raw=walker.Goal=walker.Anchor=new Vector2(25,75.4127f);
                driver.Planned=driver.Raw;driver.Search=BusyPlanner();driver.Detour=true;driver.Waiting=9;
                walker.Planned=walker.Raw;walker.Search=BusyPlanner();walker.Waiting=2;
                // Core already ended the walk, while this physical body is still queued.
                walker.Standing=true;var walkingField=typeof(PresentationTraffic.Agent).GetField("TrackWalking",BindingFlags.Instance|BindingFlags.NonPublic);walkingField.SetValue(walker,false);var raw=walker.Raw;traffic.Tick(1f/60,false,1);
                Assert.That(walker.YieldTime,Is.GreaterThan(0),"A statically clear proposed reverse must ask its actual waiting walking blocker to move aside");
                Assert.That(walker.Raw,Is.EqualTo(raw));Assert.That(walker.Standing,Is.True);Assert.That((bool)walkingField.GetValue(walker),Is.False);
                bool released=false;
                for(int step=0;step<3600;step++)
                {
                    var before=actors.Select(a=>a.Position).ToArray();
                    if(!released&&driver.Position.x<10.5f)
                    {
                        released=true;traffic.UpdatePinnedGoal(325,new Vector3(14.92f,0,68.23f),Quaternion.Euler(0,180,0),8,false);
                    }
                    traffic.Tick(1f/60,false,1);
                    for(int i=0;i<3;i++)
                    {
                        Assert.That(Vector2.Distance(before[i],actors[i].Position),Is.LessThan(.4f));
                        foreach(var c in ceilings)Assert.That(actors[i].CurrentBox.Overlaps(c,.05f),Is.False);
                        for(int j=i+1;j<3;j++)Assert.That(actors[i].CurrentBox.Overlaps(actors[j].CurrentBox,.08f),Is.False);
                    }
                    if(step%60==0)yield return null;
                    if(released&&actors.All(a=>Vector2.Distance(a.Position,a.Raw)<.1f&&a.YieldTime<=0)&&Mathf.Abs(Mathf.DeltaAngle(driver.Yaw,180))<.1f)break;
                }
                Assert.That(released,Is.True,"The driver must physically reverse before the leading body departs");
                foreach(var a in actors)Assert.That(Vector2.Distance(a.Position,a.Raw),Is.LessThan(.1f));
                Assert.That(Mathf.Abs(Mathf.DeltaAngle(driver.Yaw,180)),Is.LessThan(.1f));Assert.That(walker.YieldTime,Is.Zero);
                Assert.That(walker.Raw,Is.EqualTo(raw));Assert.That(walker.Standing,Is.True);Assert.That((bool)walkingField.GetValue(walker),Is.False);
            }
            finally{Object.Destroy(frame);}
        }
    }
}
