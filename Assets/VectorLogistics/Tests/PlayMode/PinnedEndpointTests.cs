using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class PinnedEndpointTests
    {
        [UnityTest]
        public IEnumerator RoundedStationApproachReachesItsPoseWithoutEnteringThePost()
        {
            var frame=new GameObject("Rounded station approach");
            var truck=new GameObject("Truck",typeof(VisualGeometry));truck.transform.SetParent(frame.transform,false);
            truck.GetComponent<VisualGeometry>().Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f));
            var traffic=new PresentationTraffic(frame.transform,_=>2,_=>true){ContinuousActorReservations=true};
            var target=new Vector3(17.08f,2,77.0101f);
            try
            {
                traffic.Begin();traffic.Road(new Vector3(16,0,64),new Vector3(16,0,80));
                traffic.Solid(new Bounds(new Vector3(17.6f,3.52f,78.8f),new Vector3(.18f,2.7f,.18f)),39);
                traffic.Bind(155,truck,new Vector3(17.08f,2,65.92f),Quaternion.Euler(0,1.33391356f,0),false,false,false,8,pinnedRoute:true);traffic.End(true);
                var actor=traffic.Agents.Single();
                for(int step=0;step<3600;step++)
                {
                    var previous=truck.transform.position;traffic.UpdatePinnedGoal(155,target,Quaternion.identity,8,false);
                    traffic.Tick(1f/60,false,1);
                    Assert.That(Vector3.Distance(previous,truck.transform.position),Is.LessThan(.4f));
                    Assert.That(traffic.StaticFree(actor),Is.True,"The complete body keeps the navigation margin to the post");
                    if(step%60==0)yield return null;
                    if(Vector3.Distance(truck.transform.position,target)<.02f&&Quaternion.Angle(truck.transform.rotation,Quaternion.identity)<.5f)break;
                }
                Assert.That(Vector3.Distance(truck.transform.position,target),Is.LessThan(.02f));
                Assert.That(Quaternion.Angle(truck.transform.rotation,Quaternion.identity),Is.LessThan(.5f));
                Assert.That(actor.Raw,Is.EqualTo(new Vector2(target.x,target.z)),"The queued source pose remains exact");
            }
            finally{Object.Destroy(frame);}
        }
    }
}
