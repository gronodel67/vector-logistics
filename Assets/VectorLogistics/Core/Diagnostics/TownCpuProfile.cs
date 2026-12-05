using System;
using System.Diagnostics;

namespace VectorLogistics.Core
{
    /// <summary>Опциональные измерения; не являются состоянием партии и не сериализуются.</summary>
    public sealed class TownCpuProfile
    {
        [ThreadStatic] internal static TownCpuProfile Active;
        public long Steps,Commands,Assignment,Movement,Buildings,Services,Invariants,Paths,PathCalls,Snapshots,Ui,Presentation,Total;
        public static long Stamp()=>Stopwatch.GetTimestamp();
        public static double Milliseconds(long ticks)=>ticks*1000.0/Stopwatch.Frequency;
        internal static void Mark(ref long start,ref long destination){long now=Stamp();destination+=now-start;start=now;}
    }
}
