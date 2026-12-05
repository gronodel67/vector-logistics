using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class WalkingProgressTests
    {
        [UnityTest]
        public IEnumerator CoarseHintLoopFallsBackToTheCompleteWalkingRoute()=>ReturnAroundWall(false);
        [UnityTest]
        public IEnumerator TownCoarseHintLoopFallsBackToTheCompleteWalkingRoute()=>ReturnAroundWall(true);
        private IEnumerator ReturnAroundWall(bool continuous)
        {
            var frame=new GameObject("Walking guide loop");
            var person=new GameObject("Walker",typeof(VisualGeometry));person.transform.SetParent(frame.transform,false);
            person.GetComponent<VisualGeometry>().Body=new Bounds(Vector3.up,new Vector3(1,2,1));
            // A coarse cell guide can point away from a visual obstacle without
            // finding its end. Repeated short legs must still reach the real goal.
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true,pedestrianHint:(from,to)=>from+Vector2.up*4){ContinuousActorReservations=continuous};
            void Bind(Vector3 target,bool snap){traffic.Begin();traffic.Solid(new Bounds(new Vector3(20,1,25),new Vector3(12,2,1)),90);traffic.Bind(1,person,target,Quaternion.identity,true,false,true,4,coherentWalk:true);traffic.End(snap);}
            try
            {
                Bind(new Vector3(20,0,40),true);Bind(new Vector3(20,0,10),false);
                var actor=traffic.Agents.Single();var target=actor.Raw;
                for(int frameIndex=0;frameIndex<3000&&Vector2.Distance(actor.Position,target)>.1f;frameIndex++)
                {
                    var previous=actor.Position;traffic.Tick(1f/60,false,1);
                    Assert.That(Vector2.Distance(previous,actor.Position),Is.LessThan(.3f));
                    Assert.That(traffic.StaticFree(actor),Is.True);
                    if(frameIndex%60==0)yield return null;
                }
                Assert.That(Vector2.Distance(actor.Position,target),Is.LessThan(.1f),"Short visible legs must not repeat a route with no progress to the real destination");
                Assert.That(actor.Raw,Is.EqualTo(target));
            }
            finally{Object.DestroyImmediate(frame);}
        }
    }
}
