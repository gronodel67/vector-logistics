using UnityEngine;
using VectorLogistics.Core;
namespace VectorLogistics.Runtime
{
    // A rigid map transform preserves every distance, slope and simulation path tie.
    public static class WorldFrame
    {
        public static Quaternion Rotation(uint seed)=>Quaternion.Euler(0,WorldGenerator.QuarterTurns(seed)*90,0);
        public static Vector3 Offset(uint seed,int size=128){int edge=(size-1)*4;switch(WorldGenerator.QuarterTurns(seed)){case 1:return new Vector3(0,0,edge);case 2:return new Vector3(edge,0,edge);case 3:return new Vector3(edge,0,0);default:return Vector3.zero;}}
        public static Vector3 Point(uint seed,Vector3 point)=>Offset(seed)+Rotation(seed)*point;
    }
}
