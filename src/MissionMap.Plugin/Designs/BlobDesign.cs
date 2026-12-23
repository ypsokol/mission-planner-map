using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using MissionMap.Core;

namespace MissionMap.Plugin
{
    /// <summary>"Blob" design: the drone and its target are one liquid shape on a soft map. Two colour sets: pink (Blob) and graphite with ice blue (Blob Pro).</summary>
    internal sealed class BlobDesign : DesignView
    {
        sealed class Palette
        {
            public Color Goal, GoalTxt, Traj, Back, Body, Next, Far, Done, Plan, Light, Dim, Label;
        }

        static readonly Palette Pink = new Palette
        {
            Goal = Color.FromArgb(255, 61, 154), GoalTxt = Color.White, Traj = Color.FromArgb(62, 230, 216), Back = Color.FromArgb(34, 7, 36), Body = Color.FromArgb(58, 15, 61),
            Next = Color.FromArgb(143, 44, 126), Far = Color.FromArgb(112, 38, 106), Done = Color.FromArgb(82, 29, 84), Plan = Color.FromArgb(76, 24, 78),
            Light = Color.FromArgb(255, 208, 234), Dim = Color.FromArgb(190, 126, 184), Label = Color.FromArgb(20, 6, 22),
        };

        static readonly Palette Pro = new Palette
        {
            Goal = Color.FromArgb(88, 184, 255), GoalTxt = Color.FromArgb(8, 24, 40), Traj = Color.FromArgb(186, 148, 255), Back = Color.FromArgb(20, 23, 28), Body = Color.FromArgb(35, 40, 48),
            Next = Color.FromArgb(82, 98, 118), Far = Color.FromArgb(66, 78, 94), Done = Color.FromArgb(50, 58, 69), Plan = Color.FromArgb(46, 53, 63),
            Light = Color.FromArgb(222, 231, 240), Dim = Color.FromArgb(146, 159, 175), Label = Color.FromArgb(24, 26, 30),
        };

        readonly Palette _p;
        readonly GraphicsPath _path = new GraphicsPath();

        public BlobDesign(BackgroundMode mode, bool pro) : base(mode) { _p = pro ? Pro : Pink; }

        public override Color BackColor { get { return _p.Back; } }
        public override Color GoalC { get { return _p.Goal; } }
        public override Color TrajC { get { return _p.Traj; } }
        public override Color NoseC { get { return Color.White; } }
        protected override Color PulseTo { get { return _p.Body; } }

        /// <summary>Soft outline, 0.93..1.0 of the ring radius.</summary>
        public override float RimR(Scene s, double deg)
        {
            double a = deg * Math.PI / 180.0;
            return (float)(s.R * (0.965 + 0.028 * Math.Sin(2 * a + 0.8) + 0.007 * Math.Sin(3 * a)));
        }

        protected override void MakeKit(float k)
        {
            _pill = Br(_p.Label); _plate = _pill; _pillEdge = Br(_p.Back); _btnFill = Br(_p.Body); _btn = Round(_p.Light, 2 * k);
            _case = Round(_p.Back, 6 * k); _caseThin = Round(_p.Back, 4 * k); _legCase = Round(_p.Back, 23 * k);
        }

        protected override Set MakeSet(Func<Color, Color> f, float k)
        {
            SolidBrush goal = Br(f(_p.Goal)), white = Br(f(Color.White)), light = Br(f(_p.Light)), dim = Br(f(_p.Dim)), next = Br(f(_p.Next)), goalTxt = Br(f(_p.GoalTxt));
            return new Set
            {
                Goal = goal, GoalTxt = goalTxt, Traj = Br(f(_p.Traj)), Nose = white, NoseTxt = Br(_p.Back), GoalPill = goal, GoalPillTxt = goalTxt,
                Ink = white, Accent = goal, Soft = light, Dim = dim, Light = light, Next = next, Done = Br(f(_p.Done)), Edge = Br(_p.Back),
                NextLeg = Round(f(_p.Next), 18 * k), FarLeg = Round(f(_p.Far), 13 * k), DoneLeg = Round(f(_p.Done), 13 * k), PlanLeg = Round(f(_p.Plan), 9 * k),
                GoalArc = Round(f(_p.Goal), 7 * k), NoseArc = Round(f(Color.White), 7 * k), Pulse = Round(f(_p.Goal), 4 * k),
            };
        }

        protected override void Background(Graphics g, Scene s, Func<Color, Color> f)
        {
            g.Clear(Overlay ? Theme.OverlayKey : _p.Back);
            using (var p = new GraphicsPath(FillMode.Alternate))
            using (var body = new SolidBrush(_p.Body))
            {
                AddRim(p, s, 0);
                if (Mode == BackgroundMode.Transparent) AddRim(p, s, 40 * _k); // only the rim stays over video
                g.FillPath(body, p);
            }
        }

