using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using MissionMap.Core;
using MissionMap.Plugin;

namespace MissionMap.DesignPreview
{
    /// <summary>Concept pictures for 2.0 (<see cref="AimDesign"/>) and 3.0 (<see cref="RoadView"/>). Preview only, not compiled into the plugin.</summary>
    public static partial class Program
    {
        /// <summary>Where the present flight direction leads: the turn to the target and the distance at which the drone will pass it.</summary>
        struct Aim
        {
            /// <summary>Degrees to change the flight direction, right is positive.</summary>
            public double Turn;
            /// <summary>Metres to the pass point (negative: the target is behind) and from there to the target.</summary>
            public double Pass, Miss;
            /// <summary>Miss distance that still counts as on aim; the target circle is drawn with this radius.</summary>
            public double Tol;
            public bool On;

            /// <param name="minTolM">Smallest target circle: 5 m, or more when that would be too small to see.</param>
            public static Aim At(double distM, double targetDeg, double courseDeg, double minTolM)
            {
                var a = new Aim { Turn = Geo.DiffDeg(targetDeg, courseDeg) };
                double r = a.Turn * Math.PI / 180;
                a.Pass = distM * Math.Cos(r); a.Miss = Math.Abs(distM * Math.Sin(r));
                a.Tol = Math.Max(minTolM, distM * Math.Sin(3 * Math.PI / 180));
                a.On = a.Pass > 0 && a.Miss <= a.Tol; // shortcut: no hysteresis and no hold near the target, needed once the picture moves
                return a;
            }

            public static void Check()
            {
                Aim right = At(100, 40, 10, 0), left = At(100, 350, 20, 0), on = At(200, 1, 359, 0), back = At(100, 180, 10, 0);
                if (Math.Abs(right.Turn - 30) > 1e-9 || Math.Abs(right.Miss - 50) > 1e-9 || right.On || Math.Abs(left.Turn + 30) > 1e-9 || !on.On || back.Pass >= 0 || back.On)
                    throw new InvalidOperationException("aim maths is wrong");
            }
        }

        static class Look
        {
            public static readonly Color Bg = Color.FromArgb(24, 25, 28), Body = Color.FromArgb(33, 35, 40), Blue = Color.FromArgb(58, 160, 255), Magenta = Color.FromArgb(255, 92, 220),
                Amber = Theme.Amber, Yellow = Color.FromArgb(255, 204, 40), White = Color.FromArgb(236, 238, 242), Dim = Color.FromArgb(146, 150, 160), Next = Color.FromArgb(104, 110, 122),
                Far = Color.FromArgb(64, 68, 76), Done = Color.FromArgb(50, 53, 60);
            public static Color Grey(Color c) { int v = (int)((0.3 * c.R + 0.59 * c.G + 0.11 * c.B) * 0.72 + 14); return Color.FromArgb(v, v, v + 4); }
            public static Pen Pen(Color c, float w) { return new Pen(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }; }
        }

        // ---------------------------------------------------------------- 2.0

        /// <summary>2.0 "Aim dot": the round map with the pass point on the flight arrow and the remaining turn on the rim. Rule: put the dot in the circle.</summary>
        sealed class AimDesign : DesignView
        {
            Aim _aim; PointF _d; // distances of _aim are in pixels here: a target outside the map is held inside the rim and only its angle is true

            readonly bool? _on; // the corner map of 3.0 is too small to judge by its own pixels: it shows the state of the big picture

            public AimDesign(BackgroundMode mode, bool? on = null) : base(mode)
            {
                _on = on;
                DroneR = 21; GoalR = on.HasValue ? 9 : 14; SzTarget = 24; PillIn = 38; ArcIn = 5; LetterIn = 34; TrajW0 = TrajW1 = 2.4f; TrajBall = 3; TrajTicks = true;
            }

            public override Color BackColor { get { return Look.Bg; } }
            public override Color GoalC { get { return Look.Blue; } }
            public override Color TrajC { get { return Look.Magenta; } }
            public override Color NoseC { get { return Color.White; } }
            protected override Color PulseTo { get { return Look.Body; } }

            protected override void MakeKit(float k)
            {
                _pill = Br(Color.FromArgb(38, 40, 46)); _plate = _pill; _pillEdge = Br(Look.Bg); _btnFill = Br(Look.Body); _btn = Round(Look.White, 2 * k);
                _case = Round(Look.Bg, 5 * k); _caseThin = Round(Look.Bg, 4 * k); _legCase = Round(Look.Bg, 9 * k);
            }

