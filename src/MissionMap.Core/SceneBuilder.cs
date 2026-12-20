using System;

namespace MissionMap.Core
{
    /// <summary>Inputs for one frame, already validated and smoothed.</summary>
    public struct FrameInput
    {
        public VehicleSample Vehicle;
        /// <summary>Smoothed heading for display (NaN = unknown).</summary>
        public double HeadingDeg;
        public double CourseDeg;
        public double GroundSpeed;
        public bool CourseVisible;
        public LinkState Link;
        /// <summary>Monotonic time, for the arrival pulse.</summary>
        public double NowSec;
        /// <summary>Packets came back a moment ago.</summary>
        public bool LinkBack;
    }

    /// <summary>
    /// Turns mission + vehicle + settings into screen primitives. No allocations after warm-up
    /// (arrays grow only when a bigger mission arrives; strings come from <see cref="TextCache"/>).
    /// </summary>
    public sealed class SceneBuilder
    {
        public const double PredictSec = 20.0;
        /// <summary>Approximate label width at scale 1, for keeping labels inside the view.</summary>
        public const double LabelWidthPx = 96.0;
        const double ReoriginM = 30000.0;

        LocalFrame _frame;
        readonly Countdown _eta = new Countdown();
        public readonly AutoZoom Auto = new AutoZoom();
        /// <summary>Design previews only: fixed view span in metres (NaN = normal zoom).</summary>
        public double SpanOverride = double.NaN;
        bool _hOk; double _hLat, _hLon, _hE, _hN;
        double _cdx = double.NaN, _cdy = double.NaN; // screen direction of the course line (for label placement)
        int _autoMissionVersion = -1;
        /// <summary>Below this ground speed the ETA is unknown.</summary>
        public const double EtaMinSpeed = 0.5;
        int _missionVersion = -1;
        double[] _e = new double[64], _n = new double[64];
        double _homeE, _homeN;

        // per-build view transform
        double _ce, _cn, _ax, _ay, _mpp, _cos, _sin;

