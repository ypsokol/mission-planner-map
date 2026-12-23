using System;
using System.Globalization;

namespace MissionMap.Core
{
    /// <summary>
    /// Preformatted label strings, filled lazily and kept, so drawing never allocates after warm-up.
    /// Memory is bounded: at most 360 bearings, 10000 metre values, 10000 km values.
    /// </summary>
    public static class TextCache
    {
        static readonly string[] _bearing = new string[360];
        static readonly string[] _metres = new string[10000];
        static readonly string[] _km = new string[10000];
        static readonly string[] _span = new string[ViewSettings.ZoomSpans.Length];
        static readonly string[] _int = new string[10000];
        public const string Far = "far";
        public const string Unknown = "--";

        /// <summary>"351°"</summary>
        public static string Bearing(double deg)
        {
            double d = Geo.NormDeg(deg);
            if (double.IsNaN(d)) return Unknown;
            int i = (int)Math.Round(d);
            if (i >= 360) i -= 360;
            return _bearing[i] ?? (_bearing[i] = i.ToString("000", CultureInfo.InvariantCulture) + "°");
        }

        /// <summary>"172 m", "1.4 km", "far".</summary>
        public static string Distance(double m)
        {
            if (!Geo.IsFinite(m) || m < 0) return Unknown;
            if (m < 999.5)
            {
                int i = (int)Math.Round(m);
                return _metres[i] ?? (_metres[i] = i.ToString(CultureInfo.InvariantCulture) + " m");
            }
            double km10 = Math.Round(m / 100.0);
            if (km10 >= 10000) return Far;
            int k = (int)km10;
            return _km[k] ?? (_km[k] = (k / 10.0).ToString("0.0", CultureInfo.InvariantCulture) + " km");
        }

        /// <summary>"Ø 600 m"</summary>
        public static string Span(int zoomIndex)
        {
            int z = ViewSettings.ClampZoom(zoomIndex);
            if (_span[z] == null)
            {
                int m = ViewSettings.ZoomSpans[z];
                _span[z] = "Ø " + (m >= 1000 ? (m / 1000.0).ToString("0.#", CultureInfo.InvariantCulture) + " km" : m.ToString(CultureInfo.InvariantCulture) + " m");
            }
            return _span[z];
        }

        static readonly string[] _clock = new string[36000];
        static readonly string[] _wp = new string[10000];

        /// <summary>"0:14", "12:05", "1:02:03"; "--:--" when unknown or over 10 h.</summary>
        public static string Clock(double sec)
        {
            if (!Geo.IsFinite(sec) || sec < 0 || sec >= 36000) return "--:--";
            int s = (int)Math.Round(sec);
            if (s >= 36000) s = 35999;
            if (_clock[s] == null)
            {
                int h = s / 3600, m = (s / 60) % 60, x = s % 60;
                _clock[s] = h > 0 ? h.ToString(CultureInfo.InvariantCulture) + ":" + m.ToString("00", CultureInfo.InvariantCulture) + ":" + x.ToString("00", CultureInfo.InvariantCulture)
                                  : m.ToString(CultureInfo.InvariantCulture) + ":" + x.ToString("00", CultureInfo.InvariantCulture);
            }
            return _clock[s];
        }

        static readonly string[] _off = new string[10000];
        /// <summary>"OFF TRACK 15 m"</summary>
        public static string OffTrack(double m)
        {
            if (!Geo.IsFinite(m) || m < 0 || m >= 9999.5) return "OFF TRACK far";
            int i = (int)Math.Round(m);
            return _off[i] ?? (_off[i] = "OFF TRACK " + Distance(i));
        }

        /// <summary>"WP 5"</summary>
        public static string Wp(int seq)
        {
            if (seq < 0 || seq >= _wp.Length) return "WP " + seq.ToString(CultureInfo.InvariantCulture);
            return _wp[seq] ?? (_wp[seq] = "WP " + seq.ToString(CultureInfo.InvariantCulture));
        }

        static readonly string[] _spanAuto = new string[10000];

        /// <summary>"Ø 45 m AUTO" for continuous auto-zoom spans (rounded to 1 m, or 0.1 km).</summary>
        public static string SpanAuto(double m)
        {
            if (!Geo.IsFinite(m) || m < 0) return Unknown;
            if (m < 999.5)
            {
                int i = (int)Math.Round(m);
                return _spanAuto[i] ?? (_spanAuto[i] = "Ø " + i.ToString(CultureInfo.InvariantCulture) + " m AUTO");
            }
            int k = (int)Math.Round(m / 100.0);
            if (k >= 9000) return "Ø far AUTO";
            int idx = 1000 + k;
            return _spanAuto[idx] ?? (_spanAuto[idx] = "Ø " + (k / 10.0).ToString("0.0", CultureInfo.InvariantCulture) + " km AUTO");
        }

        public const string HomeLabel = "HOME";
        public static string Int(int v)
        {
            if (v < 0 || v >= _int.Length) return v.ToString(CultureInfo.InvariantCulture);
            return _int[v] ?? (_int[v] = v.ToString(CultureInfo.InvariantCulture));
        }
    }
}
