using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class PendingTurnTests
    {
        private static IEnumerator BusySearch(){while(true)yield return null;}
        [Test]
        public void ALocallyClearUncommittedTurnStillReceivesACompleteBackoff()
        {
            var frame=new GameObject("Pending pose turn");
            var roots=new[]{new GameObject("Truck155",typeof(VisualGeometry)),new GameObject("Truck322",typeof(VisualGeometry))};
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            var ids=new long[]{155,322};var positions=new[]{new Vector3(17.1953f,0,62.6634f),new Vector3(13.9007f,0,65.9078f)};
            var angles=new[]{-45f,126.625534f};
            try
            {
                traffic.Begin();traffic.Road(new Vector3(16,0,40),new Vector3(16,0,64));traffic.Road(new Vector3(16,0,64),new Vector3(16,0,88));
                traffic.Road(new Vector3(0,0,64),new Vector3(16,0,64));traffic.Road(new Vector3(16,0,64),new Vector3(32,0,64));
                for(int i=0;i<2;i++)
                {
                    roots[i].transform.SetParent(frame.transform,false);
                    roots[i].GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
                    traffic.Bind(ids[i],roots[i],positions[i],Quaternion.Euler(0,angles[i],0),false,false,false,i==0?8:0,pinnedRoute:true);
                }
                traffic.End(true);traffic.ReserveRoadEntry(331,new Vector3(16,0,76),existing:true,roadAxis:Vector3.forward);
                // This actor already holds its station admission. That bypasses
                // the extra braking envelope while complete body sweeps remain.
                traffic.ReserveRoadEntry(155,new Vector3(16,0,44),existing:true,roadAxis:Vector3.forward);
                traffic.UpdatePinnedGoal(155,new Vector3(14.08f,0,65.08f),Quaternion.Euler(0,270,0),8,false);
                traffic.UpdatePinnedGoal(322,new Vector3(17.92f,0,62.92f),Quaternion.Euler(0,90,0),0,false);
                var actor=traffic.Agents.Single(a=>a.Id==155);actor.Search=BusySearch();actor.Detour=true;actor.Planned=actor.Raw;actor.Waiting=20;
                var before=actor.Position;traffic.Tick(1f/60,false,1);
                Assert.That(actor.Path,Is.Not.Empty,"A free first fraction cannot suppress backoff while the pose turn is still uncommitted");
                Assert.That(actor.Search,Is.Null);Assert.That(actor.Position,Is.EqualTo(before));
                Assert.That(actor.Raw,Is.EqualTo(new Vector2(14.08f,65.08f)));
                Assert.That(actor.CurrentBox.Overlaps(traffic.Agents.Single(a=>a.Id==322).CurrentBox),Is.False);
            }
            finally{Object.DestroyImmediate(frame);}
        }
    }
}