            protected override Set MakeSet(Func<Color, Color> f, float k)
            {
                SolidBrush blue = Br(f(Look.Blue)), white = Br(f(Look.White)), dim = Br(f(Look.Dim)), dark = Br(Look.Bg);
                return new Set
                {
                    Goal = blue, GoalTxt = Br(Color.Transparent), Traj = Br(f(Look.Magenta)), TrajTick = Round(f(Look.Magenta), 2.5f * k), Nose = white, NoseTxt = dark, GoalPill = blue, GoalPillTxt = dark,
                    Ink = white, Accent = blue, Soft = white, Dim = dim, Light = white, Next = Br(f(Look.Next)), Done = Br(f(Look.Done)), Edge = dark, NoseLow = Br(f(Look.Yellow)),
                    NextLeg = Round(f(Look.Next), 5 * k), FarLeg = Round(f(Look.Far), 4 * k), DoneLeg = Round(f(Look.Done), 4 * k), PlanLeg = Round(f(Look.Done), 3 * k),
                    GoalLeg = Round(f(Look.Blue), 4 * k), GoalRing = Round(f(Look.Blue), 4 * k), GoalArc = Round(f(Look.Blue), 9 * k), NoseArc = Round(f(Look.White), 5 * k), Pulse = Round(f(Look.Blue), 3 * k),
                };
            }

            protected override void Background(Graphics g, Scene s, Func<Color, Color> f)
            {
                g.Clear(Overlay ? Theme.OverlayKey : Look.Bg);
                using (var p = new GraphicsPath(FillMode.Alternate))
                using (var body = new SolidBrush(Look.Body))
                {
                    AddRim(p, s, 0);
                    if (Mode == BackgroundMode.Transparent) AddRim(p, s, 24 * _k); // only the rim stays over video
                    g.FillPath(body, p);
                }
            }

            protected override void Legs(Graphics g, Scene s) { _aim = new Aim(); DrawLegSet(g, s); }

            protected override void Waypoint(Graphics g, Scene s, PointF p, DotKind kind, string text, float z)
            {
                Disc(g, kind == DotKind.Done ? C.Done : C.Next, p, 12 * s.K * z);
                if (z > 0.75f) Txt(g, text, _fDot, kind == DotKind.Done ? C.Dim : C.Light, p.X, p.Y);
            }

            protected override void Active(Graphics g, Scene s, PointF d, float r1, PointF goal, float r2, float z)
            {
                _d = d;
                if (s.TargetMarkVisible && (s.CourseMarkVisible || s.HeadingMarkVisible))
                    _aim = Aim.At(Dist(goal, d), s.TargetMarkDeg, s.CourseMarkVisible ? s.CourseMarkDeg : s.HeadingMarkDeg, Math.Max(r2, 5 * 2 * s.R / s.SpanM));
                if (_on.HasValue) _aim.On = _on.Value;
                if (Overlay) g.DrawLine(_legCase, d, goal);
                g.DrawLine(C.GoalLeg, d, goal);
            }

            /// <summary>Called after the rim is drawn: the nose, and the gap between flight direction and target.</summary>
            protected override void Nose(Graphics g, Scene s, PointF d, float r)
            {
                Spike(g, s, C.NoseLow, d, r);
                if (!s.TargetMarkVisible || _aim.On || Math.Abs(_aim.Turn) < 0.5) return;
                float k = s.K, R = s.R - 16 * k;
                double to = s.TargetMarkDeg, from = to - _aim.Turn, sign = Math.Sign(_aim.Turn), head = Math.Min(Math.Abs(_aim.Turn), 13 * k / R * 180 / Math.PI) * sign;
                Color c = s.Greyed ? Look.Grey(Look.Amber) : Look.Amber;
                int n = 2 + (int)(Math.Abs(_aim.Turn) / 3);
                var pts = new PointF[n];
                for (int i = 0; i < n; i++) pts[i] = At(s, from + (to - head - from) * i / (n - 1), R);
                using (var cs = Look.Pen(Look.Bg, 11 * k)) using (var p = Look.Pen(c, 6 * k)) using (var b = new SolidBrush(c))
                {
                    if (Math.Abs(_aim.Turn) > Math.Abs(head)) { g.DrawLines(cs, pts); g.DrawLines(p, pts); }
                    Tri(g, _caseThin, b, At(s, to, R), At(s, to - head, R + 9 * k), At(s, to - head, R - 9 * k)); // points the way to turn
                }
            }

