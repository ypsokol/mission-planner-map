using System;
using System.Drawing;
using MissionMap.Core;

namespace MissionMap.Plugin
{
    /// <summary>"Zero" design: no map frame. One lime line to the target, a white arc for the nose, numbers for the rest.</summary>
    internal sealed class ZeroDesign : DesignView
    {
        static readonly Color Lime = Color.FromArgb(198, 255, 26), Sky = Color.FromArgb(77, 184, 255), Light = Color.FromArgb(238, 238, 238),
            Past = Color.FromArgb(128, 128, 128), Dim = Color.FromArgb(165, 165, 165);
        /// <summary>Over video the dark parts are a little lighter than black, so Windows cannot take them for the see-through colour.</summary>
        readonly Color _dark;

        public ZeroDesign(BackgroundMode mode) : base(mode)
        {
            _dark = Overlay ? Color.FromArgb(20, 22, 24) : Color.Black;
            FaceName = "Bahnschrift"; DroneR = 24; GoalR = 27; PillIn = 29; ReserveArcs = true; LetterIn = 4; ArcIn = 0; HdgHalf = 20; TgtHalf = 2.4f;
            SzTarget = 29; SzDot = SzRim = 18; TrajW0 = TrajW1 = 1.7f; TrajHead = 7; TrajBall = 3; TrajTicks = true;
        }

        public override Color BackColor { get { return _dark; } }
        public override Color GoalC { get { return Lime; } }
        public override Color TrajC { get { return Sky; } }
        public override Color NoseC { get { return Color.White; } }
        protected override Color PulseTo { get { return _dark; } }
        public override float RimR(Scene s, double deg) { return s.R - 18 * s.K; }

        protected override void MakeKit(float k)
        {
            _pill = Br(Color.FromArgb(38, 40, 44)); _plate = Br(_dark); _pillEdge = Br(_dark);
            _btnFill = Br(Color.FromArgb(38, 40, 44)); _btn = Round(Light, 2 * k);
            _case = Round(_dark, 3.6f * k); _caseThin = Round(_dark, 6 * k); _legCase = Round(_dark, 19 * k);
        }

        protected override Set MakeSet(Func<Color, Color> f, float k)
        {
            var dark = Br(_dark);
            return new Set
            {
                Goal = Br(f(Lime)), GoalTxt = Br(f(Lime)), Traj = Br(f(Sky)), TrajTick = Round(f(Sky), 3.4f * k), Nose = dark, NoseTxt = Br(f(Color.White)), GoalPill = dark, GoalPillTxt = Br(f(Lime)),
                Ink = Br(f(Color.White)), Accent = Br(f(Lime)), Soft = Br(f(Light)), Dim = Br(f(Dim)), Next = Br(f(Light)), Done = Br(f(Past)), DoneTxt = Br(f(Dim)), Edge = dark, Light = Br(f(Color.White)),
                GoalLeg = Round(f(Lime), 13 * k), GoalRing = Round(f(Lime), 6 * k), GoalArc = Round(f(Lime), 14 * k), NoseArc = Round(f(Color.White), 4 * k), Pulse = Round(Lime, 3 * k),
            };
        }

        protected override void Background(Graphics g, Scene s, Func<Color, Color> f)
        {
            g.Clear(Overlay ? Theme.OverlayKey : _dark);
            if (Mode == BackgroundMode.RingOnly) using (var b = new SolidBrush(_dark)) g.FillEllipse(b, s.Cx - s.R, s.Cy - s.R, 2 * s.R, 2 * s.R);
        }

        protected override void Legs(Graphics g, Scene s) { } // no route lines: only the way to the target

        /// <summary>A number on a dark plate over video, bare on black.</summary>
        void Num(Graphics g, string t, Brush b, PointF p)
        {
            float h = 22 * _k, w = Math.Max(h, Width(g, t, _fDot) + 10 * _k);
            if (Overlay) Pill(g, C.Edge, p.X - w / 2, p.Y - h / 2, w, h);
            Txt(g, t, _fDot, b, p.X, p.Y);
        }

        protected override void Waypoint(Graphics g, Scene s, PointF p, DotKind kind, string text, float z)
        {
            if (s.HasVehicle && Dist(p, new PointF(s.VX, s.VY)) < 18 * s.K) return; // under the drone: only a piece of the number would show
            bool done = kind == DotKind.Done; float r = 5.5f * s.K;
            if (done && Dist(p, new PointF(s.Cx, s.Cy)) > RimR(s, 0) - 9 * s.K) return; // there is no visible edge that could explain half a dot
            Num(g, text, done ? C.DoneTxt : C.Next, new PointF(p.X + 17 * s.K, p.Y));
            if (Overlay) Disc(g, C.Edge, p, r + 3 * s.K);
            Disc(g, done ? C.Done : C.Next, p, r);
        }

        protected override void Active(Graphics g, Scene s, PointF d, float r1, PointF goal, float r2, float z)
        {
            if (Overlay) g.DrawLine(_legCase, d, goal);
            g.DrawLine(C.GoalLeg, d, goal);
        }

        protected override void Goal(Graphics g, Scene s, PointF p, float r)
        {
            Disc(g, C.Edge, p, r + 3 * s.K); r -= 3 * s.K;
            g.DrawEllipse(C.GoalRing, p.X - r, p.Y - r, 2 * r, 2 * r);
        }

        protected override void Drone(Graphics g, Scene s, PointF d, float r, bool has)
        {
            if (!s.HasHeading) { Disc(g, C.Edge, d, r * 0.6f + 3 * s.K); Disc(g, C.Light, d, r * 0.6f); return; }
            double a = s.VAngDeg * Math.PI / 180.0; float sn = (float)Math.Sin(a), cs = (float)Math.Cos(a), x = r * 0.75f, y = r * 0.7f;
            Tri(g, _caseThin, C.Light, new PointF(d.X + sn * r, d.Y - cs * r), new PointF(d.X + x * cs - y * sn, d.Y + x * sn + y * cs), new PointF(d.X - x * cs - y * sn, d.Y - x * sn + y * cs));
        }

        protected override void OffMap(Graphics g, Scene s, double deg, string num, bool home, float z)
        {
            float k = s.K, R = OffMapR(s, deg, RimR(s, deg) - 8 * k, 17 * k); // the tip tells a waypoint from a compass letter
            double e = 5 * k / R * 180 / Math.PI;
            Tri(g, Overlay ? _caseThin : null, C.Next, At(s, deg, R + 20 * k), At(s, deg - e, R + 13 * k), At(s, deg + e, R + 13 * k));
            Num(g, num, C.Next, At(s, deg, R));
        }

        protected override void Letter(Graphics g, Scene s, int i, PointF p) { Num(g, Cardinals[i], i == 0 ? C.Next : C.Done, p); }

        protected override void Arc(Graphics g, Scene s, Pen pen, double deg, double half, float k)
        {
            if (Overlay) { float w = pen.Width; Color c = pen.Color; pen.Width = w + 6 * k; pen.Color = _dark; g.DrawLines(pen, ArcPoints(s, deg, half, k)); pen.Width = w; pen.Color = c; }
            base.Arc(g, s, pen, deg, half, k);
            if (pen != C.NoseArc) return;
            float r = ArcR(s, deg); // small pointer above the middle of the arc
            double e = 8 * k / r * 180 / Math.PI;
            Tri(g, null, C.Light, At(s, deg, r + 5 * k), At(s, deg - e, r + 15 * k), At(s, deg + e, r + 15 * k));
        }
    }
}
