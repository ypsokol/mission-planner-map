using System;

namespace MissionMap.Core
{
    public enum LinkState { NoData, Live, Stale, Lost }

    /// <summary>Vehicle values in SI units. NaN = unknown.</summary>
    public struct VehicleSample
    {
        public double Lat, Lon;
        public double HeadingDeg;   // yaw, 0..360
        public double CourseDeg;    // ground course, 0..360
        public double GroundSpeed;  // m/s
        public double WpNo;         // current target sequence number
        public bool Armed;
        /// <summary>Raw packet stamp from the ground station; only its changes are used.</summary>
        public long PacketStamp;
        /// <summary>Flight mode as Mission Planner shows it ("Auto", "RTL", ...); null if unknown.</summary>
        public string Mode;
        /// <summary>Home the vehicle uses (NaN if unknown).</summary>
        public double HomeLat, HomeLon;

        public static VehicleSample Unknown()
        {
            return new VehicleSample
            {
                Lat = double.NaN, Lon = double.NaN, HeadingDeg = double.NaN, CourseDeg = double.NaN,
                GroundSpeed = double.NaN, WpNo = double.NaN, HomeLat = double.NaN, HomeLon = double.NaN
            };
        }
    }

    /// <summary>
    /// Link classification from packet age. Age is measured on our own monotonic clock from the
    /// moment the packet stamp was last seen to change, so wall-clock jumps cannot fool it.
    /// </summary>
    public sealed class LinkTracker
    {
        public const double LiveSec = 1.5;
        public const double LostSec = 5.0;

        long _lastStamp;
        double _lastChangeT = double.NaN;
        bool _ever;

        public LinkState State { get; private set; }
        public double AgeSec { get; private set; } = double.NaN;

        public void Reset() { _lastStamp = 0; _lastChangeT = double.NaN; _ever = false; State = LinkState.NoData; AgeSec = double.NaN; }

        /// <param name="stamp">Packet stamp (0 = never).</param>
        /// <param name="nowSec">Monotonic time in seconds.</param>
        public LinkState Update(long stamp, double nowSec)
        {
            if (!Geo.IsFinite(nowSec)) return State;
            if (stamp != 0 && stamp != _lastStamp)
            {
                _lastStamp = stamp;
                _lastChangeT = nowSec;
                _ever = true;
            }
            if (!_ever) { State = LinkState.NoData; AgeSec = double.NaN; return State; }
            double age = nowSec - _lastChangeT;
            if (age < 0) { _lastChangeT = nowSec; age = 0; } // monotonic clock went back: restart age
            AgeSec = age;
            State = age < LiveSec ? LinkState.Live : age < LostSec ? LinkState.Stale : LinkState.Lost;
            return State;
        }
    }

    /// <summary>
    /// Smooths an angle for display (the pilot steers by it: fast both ways). Shortest-path, wraps at 360.
    /// Resets on large data gaps or time going back.
    /// </summary>
    public sealed class AngleSmoother
    {
        public double TauSec = 0.12;
        public double MaxGapSec = 1.0;
        double _v = double.NaN;
        double _t = double.NaN;

        public double Value { get { return _v; } }

        public void Reset() { _v = double.NaN; _t = double.NaN; }

        public double Update(double targetDeg, double nowSec)
        {
            double tgt = Geo.NormDeg(targetDeg);
            if (double.IsNaN(tgt) || !Geo.IsFinite(nowSec)) return _v;
            double dt = double.IsNaN(_t) ? double.NaN : nowSec - _t;
            _t = nowSec;
            if (double.IsNaN(_v) || double.IsNaN(dt) || dt <= 0 || dt > MaxGapSec) { _v = tgt; return _v; }
            double a = 1.0 - Math.Exp(-dt / Math.Max(1e-3, TauSec));
            _v = Geo.NormDeg(_v + Geo.DiffDeg(tgt, _v) * a);
            return _v;
        }
    }

    /// <summary>Show/hide with hysteresis: show at once above ShowAbove; hide after staying below HideBelow for HoldSec.</summary>
    public sealed class Hysteresis
    {
        public double ShowAbove, HideBelow, HoldSec;
        double _belowSince = double.NaN;
        public bool Visible { get; private set; }

        public Hysteresis(double showAbove, double hideBelow, double holdSec)
        {
            ShowAbove = showAbove; HideBelow = hideBelow; HoldSec = holdSec;
        }

        public void Reset() { Visible = false; _belowSince = double.NaN; }

        public bool Update(double v, double nowSec)
        {
            if (!Geo.IsFinite(v) || !Geo.IsFinite(nowSec)) { Reset(); return false; }
            if (v >= ShowAbove) { Visible = true; _belowSince = double.NaN; return true; }
            if (!Visible) return false;
            if (v < HideBelow)
            {
                if (double.IsNaN(_belowSince) || nowSec < _belowSince) _belowSince = nowSec;
                if (nowSec - _belowSince >= HoldSec) { Visible = false; _belowSince = double.NaN; }
            }
            else _belowSince = double.NaN;
            return Visible;
        }
    }

    /// <summary>
    /// Countdown for display (ETA): the shown value runs down 1 s per second and is pulled toward each new
    /// estimate, so it neither lags nor jumps. Big disagreements (> 25 % and > 5 s) are taken at once.
    /// Resets on a new target, data gaps, time going back or an unknown estimate.
    /// </summary>
    public sealed class Countdown
    {
        public double TauSec = 1.5;
        public double MaxGapSec = 2.0;
        double _v = double.NaN, _t = double.NaN;
        int _key = int.MinValue;

        public double Value { get { return _v; } }

        public void Reset() { _v = double.NaN; _t = double.NaN; _key = int.MinValue; }

        public double Update(double estimate, double nowSec, int key)
        {
            if (!Geo.IsFinite(estimate) || estimate < 0 || estimate > 1e6 || !Geo.IsFinite(nowSec)) { Reset(); return double.NaN; }
            double dt = double.IsNaN(_t) ? double.NaN : nowSec - _t;
            if (key != _key || double.IsNaN(_v) || double.IsNaN(dt) || dt < 0 || dt > MaxGapSec)
            {
                _key = key; _t = nowSec; _v = estimate;
                return _v;
            }
            _t = nowSec;
            double v = _v - dt;                       // runs down in real time
            double err = estimate - v;
            if (Math.Abs(err) > 5 && Math.Abs(err) > 0.25 * estimate) v = estimate;
            else v += err * (1.0 - Math.Exp(-dt / Math.Max(0.05, TauSec)));
            _v = v < 0 ? 0 : v;
            return _v;
        }
    }
}
