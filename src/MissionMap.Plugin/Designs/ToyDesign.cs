using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using MissionMap.Core;

namespace MissionMap.Plugin
{
    /// <summary>"Toy" design: a mobile-game map. Mint disc in a thick white rim, fat legs and candy buttons with a darker lower edge.</summary>
    internal sealed class ToyDesign : DesignView
    {
        static readonly Color Coral = Color.FromArgb(255, 111, 82), CoralLow = Color.FromArgb(200, 62, 36), Teal = Color.FromArgb(23, 96, 90), TealLow = Color.FromArgb(14, 68, 63),
            Blue = Color.FromArgb(38, 98, 240), Back = Color.FromArgb(255, 132, 104), BackLow = Color.FromArgb(217, 88, 63), Mint = Color.FromArgb(168, 236, 210),
            Gold = Color.FromArgb(255, 210, 87), GoldLow = Color.FromArgb(219, 162, 28), GoldTxt = Color.FromArgb(96, 62, 0),
            Past = Color.FromArgb(132, 210, 180), PastLow = Color.FromArgb(108, 190, 158), PastTxt = Color.FromArgb(38, 108, 84), Ink = Color.FromArgb(58, 15, 5);

        public ToyDesign(BackgroundMode mode) : base(mode) { PillIn = 19; LetterIn = ArcIn = -8.5f; ReserveArcs = true; GoalR = 29; TrajW1 = 4.5f; TrajHead = 12; TrajBall = 8; SzDot = SzRim = 16; }

        public override Color BackColor { get { return Back; } }
        public override Color GoalC { get { return Coral; } }
        public override Color TrajC { get { return Blue; } }
        public override Color NoseC { get { return Teal; } }
        protected override Color PulseTo { get { return Mint; } }
        public override float RimR(Scene s, double deg) { return s.R - 21 * s.K; } // the white rim and its lower edge are outside the map

        protected override void MakeKit(float k)
        {
            _pill = Br(Color.FromArgb(20, 30, 34)); _plate = Br(Color.FromArgb(255, 246, 240)); _pillEdge = Br(Color.White);
            _btnFill = Br(Color.White); _btn = Round(Teal, 2.6f * k);
            _case = Round(Color.White, 6 * k); _caseThin = Round(Color.White, 4 * k); _legCase = Round(Teal, 27 * k);
        }

        protected override Set MakeSet(Func<Color, Color> f, float k)
        {
            return new Set
            {
                Goal = Br(f(Coral)), GoalLow = Br(f(CoralLow)), GoalTxt = Br(Color.White), Traj = Br(f(Blue)), Nose = Br(f(Teal)), NoseLow = Br(f(TealLow)), NoseTxt = Br(Color.White),
                GoalPill = Br(f(CoralLow)), GoalPillTxt = Br(Color.White), Ink = Br(f(Ink)), Accent = Br(f(Overlay ? CoralLow : Color.FromArgb(140, 18, 6))), Soft = Br(f(Ink)), Dim = Br(f(Ink)),
                Next = Br(f(Gold)), NextLow = Br(f(GoldLow)), NextTxt = Br(f(GoldTxt)), Done = Br(f(Past)), DoneLow = Br(f(PastLow)), DoneTxt = Br(f(PastTxt)), Light = Br(f(Color.White)), North = Br(f(TealLow)),
                NextLeg = Round(f(Color.White), 22 * k), FarLeg = Round(f(Color.FromArgb(222, 248, 238)), 18 * k), DoneLeg = Round(f(Past), 18 * k), PlanLeg = Round(f(Past), 12 * k),
                GoalLeg = Round(f(Coral), 24 * k), GoalRing = Round(f(Color.White), 34 * k), GoalArc = Round(f(Coral), 9 * k), NoseArc = Round(f(Teal), 9 * k), Pulse = Round(Coral, 5 * k),
            };
        }

        protected override void Background(Graphics g, Scene s, Func<Color, Color> f)
        {
            float k = s.K, r = RimR(s, 0), o = r + 17 * k;
            g.Clear(Overlay ? Theme.OverlayKey : f(Back));
            using (var low = new SolidBrush(f(BackLow))) using (var white = new SolidBrush(f(Color.White))) using (var mint = new SolidBrush(f(Mint))) using (var key = new SolidBrush(Theme.OverlayKey))
            {
                g.FillEllipse(low, s.Cx - o, s.Cy - o + 8 * k, 2 * o, 2 * o);
                g.FillEllipse(white, s.Cx - o, s.Cy - o, 2 * o, 2 * o);
                g.FillEllipse(Mode == BackgroundMode.Transparent ? key : mint, s.Cx - r, s.Cy - r, 2 * r, 2 * r); // only the rim stays over video
            }
        }

        protected override void Legs(Graphics g, Scene s) { DrawLegSet(g, s); }

        /// <summary>Round candy button with a darker lower edge.</summary>
        void Button(Graphics g, PointF p, float r, Brush fill, Brush low, Brush edge, string t, Font f, Brush text)
        {
            if (edge != null) { Disc(g, edge, new PointF(p.X, p.Y + 4 * _k), r + 3 * _k); Disc(g, edge, p, r + 3 * _k); }
            Disc(g, low, new PointF(p.X, p.Y + 4 * _k), r); Disc(g, fill, p, r);
            if (t != null) Txt(g, t, f, text, p.X, p.Y);
        }

        protected override void Waypoint(Graphics g, Scene s, PointF p, DotKind kind, string text, float z)
        {
            bool done = kind == DotKind.Done, home = kind == DotKind.Home;
            Button(g, p, (done || home ? 14 : 17) * s.K * z, home ? C.Light : done ? C.Done : C.Next, home ? C.Nose : done ? C.DoneLow : C.NextLow, null,
                z > 0.75f || !done ? text : null, _fDot, home ? C.Nose : done ? C.DoneTxt : C.NextTxt);
        }

        protected override void Active(Graphics g, Scene s, PointF d, float r1, PointF goal, float r2, float z)
        {
            g.DrawLine(C.GoalRing, d, goal); g.DrawLine(C.GoalLeg, d, goal);
        }

        protected override void Goal(Graphics g, Scene s, PointF p, float r) { Button(g, p, r, C.Goal, C.GoalLow, C.Light, null, null, null); }

        protected override void Nose(Graphics g, Scene s, PointF d, float r) { Spike(g, s, C.Nose, d, r); }

        protected override void Drone(Graphics g, Scene s, PointF d, float r, bool has)
        {
            Button(g, d, r - 2 * s.K, C.Nose, C.NoseLow, C.Light, null, null, null);
            if (s.HasHeading) Arrow(g, C.Light, d, r * 0.62f, s.VAngDeg); else Disc(g, C.Light, d, r * 0.33f);
        }

        protected override void OffMap(Graphics g, Scene s, double deg, string num, bool home, float z)
        {
            float r = 15 * s.K * z, R = OffMapR(s, deg, RimR(s, deg) + 6 * s.K, r + 2 * s.K);
            Button(g, At(s, deg, R), r, home ? C.Light : C.Next, home ? C.Nose : C.NextLow, home ? C.Nose : C.Light, num, _fDot, home ? C.Nose : C.NextTxt);
        }

        protected override void Letter(Graphics g, Scene s, int i, PointF p)
        {
            if (i == 0) Disc(g, C.North, p, 14 * s.K);
            Txt(g, Cardinals[i], _fRim, i == 0 ? C.Light : C.DoneTxt, p.X, p.Y);
        }
    }
}