        public void Build(Scene s, Mission m, ref FrameInput inp, ViewSettings vs, int w, int h, float k)
        {
            if (s == null || m == null || vs == null) return;
            if (!(k > 0.25f && k < 8f)) k = 1f;
            s.W = w; s.H = h; s.K = k;
            s.Mode = vs.Mode; s.Orient = vs.Orient; s.Link = inp.Link;
            s.Greyed = inp.Link == LinkState.Stale || inp.Link == LinkState.Lost;
            s.LegCount = s.DotCount = s.LabelCount = s.HintCount = 0;
            s.HasVehicle = s.HasHeading = s.CourseVisible = false;
            s.InfoVisible = s.TurnVisible = s.Arrival = false;
            s.InfoWp = s.InfoBrg = s.InfoDist = s.InfoEta = s.TurnText = null;
            s.TurnDir = 0; s.Pulse = 0;
            s.HeadingMarkVisible = s.TargetMarkVisible = s.CourseMarkVisible = false;
            s.ScaleVisible = false;
            s.ScaleText = s.SpanText = s.StatusText = s.HeadingText = s.Range1Text = s.Range2Text = s.Range3Text = null;
            s.RotDeg = 0;

            s.MenuBtn = new Btn { X = w - 22 * k, Y = 22 * k, R = 15 * k };
            // 1.3.1: no + / − buttons (zoom with the wheel or the menu); R = 0 never hits
            s.ZoomInBtn = new Btn();
            s.ZoomOutBtn = new Btn();

            if (w < 40 || h < 40) { s.Hash = 0; return; }

            var v = inp.Vehicle;
            bool vp = Geo.IsValidLatLon(v.Lat, v.Lon);
            bool hdgOk = Geo.IsFinite(inp.HeadingDeg);
            double heading = hdgOk ? Geo.NormDeg(inp.HeadingDeg) : double.NaN;

            PrepareFrame(m, vp, v.Lat, v.Lon);
            int target = m.ResolveTarget(v.WpNo);

            // home: the one the vehicle uses, else the mission's
            _hOk = Geo.IsValidLatLon(v.HomeLat, v.HomeLon);
            if (_hOk) { _hLat = v.HomeLat; _hLon = v.HomeLon; }
            else if (m.HasHome) { _hOk = true; _hLat = m.HomeLat; _hLon = m.HomeLon; }
            if (_hOk) _frame.ToLocal(_hLat, _hLon, out _hE, out _hN);

            // flight mode: RTL retargets everything to home, LAND has no target
            s.ModeText = ModeLabel(v.Mode);
            bool rtl = IsMode(v.Mode, "RTL") || IsMode(v.Mode, "SmartRTL") || IsMode(v.Mode, "SMART_RTL");
            bool land = IsMode(v.Mode, "LAND");
            s.ReturningHome = rtl && _hOk;
            s.Landing = land;
            if (s.ReturningHome || land) target = m.Count; // every mission leg counts as passed (grey)

            // world centre
            bool haveCentre = true;
            if (vp) _frame.ToLocal(v.Lat, v.Lon, out _ce, out _cn);
            else if (target >= 0 && target < m.Count) { _ce = _e[target]; _cn = _n[target]; }
            else if (_hOk) { _ce = _hE; _cn = _hN; }
            else if (m.Count > 0) { _ce = _e[0]; _cn = _n[0]; }
            else haveCentre = false;

            bool trackUp = vs.Orient == MapOrientation.TrackUp && hdgOk;
            double rot = trackUp ? -heading : 0.0;
            s.RotDeg = (float)rot;
            double r = rot * Math.PI / 180.0;
            _cos = Math.Cos(r); _sin = Math.Sin(r);

            double span = vs.ZoomSpanM;
            int navT = target < m.Count ? target : -1; // index of a mission target, -1 if none
            // the point the pilot flies to: home in RTL, else the mission target
            bool navOk = false, navHome = false;
            double nLat = 0, nLon = 0;
            int navKey = int.MinValue;
            if (s.ReturningHome) { navOk = true; navHome = true; nLat = _hLat; nLon = _hLon; navKey = -1000; }
            else if (navT >= 0) { navOk = true; nLat = m.Lat[navT]; nLon = m.Lon[navT]; navKey = m.Seq[navT]; }
            s.TurnDeg = float.NaN;
            s.PredCount = 0;
            s.LinkBack = inp.LinkBack;

            // auto zoom near the target (and back out after the waypoint just passed)
            {
                bool on = vs.AutoZoom && vp && navOk && v.Armed && inp.Link == LinkState.Live;
                if (m.Version != _autoMissionVersion) { Auto.Reset(); _autoMissionVersion = m.Version; }
                double dT = double.NaN, dP = double.NaN;
                if (on)
                {
                    dT = Geo.DistanceM(v.Lat, v.Lon, nLat, nLon);
                    if (!navHome && navT > 0) dP = Geo.DistanceM(v.Lat, v.Lon, m.Lat[navT - 1], m.Lon[navT - 1]);
                }
                bool final = navHome || navT == m.Count - 1;
                span = Auto.Update(on, span, dT, dP, inp.GroundSpeed, final, navKey, inp.NowSec);
            }
            if (SpanOverride > 0) span = SpanOverride;
            float minWH = Math.Min(w, h);
            float vx0, vy0, vx1, vy1; // visible area for "is it on screen"
            if (vs.Mode == ViewMode.Ring)
            {
                // keep the top free for the info line so the ring never jumps when it appears
                float top = vs.InfoLine ? 52f * k : 0f;
                s.R = Math.Max(20f, Math.Min(w, h - top) / 2f - 6f * k);
                s.Cx = w / 2f; s.Cy = (h + top) / 2f;
                _ax = s.Cx; _ay = s.Cy;
                _mpp = span / (2.0 * s.R);
                vx0 = s.Cx - s.R; vy0 = s.Cy - s.R; vx1 = s.Cx + s.R; vy1 = s.Cy + s.R;
            }
            else
            {
                s.R = 0; s.Cx = w / 2f; s.Cy = h / 2f;
                _ax = w / 2.0; _ay = h * (trackUp ? 0.68 : 0.5);
                _mpp = span / minWH;
                vx0 = 0; vy0 = 0; vx1 = w; vy1 = h;
            }
            float pad = 40f * k;
            float cx0 = vx0 - pad, cy0 = vy0 - pad, cx1 = vx1 + pad, cy1 = vy1 + pad;

            _cdx = _cdy = double.NaN;
            if (inp.CourseVisible && Geo.IsFinite(inp.CourseDeg))
            {
                double ca = (inp.CourseDeg + rot) * Math.PI / 180.0;
                _cdx = Math.Sin(ca); _cdy = -Math.Cos(ca);
            }
            if (haveCentre)
            {
                bool focusOnly = vs.Mode == ViewMode.Focus && target >= 0;
                double vsx = _ax, vsy = _ay;
                BuildLegs(s, m, target, focusOnly, vp, vsx, vsy, v.Lat, v.Lon, cx0, cy0, cx1, cy1, k);
                BuildDots(s, m, target, focusOnly, vx0, vy0, vx1, vy1, k);
                BuildHints(s, m, target, vs, vp, v.Lat, v.Lon, k);
                if (s.ReturningHome && vp)
                {
                    double hx, hy;
                    ToScreen(_hE, _hN, out hx, out hy);
                    AddLeg(s, _ax, _ay, hx, hy, LegKind.Active, cx0, cy0, cx1, cy1); // 1.3.3: no label on the active leg (the info line has it)
                }
            }

            // vehicle
            if (vp)
            {
                s.HasVehicle = true;
                s.VX = (float)_ax; s.VY = (float)_ay;
                if (hdgOk)
                {
                    s.HasHeading = true;
                    s.HeadingText = TextCache.Bearing(heading);
                    double a = heading + rot;
                    s.VAngDeg = (float)Geo.NormDeg(a);
                    // 1.3.3: nose line runs to the edge of the map
                    Ray(a, EdgeDist(s, a, w, h, k), out s.HeadX, out s.HeadY);
                }
                if (inp.CourseVisible && Geo.IsFinite(inp.CourseDeg) && Geo.IsFinite(inp.GroundSpeed) && inp.GroundSpeed > 0)
                {
                    // 1.3.3: predicted path runs to the edge of the map; time ticks along it
                    double len = EdgeDist(s, inp.CourseDeg + rot, w, h, k);
                    s.CourseVisible = true;
                    Ray(inp.CourseDeg + rot, len, out s.CourseX, out s.CourseY);
                    BuildPrediction(s, inp.CourseDeg + rot, inp.GroundSpeed, len, k);
                    s.CourseMarkVisible = vs.Mode == ViewMode.Ring;
                    s.CourseMarkDeg = (float)Geo.NormDeg(inp.CourseDeg + rot);
                }
                if (vs.Mode == ViewMode.Ring)
                {
                    if (hdgOk) { s.HeadingMarkVisible = true; s.HeadingMarkDeg = (float)Geo.NormDeg(heading + rot); }
                    if (navOk)
                    {
                        double b = Geo.BearingDeg(v.Lat, v.Lon, nLat, nLon);
                        if (Geo.IsFinite(b)) { s.TargetMarkVisible = true; s.TargetMarkDeg = (float)Geo.NormDeg(b + rot); }
                    }
                }
            }

            // pilot readouts: info line, turn cue, arrival
            if (vp && navOk)
            {
                double brg = Geo.BearingDeg(v.Lat, v.Lon, nLat, nLon);
                double dist = Geo.DistanceM(v.Lat, v.Lon, nLat, nLon);
                if (vs.InfoLine)
                {
                    s.InfoVisible = true;
                    s.InfoWp = navHome ? TextCache.HomeLabel : TextCache.Wp(navKey);
                    s.InfoBrg = TextCache.Bearing(brg);
                    s.InfoDist = TextCache.Distance(dist);
                    double gs = inp.GroundSpeed;
                    double raw = inp.Link == LinkState.Live && Geo.IsFinite(gs) && gs >= EtaMinSpeed ? dist / gs : double.NaN;
                    s.InfoEta = TextCache.Clock(_eta.Update(raw, inp.NowSec, navKey));
                }
                if (hdgOk && Geo.IsFinite(brg))
                {
                    double d = Geo.DiffDeg(brg, heading);
                    int a = (int)Math.Round(Math.Abs(d));
                    s.TurnVisible = true;
                    s.TurnDir = a < 2 ? 0 : d < 0 ? -1 : 1;
                    s.TurnText = TextCache.Deg(a);
                    s.TurnDeg = (float)d;
                }
                if (dist <= vs.ArrivalM)
                {
                    s.Arrival = true;
                    double ph = Geo.IsFinite(inp.NowSec) ? inp.NowSec * 1.5 : 0;
                    s.Pulse = (float)(0.5 + 0.5 * Math.Sin(ph * 2 * Math.PI));
                }
            }

            if (!(vp && navOk && vs.InfoLine)) _eta.Reset();

            // decorations
            s.NorthX = 24 * k; s.NorthY = 26 * k;
            s.SpanM = span;
            if (vs.Mode == ViewMode.Ring)
            {
                s.SpanText = Auto.Active || Auto.Held || SpanOverride > 0 ? TextCache.SpanAuto(span) : TextCache.Span(vs.ZoomIndex);
                s.Range1Text = TextCache.Distance(span / 6.0);
                s.Range2Text = TextCache.Distance(span / 3.0);
                s.Range3Text = null;
            }
            else
            {
                if (Auto.Active || Auto.Held) s.SpanText = TextCache.SpanAuto(span); // Focus: drawn bottom-right
                double want = w * 0.25 * _mpp;
                double nice = NiceLength(want);
                s.ScaleVisible = true;
                s.ScaleLen = (float)(nice / _mpp);
                s.ScaleX = 14 * k; s.ScaleY = h - 12 * k;
                s.ScaleText = TextCache.Distance(nice);
                s.Range1Text = s.ScaleText;
                s.Range2Text = TextCache.Distance(nice * 2);
                s.Range3Text = TextCache.Distance(nice * 3);
            }

            if (inp.Link == LinkState.NoData && !vp) s.StatusText = "NO DATA";
            else if (inp.Link == LinkState.Lost) s.StatusText = "LINK LOST";
            else if (inp.Link == LinkState.Stale) s.StatusText = "LINK STALE";
            else if (!vp) s.StatusText = "NO GPS";
            else if (m.Count == 0) s.StatusText = "NO MISSION";

            s.Hash = ComputeHash(s);
        }

