using System;
namespace VectorLogistics.Core
{
    public static class FixedMath
    {
        public static long Ceil(long value,long divisor) { if(value<0 || divisor<=0) throw new ArgumentOutOfRangeException(); return checked(value/divisor+(value%divisor==0?0:1)); }
        public static bool InBounds(CellPos p) { return p.X>=0 && p.Y>=0 && p.X<128 && p.Y<128; }
        public static int Index(CellPos p) { return p.Y*128+p.X; }
    }
}
