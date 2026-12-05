using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class RailAdmissionTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void RailAdmissionProtectsTheWalkingSweepAndRespectsHeight(bool raised)
        {
            var frame=new GameObject("Rail admission geometry");var walker=new GameObject("Walker",typeof(VisualGeometry));walker.transform.SetParent(frame.transform,false);
            walker.GetComponent<VisualGeometry>().Body=new Bounds(Vector3.up,new Vector3(1,2,1));
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            try
            {
                traffic.Begin();traffic.Bind(1,walker,new Vector3(20,0,20),Quaternion.identity,true,false,false,4,coherentWalk:true,trackWalking:true);traffic.End(true);
                traffic.UpdatePinnedGoal(1,new Vector3(20,0,24),Quaternion.identity,4,false);traffic.Tick(.05f,false,1);
                var proposed=raised?new Bounds(new Vector3(20,10,20),Vector3.one*2):new Bounds(new Vector3(20,1,19.35f),new Vector3(.1f,2,.1f));
                Assert.That(traffic.Vacant(proposed),Is.EqualTo(raised),raised?"A train above the worker has a distinct vertical interval":"The worker's previous body position remains reserved during the visual step");
            }
            finally{Object.DestroyImmediate(frame);}
        }
    }
}