            protected override void Goal(Graphics g, Scene s, PointF p, float r)
            {
                float k = s.K, dist = Dist(p, _d);
                if (_aim.Tol > 0) r = (float)_aim.Tol;
                bool dot = s.CourseVisible && _aim.Pass > 0;
                float ux = 0, uy = -1;
                if (dist > 1) { ux = (p.X - _d.X) / dist; uy = (p.Y - _d.Y) / dist; }
                if (_aim.On && r < 26 * k) Disc(g, C.Goal, p, r + 2 * k);
                else if (_aim.On) { Ring(g, s, p, r); Disc(g, C.Goal, p, 9 * k); }
                else
                {
                    if (dot)
                    {
                        double a = (s.TargetMarkDeg - _aim.Turn) * Math.PI / 180; float len = (float)_aim.Pass;
                        var q = new PointF(_d.X + (float)Math.Sin(a) * len, _d.Y - (float)Math.Cos(a) * len);
                        using (var cs = Look.Pen(Look.Bg, 7 * k)) using (var l = Look.Pen(s.Greyed ? Look.Grey(Look.Amber) : Look.Amber, 3 * k)) { g.DrawLine(cs, p, q); g.DrawLine(l, p, q); }
                        Ring(g, s, p, r);
                        Disc(g, C.Edge, q, 11 * k); Disc(g, C.Traj, q, 8.5f * k);
                    }
                    else Ring(g, s, p, r);
                }
                // the number stands beside the circle: away from the dot, or from the next leg when on aim
                float side = _aim.Turn < 0 ? -1 : 1;
                if (_aim.On) for (int i = 0; i < s.LegCount; i++) if (s.Legs[i].Kind == LegKind.Next) side = (s.Legs[i].X2 - p.X) * -uy + (s.Legs[i].Y2 - p.Y) * ux > 0 ? -1 : 1;
                string t = ""; // the base class keeps its target text private
                for (int i = 0; i < s.DotCount; i++) if (IsTarget(s.Dots[i].Kind)) t = s.Dots[i].Text;
                for (int i = 0; i < s.HintCount; i++) if (s.Hints[i].Target) t = s.Hints[i].Num;
                float o = r + 20 * k; var m = new PointF(p.X - uy * o * side, p.Y + ux * o * side);
                Disc(g, _pill, m, 15 * k); Txt(g, t, _fTarget, C.Goal, m.X, m.Y);
            }

            void Ring(Graphics g, Scene s, PointF p, float r) { Disc(g, C.Edge, p, r + 4 * s.K); g.DrawEllipse(C.GoalRing, p.X - r, p.Y - r, 2 * r, 2 * r); }

            protected override void Drone(Graphics g, Scene s, PointF d, float r, bool has)
            {
                if (!s.HasHeading) { Disc(g, C.Edge, d, r * 0.6f + 3 * s.K); Disc(g, C.Light, d, r * 0.6f); return; }
                Arrow(g, C.Edge, d, r * 1.3f, s.VAngDeg); Arrow(g, C.Light, d, r, s.VAngDeg);
            }

            protected override void OffMap(Graphics g, Scene s, double deg, string num, bool home, float z)
            {
                float k = s.K, r = 11 * k * z, R = OffMapR(s, deg, s.R - r - 26 * k, r);
                var p = At(s, deg, R); double e = r / R * 40;
                Tri(g, null, C.Next, At(s, deg, R + r + 6 * k), At(s, deg - e, R + r * 0.62f), At(s, deg + e, R + r * 0.62f));
                Disc(g, C.Next, p, r); Txt(g, num, _fDot, C.Light, p.X, p.Y);
            }

            protected override void Letter(Graphics g, Scene s, int i, PointF p) { Txt(g, Cardinals[i], _fRim, i == 0 ? C.Light : C.Dim, p.X, p.Y); }
        }

        // ---------------------------------------------------------------- 3.0

