using System;

namespace MissionMap.Core
{
    /// <summary>
    /// Grow-only array helpers. Capacity doubles (minimum 16), so a buffer is reallocated only when a bigger
    /// input arrives and never per frame.
    /// </summary>
    public static class Buffers
    {
        const int MinCapacity = 16;

        /// <summary>Makes sure <paramref name="a"/> holds at least <paramref name="n"/> items. Old contents are NOT kept.</summary>
        public static void Ensure<T>(ref T[] a, int n)
        {
            if (a != null && a.Length >= n) return;
            a = new T[Capacity(a == null ? 0 : a.Length, n)];
        }

        /// <summary>Like <see cref="Ensure{T}"/> but copies the old contents into the bigger array.</summary>
        public static void EnsureKeep<T>(ref T[] a, int n)
        {
            if (a != null && a.Length >= n) return;
            var bigger = new T[Capacity(a == null ? 0 : a.Length, n)];
            if (a != null) Array.Copy(a, bigger, a.Length);
            a = bigger;
        }

        static int Capacity(int current, int needed)
        {
            int c = current < MinCapacity ? MinCapacity : current;
            while (c < needed) c *= 2;
            return c;
        }
    }
}
