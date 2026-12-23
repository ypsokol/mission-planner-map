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
        const double ReoriginM = 30000.0;

        LocalFrame _frame;
        readonly Countdown _eta = new Countdown();
        public readonly AutoZoom Auto = new AutoZoom();
        bool _hOk; double _hLat, _hLon, _hE, _hN;
        int _autoMissionVersion = -1;
        /// <summary>Below this ground speed the ETA is unknown.</summary>
        public const double EtaMinSpeed = 0.5;
        int _missionVersion = -1;
        double[] _e = new double[64], _n = new double[64];

        // per-build view transform and visible area
        double _ce, _cn, _ax, _ay, _mpp, _cos, _sin;
        /// <summary>Vertical squash of the ground (Disc view: ellipse height / width); 1 in Ring and Focus.</summary>
        double _ky = 1.0;

        // Disc view state: drone height in the ellipse (smoothed), corridor leg origin, flowing bars
        double _dv = Layout.DiscAnchorForward, _dvT = double.NaN;
        bool _back;
        int _legKey = int.MinValue;
        double _legLat, _legLon;
        bool _off;
        double _flow, _flowT = double.NaN;
        float _vx0, _vy0, _vx1, _vy1;

        /// <summary>Where the pilot is flying to: home in RTL, else the mission target.</summary>
        struct Nav
        {
            public bool Ok, Home;
            public double Lat, Lon;
            /// <summary>Identifies the target for auto zoom and ETA (waypoint seq, or -1000 for home).</summary>
            public int Key;
            /// <summary>Index of the mission target in <see cref="Mission"/>, -1 if none or going home.</summary>
            public int Index;
        }

        public void Build(Scene s, Mission m, ref FrameInput inp, ViewSettings vs, int w, int h, float k)
        {
            if (s == null || m == null || vs == null) return;
            if (!(k > 0.25f && k < 8f)) k = 1f;
            ResetScene(s, vs, ref inp, w, h, k);
            if (w < 40 || h < 40) { s.Hash = 0; return; }

            var v = inp.Vehicle;
            bool vp = Geo.IsValidLatLon(v.Lat, v.Lon);
            bool hdgOk = Geo.IsFinite(inp.HeadingDeg);
            double heading = hdgOk ? Geo.NormDeg(inp.HeadingDeg) : double.NaN;

            PrepareFrame(m, vp, v.Lat, v.Lon);
            ResolveHome(m, ref v);
            int target = ResolveTarget(s, m, ref v);
            Nav nav = ResolveNav(s, m, target);
            bool haveCentre = SetWorldCentre(m, vp, ref v, target);

            bool trackUp = vs.Orient == MapOrientation.TrackUp && hdgOk;
            double rot = trackUp ? -heading : 0.0;
            s.RotDeg = (float)rot;
            _cos = Math.Cos(rot * Math.PI / 180.0); _sin = Math.Sin(rot * Math.PI / 180.0);

            double span = ChooseSpan(m, ref inp, vs, vp, ref nav);
            SetViewport(s, vs, w, h, k, span, trackUp, AnchorTarget(ref inp, hdgOk, rot), inp.NowSec);

            if (haveCentre) BuildMap(s, m, vs, vp, target, k);
            if (vp) BuildVehicle(s, ref inp, vs, ref nav, hdgOk, heading, rot, k);
            if (vs.View == ViewMode.Disc) { UpdateFlow(vs, ref inp); if (vp && nav.Ok) BuildCorridor(s, m, vs, ref inp, ref nav, k, span); }
            BuildReadouts(s, ref inp, vs, vp, ref nav);
            BuildDecorations(s, vs, span, k);
            s.StatusText = StatusFor(inp.Link, vp, m.Count);
            s.Hash = ComputeHash(s);
        }

        static void ResetScene(Scene s, ViewSettings vs, ref FrameInput inp, int w, int h, float k)
        {
            s.W = w; s.H = h; s.K = k;
            s.Mode = vs.View; s.Orient = vs.Orient; s.Link = inp.Link;
            s.Greyed = inp.Link == LinkState.Stale || inp.Link == LinkState.Lost;
            s.LegCount = s.DotCount = s.HintCount = 0;
            s.HasVehicle = s.HasHeading = s.CourseVisible = false;
            s.InfoVisible = s.Arrival = s.PulseOn = false;
            s.InfoWp = s.InfoBrg = s.InfoDist = s.InfoEta = null;
            s.Pulse = 0;
            s.HeadingMarkVisible = s.TargetMarkVisible = s.CourseMarkVisible = false;
            s.ScaleVisible = false;
            s.ScaleText = s.SpanText = s.StatusText = s.HeadingText = null;
            s.RotDeg = 0;
            s.PredCount = 0;
            s.TapeOn = s.TapeCourseOn = s.TapeTargetOn = false;
            s.CorrOn = s.CorrOff = false; s.CorrBarCount = 0; s.OffText = null;
            s.Motion = vs.Motion; s.Ry = 0;
            s.LinkBack = inp.LinkBack;
            s.MenuBtn = new Btn { X = w - Layout.MenuBtnInset * k, Y = Layout.MenuBtnInset * k, R = Layout.MenuBtnRadius * k };
        }

        /// <summary>Home: the one the vehicle uses, else the mission's.</summary>
        void ResolveHome(Mission m, ref VehicleSample v)
        {
            _hOk = Geo.IsValidLatLon(v.HomeLat, v.HomeLon);
            if (_hOk) { _hLat = v.HomeLat; _hLon = v.HomeLon; }
            else if (m.HasHome) { _hOk = true; _hLat = m.HomeLat; _hLon = m.HomeLon; }
            if (_hOk) _frame.ToLocal(_hLat, _hLon, out _hE, out _hN);
        }

        /// <summary>
        /// Index of the mission target. RTL retargets everything to home and LAND has no target:
        /// then every mission leg counts as passed (grey).
        /// </summary>
        int ResolveTarget(Scene s, Mission m, ref VehicleSample v)
        {
            s.ReturningHome = IsRtl(v.Mode) && _hOk;
            s.Landing = IsMode(v.Mode, "LAND");
            return s.ReturningHome || s.Landing ? m.Count : m.ResolveTarget(v.WpNo);
        }

        Nav ResolveNav(Scene s, Mission m, int target)
        {
            var nav = new Nav { Key = int.MinValue, Index = target < m.Count ? target : -1 };
            if (s.ReturningHome) { nav.Ok = nav.Home = true; nav.Lat = _hLat; nav.Lon = _hLon; nav.Key = -1000; }
            else if (nav.Index >= 0) { nav.Ok = true; nav.Lat = m.Lat[nav.Index]; nav.Lon = m.Lon[nav.Index]; nav.Key = m.Seq[nav.Index]; }
            return nav;
        }

        /// <summary>World point shown at the anchor: the vehicle, else the target, home or first waypoint. False when there is nothing to show.</summary>
        bool SetWorldCentre(Mission m, bool vp, ref VehicleSample v, int target)
        {
            if (vp) _frame.ToLocal(v.Lat, v.Lon, out _ce, out _cn);
            else if (target >= 0 && target < m.Count) { _ce = _e[target]; _cn = _n[target]; }
            else if (_hOk) { _ce = _hE; _cn = _hN; }
            else if (m.Count > 0) { _ce = _e[0]; _cn = _n[0]; }
            else return false;
            return true;
        }

        /// <summary>View span in metres: the user's zoom, zoomed in near the target (and back out after the waypoint just passed).</summary>
        double ChooseSpan(Mission m, ref FrameInput inp, ViewSettings vs, bool vp, ref Nav nav)
        {
            var v = inp.Vehicle;
            bool on = vs.AutoZoom && vp && nav.Ok && v.Armed && inp.Link == LinkState.Live;
            if (m.Version != _autoMissionVersion) { Auto.Reset(); _autoMissionVersion = m.Version; }
            double dT = double.NaN, dP = double.NaN;
            if (on)
            {
                dT = Geo.DistanceM(v.Lat, v.Lon, nav.Lat, nav.Lon);
                if (!nav.Home && nav.Index > 0) dP = Geo.DistanceM(v.Lat, v.Lon, m.Lat[nav.Index - 1], m.Lon[nav.Index - 1]);
            }
            bool final = nav.Home || nav.Index == m.Count - 1;
            return Auto.Update(on, vs.ZoomSpanM, dT, dP, inp.GroundSpeed, final, nav.Key, inp.NowSec);
        }

        /// <summary>Sets the ring (or Focus) geometry, the metres-per-pixel scale and the visible area.</summary>
        void SetViewport(Scene s, ViewSettings vs, int w, int h, float k, double span, bool trackUp, double dvTarget, double now)
        {
            _ky = 1.0;
            if (vs.View == ViewMode.Disc)
            {
                // tape and its marks on top, ground ellipse below; the ellipse is the circle of radius span / 2 squashed to ry / rx
                float top = (Layout.TapeTop + Layout.TapeHeight + Layout.TapeMarkBand) * k, bottom = Layout.DiscBottom * k;
                float availH = Math.Max(2 * Layout.RingMinRadius * k, h - top - bottom);
                float rx = Math.Max(Layout.RingMinRadius, w / 2f - Layout.DiscMarginX * k), ry = availH / 2f;
                if (rx > ry / Layout.DiscMinRatio) rx = (float)(ry / Layout.DiscMinRatio);
                if (ry > rx * Layout.DiscMaxRatio) ry = (float)(rx * Layout.DiscMaxRatio);
                s.R = rx; s.Ry = ry; s.Cx = w / 2f; s.Cy = top + availH / 2f;
                _ky = ry / rx;
                SmoothAnchor(dvTarget, now);
                _ax = s.Cx; _ay = s.Cy - _dv * ry;
                _mpp = span / (2.0 * rx);
                _vx0 = s.Cx - rx; _vy0 = s.Cy - ry; _vx1 = s.Cx + rx; _vy1 = s.Cy + ry;
            }
            else if (vs.View == ViewMode.Ring)
            {
                // keep the top free for the info line so the ring never jumps when it appears
                float top = vs.InfoLine ? Layout.InfoBand * k : 0f;
                s.R = Math.Max(Layout.RingMinRadius, Math.Min(w, h - top) / 2f - Layout.RingMargin * k);
                s.Cx = w / 2f; s.Cy = (h + top) / 2f;
                _ax = s.Cx; _ay = s.Cy;
                _mpp = span / (2.0 * s.R);
                _vx0 = s.Cx - s.R; _vy0 = s.Cy - s.R; _vx1 = s.Cx + s.R; _vy1 = s.Cy + s.R;
            }
            else
            {
                s.R = 0; s.Cx = w / 2f; s.Cy = h / 2f;
                _ax = w / 2.0; _ay = h * (trackUp ? Layout.FocusAnchorTrackUp : 0.5);
                _mpp = span / Math.Min(w, h);
                _vx0 = 0; _vy0 = 0; _vx1 = w; _vy1 = h;
            }
        }

        /// <summary>Legs, waypoint dots, edge hints and the RTL line to home.</summary>
        void BuildMap(Scene s, Mission m, ViewSettings vs, bool vp, int target, float k)
        {
            float pad = Layout.ClipPad * k;
            float cx0 = _vx0 - pad, cy0 = _vy0 - pad, cx1 = _vx1 + pad, cy1 = _vy1 + pad;
            bool focusOnly = vs.View == ViewMode.Focus && target >= 0;
            bool disc = vs.View == ViewMode.Disc; // Disc: the corridor replaces the active and planned legs
            BuildLegs(s, m, target, focusOnly, vp, disc, _ax, _ay, cx0, cy0, cx1, cy1);
            BuildDots(s, m, target, focusOnly, _vx0, _vy0, _vx1, _vy1, k);
            BuildHints(s, m, target, vs, vp, k);
            if (s.ReturningHome && vp && !disc)
            {
                double hx, hy;
                ToScreen(_hE, _hN, out hx, out hy);
                AddLeg(s, _ax, _ay, hx, hy, LegKind.Active, cx0, cy0, cx1, cy1);
            }
        }

        /// <summary>The drone, its nose line, the predicted path and the rim marks.</summary>
        void BuildVehicle(Scene s, ref FrameInput inp, ViewSettings vs, ref Nav nav, bool hdgOk, double heading, double rot, float k)
        {
            var v = inp.Vehicle;
            bool ring = vs.View == ViewMode.Ring;
            s.HasVehicle = true;
            s.VX = (float)_ax; s.VY = (float)_ay;
            if (hdgOk)
            {
                s.HasHeading = true;
                s.HeadingText = TextCache.Bearing(heading);
                double a = heading + rot;
                s.VAngDeg = (float)Geo.NormDeg(a);
                Ray(a, EdgeDist(s, a, s.W, s.H, k), out s.HeadX, out s.HeadY); // nose line runs to the edge of the map
            }
            if (inp.CourseVisible && Geo.IsFinite(inp.CourseDeg) && Geo.IsFinite(inp.GroundSpeed) && inp.GroundSpeed > 0)
            {
                // predicted path runs to the edge of the map; time ticks along it
                double len = EdgeDist(s, inp.CourseDeg + rot, s.W, s.H, k);
                s.CourseVisible = true;
                Ray(inp.CourseDeg + rot, len, out s.CourseX, out s.CourseY);
                BuildPrediction(s, inp.CourseDeg + rot, inp.GroundSpeed, len, k);
                s.CourseMarkVisible = ring;
                s.CourseMarkDeg = (float)Geo.NormDeg(inp.CourseDeg + rot);
            }
            if (vs.View == ViewMode.Disc)
            {
                if (hdgOk)
                {
                    s.TapeOn = true; s.TapeHdg = (float)heading;
                    if (s.CourseVisible)
                    {
                        s.TapeCourseOn = true; s.TapeCourseDeg = (float)Geo.NormDeg(inp.CourseDeg);
                        s.TapeCourseRel = (float)Geo.DiffDeg(inp.CourseDeg, heading);
                    }
                    if (nav.Ok)
                    {
                        double bt = Geo.BearingDeg(v.Lat, v.Lon, nav.Lat, nav.Lon);
                        if (Geo.IsFinite(bt)) { s.TapeTargetOn = true; s.TapeTargetDeg = (float)Geo.NormDeg(bt); s.TapeTargetRel = (float)Geo.DiffDeg(bt, heading); }
                    }
                }
                return;
            }
            if (!ring) return;
            if (hdgOk) { s.HeadingMarkVisible = true; s.HeadingMarkDeg = (float)Geo.NormDeg(heading + rot); }
            if (nav.Ok)
            {
                double b = Geo.BearingDeg(v.Lat, v.Lon, nav.Lat, nav.Lon);
                if (Geo.IsFinite(b)) { s.TargetMarkVisible = true; s.TargetMarkDeg = (float)Geo.NormDeg(b + rot); }
            }
        }

        /// <summary>Pilot readouts: info line (WP, bearing, distance, ETA) and the arrival pulse.</summary>
        void BuildReadouts(Scene s, ref FrameInput inp, ViewSettings vs, bool vp, ref Nav nav)
        {
            if (!(vp && nav.Ok && vs.InfoLine)) _eta.Reset();
            if (!(vp && nav.Ok)) return;
            var v = inp.Vehicle;
            double dist = Geo.DistanceM(v.Lat, v.Lon, nav.Lat, nav.Lon);
            if (vs.InfoLine)
            {
                s.InfoVisible = true;
                s.InfoWp = nav.Home ? TextCache.HomeLabel : TextCache.Wp(nav.Key);
                s.InfoBrg = TextCache.Bearing(Geo.BearingDeg(v.Lat, v.Lon, nav.Lat, nav.Lon));
                s.InfoDist = TextCache.Distance(dist);
                double gs = inp.GroundSpeed;
                double raw = inp.Link == LinkState.Live && Geo.IsFinite(gs) && gs >= EtaMinSpeed ? dist / gs : double.NaN;
                s.InfoEta = TextCache.Clock(_eta.Update(raw, inp.NowSec, nav.Key));
            }
            if (dist <= vs.ArrivalM)
            {
                s.Arrival = true;
                double ph = Geo.IsFinite(inp.NowSec) ? inp.NowSec * 1.5 : 0;
                s.Pulse = (float)(0.5 + 0.5 * Math.Sin(ph * 2 * Math.PI));
            }
            else if (vs.View == ViewMode.Disc && vs.Motion && inp.Vehicle.Armed && inp.Link == LinkState.Live && Geo.IsFinite(inp.NowSec))
            {
                s.PulseOn = true; // slow idle pulse of the target ring
                s.Pulse = (float)(0.5 + 0.5 * Math.Sin(inp.NowSec * 0.6 * 2 * Math.PI));
            }
        }

        /// <summary>North arrow position, span text, and the scale bar in Focus.</summary>
        void BuildDecorations(Scene s, ViewSettings vs, double span, float k)
        {
            s.NorthX = Layout.NorthX * k; s.NorthY = Layout.NorthY * k;
            s.SpanM = span;
            bool auto = Auto.Active || Auto.Held;
            if (vs.View != ViewMode.Focus)
            {
                s.SpanText = auto ? TextCache.SpanAuto(span) : TextCache.Span(vs.ZoomIndex);
                return;
            }
            if (auto) s.SpanText = TextCache.SpanAuto(span); // Focus: drawn bottom-right
            double nice = NiceLength(s.W * 0.25 * _mpp);
            s.ScaleVisible = true;
            s.ScaleLen = (float)(nice / _mpp);
            s.ScaleX = Layout.ScaleBarX * k; s.ScaleY = s.H - Layout.ScaleBarFromBottom * k;
            s.ScaleText = TextCache.Distance(nice);
        }

        static string StatusFor(LinkState link, bool vp, int missionCount)
        {
            if (link == LinkState.NoData && !vp) return "NO DATA";
            if (link == LinkState.Lost) return "LINK LOST";
            if (link == LinkState.Stale) return "LINK STALE";
            if (!vp) return "NO GPS";
            if (missionCount == 0) return "NO MISSION";
            return null;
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
            Buffers.Ensure(ref _e, m.Count);
            Buffers.Ensure(ref _n, m.Count);
            for (int i = 0; i < m.Count; i++) _frame.ToLocal(m.Lat[i], m.Lon[i], out _e[i], out _n[i]);
            _missionVersion = m.Version;
        }

        void ToScreen(double e, double n, out double x, out double y)
        {
            double de = (e - _ce) / _mpp, dn = (n - _cn) / _mpp;
            x = _ax + de * _cos + dn * _sin;
            y = _ay - (-de * _sin + dn * _cos) * _ky;
        }

        void Ray(double screenDeg, double len, out float x, out float y)
        {
            double a = screenDeg * Math.PI / 180.0;
            x = (float)(_ax + Math.Sin(a) * len);
            y = (float)(_ay - Math.Cos(a) * len * _ky);
        }

        void BuildLegs(Scene s, Mission m, int target, bool focusOnly, bool vp, bool disc, double vsx, double vsy,
                       float x0, float y0, float x1, float y1)
        {
            Buffers.Ensure(ref s.Legs, m.Count + 2);
            for (int i = 0; i < m.Count; i++)
            {
                double px, py;
                ToScreen(_e[i], _n[i], out px, out py);
                if (i == target)
                {
                    if (disc) continue;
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
                AddLeg(s, sx, sy, px, py, kind, x0, y0, x1, y1);
            }
        }

        bool AddLeg(Scene s, double ax, double ay, double bx, double by, LegKind kind, float x0, float y0, float x1, float y1)
        {
            if (!Clip(ref ax, ref ay, ref bx, ref by, x0, y0, x1, y1)) return false;
            int j = s.LegCount;
            if (j >= s.Legs.Length) return false;
            s.Legs[j] = new Leg { X1 = (float)ax, Y1 = (float)ay, X2 = (float)bx, Y2 = (float)by, Kind = kind };
            s.LegCount = j + 1;
            return true;
        }

        void BuildDots(Scene s, Mission m, int target, bool focusOnly, float x0, float y0, float x1, float y1, float k)
        {
            Buffers.Ensure(ref s.Dots, m.Count + 1);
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
            if (j >= s.Dots.Length) return;
            float sc = 1f;
            if (s.Mode == ViewMode.Disc) sc = (float)Math.Max(0.75, Math.Min(1.2, 1.0 + 0.2 * (y - s.Cy) / s.Ry)); // further up = further away = smaller
            s.Dots[j] = new Dot { X = (float)x, Y = (float)y, Kind = kind, Text = text, Sc = sc };
            s.DotCount = j + 1;
        }

        bool Inside(Scene s, double x, double y, float inset)
        {
            if (double.IsNaN(x) || double.IsNaN(y)) return false;
            if (s.Mode == ViewMode.Disc)
            {
                double rx = s.R - inset, ry = s.Ry - inset * _ky;
                if (!(rx > 0 && ry > 0)) return false;
                double ex = (x - s.Cx) / rx, ey = (y - s.Cy) / ry;
                return ex * ex + ey * ey <= 1.0;
            }
            if (s.Mode == ViewMode.Ring)
            {
                double dx = x - s.Cx, dy = y - s.Cy, lim = s.R - inset;
                return lim > 0 && dx * dx + dy * dy <= lim * lim;
            }
            return x >= inset && y >= inset && x <= s.W - inset && y <= s.H - inset;
        }

        void BuildHints(Scene s, Mission m, int target, ViewSettings vs, bool vp, float k)
        {
            int n = ViewSettings.NormHints(vs.Hints);
            int first = target < 0 ? 0 : target;
            int last = target < 0 ? -1 : n == ViewSettings.HintsAll ? m.Count - 1 : Math.Min(m.Count - 1, target + n);
            Buffers.Ensure(ref s.Hints, Math.Max(0, last - first + 1) + 1);
            float margin = Layout.HintFocusMargin * k;
            bool ringLike = s.Mode != ViewMode.Focus;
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
                if (!focusHome && Inside(s, px, py, ringLike ? Layout.HintRingDotInset * k : margin)) continue;
                double ox = ringLike ? s.Cx : _ax, oy = ringLike ? s.Cy : _ay;
                double dx = px - ox, dy = py - oy;
                double d = Math.Sqrt(dx * dx + dy * dy);
                if (!(d > 1e-6) || double.IsInfinity(d)) continue;
                dx /= d; dy /= d;
                double tx, ty;
                if (s.Mode == ViewMode.Disc)
                {
                    // pointer on the ellipse, turned along the rim normal
                    double eu = (px - s.Cx) / s.R, ev = (py - s.Cy) / s.Ry, et = 1.0 / Math.Sqrt(eu * eu + ev * ev);
                    double inset = Layout.DiscHintInset * k;
                    tx = s.Cx + eu * et * (s.R - inset); ty = s.Cy + ev * et * (s.Ry - inset * _ky);
                    double nxn = eu * et / s.R, nyn = ev * et / s.Ry, nl = Math.Sqrt(nxn * nxn + nyn * nyn);
                    if (nl > 1e-12) { dx = nxn / nl; dy = nyn / nl; }
                }
                else if (s.Mode == ViewMode.Ring)
                {
                    double rp = s.R - Layout.HintRingInset * k;
                    if (rp < Layout.HintRingMinRadius * k) rp = s.R * 0.75;
                    tx = s.Cx + dx * rp; ty = s.Cy + dy * rp;
                }
                else
                {
                    double t = RayToRect(ox, oy, dx, dy, s.W, s.H, margin);
                    if (t == double.MaxValue || t < 0) continue;
                    tx = ox + dx * t; ty = oy + dy * t;
                }
                double bx = tx - dx * Layout.HintBadgeBack * k, by = ty - dy * Layout.HintBadgeBack * k;
                bool overlap = false;
                for (int o = 0; o < s.HintCount; o++)
                {
                    double ex = s.Hints[o].BadgeX - bx, ey = s.Hints[o].BadgeY - by;
                    if (ex * ex + ey * ey < Layout.HintMinGap * k * Layout.HintMinGap * k) { overlap = true; break; }
                }
                if (overlap) continue;
                int j = s.HintCount;
                if (j >= s.Hints.Length) break;
                s.Hints[j] = new Hint
                {
                    X = (float)tx, Y = (float)ty,
                    AngDeg = (float)(Math.Atan2(dy, dx) * 180.0 / Math.PI),
                    BadgeX = (float)bx, BadgeY = (float)by,
                    Home = home,
                    Num = home ? "H" : TextCache.Int(m.Seq[i]),
                    Target = home ? s.ReturningHome : i == target,
                };
                s.HintCount = j + 1;
            }
        }

        static bool IsMode(string mode, string name)
        {
            return mode != null && string.Equals(mode.Trim(), name, StringComparison.OrdinalIgnoreCase);
        }

        static bool IsRtl(string mode)
        {
            return IsMode(mode, "RTL") || IsMode(mode, "SmartRTL") || IsMode(mode, "SMART_RTL");
        }

        /// <summary>Screen distance from the drone along a screen angle to the edge of the map (ring: inside the band).</summary>
        double EdgeDist(Scene s, double screenDeg, int w, int h, float k)
        {
            if (s.Mode == ViewMode.Disc)
            {
                // ray from the drone (per unit of length: sin a across, cos a * ky up) to the ellipse shrunk by the inset
                double ad = screenDeg * Math.PI / 180.0, dxu = Math.Sin(ad), dyu = -Math.Cos(ad) * _ky;
                double rx = s.R - Layout.DiscLineInset * k, ry = s.Ry - Layout.DiscLineInset * k * _ky;
                double ox = _ax - s.Cx, oy = _ay - s.Cy;
                double qa = dxu * dxu / (rx * rx) + dyu * dyu / (ry * ry);
                double qb = 2 * (ox * dxu / (rx * rx) + oy * dyu / (ry * ry));
                double qc = ox * ox / (rx * rx) + oy * oy / (ry * ry) - 1;
                double dsc = qb * qb - 4 * qa * qc;
                double tt = qa > 0 && dsc >= 0 ? (-qb + Math.Sqrt(dsc)) / (2 * qa) : 0;
                return !Geo.IsFinite(tt) || tt < Layout.MinLineLength * k ? Layout.MinLineLength * k : tt;
            }
            if (s.Mode == ViewMode.Ring) return Math.Max(Layout.MinLineLength * k, s.R - Layout.LineEndInsetRing * k);
            double a = screenDeg * Math.PI / 180.0;
            double t = RayToRect(_ax, _ay, Math.Sin(a), -Math.Cos(a), w, h, Layout.LineEndInsetFocus * k);
            return !Geo.IsFinite(t) || t < Layout.MinLineLength * k ? Layout.MinLineLength * k : t;
        }

        /// <summary>Distance along the unit direction (dx, dy) from (ox, oy) to the border of the w×h rectangle shrunk by margin. MaxValue if the direction is zero.</summary>
        static double RayToRect(double ox, double oy, double dx, double dy, double w, double h, double margin)
        {
            double t = double.MaxValue;
            if (dx > 1e-9) t = Math.Min(t, (w - margin - ox) / dx);
            else if (dx < -1e-9) t = Math.Min(t, (margin - ox) / dx);
            if (dy > 1e-9) t = Math.Min(t, (h - margin - oy) / dy);
            else if (dy < -1e-9) t = Math.Min(t, (margin - oy) / dy);
            return t;
        }

        /// <summary>Time ticks on the predicted path: every 10 s (30 s / 60 s when that would be too dense), up to the edge.</summary>
        void BuildPrediction(Scene s, double screenCourseDeg, double gs, double lenPx, float k)
        {
            s.PredCount = 0;
            s.PredStepSec = 0;
            if (!Geo.IsFinite(gs) || gs <= 0 || !Geo.IsFinite(screenCourseDeg)) return;
            double a = screenCourseDeg * Math.PI / 180.0, perSec = gs / _mpp;
            double sx = Math.Sin(a), sy = -Math.Cos(a) * _ky;
            int step = 10;
            while (step * perSec < Layout.TickMinSpacing * k && step < 60) step = step == 10 ? 30 : 60;
            if (step * perSec < Layout.TickMinSpacing * k) return;
            s.PredStepSec = step;
            int c = 0;
            for (int i = 1; c < Scene.PredMax; i++)
            {
                double d = i * step * perSec;
                if (d > lenPx - Layout.TickArrowClear * k) break; // keep clear of the arrow tip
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

        /// <summary>Where the drone sits in the ellipse: low while flying forward, high while flying backwards (room for the way back). Hysteresis 90°/120°.</summary>
        double AnchorTarget(ref FrameInput inp, bool hdgOk, double rot)
        {
            bool known = inp.CourseVisible && hdgOk && Geo.IsFinite(inp.CourseDeg) && Geo.IsFinite(inp.GroundSpeed) && inp.GroundSpeed >= 2.0;
            if (!known) { _back = false; return Layout.DiscAnchorForward; }
            double diff = Math.Abs(Geo.DiffDeg(inp.CourseDeg + rot, 0.0)); // course on the screen: down = backwards
            if (diff > 120) _back = true; else if (diff < 90) _back = false;
            return _back ? Layout.DiscAnchorBackward : Layout.DiscAnchorForward;
        }

        /// <summary>Eases the drone's height in the ellipse (tau 0.6 s); jumps on the first frame, after a gap or when time goes back.</summary>
        void SmoothAnchor(double target, double now)
        {
            if (!Geo.IsFinite(now)) { _dv = target; return; }
            double dt = double.IsNaN(_dvT) ? double.NaN : now - _dvT;
            _dvT = now;
            if (double.IsNaN(dt) || dt <= 0 || dt > 2.0) { _dv = target; return; }
            _dv += (target - _dv) * (1.0 - Math.Exp(-dt / 0.6));
            if (Math.Abs(target - _dv) < 1e-3) _dv = target; // under a third of a pixel: settle, so the cached background stops being rebuilt
        }

        /// <summary>Phase 0..1 of the flowing corridor bars: runs while flying (cycles per second follow the ground speed), holds when hovering.</summary>
        void UpdateFlow(ViewSettings vs, ref FrameInput inp)
        {
            double now = inp.NowSec;
            if (!Geo.IsFinite(now)) return;
            double dt = double.IsNaN(_flowT) ? 0 : now - _flowT;
            _flowT = now;
            if (dt < 0 || dt > 1.0) dt = 0;
            double gs = inp.GroundSpeed;
            if (!vs.Motion || inp.Link != LinkState.Live || !Geo.IsFinite(gs) || gs < 0.8) return;
            double rate = Math.Max(0.4, Math.Min(2.5, gs / Layout.CorridorBarM));
            _flow += dt * rate;
            _flow -= Math.Floor(_flow);
        }

        /// <summary>
        /// Corridor of ±CorridorM around the active leg (previous waypoint → target; in RTL from where the return began).
        /// Inside it the drone is on track; outside, the scene flags it (with 15 % hysteresis) and gives the cross-track distance.
        /// </summary>
        void BuildCorridor(Scene s, Mission m, ViewSettings vs, ref FrameInput inp, ref Nav nav, float k, double span)
        {
            double olat, olon;
            if (!nav.Home && nav.Index > 0) { olat = m.Lat[nav.Index - 1]; olon = m.Lon[nav.Index - 1]; }
            else
            {
                if (nav.Key != _legKey)
                {
                    if (!nav.Home && _hOk) { _legLat = _hLat; _legLon = _hLon; }
                    else { _legLat = inp.Vehicle.Lat; _legLon = inp.Vehicle.Lon; }
                }
                olat = _legLat; olon = _legLon;
            }
            if (nav.Key != _legKey) { _legKey = nav.Key; _off = false; }
            double ox, oy;
            _frame.ToLocal(olat, olon, out ox, out oy);
            double tx = nav.Home ? _hE : _e[nav.Index], ty = nav.Home ? _hN : _n[nav.Index];
            double dx = tx - ox, dy = ty - oy, len = Math.Sqrt(dx * dx + dy * dy);
            if (!(len > 1.0) || double.IsInfinity(len)) return;
            double ux = dx / len, uy = dy / len, nx = -uy, ny = ux; // n points to the left of the flight direction
            double vx = _ce - ox, vy = _cn - oy;
            double along = vx * ux + vy * uy, xte = Math.Abs(vx * nx + vy * ny), half = vs.CorridorM;
            if (_off) { if (xte < half * 0.85) _off = false; }
            else if (xte > half) _off = true;
            double t0 = Math.Min(len, Math.Max(0.0, along - Layout.CorridorBehindM));
            double t1 = Math.Min(len, Math.Max(t0, along) + span); // only the stretch that can be on screen: bar spacing stays fixed on long legs
            if (t1 - t0 < 1.0) return;
            s.CorrOn = true; s.CorrOff = _off;
            if (_off) s.OffText = TextCache.OffTrack(xte);
            Corner(s, 0, ox + ux * t0 + nx * half, oy + uy * t0 + ny * half);
            Corner(s, 1, ox + ux * t0 - nx * half, oy + uy * t0 - ny * half);
            Corner(s, 2, ox + ux * t1 - nx * half, oy + uy * t1 - ny * half);
            Corner(s, 3, ox + ux * t1 + nx * half, oy + uy * t1 + ny * half);
            // bars across the corridor, flowing towards the target; they fade in at the start and out at the target
            double step = Math.Max(Layout.CorridorBarM, Layout.CorridorBarMinPx * k * _mpp), run = t1 - t0;
            if (run / step > Layout.CorridorBarMax - 2) step = run / (Layout.CorridorBarMax - 2);
            double phase = vs.Motion ? _flow : 0.0;
            int c = 0;
            for (int j = 0; c < Layout.CorridorBarMax; j++)
            {
                double t = t0 + (j + phase) * step;
                if (t > t1) break;
                double a = Math.Min(1.0, Math.Min((t - t0) / step, (len - t) / step));
                if (a <= 0.02) continue;
                double x1, y1, x2, y2;
                ToScreen(ox + ux * t + nx * half, oy + uy * t + ny * half, out x1, out y1);
                ToScreen(ox + ux * t - nx * half, oy + uy * t - ny * half, out x2, out y2);
                s.CorrBarX1[c] = (float)x1; s.CorrBarY1[c] = (float)y1; s.CorrBarX2[c] = (float)x2; s.CorrBarY2[c] = (float)y2;
                s.CorrBarA[c] = (byte)(a * 255);
                c++;
            }
            s.CorrBarCount = c;
        }

        void Corner(Scene s, int i, double e, double n)
        {
            double x, y;
            ToScreen(e, n, out x, out y);
            s.CorrX[i] = (float)x; s.CorrY[i] = (float)y;
        }

        public static double NiceLength(double want)
        {
            if (!(want > 0) || double.IsInfinity(want)) return 100;
            double p = Math.Pow(10, Math.Floor(Math.Log10(want)));
            double f = want / p;
            double n = f < 1.5 ? 1 : f < 3.5 ? 2 : f < 7.5 ? 5 : 10;
            return n * p;
        }

        /// <summary>Fingerprint of everything drawn; the window re-renders only when it changes.</summary>
        static long ComputeHash(Scene s)
        {
            var h = Fnv64.Start();
            h.Add(s.W); h.Add(s.H); h.Add((int)s.Mode); h.Add((int)s.Orient);
            h.Add(s.Greyed ? 1 : 0); h.Add(Q(s.RotDeg * 10));
            for (int i = 0; i < s.LegCount; i++)
            {
                h.Add(Q(s.Legs[i].X1)); h.Add(Q(s.Legs[i].Y1)); h.Add(Q(s.Legs[i].X2)); h.Add(Q(s.Legs[i].Y2)); h.Add((int)s.Legs[i].Kind);
            }
            for (int i = 0; i < s.DotCount; i++) { h.Add(Q(s.Dots[i].X)); h.Add(Q(s.Dots[i].Y)); h.Add((int)s.Dots[i].Kind); h.Add(Ref(s.Dots[i].Text)); }
            for (int i = 0; i < s.HintCount; i++) { h.Add(Q(s.Hints[i].X)); h.Add(Q(s.Hints[i].Y)); h.Add(Ref(s.Hints[i].Num)); h.Add(s.Hints[i].Target ? 1 : 0); }
            h.Add(s.HasVehicle ? 1 : 0); h.Add(s.HasHeading ? 1 : 0); h.Add(s.CourseVisible ? 1 : 0);
            h.Add(Q(s.VX)); h.Add(Q(s.VY)); h.Add(Q(s.VAngDeg * 5)); h.Add(Q(s.CourseX)); h.Add(Q(s.CourseY));
            h.Add(s.HeadingMarkVisible ? Q(s.HeadingMarkDeg * 5) : -1);
            h.Add(s.TargetMarkVisible ? Q(s.TargetMarkDeg * 5) : -1);
            h.Add(s.CourseMarkVisible ? Q(s.CourseMarkDeg * 5) : -1);
            h.Add(Ref(s.ScaleText)); h.Add(Q(s.ScaleLen)); h.Add(Ref(s.SpanText)); h.Add(Ref(s.StatusText)); h.Add(Ref(s.HeadingText));
            h.Add(s.InfoVisible ? 1 : 0); h.Add(Ref(s.InfoWp)); h.Add(Ref(s.InfoBrg)); h.Add(Ref(s.InfoDist)); h.Add(Ref(s.InfoEta));
            h.Add(s.Arrival || s.PulseOn ? Q(s.Pulse * 20) : -1);
            h.Add(Q(s.Ry)); h.Add(s.TapeOn ? Q(s.TapeHdg * 5) : -1);
            h.Add(s.TapeCourseOn ? Q(s.TapeCourseRel * 5) : -1); h.Add(s.TapeTargetOn ? Q(s.TapeTargetRel * 5) : -1);
            h.Add(s.CorrOn ? (s.CorrOff ? 2 : 1) : 0); h.Add(Ref(s.OffText)); h.Add(s.CorrBarCount);
            if (s.CorrOn) for (int i = 0; i < 4; i++) { h.Add(Q(s.CorrX[i])); h.Add(Q(s.CorrY[i])); }
            for (int i = 0; i < s.CorrBarCount; i++) { h.Add(Q(s.CorrBarX1[i])); h.Add(Q(s.CorrBarY1[i])); h.Add(s.CorrBarA[i]); }
            h.Add(s.ButtonsVisible ? 1 : 0);
            for (int i = 0; i < s.PredCount; i++) { h.Add(Q(s.PredX[i])); h.Add(Q(s.PredY[i])); }
            h.Add(s.ReturningHome ? 1 : 0); h.Add(s.Landing ? 1 : 0);
            h.Add(s.LinkBack ? 1 : 0);
            return h.Value;
        }

        static int Q(float v) { if (float.IsNaN(v) || float.IsInfinity(v)) return int.MinValue; double q = Math.Round(v * 2.0); return q > int.MaxValue ? int.MaxValue : q < -int.MaxValue ? -int.MaxValue : (int)q; }
        static int Ref(string s) { return s == null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(s); }
    }
}
