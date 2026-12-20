using System;

namespace MissionMap.Core
{
    /// <summary>One mission item as read from the ground station (degrees).</summary>
    public struct RawMissionItem
    {
        public int Seq;
        public int Command;
        public double Lat;
        public double Lon;
    }

    /// <summary>
    /// Navigation points of the mission with a position, sorted by sequence.
    /// Arrays grow only when a larger mission arrives (never per frame).
    /// </summary>
    public sealed class Mission
    {
        public const int MaxItems = 4096;

        public int Count;
        public int[] Seq = new int[64];
        public double[] Lat = new double[64];
        public double[] Lon = new double[64];

        public bool HasHome;
        public double HomeLat, HomeLon;

        /// <summary>Changes whenever the navigation content changes.</summary>
        public long Signature { get; private set; }
        public int Version { get; private set; }

        RawMissionItem[] _sortBuf = new RawMissionItem[64];

        /// <summary>MAV_CMD navigation commands that carry a position.</summary>
        public static bool IsNavWithPosition(int cmd)
        {
            switch (cmd)
            {
                case 16:  // NAV_WAYPOINT
                case 17:  // LOITER_UNLIM
                case 18:  // LOITER_TURNS
                case 19:  // LOITER_TIME
                case 21:  // LAND
                case 22:  // TAKEOFF (usually no position; filtered by (0,0))
                case 31:  // LOITER_TO_ALT
                case 82:  // SPLINE_WAYPOINT
                case 84:  // VTOL_TAKEOFF
                case 85:  // VTOL_LAND
                case 94:  // PAYLOAD_PLACE
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Rebuild from raw items. Returns true if the navigation content changed.</summary>
        public bool Update(RawMissionItem[] items, int count)
        {
            if (items == null || count < 0) count = 0;
            if (count > items?.Length) count = items.Length;
            if (count > MaxItems) count = MaxItems;

            if (_sortBuf.Length < count) _sortBuf = new RawMissionItem[NextCap(count)];
            int m = 0;
            bool hasHome = false;
            double hLat = 0, hLon = 0;
            for (int i = 0; i < count; i++)
            {
                var it = items[i];
                if (it.Seq < 0) continue;
                if (!Geo.IsValidLatLon(it.Lat, it.Lon)) continue;
                if (it.Seq == 0) { hasHome = true; hLat = it.Lat; hLon = it.Lon; continue; }
                if (!IsNavWithPosition(it.Command)) continue;
                _sortBuf[m++] = it;
            }
            // insertion sort by seq (missions are almost always sorted already)
            for (int i = 1; i < m; i++)
            {
                var x = _sortBuf[i];
                int j = i - 1;
                while (j >= 0 && _sortBuf[j].Seq > x.Seq) { _sortBuf[j + 1] = _sortBuf[j]; j--; }
                _sortBuf[j + 1] = x;
            }
            // drop duplicate seq numbers (keep first)
            int w = 0;
            for (int i = 0; i < m; i++)
            {
                if (w > 0 && _sortBuf[w - 1].Seq == _sortBuf[i].Seq) continue;
                _sortBuf[w++] = _sortBuf[i];
            }
            m = w;

            long sig = 1469598103934665603L;
            unchecked
            {
                sig = (sig ^ m) * 1099511628211L;
                sig = (sig ^ (hasHome ? 1 : 0)) * 1099511628211L;
                sig = (sig ^ BitConverter.DoubleToInt64Bits(hLat)) * 1099511628211L;
                sig = (sig ^ BitConverter.DoubleToInt64Bits(hLon)) * 1099511628211L;
                for (int i = 0; i < m; i++)
                {
                    sig = (sig ^ _sortBuf[i].Seq) * 1099511628211L;
                    sig = (sig ^ BitConverter.DoubleToInt64Bits(_sortBuf[i].Lat)) * 1099511628211L;
                    sig = (sig ^ BitConverter.DoubleToInt64Bits(_sortBuf[i].Lon)) * 1099511628211L;
                }
            }
            if (sig == Signature && m == Count && Version > 0) return false;

            if (Seq.Length < m)
            {
                int cap = NextCap(m);
                Seq = new int[cap]; Lat = new double[cap]; Lon = new double[cap];
            }
            for (int i = 0; i < m; i++)
            {
                Seq[i] = _sortBuf[i].Seq; Lat[i] = _sortBuf[i].Lat; Lon[i] = _sortBuf[i].Lon;
            }
            Count = m;
            HasHome = hasHome; HomeLat = hLat; HomeLon = hLon;
            Signature = sig;
            Version++;
            return true;
        }

        public void Clear()
        {
            if (Count == 0 && !HasHome && Version > 0) return;
            Count = 0; HasHome = false; Signature = 0; Version++;
        }

        /// <summary>Index of the navigation point the vehicle is flying to: first with Seq >= wpno. -1 if none.</summary>
        public int ResolveTarget(double wpno)
        {
            if (Count == 0 || !Geo.IsFinite(wpno) || wpno < 0 || wpno > 100000) return -1;
            int w = (int)Math.Round(wpno);
            for (int i = 0; i < Count; i++) if (Seq[i] >= w) return i;
            return -1;
        }

        static int NextCap(int n)
        {
            int c = 64;
            while (c < n) c *= 2;
            return c;
        }
    }
}
