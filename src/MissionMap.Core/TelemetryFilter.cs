namespace MissionMap.Core
{
    /// <summary>
    /// Validates raw samples, tracks the link, smooths the display heading and decides whether the
    /// course line is shown. After a link loss the last good values are kept (drawn greyed).
    /// </summary>
    public sealed class TelemetryFilter
    {
        public const double MaxSpeed = 150.0;   // m/s; above that a reading is treated as unknown
        public const double MaxGapSec = 2.0;

        public readonly LinkTracker Link = new LinkTracker();
        public readonly AngleSmoother Heading = new AngleSmoother();
        public readonly Hysteresis CourseVis = new Hysteresis(1.5, 0.8, 2.0);
        public double LinkBackSec = 2.0;
        double _backUntil = double.NaN;

        VehicleSample _good = VehicleSample.Unknown();
        bool _hasGood;
        bool _lastArmed;
        LinkState _lastLink = LinkState.NoData;
        double _lastT = double.NaN;

        public int Resets { get; private set; }

        public void Reset()
        {
            Link.Reset(); Heading.Reset(); CourseVis.Reset();
            _good = VehicleSample.Unknown(); _hasGood = false; _lastArmed = false;
            _lastLink = LinkState.NoData; _lastT = double.NaN;
            Resets++;
        }

        public FrameInput Process(VehicleSample raw, double nowSec)
        {
            var link = Link.Update(raw.PacketStamp, nowSec);

            // filter resets: disarm, link loss, data gap, time going back
            bool reset = false;
            if (Geo.IsFinite(_lastT) && Geo.IsFinite(nowSec) && (nowSec < _lastT || nowSec - _lastT > MaxGapSec)) reset = true;
            if (_lastArmed && !raw.Armed) reset = true;
            if (link == LinkState.Lost && _lastLink != LinkState.Lost) reset = true;
            if (reset) { Heading.Reset(); CourseVis.Reset(); Resets++; }
            if (link == LinkState.Live && (_lastLink == LinkState.Lost || _lastLink == LinkState.Stale) && _hasGood) _backUntil = nowSec + LinkBackSec;
            _lastT = nowSec; _lastArmed = raw.Armed; _lastLink = link;

            var s = Sanitize(raw);
            bool fresh = link == LinkState.Live;
            if (fresh && Geo.IsValidLatLon(s.Lat, s.Lon)) { _good = s; _hasGood = true; }
            else if (_hasGood && !fresh)
            {
                // keep last good values while the link is stale/lost
                if (!Geo.IsValidLatLon(s.Lat, s.Lon)) { s.Lat = _good.Lat; s.Lon = _good.Lon; }
                if (double.IsNaN(s.HeadingDeg)) s.HeadingDeg = _good.HeadingDeg;
                if (double.IsNaN(s.WpNo)) s.WpNo = _good.WpNo;
            }

            var f = new FrameInput { Vehicle = s, Link = link, CourseDeg = s.CourseDeg, GroundSpeed = s.GroundSpeed };
            f.HeadingDeg = fresh ? Heading.Update(s.HeadingDeg, nowSec) : (double.IsNaN(Heading.Value) ? s.HeadingDeg : Heading.Value);
            f.CourseVisible = fresh ? CourseVis.Update(s.GroundSpeed, nowSec) : false;
            f.LinkBack = fresh && Geo.IsFinite(_backUntil) && nowSec < _backUntil;
            f.NowSec = nowSec;
            return f;
        }

        public static VehicleSample Sanitize(VehicleSample r)
        {
            var s = r;
            if (!Geo.IsValidLatLon(r.Lat, r.Lon)) { s.Lat = double.NaN; s.Lon = double.NaN; }
            s.HeadingDeg = Geo.NormDeg(r.HeadingDeg);
            s.CourseDeg = Geo.NormDeg(r.CourseDeg);
            s.GroundSpeed = Geo.IsFinite(r.GroundSpeed) && r.GroundSpeed >= 0 && r.GroundSpeed <= MaxSpeed ? r.GroundSpeed : double.NaN;
            s.WpNo = Geo.IsFinite(r.WpNo) && r.WpNo >= 0 && r.WpNo <= 65535 ? r.WpNo : double.NaN;
            return s;
        }
    }
}
