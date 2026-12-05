using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Core;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class GeometryReuseTests
    {
        [Test]
        public void BodyPoseTracksBoundsYawPositionAndGroundIndependently()
        {
            var a=new PresentationTraffic.Agent{Id=7,Body=new Bounds(new Vector3(.2f,1,.7f),new Vector3(2,2,4))};
            var first=a.BodyAt(new Vector2(10,10),0,0);Assert.That(first.Center.x,Is.EqualTo(10.2f).Within(.00001f));Assert.That(first.Center.y,Is.EqualTo(10.7f).Within(.00001f));
            var translated=a.BodyAt(new Vector2(20,30),0,3);Assert.That(translated.Center.x,Is.EqualTo(20.2f).Within(.00001f));Assert.That(translated.Center.y,Is.EqualTo(30.7f).Within(.00001f));
            Assert.That(translated.Bottom,Is.EqualTo(3.23f).Within(.00001f));Assert.That(translated.Top,Is.EqualTo(5).Within(.00001f));
            var turned=a.BodyAt(new Vector2(20,30),90,3);Assert.That(turned.Center.x,Is.EqualTo(20.7f).Within(.00001f));Assert.That(turned.Center.y,Is.EqualTo(29.8f).Within(.00001f));
            Assert.That(Vector2.Distance(turned.Right,Vector2.down),Is.LessThan(.00001f));
            a.Body=new Bounds(new Vector3(.5f,2,-.4f),new Vector3(4,4,6));
            var resized=a.BodyAt(new Vector2(20,30),90,4);Assert.That(resized.Center.x,Is.EqualTo(19.6f).Within(.00001f));Assert.That(resized.Center.y,Is.EqualTo(29.5f).Within(.00001f));
            Assert.That(resized.Half,Is.EqualTo(new Vector2(2,3)));Assert.That(resized.Bottom,Is.EqualTo(4.23f).Within(.00001f));Assert.That(resized.Top,Is.EqualTo(8));
            Assert.That(resized.Owner,Is.EqualTo(7));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AnIndependentObstacleStaysInPlaceWhenTheWorldFrameChanges(bool town)
        {
            var frame=new GameObject("Geometry frame",typeof(WorldView));var obstacle=new GameObject("Independent obstacle",typeof(VisualGeometry));
            var world=frame.GetComponent<WorldView>();var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=town};
            var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            typeof(WorldView).GetField("state",flags).SetValue(world,new GameState{Town=town?new TownState():null});
            typeof(WorldView).GetField("traffic",flags).SetValue(world,traffic);
            var reserve=typeof(WorldView).GetMethod("ReserveSolids",flags);var geometry=obstacle.GetComponent<VisualGeometry>();
            geometry.Solids=new[]{new Bounds(Vector3.up,new Vector3(2,2,2))};obstacle.transform.position=new Vector3(20,0,20);
            bool Free(Vector3 at)
            {
                var p=frame.transform.InverseTransformPoint(at);var actor=new PresentationTraffic.Agent{Id=999,Position=new Vector2(p.x,p.z),Body=new Bounds(Vector3.up*.5f,Vector3.one*.5f)};
                actor.CurrentBox=actor.At(actor.Position,0,0);return traffic.StaticFree(actor);
            }
            void Add(long owner,bool reservation)
            {traffic.Begin();reserve.Invoke(world,new object[]{geometry,geometry.Solids,null,owner,reservation});}
            try
            {
                Add(111,false);Assert.That(Free(new Vector3(20,0,20)),Is.False);Assert.That(Free(new Vector3(32,0,20)),Is.True);
                var matrix=obstacle.transform.localToWorldMatrix;
                frame.transform.SetPositionAndRotation(new Vector3(20,0,12),Quaternion.Euler(0,90,0));
                Assert.That(obstacle.transform.localToWorldMatrix,Is.EqualTo(matrix),"The mesh matrix stays unchanged; only its navigation frame changes");
                Add(222,false);Assert.That(Free(new Vector3(20,0,20)),Is.False);Assert.That(Free(new Vector3(32,0,20)),Is.True);
                Add(333,true);var boxes=traffic.NavigationGeometry();Assert.That(boxes.Length,Is.EqualTo(1));
                var item=boxes.Single();Assert.That((long)item.GetType().GetProperty("Owner").GetValue(item),Is.EqualTo(333));
                Assert.That((bool)item.GetType().GetProperty("Reservation").GetValue(item),Is.True,"Ownership and plot status are current even when geometry is reused");
            }
            finally{Object.DestroyImmediate(obstacle);Object.DestroyImmediate(frame);}
        }
    }
}