        /// <summary>3.0 "Road ahead": seen from just behind the drone along its nose. A road with gates leads straight to the target; the magenta marker is the pass point.</summary>
        sealed class RoadView
        {
            const double Back = 14, Above = 6, Pitch = 8 * Math.PI / 180, HalfFov = 40, Near = 3, GateM = 50;
            readonly Shot _c; readonly BackgroundMode _bg; readonly Scene _s;
            readonly float _k, _f, _yc; readonly bool _over;
            readonly double _sin, _cos;
            Graphics _g;
            float _ring; // target circle on the screen

            public RoadView(Shot c, BackgroundMode bg)
            {
                _c = c; _bg = bg; _s = BuildScene(c); _k = c.K; _over = bg == BackgroundMode.Transparent;
                _f = (float)(c.W / 2.0 / Math.Tan(HalfFov * Math.PI / 180)); _yc = c.H * 0.5f;
                _sin = Math.Sin(c.Hdg * Math.PI / 180); _cos = Math.Cos(c.Hdg * Math.PI / 180);
            }

            struct P3 { public double E, N, Z; public P3(double e, double n, double z) { E = e; N = n; Z = z; } }
            static P3 Lerp(P3 a, P3 b, double t) { return new P3(a.E + (b.E - a.E) * t, a.N + (b.N - a.N) * t, a.Z + (b.Z - a.Z) * t); }
            static double Flat(P3 a, P3 b) { return Math.Sqrt((a.E - b.E) * (a.E - b.E) + (a.N - b.N) * (a.N - b.N)); }

            /// <summary>World point → screen. False when it is not in front of the camera.</summary>
            bool Project(P3 w, out PointF p, out double depth)
            {
                double e = w.E - _c.E, n = w.N - _c.N, fwd = e * _sin + n * _cos + Back, right = e * _cos - n * _sin, up = w.Z - _c.Alt - Above;
                depth = fwd * Math.Cos(Pitch) - up * Math.Sin(Pitch);
                p = PointF.Empty;
                if (depth < Near) return false;
                p = new PointF((float)(_c.W / 2.0 + _f * right / depth), (float)(_yc - _f * (up * Math.Cos(Pitch) + fwd * Math.Sin(Pitch)) / depth));
                return true;
            }

            Color F(Color c) { return _s.Greyed ? Look.Grey(c) : c; }

            void Stroke(Color c, float w, bool closed, params PointF[] p)
            {
                using (var cs = Look.Pen(Look.Bg, (w + 4) * _k)) using (var l = Look.Pen(F(c), w * _k))
                {
                    if (closed) { _g.DrawPolygon(cs, p); _g.DrawPolygon(l, p); } else { _g.DrawLines(cs, p); _g.DrawLines(l, p); }
                }
            }
            void Fill(Color c, params PointF[] p) { using (var b = new SolidBrush(c)) _g.FillPolygon(b, p); }
            void Circle(Color c, float w, PointF p, float r)
            {
                using (var cs = Look.Pen(Look.Bg, (w + 4) * _k)) using (var l = Look.Pen(F(c), w * _k)) { _g.DrawEllipse(cs, p.X - r, p.Y - r, 2 * r, 2 * r); _g.DrawEllipse(l, p.X - r, p.Y - r, 2 * r, 2 * r); }
            }
            void Ball(Color c, PointF p, float r) { using (var b = new SolidBrush(c)) _g.FillEllipse(b, p.X - r, p.Y - r, 2 * r, 2 * r); }

            /// <summary>Text on a dark plate; x is the left end, the middle or the right end (align −1, 0, 1). Returns the width.</summary>
            float Text(string t, float size, Color c, float x, float y, int align, bool plate)
            {
                using (var f = new Font("Segoe UI Black", size * _k, GraphicsUnit.Pixel)) using (var b = new SolidBrush(F(c)))
                using (var sf = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center })
                {
                    sf.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
                    float w = _g.MeasureString(t, f, PointF.Empty, StringFormat.GenericTypographic).Width, h = size * 1.45f * _k, pad = 8 * _k;
                    x -= align < 0 ? 0 : align == 0 ? w / 2 : w;
                    if (plate) using (var pb = new SolidBrush(Color.FromArgb(38, 40, 46))) using (var gp = new GraphicsPath())
                    {
                        float W = Math.Max(h, w + 2 * pad), X = x + w / 2 - W / 2;
                        gp.AddArc(X, y - h / 2, h, h, 90, 180); gp.AddArc(X + W - h, y - h / 2, h, h, 270, 180); gp.CloseFigure(); _g.FillPath(pb, gp);
                    }
                    _g.DrawString(t, f, b, x, y, sf);
                    return w;
                }
            }

