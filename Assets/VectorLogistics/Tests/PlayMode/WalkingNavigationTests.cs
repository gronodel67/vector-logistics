using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class WalkingNavigationTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void CommittedWalkingDetourSurvivesAClearLocalLookahead(bool destinationAdvanced)
        {
            var frame=new GameObject("Committed walking detour");var person=new GameObject("Walker",typeof(VisualGeometry));person.transform.SetParent(frame.transform,false);
            person.GetComponent<VisualGeometry>().Body=new Bounds(Vector3.up,new Vector3(1,2,1));
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true);
            void Bind(Vector3 target,bool snap){traffic.Begin();traffic.Solid(new Bounds(new Vector3(40,1,22.5f),new Vector3(2,2,35)),90);traffic.Bind(1,person,target,Quaternion.identity,true,false,false,4,coherentWalk:true);traffic.End(snap);}
            try
            {
                Bind(new Vector3(20,0,20),true);Bind(new Vector3(100,0,20),false);
                var actor=System.Linq.Enumerable.Single(traffic.Agents);actor.Planned=new Vector2(destinationAdvanced?104:100,20);
                actor.Path.Add(new PresentationTraffic.Waypoint{Position=new Vector2(20,44),Yaw=0});
                actor.Path.Add(new PresentationTraffic.Waypoint{Position=new Vector2(50,44),Yaw=90});
                actor.Path.Add(new PresentationTraffic.Waypoint{Position=new Vector2(50,20),Yaw=180});
                actor.Path.Add(new PresentationTraffic.Waypoint{Position=new Vector2(destinationAdvanced?104:100,20),Yaw=90});
                traffic.Tick(1f/60,false,1);
                Assert.That(actor.Path.Count,Is.Positive,"A clear short horizon does not replace the verified complete detour");
                Assert.That(actor.Position.x,Is.EqualTo(20).Within(.0001f));Assert.That(actor.Position.y,Is.GreaterThan(20));
            }
            finally{Object.DestroyImmediate(frame);}
        }
        [Test]
        public void ReassignedStandingGoalCancelsItsUnfinishedSearch()
        {
            var frame=new GameObject("Reassigned waiting goal");var person=new GameObject("Walker",typeof(VisualGeometry));person.transform.SetParent(frame.transform,false);
            person.GetComponent<VisualGeometry>().Body=new Bounds(Vector3.up,new Vector3(1,2,1));
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true);
            try
            {
                traffic.Begin();traffic.Bind(1,person,new Vector3(4,0,4),Quaternion.identity,true,false,true,4,coherentWalk:true);traffic.End(true);
                traffic.Begin();traffic.Bind(1,person,new Vector3(150,0,4),Quaternion.identity,true,false,true,4,coherentWalk:true);traffic.End(false);
                var actor=System.Linq.Enumerable.Single(traffic.Agents);var position=actor.Position;
                typeof(PresentationTraffic).GetMethod("Plan",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(traffic,new object[]{actor,false});
                Assert.That(actor.Search,Is.Not.Null);actor.Goal=new Vector2(100,4);traffic.End(false);
                Assert.That(actor.Search,Is.Null,"The old waiting position may now be occupied");
                Assert.That(actor.Goal,Is.EqualTo(new Vector2(100,4)));Assert.That(actor.Raw,Is.EqualTo(new Vector2(150,4)));
                Assert.That(actor.Position,Is.EqualTo(position));
            }
            finally{Object.DestroyImmediate(frame);}
        }
        [TestCase(false)]
        [TestCase(true)]
        public void UnfinishedWalkingSearchIsCancelledWhenItsDestinationChanges(bool walkEnds)
        {
            var frame=new GameObject("Superseded pedestrian search");
            var person=new GameObject("Walker",typeof(VisualGeometry));person.transform.SetParent(frame.transform,false);
            person.GetComponent<VisualGeometry>().Body=new Bounds(Vector3.up,new Vector3(1,2,1));
            var traffic=new PresentationTraffic(frame.transform,_=>0,_=>true);
            void Bind(Vector3 target,bool standing,bool snap)
            {traffic.Begin();traffic.Bind(1,person,target,Quaternion.identity,true,false,standing,4,coherentWalk:true);traffic.End(snap);}
            try
            {
                Bind(new Vector3(4,0,4),false,true);Bind(new Vector3(150,0,4),false,false);
                var actor=System.Linq.Enumerable.Single(traffic.Agents);var position=actor.Position;
                typeof(PresentationTraffic).GetMethod("Plan",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(traffic,new object[]{actor,false});
                Assert.That(actor.Search,Is.Not.Null,"The old destination must have a pending real search");
                var target=new Vector3(walkEnds?150:100,0,4);
                Bind(target,walkEnds,false);
                Assert.That(actor.Search,Is.Null,"A pending search must not retain an obsolete destination");
                Assert.That(actor.Position,Is.EqualTo(position),"Cancelling a search must not move the worker");
                Assert.That(actor.Raw,Is.EqualTo(new Vector2(target.x,target.z)));
            }
            finally{Object.DestroyImmediate(frame);}
        }
    }
}
