using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class PinnedQueueProgressTests
    {
        [Test]
        public void PendingSearchDoesNotReserveTheWholeClearStraightCorridor()
        {
            var frame=new GameObject("Straight queue progress");
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var trucks=new[]{new GameObject("Follower",typeof(VisualGeometry)),new GameObject("Distant stopped truck",typeof(VisualGeometry))};
            try
            {
                traffic.Begin();traffic.Road(new Vector3(0,0,20),new Vector3(128,0,20));
                for(int i=0;i<2;i++)
                {
                    trucks[i].transform.SetParent(frame.transform,false);
                    trucks[i].GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
                    traffic.Bind(i+1,trucks[i],new Vector3(i==0?20:60,0,20),Quaternion.Euler(0,90,0),false,false,i==1,8,pinnedRoute:true);
                }
                traffic.End(true);traffic.UpdatePinnedGoal(1,new Vector3(100,0,20),Quaternion.Euler(0,90,0),8,false);
                var follower=traffic.Agents.Single(a=>a.Id==1);
                // A blocker can move away while this real dynamic search is
                // pending. Its distant body still occupies the merged segment.
                typeof(PresentationTraffic).GetMethod("Plan",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(traffic,new object[]{follower,true});
                Assert.That(follower.Search,Is.Not.Null);
                traffic.Tick(1f/60,false,1);
                Assert.That(follower.Position.x,Is.GreaterThan(20.1f),"A verified local step must not wait for all eighty metres to be empty");
                Assert.That(follower.Position.x,Is.LessThan(20.4f));
                Assert.That(follower.Raw,Is.EqualTo(new Vector2(100,20)));
                var other=traffic.Agents.Single(a=>a.Id==2);
                Assert.That(follower.CurrentBox.Overlaps(other.CurrentBox),Is.False);
                Assert.That(traffic.StaticFree(follower),Is.True);
            }
            finally{Object.DestroyImmediate(frame);}
        }
    }
}