        void PrepareFrame(Mission m, bool vp, double vlat, double vlon)
        {
            bool need = !_frame.Valid || m.Version != _missionVersion;
            if (_frame.Valid && vp && !need)
            {
                double e, n;
                _frame.ToLocal(vlat, vlon, out e, out n);
                if (Math.Abs(e) > ReoriginM || Math.Abs(n) > ReoriginM) need = true;
            }
            if (!need) return;
            LocalFrame f;
            if (vp) f = LocalFrame.At(vlat, vlon);
            else if (m.HasHome) f = LocalFrame.At(m.HomeLat, m.HomeLon);
            else if (m.Count > 0) f = LocalFrame.At(m.Lat[0], m.Lon[0]);
            else f = _frame.Valid ? _frame : LocalFrame.At(0.000001, 0.000001);
            if (!f.Valid) f = LocalFrame.At(0.000001, 0.000001);
            _frame = f;
            if (_e.Length < m.Count)
            {
                int c = _e.Length; while (c < m.Count) c *= 2;
                _e = new double[c]; _n = new double[c];
            }
            for (int i = 0; i < m.Count; i++) _frame.ToLocal(m.Lat[i], m.Lon[i], out _e[i], out _n[i]);
            if (m.HasHome) _frame.ToLocal(m.HomeLat, m.HomeLon, out _homeE, out _homeN);
            _missionVersion = m.Version;
        }

