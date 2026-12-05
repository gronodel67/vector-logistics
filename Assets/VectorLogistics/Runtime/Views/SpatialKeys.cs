using System.Collections.Generic;
using UnityEngine;
namespace VectorLogistics.Runtime
{
    // Exact equality is identical to Unity's vector keys. Only bucket distribution
    // changes; no coordinates, tolerances or traversal order are transformed.
    internal static class SpatialKeys
    {
        internal static readonly IEqualityComparer<Vector2Int> Cells = new CellComparer();
        internal static readonly IEqualityComparer<Vector2> Points = new PointComparer();
        private sealed class CellComparer : IEqualityComparer<Vector2Int>
        {
            public bool Equals(Vector2Int a, Vector2Int b) { return a.Equals(b); }
            public int GetHashCode(Vector2Int value)
            {
                unchecked { return value.x * 73856093 ^ value.y * 19349663; }
            }
        }
        private sealed class PointComparer : IEqualityComparer<Vector2>
        {
            public bool Equals(Vector2 a, Vector2 b) { return a.Equals(b); }
            public int GetHashCode(Vector2 value)
            {
                // Single.GetHashCode preserves equal zero/NaN representations.
                // Mix both axes before the final avalanche instead of shifting
                // the original float bits by two, which aliases regular grids.
                unchecked
                {
                    uint hash = (uint)value.x.GetHashCode() * 0x9e3779b9u;
                    hash = (hash << 13) | (hash >> 19);
                    hash ^= (uint)value.y.GetHashCode() * 0x85ebca77u;
                    hash ^= hash >> 16;
                    hash *= 0xc2b2ae3du;
                    hash ^= hash >> 16;
                    return (int)hash;
                }
            }
        }
    }
}
