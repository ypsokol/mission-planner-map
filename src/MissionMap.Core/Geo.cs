using System;

namespace MissionMap.Core
{
    /// <summary>Geodesy helpers. All angles in degrees, distances in metres. NaN means unknown.</summary>
    public static class Geo
    {
        public const double EarthRadiusM = 6371008.8;
        const double D2R = Math.PI / 180.0;
        const double R2D = 180.0 / Math.PI;

        public static bool IsFinite(double v) { return !double.IsNaN(v) && !double.IsInfinity(v); }

        /// <summary>Valid coordinate; (0,0) is treated as "no position".</summary>
        public static bool IsValidLatLon(double lat, double lon)
        {
            if (!IsFinite(lat) || !IsFinite(lon)) return false;
            if (lat < -90 || lat > 90 || lon < -180 || lon > 180) return false;
            return !(Math.Abs(lat) < 1e-7 && Math.Abs(lon) < 1e-7);
        }

        /// <summary>Normalise to [0,360). NaN in, NaN out.</summary>
        public static double NormDeg(double d)
        {
            if (!IsFinite(d)) return double.NaN;
            if (d >= 0 && d < 360) return d;
            d %= 360.0;
            if (d < 0) d += 360.0;
            if (d >= 360.0) d -= 360.0;
            return d;
        }

        /// <summary>Signed shortest difference a-b in (-180,180].</summary>
        public static double DiffDeg(double a, double b)
        {
            if (!IsFinite(a) || !IsFinite(b)) return double.NaN;
            double d = (a - b) % 360.0;
            if (d > 180) d -= 360;
            else if (d <= -180) d += 360;
            return d;
        }

        public static double BearingDeg(double lat1, double lon1, double lat2, double lon2)
        {
            double p1 = lat1 * D2R, p2 = lat2 * D2R, dl = (lon2 - lon1) * D2R;
            double y = Math.Sin(dl) * Math.Cos(p2);
            double x = Math.Cos(p1) * Math.Sin(p2) - Math.Sin(p1) * Math.Cos(p2) * Math.Cos(dl);
            if (x == 0 && y == 0) return double.NaN;
            return NormDeg(Math.Atan2(y, x) * R2D);
        }

        public static double DistanceM(double lat1, double lon1, double lat2, double lon2)
        {
            double p1 = lat1 * D2R, p2 = lat2 * D2R;
            double dp = p2 - p1, dl = (lon2 - lon1) * D2R;
            double a = Math.Sin(dp / 2) * Math.Sin(dp / 2) + Math.Cos(p1) * Math.Cos(p2) * Math.Sin(dl / 2) * Math.Sin(dl / 2);
            if (a > 1) a = 1;
            if (a < 0) a = 0;
            return 2 * EarthRadiusM * Math.Asin(Math.Sqrt(a));
        }
    }

    /// <summary>Flat local frame (east/north metres) around an origin. Good to a few tens of km.</summary>
    public struct LocalFrame
    {
        public double Lat0, Lon0, MPerDegLat, MPerDegLon;
        public bool Valid;

        public static LocalFrame At(double lat, double lon)
        {
            var f = new LocalFrame();
            if (!Geo.IsValidLatLon(lat, lon)) return f;
            f.Lat0 = lat; f.Lon0 = lon;
            f.MPerDegLat = Geo.EarthRadiusM * Math.PI / 180.0;
            f.MPerDegLon = f.MPerDegLat * Math.Cos(lat * Math.PI / 180.0);
            if (f.MPerDegLon < 1) f.MPerDegLon = 1;
            f.Valid = true;
            return f;
        }

        public void ToLocal(double lat, double lon, out double e, out double n)
        {
            double dl = lon - Lon0;
            if (dl > 180) dl -= 360;
            else if (dl < -180) dl += 360;
            e = dl * MPerDegLon;
            n = (lat - Lat0) * MPerDegLat;
        }
    }
}