        void ToScreen(double e, double n, out double x, out double y)
        {
            double de = (e - _ce) / _mpp, dn = (n - _cn) / _mpp;
            x = _ax + de * _cos + dn * _sin;
            y = _ay - (-de * _sin + dn * _cos);
        }

        void Ray(double screenDeg, double len, out float x, out float y)
        {
            double a = screenDeg * Math.PI / 180.0;
            x = (float)(_ax + Math.Sin(a) * len);
            y = (float)(_ay - Math.Cos(a) * len);
        }

        void BuildLegs(Scene s, Mission m, int target, bool focusOnly, bool vp, double vsx, double vsy,
                       double vlat, double vlon, float x0, float y0, float x1, float y1, float k)
        {
            s.EnsureLegs(m.Count + 2);
            s.EnsureLabels(m.Count + 2);
            for (int i = 0; i < m.Count; i++)
            {
                double px, py;
                ToScreen(_e[i], _n[i], out px, out py);
                if (i == target)
                {
                    double qx = 0, qy = 0;
                    bool hasPrev = i > 0;
                    if (hasPrev)
                    {
                        ToScreen(_e[i - 1], _n[i - 1], out qx, out qy);
                        AddLeg(s, qx, qy, px, py, LegKind.Planned, x0, y0, x1, y1);
                    }
                    if (vp)
                    {
                        AddLeg(s, vsx, vsy, px, py, LegKind.Active, x0, y0, x1, y1); // 1.3.3: bearing/distance only in the info line
                    }
                    else if (hasPrev)
                    {
                        AddLeg(s, qx, qy, px, py, LegKind.Active, x0, y0, x1, y1);
                    }
                    continue;
                }
                if (i == 0) continue;
                if (focusOnly && i != target + 1) continue;
                LegKind kind = target < 0 ? LegKind.Future : i < target ? LegKind.Done : i == target + 1 ? LegKind.Next : LegKind.Future;
                double sx, sy;
                ToScreen(_e[i - 1], _n[i - 1], out sx, out sy);
                if (AddLeg(s, sx, sy, px, py, kind, x0, y0, x1, y1) && (kind == LegKind.Future || kind == LegKind.Next))
                    AddLabel(s, m.Lat[i - 1], m.Lon[i - 1], m.Lat[i], m.Lon[i], false, k);
            }
        }

