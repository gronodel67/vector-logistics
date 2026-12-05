namespace VectorLogistics.Core
{
    public struct DeterministicRandom
    {
        public uint State;
        public DeterministicRandom(uint seed) { State=seed==0?0x6D2B79F5u:seed; }
        public uint Next() { unchecked { uint x=State; x^=x<<13; x^=x>>17; x^=x<<5; return State=x; } }
    }
}