            /// <summary>One leg as a road strip just under the flight path, with gates every 50 m counted back from its end.</summary>
            void Road(P3 a, P3 b, Color gate, Color fill, Color edge, float gateW)
            {
                double len = Flat(a, b);
                if (len < 1) return;
                double nx = (b.N - a.N) / len, ny = -(b.E - a.E) / len; // to the right of the way
                PointF p; double z;
                if (!_over)
                {
                    var left = new List<PointF>(); var right = new List<PointF>();
                    for (int i = 0; i <= 200; i++)
                    {
                        var c = Lerp(a, b, i / 200.0); PointF l, r;
                        if (!Project(new P3(c.E - nx * 3, c.N - ny * 3, c.Z - 1.5), out l, out z) | !Project(new P3(c.E + nx * 3, c.N + ny * 3, c.Z - 1.5), out r, out z)) { if (left.Count > 0) break; continue; }
                        left.Add(l); right.Add(r);
                    }
                    if (left.Count > 1)
                    {
                        var poly = new List<PointF>(left); for (int i = right.Count - 1; i >= 0; i--) poly.Add(right[i]);
                        Fill(F(fill), poly.ToArray());
                        using (var e = Look.Pen(F(edge), 2 * _k)) { _g.DrawLines(e, left.ToArray()); _g.DrawLines(e, right.ToArray()); }
                    }
                }
                for (double d = GateM; d < len - 8; d += GateM) // from the far end towards the drone
                {
                    var c = Lerp(b, a, d / len);
                    if (!Project(c, out p, out z) || z < Back + 4) continue;
                    var q = new PointF[4]; bool ok = true;
                    for (int i = 0; i < 4; i++) { double x = i == 0 || i == 3 ? -5 : 5, y = i < 2 ? 3.5 : -1.5; ok &= Project(new P3(c.E + nx * x, c.N + ny * x, c.Z + y), out q[i], out z); }
                    if (ok && Math.Abs(q[1].X - q[0].X) > (gateW > 3 ? 2.4f * _ring : 0)) Stroke(gate, gateW * (float)Math.Max(0.7, // smaller ones only clutter the target circle
                         Math.Min(1.3, 60 / z)), true, q);
                }
            }

            /// <summary>Arrow at the left or right edge: the target or the flight direction is outside the view.</summary>
            void EdgeArrow(int side, float y, Color c, float h, string text)
            {
                float x = side > 0 ? _c.W - 18 * _k : 18 * _k, s = -side * h * 0.62f;
                var p = new[] { new PointF(x, y), new PointF(x + s, y - h), new PointF(x + s, y - h * 0.42f), new PointF(x + 2.3f * s, y - h * 0.42f), new PointF(x + 2.3f * s, y + h * 0.42f), new PointF(x + s, y + h * 0.42f), new PointF(x + s, y + h) };
                Stroke(c, 1, true, p); Fill(F(c), p);
                if (text != null) Text(text, 24, c, x + 2.3f * s - side * 24 * _k, y, 0, true);
            }