        bool AddLeg(Scene s, double ax, double ay, double bx, double by, LegKind kind, float x0, float y0, float x1, float y1)
        {
            if (!Clip(ref ax, ref ay, ref bx, ref by, x0, y0, x1, y1)) return false;
            int j = s.LegCount;
            if (j >= s.LX1.Length) return false;
            s.LX1[j] = (float)ax; s.LY1[j] = (float)ay; s.LX2[j] = (float)bx; s.LY2[j] = (float)by; s.LKind[j] = kind;
            s.LegCount = j + 1;
            return true;
        }

        /// <summary>Label for the leg just added (uses its clipped, visible part).</summary>
        void AddLabel(Scene s, double lat1, double lon1, double lat2, double lon2, bool active, float k)
        {
            int li = s.LegCount - 1;
            float ax = s.LX1[li], ay = s.LY1[li], bx = s.LX2[li], by = s.LY2[li];
            // keep the label inside the real view, not the padded clip area
            double cax = ax, cay = ay, cbx = bx, cby = by;
            float vx0, vy0, vx1, vy1;
            if (s.Mode == ViewMode.Ring) { vx0 = s.Cx - s.R; vy0 = s.Cy - s.R; vx1 = s.Cx + s.R; vy1 = s.Cy + s.R; }
            else { vx0 = 0; vy0 = 0; vx1 = s.W; vy1 = s.H; }
            if (!Clip(ref cax, ref cay, ref cbx, ref cby, vx0, vy0, vx1, vy1)) return;
            double dx = cbx - cax, dy = cby - cay;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 70 * k) return;
            double nx = -dy / len;
            // mostly vertical line: whole label to its right; otherwise centred above it.
            // The shift is horizontal/vertical with enough clearance for the slope, so text never crosses the line.
            double ux = dx / len, uy = dy / len;
            sbyte side;
            double mx = (cax + cbx) / 2, my = (cay + cby) / 2;
            // active leg: keep the label off the side where the predicted path (course) runs
            bool courseRight = active && Geo.IsFinite(_cdx) && (_cdx * -uy + _cdy * ux) > 0;
            if (Math.Abs(nx) >= 0.6)
            {
                double off = 8 * k + 8 * k * Math.Min(1.5, Math.Abs(ux / uy));
                if (courseRight) { side = -1; mx -= off; } else { side = 1; mx += off; }
            }
            else
            {
                double off = 9 * k + LabelWidthPx * k / 2 * Math.Min(1.5, Math.Abs(uy / ux));
                bool courseUp = active && Geo.IsFinite(_cdy) && _cdy < 0;
                side = 0;
                my += courseUp ? off : -off;
            }
            double half = LabelWidthPx * k / 2;
            double lx0 = side > 0 ? mx : side < 0 ? mx - 2 * half : mx - half, lx1 = side > 0 ? mx + 2 * half : side < 0 ? mx : mx + half;
            if (s.Mode == ViewMode.Ring)
            {
                double lim = s.R - 30 * k;
                if (lim < 0) return;
                double dy0 = my - s.Cy, e0 = lx0 - s.Cx, e1 = lx1 - s.Cx;
                if (e0 * e0 + dy0 * dy0 > lim * lim || e1 * e1 + dy0 * dy0 > lim * lim) return;
            }
            else if (lx0 < 6 * k || lx1 > s.W - 44 * k || my < 12 * k || my > s.H - 26 * k) return;
            int j = s.LabelCount;
            if (j >= s.LbX.Length) return;
            s.LbX[j] = (float)mx; s.LbY[j] = (float)my; s.LbSide[j] = side;
            s.LbA[j] = TextCache.Bearing(Geo.BearingDeg(lat1, lon1, lat2, lon2));
            s.LbB[j] = TextCache.Distance(Geo.DistanceM(lat1, lon1, lat2, lon2));
            s.LbActive[j] = active;
            s.LabelCount = j + 1;
        }

        void BuildDots(Scene s, Mission m, int target, bool focusOnly, float x0, float y0, float x1, float y1, float k)
        {
            s.EnsureDots(m.Count + 1);
            if (_hOk && (!focusOnly || s.ReturningHome)) AddDot(s, _hE, _hN, s.ReturningHome ? DotKind.HomeTarget : DotKind.Home, "H", x0, y0, x1, y1, k);
            for (int i = 0; i < m.Count; i++)
            {
                if (focusOnly && i != target && i != target + 1) continue;
                DotKind kind = target < 0 ? DotKind.Future : i < target ? DotKind.Done : i == target ? DotKind.Target : DotKind.Future;
                AddDot(s, _e[i], _n[i], kind, TextCache.Int(m.Seq[i]), x0, y0, x1, y1, k);
            }
        }

