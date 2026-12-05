using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;
using Object=UnityEngine.Object;
namespace VectorLogistics.Tests
{
    public sealed class SpatialQueryTests
    {
        private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
        private static T Field<T>(PresentationTraffic t,string n)=>(T)typeof(PresentationTraffic).GetField(n,Flags).GetValue(t);
        private static readonly MethodInfo Index=typeof(PresentationTraffic).GetMethod("IndexAgent",Flags),Nearby=typeof(PresentationTraffic).GetMethod("NearbyActors",Flags),Distance=typeof(PresentationTraffic).GetMethod("RoadDistance",Flags);
        private static PresentationTraffic.Agent Add(PresentationTraffic t,long id,Vector2 p)
        {
            var a=new PresentationTraffic.Agent{Id=id,Body=new Bounds(new Vector3(0,1.15f,-.1f),new Vector3(1.98f,2.3f,3.5f)),Position=p,Raw=p,Goal=p,Fresh=false};a.CurrentBox=a.At(p,0,0);Field<Dictionary<long,PresentationTraffic.Agent>>(t,"agents").Add(id,a);Field<List<PresentationTraffic.Agent>>(t,"ordered").Add(a);Index.Invoke(t,new object[]{a});return a;
        }
        private static IEnumerable<PresentationTraffic.Agent> Query(PresentationTraffic t,Vector2 min,Vector2 max)=>(IEnumerable<PresentationTraffic.Agent>)Nearby.Invoke(t,new object[]{min,max});
        [TestCase(true,1)][TestCase(false,4)]
        public void ABodySpanningFourBucketsKeepsItsMembershipAfterReindexing(bool dense,int expected)
        {
            var frame=new GameObject("Four actor buckets");var t=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=dense};
            try
            {
                t.Begin();var a=Add(t,101,new Vector2(8,8));var hits=Query(t,Vector2.zero,new Vector2(15.9f,15.9f)).ToArray();Assert.That(hits.All(x=>x==a),Is.True);Assert.That(hits.Length,Is.EqualTo(expected),"M2 should not repeat one physical body for all four buckets");
                a.Position=new Vector2(24,24);a.CurrentBox=a.At(a.Position,0,0);Index.Invoke(t,new object[]{a});Assert.That(Query(t,Vector2.zero,new Vector2(15.9f,15.9f)),Is.Empty);
                hits=Query(t,new Vector2(18,18),new Vector2(30,30)).ToArray();Assert.That(hits.Length,Is.EqualTo(expected));Assert.That(hits.All(x=>x==a),Is.True);
            }
            finally{Object.DestroyImmediate(frame);}
        }
        [TestCase(true)][TestCase(false)]
        public void ANestedQueryCannotMakeTheOuterQueryLoseAnyActor(bool dense)
        {
            var frame=new GameObject("Nested actor queries");var t=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=dense};
            try
            {
                t.Begin();Add(t,101,new Vector2(8,8));Add(t,102,new Vector2(24,8));var outer=Query(t,Vector2.zero,new Vector2(32,16)).GetEnumerator();var ids=new List<long>();
                try{Assert.That(outer.MoveNext(),Is.True);ids.Add(outer.Current.Id);Assert.That(Query(t,Vector2.zero,new Vector2(32,16)).Select(a=>a.Id).Distinct().ToArray(),Is.EqualTo(new long[]{101,102}));while(outer.MoveNext())ids.Add(outer.Current.Id);}
                finally{outer.Dispose();}
                Assert.That(ids.Distinct().ToArray(),Is.EqualTo(new long[]{101,102}),"An inner stamp may cause another outer visit, but must never remove an actor");
            }
            finally{Object.DestroyImmediate(frame);}
        }
        [TestCase(true,false)][TestCase(false,true)]
        public void SwitchingModesDuringEnumerationCannotLoseAnActor(bool initial,bool next)
        {
            var frame=new GameObject("Mode change inside spatial query");var t=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=initial};
            try
            {
                t.Begin();Add(t,101,new Vector2(8,8));Add(t,102,new Vector2(24,8));var iterator=Query(t,Vector2.zero,new Vector2(32,16)).GetEnumerator();var ids=new List<long>();
                try{Assert.That(iterator.MoveNext(),Is.True);ids.Add(iterator.Current.Id);t.ContinuousActorReservations=next;while(iterator.MoveNext())ids.Add(iterator.Current.Id);}
                finally{iterator.Dispose();}
                Assert.That(ids.Distinct().ToArray(),Is.EqualTo(new long[]{101,102}));
            }
            finally{Object.DestroyImmediate(frame);}
        }
        [TestCase(true,1)][TestCase(false,2)]
        public void OnlyExactSameDirectionRoadDuplicatesAreRemovedAndBeginResetsTheIndex(bool dense,int expected)
        {
            var frame=new GameObject("Exact road identity");var t=new PresentationTraffic(frame.transform,_=>0,_=>true){ContinuousActorReservations=dense};
            try
            {
                var first=new Vector3(4,0,8);var last=new Vector3(12,0,8);var points=new[]{new Vector2(4,9.08f),new Vector2(8,5.45f),new Vector2(16,8)};
                t.Begin();t.Road(first,last);var before=points.Select(p=>(float)Distance.Invoke(t,new object[]{p})).ToArray();t.Road(first,last);
                Assert.That(points.Select(p=>(float)Distance.Invoke(t,new object[]{p})).ToArray(),Is.EqualTo(before));Assert.That(Field<List<Vector2[]>>(t,"roads").Count,Is.EqualTo(expected),"M2 keeps a single exact first occurrence");
                t.Road(first,last+new Vector3(0,0,.00001f));Assert.That(Field<List<Vector2[]>>(t,"roads").Count,Is.EqualTo(expected+1),"Nearby float geometry must not be quantized away");
                t.Road(last,first);Assert.That(Field<List<Vector2[]>>(t,"roads").Count,Is.EqualTo(expected+2),"Reverse arithmetic/direction remains a distinct original input");
                t.Begin();Assert.That(Field<List<Vector2[]>>(t,"roads"),Is.Empty);t.Road(first,last);Assert.That(Field<List<Vector2[]>>(t,"roads").Count,Is.EqualTo(1));Assert.That(points.Select(p=>(float)Distance.Invoke(t,new object[]{p})).ToArray(),Is.EqualTo(before));
            }
            finally{Object.DestroyImmediate(frame);}
        }
    }
}
