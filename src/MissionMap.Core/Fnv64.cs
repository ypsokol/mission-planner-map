using System;

namespace MissionMap.Core
{
    /// <summary>64-bit FNV-1a style hash over a sequence of numbers. A struct, so hashing never allocates.</summary>
    public struct Fnv64
    {
        const long OffsetBasis = 1469598103934665603L;
        const long Prime = 1099511628211L;

        long _h;

        public long Value { get { return _h; } }

        public static Fnv64 Start()
        {
            return new Fnv64 { _h = OffsetBasis };
        }

        public void Add(int v) { unchecked { _h = (_h ^ v) * Prime; } }

        public void Add(long v) { unchecked { _h = (_h ^ v) * Prime; } }

        public void Add(double v) { Add(BitConverter.DoubleToInt64Bits(v)); }
    }
}