        void AddDot(Scene s, double e, double n, DotKind kind, string text, float x0, float y0, float x1, float y1, float k)
        {
            double x, y;
            ToScreen(e, n, out x, out y);
            if (!Inside(s, x, y, 2 * k)) return;
            int j = s.DotCount;
            if (j >= s.DX.Length) return;
            s.DX[j] = (float)x; s.DY[j] = (float)y; s.DKind[j] = kind; s.DText[j] = text;
            s.DotCount = j + 1;
        }

        bool Inside(Scene s, double x, double y, float inset)
        {
            if (double.IsNaN(x) || double.IsNaN(y)) return false;
            if (s.Mode == ViewMode.Ring)
            {
                double dx = x - s.Cx, dy = y - s.Cy, lim = s.R - inset;
                return lim > 0 && dx * dx + dy * dy <= lim * lim;
            }
            return x >= inset && y >= inset && x <= s.W - inset && y <= s.H - inset;
        }

        void BuildHints(Scene s, Mission m, int target, ViewSettings vs, bool vp, double vlat, double vlon, float k)
        {
            int n = ViewSettings.NormHints(vs.Hints);
            int first = target < 0 ? 0 : target;
            int last = target < 0 ? -1 : n == ViewSettings.HintsAll ? m.Count - 1 : Math.Min(m.Count - 1, target + n);
            s.EnsureHints(Math.Max(0, last - first + 1) + 1);
            float margin = 16 * k;
            // waypoints first, home last: a hint that overlaps an earlier one is dropped, and the target wins
            int nWp = Math.Max(0, last - first + 1);
            int total = nWp + (_hOk && vp ? 1 : 0);
            for (int q = 0; q < total; q++)
            {
                bool home = q >= nWp;
                int i = home ? -1 : first + q;
                double px, py;
                double ie = home ? _hE : _e[i], inn = home ? _hN : _n[i];
                ToScreen(ie, inn, out px, out py);
                // the H dot is not drawn in Focus, so home is always shown as an edge hint there
                bool focusHome = home && s.Mode == ViewMode.Focus && target >= 0 && !s.ReturningHome;
                if (!focusHome && Inside(s, px, py, s.Mode == ViewMode.Ring ? 8 * k : margin)) continue;
                double ox = s.Mode == ViewMode.Ring ? s.Cx : _ax, oy = s.Mode == ViewMode.Ring ? s.Cy : _ay;
                double dx = px - ox, dy = py - oy;
                double d = Math.Sqrt(dx * dx + dy * dy);
                if (!(d > 1e-6) || double.IsInfinity(d)) continue;
                dx /= d; dy /= d;
                double tx, ty;
                if (s.Mode == ViewMode.Ring)
                {
                    double rp = s.R - 34 * k;
                    if (rp < 30 * k) rp = s.R * 0.75;
                    tx = s.Cx + dx * rp; ty = s.Cy + dy * rp;
                }
                else
                {
                    double t = double.MaxValue;
                    if (dx > 1e-9) t = Math.Min(t, (s.W - margin - ox) / dx);
                    if (dx < -1e-9) t = Math.Min(t, (margin - ox) / dx);
                    if (dy > 1e-9) t = Math.Min(t, (s.H - margin - oy) / dy);
                    if (dy < -1e-9) t = Math.Min(t, (margin - oy) / dy);
                    if (t == double.MaxValue || t < 0) continue;
                    tx = ox + dx * t; ty = oy + dy * t;
                }
                double bx = tx - dx * 22 * k, by = ty - dy * 22 * k;
                bool overlap = false;
                for (int o = 0; o < s.HintCount; o++)
                {
                    double ex = s.HBX[o] - bx, ey = s.HBY[o] - by;
                    if (ex * ex + ey * ey < 24 * k * 24 * k) { overlap = true; break; }
                }
                if (overlap) continue;
                int j = s.HintCount;
                if (j >= s.HX.Length) break;
                s.HX[j] = (float)tx; s.HY[j] = (float)ty;
                s.HAngDeg[j] = (float)(Math.Atan2(dy, dx) * 180.0 / Math.PI);
                s.HBX[j] = (float)bx; s.HBY[j] = (float)by;
                s.HLX[j] = (float)(bx - dx * 36 * k); s.HLY[j] = (float)(by - dy * 36 * k);
                s.HHome[j] = home;
                s.HNum[j] = home ? "H" : TextCache.Int(m.Seq[i]);
                double hl = home ? _hLat : m.Lat[i], hn = home ? _hLon : m.Lon[i];
                s.HDist[j] = vp ? TextCache.Distance(Geo.DistanceM(vlat, vlon, hl, hn)) : TextCache.Unknown;
                s.HTarget[j] = home ? s.ReturningHome : i == target;
                s.HintCount = j + 1;
            }
        }