        protected override void Legs(Graphics g, Scene s) { DrawLegSet(g, s); }

        protected override void Waypoint(Graphics g, Scene s, PointF p, DotKind kind, string text, float z)
        {
            bool done = kind == DotKind.Done, home = kind == DotKind.Home;
            Disc(g, home ? C.Dim : done ? C.Done : C.Next, p, (done || home ? 13 : 17) * s.K * z);
            if (z > 0.75f || !done) Txt(g, text, _fDot, home ? C.Edge : done ? C.Dim : C.Light, p.X, p.Y);
        }

        /// <summary>Two drops and the neck between them: two circles joined by smooth curves that leave each circle along its tangent.</summary>
        protected override void Active(Graphics g, Scene s, PointF a, float ra, PointF t, float rt, float z)
        {
            Disc(g, C.Goal, a, ra); Disc(g, C.Goal, t, rt);
            float L = Dist(a, t);
            if (L < 1f) return;
            float ux = (t.X - a.X) / L, uy = (t.Y - a.Y) / L, nx = -uy, ny = ux, q = L / (ra + rt);
            float cos = Math.Min(0.57f, 0.5f * q), sin = (float)Math.Sqrt(1 - cos * cos);
            float w = Math.Min(ra, rt) * (0.36f + 0.62f / (1 + q * q / 1.21f)); // far: thin neck (still wider than the trajectory), close: one drop
            float x1 = ra * cos, x2 = L - rt * cos, xm = (x1 + x2) / 2, h1 = (xm - x1) * 0.55f, h2 = (x2 - xm) * 0.55f;
            float c1 = Math.Min(h1, Math.Max(0, ra * sin - w) / cos), c2 = Math.Min(h2, Math.Max(0, rt * sin - w) / cos); // handles on the drops stop at the neck: no crossing
            _path.Reset();
            Bez(a, ux, uy, nx, ny, x1, ra * sin, x1 + sin * c1, ra * sin - cos * c1, xm - h1, w, xm, w);
            Bez(a, ux, uy, nx, ny, xm, w, xm + h2, w, x2 - sin * c2, rt * sin - cos * c2, x2, rt * sin);
            Bez(a, ux, uy, nx, ny, x2, -rt * sin, x2 - sin * c2, -(rt * sin - cos * c2), xm + h2, -w, xm, -w);
            Bez(a, ux, uy, nx, ny, xm, -w, xm - h1, -w, x1 + sin * c1, -(ra * sin - cos * c1), x1, -ra * sin);
            _path.CloseFigure();
            g.FillPath(C.Goal, _path);
        }

        void Bez(PointF o, float ux, float uy, float nx, float ny, float ax, float ay, float bx, float by, float cx, float cy, float dx, float dy)
        {
            _path.AddBezier(o.X + ux * ax + nx * ay, o.Y + uy * ax + ny * ay, o.X + ux * bx + nx * by, o.Y + uy * bx + ny * by,
                            o.X + ux * cx + nx * cy, o.Y + uy * cx + ny * cy, o.X + ux * dx + nx * dy, o.Y + uy * dx + ny * dy);
        }

        protected override void Goal(Graphics g, Scene s, PointF p, float r) { Disc(g, C.Goal, p, r); }

        protected override void Nose(Graphics g, Scene s, PointF d, float r) { Spike(g, s, C.Nose, d, r); }

        protected override void Drone(Graphics g, Scene s, PointF d, float r, bool has)
        {
            Disc(g, has ? C.Goal : C.Next, d, r);
            if (s.HasHeading) Arrow(g, C.Nose, d, r * 0.68f, s.VAngDeg); else Disc(g, C.Nose, d, r * 0.35f);
        }

        /// <summary>A waypoint outside the map: small drop on the rim with a tip pointing at it.</summary>
        protected override void OffMap(Graphics g, Scene s, double deg, string num, bool home, float z)
        {
            float k = s.K, r = 13 * k * z, R = OffMapR(s, deg, RimR(s, deg) - r - 9 * k, r);
            var p = At(s, deg, R);
            Brush b = home ? C.Dim : C.Next;
            float e = (float)(Math.Asin(Math.Min(1, r / Math.Max(R, 2 * r))) * 180 / Math.PI) * 0.72f;
            Tri(g, null, b, At(s, deg, R + r + 7 * k), At(s, deg - e, R + r * 0.62f), At(s, deg + e, R + r * 0.62f));
            Disc(g, b, p, r);
            Txt(g, num, _fDot, home ? C.Edge : C.Light, p.X, p.Y);
        }

        protected override void Letter(Graphics g, Scene s, int i, PointF p) { Txt(g, Cardinals[i], _fRim, i == 0 ? C.Light : C.Dim, p.X, p.Y); }

        public override void Dispose() { base.Dispose(); _path.Dispose(); }
    }
}
