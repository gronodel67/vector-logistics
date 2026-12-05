using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;
using Object = UnityEngine.Object;
namespace VectorLogistics.Tests
{
    public sealed class SpatialHashTests
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
        private sealed class Counted<T> : IEqualityComparer<T>
        {
            private readonly IEqualityComparer<T> inner;
            public long Comparisons;
            public Counted(IEqualityComparer<T> value) { inner = value; }
            public bool Equals(T a, T b) { Comparisons++; return inner.Equals(a, b); }
            public int GetHashCode(T value) { return inner.GetHashCode(value); }
        }
        private static IEqualityComparer<T> Comparer<T>(PresentationTraffic traffic, string field)
        {
            var index = typeof(PresentationTraffic).GetField(field, Flags).GetValue(traffic);
            return (IEqualityComparer<T>)index.GetType().GetProperty("Comparer").GetValue(index);
        }
        private static void VerifyLookups<T>(IEqualityComparer<T> comparer, T[] keys)
        {
            var hashes = new HashSet<int>();
            foreach (var key in keys) hashes.Add(comparer.GetHashCode(key));
            Assert.That(hashes.Count, Is.GreaterThanOrEqualTo(keys.Length * .99f),
                "Regular map coordinates must not collapse to a small hash range");
            var counted = new Counted<T>(comparer);
            var index = new Dictionary<T, int>(counted);
            for (int i = 0; i < keys.Length; i++) index.Add(keys[i], i);
            counted.Comparisons = 0;
            for (int repeat = 0; repeat < 4; repeat++)
                for (int i = keys.Length - 1; i >= 0; i--)
                    Assert.That(index[keys[i]], Is.EqualTo(i));
            Assert.That(index.Count, Is.EqualTo(keys.Length));
            Assert.That(counted.Comparisons, Is.LessThanOrEqualTo(keys.Length * 4L * 1.05),
                "Queries should not compare a chain of unrelated grid cells");
        }
        [TestCase("bins")]
        [TestCase("actorBins")]
        [TestCase("goalBins")]
        [TestCase("roadBins")]
        [TestCase("railBins")]
        public void CellIndicesKeepRegularMapLookupsBounded(string field)
        {
            var frame = new GameObject("Exact spatial cell keys");
            try
            {
                var traffic = new PresentationTraffic(frame.transform, _ => 0, _ => true)
                    { ContinuousActorReservations = true };
                var keys = new Vector2Int[4096];
                int index = 0;
                for (int y = 0; y < 64; y++)
                    for (int x = 0; x < 64; x++) keys[index++] = new Vector2Int(x, y);
                VerifyLookups(Comparer<Vector2Int>(traffic, field), keys);
            }
            finally { Object.DestroyImmediate(frame); }
        }
        [TestCase("phaseHeights")]
        [TestCase("roadDegree")]
        [TestCase("junctionOwners")]
        public void ExactPointIndicesKeepRegularMapLookupsBounded(string field)
        {
            var frame = new GameObject("Exact spatial point keys");
            try
            {
                var traffic = new PresentationTraffic(frame.transform, _ => 0, _ => true)
                    { ContinuousActorReservations = true };
                var keys = new Vector2[4096];
                int index = 0;
                for (int y = 0; y < 64; y++)
                    for (int x = 0; x < 64; x++) keys[index++] = new Vector2(x * 4, y * 4);
                VerifyLookups(Comparer<Vector2>(traffic, field), keys);
            }
            finally { Object.DestroyImmediate(frame); }
        }
        [Test]
        public void PointEqualityRetainsExactUnitySemanticsIncludingSpecialValues()
        {
            var frame = new GameObject("Exact point equality controls");
            try
            {
                var traffic = new PresentationTraffic(frame.transform, _ => 0, _ => true);
                var current = Comparer<Vector2>(traffic, "phaseHeights");
                var original = EqualityComparer<Vector2>.Default;
                var values = new[] { 0f, -0f, .0000001f, -.0000001f, 1f, -1f,
                    float.NaN, float.PositiveInfinity, float.NegativeInfinity, float.MaxValue };
                foreach (float x in values) foreach (float y in values)
                {
                    var a = new Vector2(x, y);
                    foreach (float dx in new[] { 0f, .0000001f, 1f })
                    {
                        var b = new Vector2(x + dx, y);
                        Assert.That(current.Equals(a, b), Is.EqualTo(original.Equals(a, b)));
                        if (original.Equals(a, b))
                            Assert.That(current.GetHashCode(a), Is.EqualTo(current.GetHashCode(b)));
                    }
                }
                Assert.That(current.Equals(new Vector2(1, 1), new Vector2(1.0000001f, 1)), Is.False,
                    "An approximate operator must never merge distinct coordinate keys");
            }
            finally { Object.DestroyImmediate(frame); }
        }
        [Test]
        public void CellEqualityRetainsNegativeAndExtremeCoordinateLookups()
        {
            var frame = new GameObject("Exact cell equality controls");
            try
            {
                var traffic = new PresentationTraffic(frame.transform, _ => 0, _ => true);
                var current = Comparer<Vector2Int>(traffic, "bins");
                var original = EqualityComparer<Vector2Int>.Default;
                var values = new[] { int.MinValue, -100000, -64, -1, 0, 1, 64, 100000, int.MaxValue };
                var index = new Dictionary<Vector2Int, int>(current);
                int count = 0;
                foreach (int x in values) foreach (int y in values) index.Add(new Vector2Int(x, y), count++);
                count = 0;
                foreach (int x in values) foreach (int y in values)
                {
                    var a = new Vector2Int(x, y);
                    Assert.That(index[a], Is.EqualTo(count++));
                    var b = new Vector2Int(unchecked(x + 1), y);
                    Assert.That(current.Equals(a, b), Is.EqualTo(original.Equals(a, b)));
                    Assert.That(current.Equals(a, a), Is.True);
                }
                Assert.That(index.Count, Is.EqualTo(values.Length * values.Length));
            }
            finally { Object.DestroyImmediate(frame); }
        }
    }
}