        static bool IsMode(string mode, string name)
        {
            return mode != null && string.Equals(mode.Trim(), name, StringComparison.OrdinalIgnoreCase);
        }

        readonly System.Collections.Generic.Dictionary<string, string> _modeLabels = new System.Collections.Generic.Dictionary<string, string>(16);

        /// <summary>Upper-case chip text for every mode except AUTO (cached per Mission Planner string).</summary>
        string ModeLabel(string mode)
        {
            if (string.IsNullOrEmpty(mode) || IsMode(mode, "AUTO")) return null;
            string r;
            if (_modeLabels.TryGetValue(mode, out r)) return r;
            if (_modeLabels.Count > 64) _modeLabels.Clear();
            var t = mode.Trim();
            if (t.Length > 16) t = t.Substring(0, 16);
            r = IsMode(t, "RTL") || IsMode(t, "SmartRTL") || IsMode(t, "SMART_RTL") ? "RTL  ›  HOME" : t.ToUpperInvariant();
            _modeLabels[mode] = r;
            return r;
        }

        /// <summary>Predicted straight path for 20 s in 1 s steps (ticks at 10 s and 20 s are drawn on it).</summary>
        /// <summary>Screen distance from the drone along a screen angle to the edge of the map (ring: inside the band).</summary>
        double EdgeDist(Scene s, double screenDeg, int w, int h, float k)
        {
            if (s.Mode == ViewMode.Ring) return Math.Max(20 * k, s.R - 30 * k);
            double a = screenDeg * Math.PI / 180.0, dx = Math.Sin(a), dy = -Math.Cos(a), t = double.MaxValue;
            double m = 4 * k;
            if (dx > 1e-9) t = Math.Min(t, (w - m - _ax) / dx); else if (dx < -1e-9) t = Math.Min(t, (m - _ax) / dx);
            if (dy > 1e-9) t = Math.Min(t, (h - m - _ay) / dy); else if (dy < -1e-9) t = Math.Min(t, (m - _ay) / dy);
            if (!Geo.IsFinite(t) || t < 20 * k) t = 20 * k;
            return t;
        }

        /// <summary>Time ticks on the predicted path: every 10 s (30 s / 60 s when that would be too dense), up to the edge.</summary>
        void BuildPrediction(Scene s, double screenCourseDeg, double gs, double lenPx, float k)
        {
            s.PredCount = 0;
            s.PredStepSec = 0;
            if (!Geo.IsFinite(gs) || gs <= 0 || !Geo.IsFinite(screenCourseDeg)) return;
            double a = screenCourseDeg * Math.PI / 180.0, perSec = gs / _mpp;
            double sx = Math.Sin(a), sy = -Math.Cos(a);
            int step = 10;
            while (step * perSec < 26 * k && step < 60) step = step == 10 ? 30 : 60;
            if (step * perSec < 26 * k) return;
            s.PredStepSec = step;
            int c = 0;
            for (int i = 1; c < Scene.PredMax; i++)
            {
                double d = i * step * perSec;
                if (d > lenPx - 24 * k) break; // keep clear of the arrow tip
                s.PredX[c] = (float)(_ax + sx * d); s.PredY[c] = (float)(_ay + sy * d); c++;
            }
            s.PredCount = c;
        }

        /// <summary>Liang–Barsky line clipping. False if fully outside or not finite.</summary>
        public static bool Clip(ref double x0, ref double y0, ref double x1, ref double y1, double xmin, double ymin, double xmax, double ymax)
        {
            if (!Geo.IsFinite(x0) || !Geo.IsFinite(y0) || !Geo.IsFinite(x1) || !Geo.IsFinite(y1)) return false;
            double dx = x1 - x0, dy = y1 - y0, t0 = 0, t1 = 1;
            if (!ClipT(-dx, x0 - xmin, ref t0, ref t1)) return false;
            if (!ClipT(dx, xmax - x0, ref t0, ref t1)) return false;
            if (!ClipT(-dy, y0 - ymin, ref t0, ref t1)) return false;
            if (!ClipT(dy, ymax - y0, ref t0, ref t1)) return false;
            double nx0 = x0 + t0 * dx, ny0 = y0 + t0 * dy, nx1 = x0 + t1 * dx, ny1 = y0 + t1 * dy;
            x0 = nx0; y0 = ny0; x1 = nx1; y1 = ny1;
            return true;
        }

