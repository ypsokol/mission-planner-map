using System;

namespace MissionMap.Core
{
    /// <summary>
    /// Follow-zoom near waypoints (1.3). Inside 500 m the view radius follows the distance:
    /// radius = distance × max(1.4, userRadius / 500), so the waypoint sits at a fixed part of the ring and
    /// grows as the drone closes in, with no jump at 500 m. Limits: never wider than the user's zoom, never
    /// closer than 15 m (5 m at the last waypoint and at home in RTL), and never closer than 3 s of flight
    /// at the current speed. The distance is the smaller of "to the target" and "from the waypoint just
    /// passed", so leaving zooms out exactly as arriving zoomed in. Fast smoothing in log space (tau 0.1 s,
    /// at most ×20 per second). A manual zoom while auto is working holds the view until the next target.
    /// </summary>
    public sealed class AutoZoom
    {
        public const double StartM = 500.0;
        public const double Factor = 1.4;
        public const double MinRadiusM = 15.0;
        public const double FinalRadiusM = 5.0;
        public const double SpeedFloorSec = 3.0;
        public const double MaxSpanM = 25000.0;
        public double TauSec = 0.1;
        /// <summary>Largest zoom change: factor 20 per second.</summary>
        public double MaxLogRatePerSec = 3.0;
        public double MaxGapSec = 2.0;

        double _logR = double.NaN, _t = double.NaN;
        bool _lastWasAuto;
        int _seq = int.MinValue;
        double _heldSpan = double.NaN;

        public bool Active { get; private set; }
        public bool Held { get { return !double.IsNaN(_heldSpan); } }
        public double SpanM { get; private set; } = double.NaN;

        public void Reset()
        {
            _logR = double.NaN; _t = double.NaN; _lastWasAuto = false; _seq = int.MinValue; _heldSpan = double.NaN;
            Active = false;
        }

        /// <summary>View radius for a distance; never wider than <paramref name="userR"/>.</summary>
        public static double CurveRadius(double distM, double userR, double speed, bool final)
        {
            if (!(userR > 0) || double.IsInfinity(userR)) return userR;
            if (!Geo.IsFinite(distM) || distM < 0 || distM >= StartM) return userR;
            double r = distM * Math.Max(Factor, userR / StartM);
            double floor = final ? FinalRadiusM : MinRadiusM;
            if (Geo.IsFinite(speed) && speed > 0) floor = Math.Max(floor, speed * SpeedFloorSec);
            if (r < floor) r = floor;
            return Math.Min(userR, r);
        }

        public double Update(bool enabled, double userSpan, double distToTarget, double distFromPrev, double speed, bool final, int targetKey, double nowSec)
        {
            if (!enabled || !(userSpan > 0) || double.IsInfinity(userSpan) || !Geo.IsFinite(nowSec))
            {
                Reset();
                SpanM = userSpan;
                return userSpan;
            }
            if (targetKey != _seq) { _seq = targetKey; _heldSpan = double.NaN; }

            double userR = userSpan / 2;
            double d = Min(distToTarget, distFromPrev);
            double want = CurveRadius(d, userR, speed, final);
            bool auto = want < userR - 1e-9;
            Active = auto && !Held;

            if (Held) { SpanM = _heldSpan; _logR = Math.Log(_heldSpan / 2); _t = nowSec; _lastWasAuto = true; return SpanM; }

            double dt = double.IsNaN(_t) ? double.NaN : nowSec - _t;
            _t = nowSec;
            double lw = Math.Log(want);
            if (double.IsNaN(_logR) || double.IsNaN(dt) || dt <= 0 || dt > MaxGapSec || (!auto && !_lastWasAuto))
                _logR = lw;
            else
            {
                double step = (lw - _logR) * (1.0 - Math.Exp(-dt / Math.Max(0.02, TauSec)));
                double lim = MaxLogRatePerSec * dt;
                if (step > lim) step = lim;
                else if (step < -lim) step = -lim;
                _logR += step;
            }
            _lastWasAuto = auto || Math.Abs(_logR - lw) > 0.002;
            SpanM = 2 * Math.Exp(_logR);
            return SpanM;
        }

        /// <summary>Manual +/- while auto zoom is working: hold the current view and step it by 1.5x.</summary>
        public bool Nudge(bool zoomIn)
        {
            if (!(Active || Held) || !(SpanM > 0)) return false;
            double s = Held ? _heldSpan : SpanM;
            s = zoomIn ? s / 1.5 : s * 1.5;
            if (s < 2 * FinalRadiusM) s = 2 * FinalRadiusM;
            if (s > MaxSpanM) s = MaxSpanM;
            _heldSpan = s;
            SpanM = s;
            return true;
        }

        static double Min(double a, double b)
        {
            bool fa = Geo.IsFinite(a) && a >= 0, fb = Geo.IsFinite(b) && b >= 0;
            if (fa && fb) return Math.Min(a, b);
            return fa ? a : fb ? b : double.NaN;
        }
    }
}