            public void Draw(Graphics g)
            {
                _g = g; float k = _k; int W = _c.W, H = _c.H;
                g.Clear(_over ? Theme.OverlayKey : Look.Bg);
                g.SmoothingMode = _over ? SmoothingMode.None : SmoothingMode.AntiAlias;
                g.TextRenderingHint = _over ? TextRenderingHint.SingleBitPerPixelGridFit : TextRenderingHint.AntiAliasGridFit;

                bool rtl = _s.ReturningHome;
                int wp = rtl ? 0 : _c.Wp;
                var me = new P3(_c.E, _c.N, _c.Alt); var goal = new P3(Route[wp, 0], Route[wp, 1], _c.GoalAlt);
                double dist = Flat(me, goal), brg = Math.Atan2(goal.E - me.E, goal.N - me.N) * 180 / Math.PI;
                bool moving = _s.CourseVisible;
                double crs = moving ? _c.Crs : _c.Hdg;
                PointF gp, mp = PointF.Empty; double gz, mz;
                bool seen = Project(goal, out gp, out gz) && gp.X > 30 * k && gp.X < W - 30 * k;
                var aim = Aim.At(dist, brg, crs, Math.Max(5, seen ? 14 * k * gz / _f : 0)); // the circle is never smaller than 14 px, and it is the tolerance
                double vMiss = goal.Z - me.Z - (_c.Gs > 0.5 ? _c.Climb / _c.Gs * aim.Pass : 0);
                bool level = aim.On;
                aim.On &= Math.Abs(vMiss) <= aim.Tol; // here the dot also moves up and down
                _ring = seen ? (float)(_f * aim.Tol / gz) : 0;
                Color state = aim.On ? Look.Blue : Look.Amber;

                if (!_over) using (var hz = new Pen(Color.FromArgb(58, 61, 68), 1.5f * k)) { float y = _yc - _f * (float)Math.Tan(Pitch); g.DrawLine(hz, 0, y, W, y); }

                if (!rtl && wp + 1 < Route.GetLength(0))
                {
                    var next = new P3(Route[wp + 1, 0], Route[wp + 1, 1], _c.GoalAlt);
                    Road(goal, next, Color.FromArgb(160, 166, 178), Color.FromArgb(38, 41, 47), Look.Far, 2.5f);
                    PointF np; double nz;
                    if (Project(next, out np, out nz) && np.X > 20 * k && np.X < W - 20 * k) Text((wp + 1).ToString(), 15, Look.White, np.X, np.Y, 0, true);
                }
                if (seen) Road(me, goal, state, aim.On ? Color.FromArgb(27, 50, 76) : Color.FromArgb(62, 50, 32), aim.On ? Color.FromArgb(44, 100, 156) : Color.FromArgb(140, 100, 40), 4);

                // pass point: beside the target; with the target behind, a point on the flight direction
                double ahead = aim.Pass > 0 ? aim.Pass : 200, ca = crs * Math.PI / 180;
                var pass = new P3(me.E + Math.Sin(ca) * ahead, me.N + Math.Cos(ca) * ahead, me.Z + (_c.Gs > 0.5 ? _c.Climb / _c.Gs * ahead : 0));
                bool marker = moving && Project(pass, out mp, out mz) && mp.X > 20 * k && mp.X < W - 20 * k;
                PointF o; double oz; Project(me, out o, out oz);

                if (marker) Stroke(Look.Magenta, 2.5f, false, o, mp);
                if (seen)
                {
                    float r = _ring, mx = mp.X - gp.X, my = mp.Y - gp.Y, ml = (float)Math.Sqrt(mx * mx + my * my);
                    if (marker && aim.Pass > 0 && !aim.On && ml > r + 14 * k) Stroke(Look.Amber, 3, false, new PointF(gp.X + mx / ml * r, gp.Y + my / ml * r), new PointF(mp.X - mx / ml * 12 * k, mp.Y - my / ml * 12 * k));
                    Circle(Look.Blue, aim.On ? 7 : 4, gp, r);
                    Text(rtl ? "H" : wp.ToString(), 24, Look.Blue, gp.X, gp.Y - r - 24 * k, 0, true);
                }
                if (marker)
                {
                    float r = 9 * k; // small aircraft symbol, as in a head-up display
                    Stroke(Look.Magenta, 3, false, new PointF(mp.X - 2.3f * r, mp.Y), new PointF(mp.X - r, mp.Y)); Stroke(Look.Magenta, 3, false, new PointF(mp.X + r, mp.Y), new PointF(mp.X + 2.3f * r, mp.Y));
                    Circle(Look.Magenta, 3, mp, r); Ball(F(Look.Magenta), mp, 3.5f * k);
                }

                var icon = new PointF[4]; double[] ix = { 0, 1.15, 0, -1.15 }, iy = { 1.7, -1.1, -0.45, -1.1 };
                for (int i = 0; i < 4; i++) Project(new P3(me.E + ix[i] * _cos + iy[i] * _sin, me.N - ix[i] * _sin + iy[i] * _cos, me.Z), out icon[i], out oz);
                Stroke(Look.White, 1, true, icon); Fill(F(Look.White), icon);

                if (!seen) EdgeArrow(Math.Sign(Geo.DiffDeg(brg, _c.Hdg)), _yc, state, 34 * k, rtl ? "H" : wp.ToString());
                if (moving && !marker) EdgeArrow(Math.Sign(Geo.DiffDeg(crs, _c.Hdg)), _yc + 80 * k, Look.Magenta, 18 * k, null);

                CornerMap(level);
                TopLine();
                double dz = goal.Z - me.Z; float hx = W - 20 * k, hy = H - 62 * k; // height, bottom right
                Text(Math.Round(me.Z) + " m", 26, Look.White, hx, hy, 1, _over);
                if (!_over) Text("HEIGHT", 11, Look.Dim, hx, hy - 24 * k, 1, false);
                if (Math.Abs(dz) >= 1)
                {
                    float w = Text(Math.Abs(Math.Round(dz)) + " m", 20, Look.Blue, hx, hy + 34 * k, 1, _over), x = hx - w - 20 * k, y = hy + 34 * k, u = (dz > 0 ? -7 : 7) * k;
                    var tri = new[] { new PointF(x, y + u), new PointF(x - 8 * k, y - u), new PointF(x + 8 * k, y - u) };
                    Stroke(Look.Blue, 0.5f, true, tri); Fill(F(Look.Blue), tri);
                }
                string link = _s.Link == LinkState.Lost ? "NO LINK" : _s.Link == LinkState.Stale ? "LINK WEAK" : null;
                if (link != null) // never grey
                    using (var f = new Font("Segoe UI Black", 15 * k, GraphicsUnit.Pixel)) using (var b = new SolidBrush(_s.Link == LinkState.Lost ? Color.FromArgb(255, 80, 70) : Color.FromArgb(255, 210, 60)))
                        g.DrawString(link, f, b, W / 2f - g.MeasureString(link, f).Width / 2, 56 * k);
            }