        static bool ClipT(double p, double q, ref double t0, ref double t1)
        {
            if (p == 0) return q >= 0;
            double t = q / p;
            if (p < 0) { if (t > t1) return false; if (t > t0) t0 = t; }
            else { if (t < t0) return false; if (t < t1) t1 = t; }
            return true;
        }

        public static double NiceLength(double want)
        {
            if (!(want > 0) || double.IsInfinity(want)) return 100;
            double p = Math.Pow(10, Math.Floor(Math.Log10(want)));
            double f = want / p;
            double n = f < 1.5 ? 1 : f < 3.5 ? 2 : f < 7.5 ? 5 : 10;
            return n * p;
        }

        static long ComputeHash(Scene s)
        {
            unchecked
            {
                long h = 1469598103934665603L;
                h = Mix(h, s.W); h = Mix(h, s.H); h = Mix(h, (int)s.Mode); h = Mix(h, (int)s.Orient);
                h = Mix(h, s.Greyed ? 1 : 0); h = Mix(h, Q(s.RotDeg * 10));
                for (int i = 0; i < s.LegCount; i++)
                {
                    h = Mix(h, Q(s.LX1[i])); h = Mix(h, Q(s.LY1[i])); h = Mix(h, Q(s.LX2[i])); h = Mix(h, Q(s.LY2[i])); h = Mix(h, (int)s.LKind[i]);
                }
                for (int i = 0; i < s.DotCount; i++) { h = Mix(h, Q(s.DX[i])); h = Mix(h, Q(s.DY[i])); h = Mix(h, (int)s.DKind[i]); h = Mix(h, Ref(s.DText[i])); }
                for (int i = 0; i < s.LabelCount; i++) { h = Mix(h, Q(s.LbX[i])); h = Mix(h, Q(s.LbY[i])); h = Mix(h, Ref(s.LbA[i])); h = Mix(h, Ref(s.LbB[i])); h = Mix(h, s.LbSide[i]); }
                for (int i = 0; i < s.HintCount; i++) { h = Mix(h, Q(s.HX[i])); h = Mix(h, Q(s.HY[i])); h = Mix(h, Ref(s.HNum[i])); h = Mix(h, Ref(s.HDist[i])); h = Mix(h, s.HTarget[i] ? 1 : 0); }
                h = Mix(h, s.HasVehicle ? 1 : 0); h = Mix(h, s.HasHeading ? 1 : 0); h = Mix(h, s.CourseVisible ? 1 : 0);
                h = Mix(h, Q(s.VX)); h = Mix(h, Q(s.VY)); h = Mix(h, Q(s.VAngDeg * 5)); h = Mix(h, Q(s.CourseX)); h = Mix(h, Q(s.CourseY));
                h = Mix(h, s.HeadingMarkVisible ? Q(s.HeadingMarkDeg * 5) : -1);
                h = Mix(h, s.TargetMarkVisible ? Q(s.TargetMarkDeg * 5) : -1);
                h = Mix(h, s.CourseMarkVisible ? Q(s.CourseMarkDeg * 5) : -1);
                h = Mix(h, Ref(s.ScaleText)); h = Mix(h, Q(s.ScaleLen)); h = Mix(h, Ref(s.SpanText)); h = Mix(h, Ref(s.StatusText)); h = Mix(h, Ref(s.HeadingText));
                h = Mix(h, s.InfoVisible ? 1 : 0); h = Mix(h, Ref(s.InfoWp)); h = Mix(h, Ref(s.InfoBrg)); h = Mix(h, Ref(s.InfoDist)); h = Mix(h, Ref(s.InfoEta));
                h = Mix(h, s.TurnVisible ? s.TurnDir + 2 : 0); h = Mix(h, Ref(s.TurnText)); h = Mix(h, s.Arrival ? Q(s.Pulse * 20) : -1);
                h = Mix(h, s.ButtonsVisible ? 1 : 0);
                for (int i = 0; i < s.PredCount; i++) { h = Mix(h, Q(s.PredX[i])); h = Mix(h, Q(s.PredY[i])); }
                h = Mix(h, Ref(s.ModeText)); h = Mix(h, s.ReturningHome ? 1 : 0); h = Mix(h, s.Landing ? 1 : 0);
                h = Mix(h, s.LinkBack ? 1 : 0);
                return h;
            }
        }

        static long Mix(long h, int v) { unchecked { return (h ^ v) * 1099511628211L; } }
        static int Q(float v) { if (float.IsNaN(v) || float.IsInfinity(v)) return int.MinValue; double q = Math.Round(v * 2.0); return q > int.MaxValue ? int.MaxValue : q < -int.MaxValue ? -int.MaxValue : (int)q; }
        static int Ref(string s) { return s == null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(s); }
    }
}
