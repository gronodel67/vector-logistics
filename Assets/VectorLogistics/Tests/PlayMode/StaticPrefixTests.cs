using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;

namespace VectorLogistics.Tests
{
    public sealed class StaticPrefixTests
    {
        private static Bounds Obstacle(float x,float width=2)=>new Bounds(new Vector3(x,1.5f,20),new Vector3(width,3,2));
        private static bool Free(PresentationTraffic traffic,float x)
            =>traffic.StaticFree(new PresentationTraffic.Agent{Id=100,Position=new Vector2(x,20),Body=new Bounds(new Vector3(0,1,0),Vector3.one)});
        private static PresentationTraffic.Box[] Nearby(PresentationTraffic traffic,float x)
            =>((IEnumerable<PresentationTraffic.Box>)typeof(PresentationTraffic).GetMethod("NearbySolids",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(traffic,new object[]{new Vector2(x-.6f,19.4f),new Vector2(x+.6f,20.6f)})).ToArray();

        [TestCase(true)]
        [TestCase(false)]
        public void StaticQueriesSeeOnlyTheCurrentPrefixAndFreshMetadata(bool dense)
        {
            var frame=new GameObject("Static prefix control");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=dense};
            try
            {
                traffic.Begin();traffic.Solid(Obstacle(20),10);traffic.Solid(Obstacle(40),20);traffic.End(false);
                Assert.That(Free(traffic,20),Is.False);Assert.That(Free(traffic,40),Is.False);
                traffic.Begin();Assert.That(Free(traffic,20),Is.True);Assert.That(Free(traffic,40),Is.True);Assert.That(Nearby(traffic,40),Is.Empty);
                traffic.Solid(Obstacle(20),10);Assert.That(Free(traffic,20),Is.False);Assert.That(Free(traffic,40),Is.True);Assert.That(Nearby(traffic,40),Is.Empty,"The preceding frame's unfinished suffix must not participate in a prefix query");
                traffic.Solid(Obstacle(40),20);Assert.That(Free(traffic,40),Is.False);traffic.End(false);
                traffic.Begin();traffic.Solid(Obstacle(20),11,true);Assert.That(Nearby(traffic,20),Is.Not.Empty);Assert.That(Nearby(traffic,20).All(b=>b.Owner==11&&b.Reservation),Is.True);Assert.That(Free(traffic,40),Is.True);traffic.End(false);
                traffic.Begin();traffic.Solid(Obstacle(20),11,false);Assert.That(Nearby(traffic,20),Is.Not.Empty);Assert.That(Nearby(traffic,20).All(b=>b.Owner==11&&!b.Reservation),Is.True);traffic.Solid(Obstacle(60),30);Assert.That(Free(traffic,40),Is.True);Assert.That(Free(traffic,60),Is.False);traffic.End(false);
                traffic.Begin();traffic.Solid(Obstacle(20,4),11,false);Assert.That(Free(traffic,22.2f),Is.False,"A changed footprint must update the binned shape too");Assert.That(Free(traffic,60),Is.True);traffic.End(false);
                traffic.Begin();traffic.End(false);Assert.That(Free(traffic,20),Is.True);Assert.That(Nearby(traffic,20),Is.Empty);
                traffic.Begin();traffic.Solid(Obstacle(40),40);traffic.End(false);Assert.That(Free(traffic,20),Is.True);Assert.That(Free(traffic,40),Is.False);Assert.That(Nearby(traffic,40).Select(b=>b.Owner).Distinct().ToArray(),Is.EqualTo(new long[]{40}));
            }
            finally{Object.DestroyImmediate(frame);}
        }

        [Test]
        public void APartialStaticPrefixCanSwitchToLegacyAndBackWithoutRetainingAnOldObstacle()
        {
            var frame=new GameObject("Static mode switch control");var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=true};
            try
            {
                traffic.Begin();traffic.Solid(Obstacle(20),10);traffic.Solid(Obstacle(40),20);traffic.End(false);
                traffic.Begin();traffic.Solid(Obstacle(20),10);traffic.ContinuousActorReservations=false;
                Assert.That(Free(traffic,40),Is.True);Assert.That(Nearby(traffic,40),Is.Empty);
                traffic.End(false);traffic.Begin();traffic.Solid(Obstacle(60),30);traffic.End(false);Assert.That(Free(traffic,20),Is.True);Assert.That(Free(traffic,60),Is.False);
                traffic.ContinuousActorReservations=true;traffic.Begin();traffic.Solid(Obstacle(60),30);traffic.End(false);Assert.That(Free(traffic,20),Is.True);Assert.That(Free(traffic,60),Is.False);
            }
            finally{Object.DestroyImmediate(frame);}
        }
    }
}