            void TopLine()
            {
                if (!_s.InfoVisible) return;
                string[] t = { _s.InfoWp, _s.InfoBrg, _s.InfoDist, _s.InfoEta }; float[] w = new float[4]; float gap = 18 * _k, sum = 3 * gap, y = Layout.InfoLineY * _k;
                using (var f = new Font("Segoe UI Black", 22 * _k, GraphicsUnit.Pixel)) for (int i = 0; i < 4; i++) sum += w[i] = _g.MeasureString(t[i], f, PointF.Empty, StringFormat.GenericTypographic).Width;
                float x = (_c.W - sum) / 2;
                if (_over) { Ball(Color.FromArgb(38, 40, 46), new PointF(x, y), 18 * _k); Ball(Color.FromArgb(38, 40, 46), new PointF(x + sum, y), 18 * _k); using (var b = new SolidBrush(Color.FromArgb(38, 40, 46))) _g.FillRectangle(b, x, y - 18 * _k, sum, 36 * _k); }
                for (int i = 0; i < 4; i++) { Text(t[i], 22, i == 1 ? Look.Blue : Look.White, x, y, -1, false); x += w[i] + gap; }
            }

            /// <summary>The 2.0 map, small, bottom left.</summary>
            void CornerMap(bool on)
            {
                int m = Math.Max(150, (int)(Math.Min(_c.W, _c.H) * 0.32));
                var c = _c.Copy(); c.W = c.H = m; c.K = m / 240f; c.Buttons = false;
                c.Vs = new ViewSettings { ZoomIndex = _c.Vs.ZoomIndex, AutoZoom = _c.Vs.AutoZoom, InfoLine = false };
                using (var b = new Bitmap(m, m, PixelFormat.Format32bppPArgb))
                {
                    var s = BuildScene(c); s.SpanText = s.HeadingText = null; s.Link = LinkState.Live; s.StatusText = null; // the big picture has the link state
                    using (var g = Graphics.FromImage(b)) using (var v = new AimDesign(_bg, on)) v.Draw(g, s);
                    var at = new Rectangle((int)(10 * _k), _c.H - m - (int)(10 * _k), m, m);
                    using (var gp = new GraphicsPath()) { gp.AddEllipse(at.X + 4, at.Y + 4, m - 8, m - 8); _g.SetClip(gp); }
                    _g.DrawImage(b, at, 0, 0, m, m, GraphicsUnit.Pixel);
                    _g.ResetClip();
                }
            }
        }

        // ---------------------------------------------------------------- pictures

        static int Concepts(string dir)
        {
            Aim.Check();
            Func<double, double, double, double, double, Shot> at = (e, n, hdg, crs, gs) => new Shot { Vs = new ViewSettings { ZoomIndex = 6 }, E = e, N = n, Hdg = hdg, Crs = crs, Gs = gs, Now = 0.1, Buttons = false };
            var shots = new List<KeyValuePair<string, Shot>>();
            Action<string, Shot> add = (name, c) => shots.Add(new KeyValuePair<string, Shot>(name, c));
            // target WP 5 bears 352 deg, 222 m away
            add("On aim", at(1070, 340, 350, 353, 14.5));
            add("15 deg off: turn left", at(1070, 340, 5, 7, 14.5));
            add("Side wind: nose on target, drifting right", at(1070, 340, 352, 14, 11));
            add("Target behind: turn right", at(1070, 340, 200, 205, 12));
            add("Arrival, 18 m to go", at(1042, 542, 354, 355, 5));
            add("Turn coming up", at(1046, 505, 354, 354, 9));
            add("Return home", at(420, 380, 215, 222, 15)); shots[shots.Count - 1].Value.Mode = "RTL";
            add("Link lost", at(1070, 340, 5, 7, 14.5)); shots[shots.Count - 1].Value.Lost = true;
            var small = at(1070, 340, 5, 7, 14.5); small.W = small.H = 420; add("Small window, 420 px", small);
            var video = at(1070, 340, 5, 7, 14.5); video.W = 1920; video.H = 1080; video.K = 1.5f; add("Full HD over video", video);
            for (int ver = 2; ver <= 3; ver++)
            {
                var names = new List<string>(); int no = 0;
                var list = new List<KeyValuePair<string, Shot>>(shots);
                Shot last;
                if (ver == 2) { last = at(1070, 300, 330, 320, 12); last.Vs = new ViewSettings { ZoomIndex = 3, AutoZoom = false }; list.Add(new KeyValuePair<string, Shot>("Target outside the map", last)); }
                else { last = at(1070, 340, 350, 353, 12); last.GoalAlt = 85; last.Climb = 0.5; list.Add(new KeyValuePair<string, Shot>("Climbing too slowly: target 25 m higher", last)); }
                foreach (var q in list)
                {
                    var c = q.Value.Copy(); var back = c.W == 1920 ? BackgroundMode.Transparent : BackgroundMode.Solid;
                    if (c.W == 0) { c.W = ver == 2 ? 760 : 1180; c.H = ver == 2 ? 800 : 760; }
                    string name = ver + "-" + (++no).ToString("00") + " " + q.Key.Replace(":", "");
                    Shoot(dir, name, c, back, g => { if (ver == 2) using (var v = new AimDesign(back)) v.Draw(g, BuildScene(c)); else new RoadView(c, back).Draw(g); });
                    names.Add(name);
                }
                Sheet(dir, names, list, ver);
            }
            return 0;
        }

        /// <summary>All pictures of one concept on one page, with captions.</summary>
        static void Sheet(string dir, List<string> names, List<KeyValuePair<string, Shot>> shots, int ver)
        {
            const int Cols = 3, Gap = 24, Cap = 44, Top = 130;
            int cw = 760, ch = ver == 2 ? 800 : 490, rows = (names.Count + Cols - 1) / Cols;
            using (var b = new Bitmap(Gap + Cols * (cw + Gap), Top + rows * (ch + Cap + Gap), PixelFormat.Format32bppPArgb))
            using (var g = Graphics.FromImage(b)) using (var big = new Font("Segoe UI Black", 44, GraphicsUnit.Pixel)) using (var cap = new Font("Segoe UI Semibold", 24, GraphicsUnit.Pixel))
            {
                g.Clear(Color.FromArgb(12, 12, 14)); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.DrawString(ver == 2 ? "2.0  Aim dot" : "3.0  Road ahead", big, Brushes.White, Gap - 6, 18);
                g.DrawString("Put the dot in the circle. Magenta: where you are flying. Blue: the target. Amber: the error.", cap, Brushes.Silver, Gap, 78);
                for (int i = 0; i < names.Count; i++)
                {
                    int x = Gap + i % Cols * (cw + Gap), y = Top + i / Cols * (ch + Cap + Gap);
                    g.DrawString(shots[i].Key, cap, Brushes.White, x, y + 4);
                    using (var p = new Bitmap(Path.Combine(dir, names[i] + ".png")))
                    {
                        float q = Math.Min(1f, Math.Min((float)cw / p.Width, (float)ch / p.Height));
                        g.DrawImage(p, x, y + Cap, p.Width * q, p.Height * q);
                    }
                }
                b.Save(Path.Combine(dir, "concept-" + ver + ".0.png"), ImageFormat.Png);
            }
        }
    }
}
