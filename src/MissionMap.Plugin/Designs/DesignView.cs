using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using MissionMap.Core;

namespace MissionMap.Plugin
{
    /// <summary>
    /// Common part of the switchable designs (Blob, Blob Pro, Toy, Zero): draws a <see cref="Scene"/> in ring geometry with opaque colours
    /// only (the see-through window needs that). Pens, brushes, fonts and point buffers are made once per scale; a frame allocates nothing.
    /// A design adds its colours and shapes. <see cref="FramePipeline"/> falls back to <see cref="Renderer"/> when a design throws.
    /// </summary>
    internal abstract class DesignView : IDisposable
    {
        /// <summary>Marks on the rim move inward at most to this part of the radius: past the centre they would show the opposite direction.</summary>
        const float MinIn = 0.42f;
        protected static readonly string[] Cardinals = { "N", "E", "S", "W" };

        /// <summary>Brushes and pens in the live colours or in grey (old link). A design fills what it uses; the first two lines are used here.</summary>
        protected sealed class Set
        {
            public SolidBrush Goal, GoalTxt, Traj, Nose, NoseTxt, GoalPill, GoalPillTxt;
            public SolidBrush Ink, Accent, Soft, Dim; // top line: main, azimuth, time; small text
            public Pen GoalArc, NoseArc, Pulse, TrajTick;
            public SolidBrush Next, NextTxt, NextLow, Done, DoneTxt, DoneLow, Light, GoalLow, Edge, NoseLow, North;
            public Pen NextLeg, FarLeg, DoneLeg, PlanLeg, GoalLeg, GoalRing;
        }

        readonly List<IDisposable> _own = new List<IDisposable>();
        readonly Dictionary<string, float> _widthInfo = new Dictionary<string, float>(), _widthSmall = new Dictionary<string, float>();
        readonly PointF[] _arc = new PointF[9], _tri = new PointF[3], _quad = new PointF[4];
        readonly StringFormat _mid, _left;
        readonly RectangleF[] _taken = new RectangleF[32];
        int _takenCount;
        Set _live, _grey;
        bool _kitReady;
        SolidBrush _red, _yellow, _green;
        Bitmap _static;
        float _sCx, _sCy, _sR;
        bool _sGrey;

        protected Set C; // the set of this frame
        protected SolidBrush _pill, _plate, _pillEdge, _btnFill;
        protected Pen _case, _caseThin, _legCase, _btn;
        protected Font _fInfo, _fTarget, _fDot, _fRim, _fSmall;
        protected float _k, _pillW;
        protected GraphicsPath _clip;

        // numbers a design may change (pixels at scale 1)
        protected float DroneR = 25, GoalR = 30, PillIn = 27, LetterIn = 18, ArcIn = 4.5f, HdgHalf = 8, TgtHalf = 3.5f, SzTarget = 31, SzDot = 15, SzRim = 15;
        protected float TrajW0 = 4.5f, TrajW1 = 2f, TrajHead = 9f, TrajBall = 5f;
        /// <summary>Marks on the rim must not cover the arcs either.</summary>
        protected bool ReserveArcs;
        protected bool TrajTicks;
        protected string FaceName = "Segoe UI Black";

        public readonly BackgroundMode Mode;
        public int StaticBuilds;

        protected DesignView(BackgroundMode mode)
        {
            Mode = mode;
            _mid = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            _left = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center };
            _mid.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip; _left.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
        }

        // ---------------------------------------------------------------- what a design defines

        /// <summary>The chosen design, or null for Original (drawn by <see cref="Renderer"/>).</summary>
        public static DesignView Create(MapDesign d, BackgroundMode bg)
        {
            switch (d)
            {
                case MapDesign.Blob: return new BlobDesign(bg, false);
                case MapDesign.BlobPro: return new BlobDesign(bg, true);
                case MapDesign.Toy: return new ToyDesign(bg);
                case MapDesign.Zero: return new ZeroDesign(bg);
                default: return null;
            }
        }

        /// <summary>Window colour before the first frame.</summary>
        public abstract Color BackColor { get; }
        /// <summary>Way to the target, predicted path and nose (also used by the picture tests).</summary>
        public abstract Color GoalC { get; }
        public abstract Color TrajC { get; }
        public abstract Color NoseC { get; }
        protected abstract Color PulseTo { get; }
        /// <summary>Distance from the centre to the edge of the map at a screen angle. Everything on the rim follows it.</summary>
        public virtual float RimR(Scene s, double deg) { return s.R; }
        public float ArcR(Scene s, double deg) { return RimR(s, deg) - ArcIn * s.K; }
        /// <summary>Pens and brushes that do not turn grey: _pill, _plate, _pillEdge, _btnFill, _btn, _case, _caseThin, _legCase.</summary>
        protected abstract void MakeKit(float k);
        protected abstract Set MakeSet(Func<Color, Color> f, float k);
        protected abstract void Background(Graphics g, Scene s, Func<Color, Color> f);
        protected abstract void Legs(Graphics g, Scene s);
        protected abstract void Waypoint(Graphics g, Scene s, PointF p, DotKind kind, string text, float z);
        /// <summary>The way from the drone to the target.</summary>
        protected abstract void Active(Graphics g, Scene s, PointF d, float r1, PointF goal, float r2, float z);
        protected abstract void Goal(Graphics g, Scene s, PointF p, float r);
        protected abstract void Drone(Graphics g, Scene s, PointF d, float r, bool has);
        protected virtual void Nose(Graphics g, Scene s, PointF d, float r) { }
        /// <summary>A waypoint outside the map.</summary>
        protected abstract void OffMap(Graphics g, Scene s, double deg, string num, bool home, float z);
        protected abstract void Letter(Graphics g, Scene s, int i, PointF p);

        // ---------------------------------------------------------------- kit

        protected bool Overlay { get { return Mode != BackgroundMode.Solid; } }

        protected T Own<T>(T d) where T : IDisposable { _own.Add(d); return d; }
        protected SolidBrush Br(Color c) { return Own(new SolidBrush(c)); }
        protected Pen Round(Color c, float w) { return Own(new Pen(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }); }
        static Color Same(Color c) { return c; }
        static Color Grey(Color c) { int v = (int)((0.3 * c.R + 0.59 * c.G + 0.11 * c.B) * 0.72 + 14); return Color.FromArgb(v, v, v + 4); }

        void EnsureKit(Graphics g, float k)
        {
            if (_kitReady && k == _k) return;
            DisposeKit();
            _k = k;
            _live = MakeSet(Same, k); _grey = MakeSet(Grey, k);
            _red = Br(Color.FromArgb(255, 80, 70)); _yellow = Br(Color.FromArgb(255, 210, 60)); _green = Br(Color.FromArgb(90, 220, 120));
            MakeKit(k);
            _fInfo = Own(Face(22 * k)); _fTarget = Own(Face(SzTarget * k)); _fDot = Own(Face(SzDot * k)); _fRim = Own(Face(SzRim * k)); _fSmall = Own(Face(11 * k));
            _widthInfo.Clear(); _widthSmall.Clear();
            _pillW = g.MeasureString("000\u00b0", _fRim, PointF.Empty, StringFormat.GenericTypographic).Width + 18 * k;
            _kitReady = true; // last: a fault half way builds everything again
        }

        Font Face(float px)
        {
            var style = FaceName == "Bahnschrift" ? FontStyle.Bold : FontStyle.Regular;
            using (var f = new Font(FaceName, px, style, GraphicsUnit.Pixel))
                if (f.Name == FaceName) return (Font)f.Clone();
            return new Font(FontFamily.GenericSansSerif, px, FontStyle.Bold, GraphicsUnit.Pixel);
        }

        void SetQuality(Graphics g)
        {
            g.SmoothingMode = Overlay ? SmoothingMode.None : SmoothingMode.AntiAlias;
            g.TextRenderingHint = Overlay ? TextRenderingHint.SingleBitPerPixelGridFit : TextRenderingHint.AntiAliasGridFit;
            g.PixelOffsetMode = Overlay ? PixelOffsetMode.None : PixelOffsetMode.Half;
        }

        void EnsureStatic(Scene s)
        {
            if (_static != null && _static.Width == s.W && _static.Height == s.H && _sCx == s.Cx && _sCy == s.Cy && _sR == s.R && _sGrey == s.Greyed) return;
            DropStatic();
            _clip = new GraphicsPath(); AddRim(_clip, s, 0);
            _static = new Bitmap(s.W, s.H, PixelFormat.Format32bppPArgb);
            try { using (var g = Graphics.FromImage(_static)) { SetQuality(g); Background(g, s, s.Greyed ? (Func<Color, Color>)Grey : Same); } }
            catch { DropStatic(); throw; }
            _sCx = s.Cx; _sCy = s.Cy; _sR = s.R; _sGrey = s.Greyed;
            StaticBuilds++;
        }

        protected void AddRim(GraphicsPath p, Scene s, float inset)
        {
            var pts = new PointF[72];
            for (int i = 0; i < 72; i++) pts[i] = At(s, i * 5, RimR(s, i * 5) - inset);
            p.AddClosedCurve(pts);
        }

        // ---------------------------------------------------------------- frame

        public void Draw(Graphics g, Scene s)
        {
            if (s.W < 40 || s.H < 40) { g.Clear(Overlay ? Theme.OverlayKey : BackColor); return; }
            EnsureKit(g, s.K);
            EnsureStatic(s);
            SetQuality(g);
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImage(_static, new Rectangle(0, 0, s.W, s.H), new Rectangle(0, 0, s.W, s.H), GraphicsUnit.Pixel);
            g.CompositingMode = CompositingMode.SourceOver;
            C = s.Greyed ? _grey : _live;
            float k = s.K, z = Math.Max(0.6f, Math.Min(1f, s.R / (165 * k))); // smaller drops in a small window

            _takenCount = 0;
            PointF hPill = PointF.Empty, tPill = PointF.Empty;
            bool showHdg = s.HeadingMarkVisible && s.HeadingText != null && s.R >= 100 * k, showTgt = s.TargetMarkVisible && s.R >= 130 * k;
            if (showHdg) { hPill = PillAt(s, s.HeadingMarkDeg); TakePill(hPill); }
            if (showTgt) { tPill = FreePill(s, s.TargetMarkDeg); TakePill(tPill); }
            if (ReserveArcs && s.HeadingMarkVisible) Take(Box(ArcPoints(s, s.HeadingMarkDeg, HdgHalf, k)));
            if (ReserveArcs && s.TargetMarkVisible) Take(Box(ArcPoints(s, s.TargetMarkDeg, TgtHalf, k)));

            g.SetClip(_clip);
            Legs(g, s);
            PointF goal; bool has = FindTarget(s, z, out goal);
            for (int i = 0; i < s.DotCount; i++) if (!IsTarget(s.Dots[i].Kind) && !AtRim(s, s.Dots[i])) Waypoint(g, s, new PointF(s.Dots[i].X, s.Dots[i].Y), s.Dots[i].Kind, s.Dots[i].Text, z);
            float r1 = DroneR * k * z, r2 = GoalR * k * z;
            var d = new PointF(s.VX, s.VY);
            if (s.HasVehicle && has) Active(g, s, d, r1, goal, r2, z);
            if (s.HasVehicle) DrawTrajectory(g, s, r1);
            g.ResetClip();
            for (int i = 0; i < s.DotCount; i++)
                if (AtRim(s, s.Dots[i])) OffMap(g, s, AngleOf(s, s.Dots[i].X, s.Dots[i].Y), s.Dots[i].Text, s.Dots[i].Kind == DotKind.Home, z);
            for (int i = 0; i < s.HintCount; i++)
                if (!s.Hints[i].Target) OffMap(g, s, s.Hints[i].AngDeg + 90, s.Hints[i].Num, s.Hints[i].Home, z);
            DrawRim(g, s, k);
            if (s.HasVehicle && s.HasHeading) Nose(g, s, d, r1);
            if (has)
            {
                if (s.Arrival && !s.Greyed) { float pr = r2 + (4 + 14 * s.Pulse) * k; C.Pulse.Color = RenderKit.Mix(GoalC, PulseTo, 0.8f * s.Pulse); g.DrawEllipse(C.Pulse, goal.X - pr, goal.Y - pr, 2 * pr, 2 * pr); }
                Goal(g, s, goal, r2);
                float gap = Dist(goal, d);
                if (!s.HasVehicle || gap > r1 + 8 * k) Txt(g, TargetText(s), _fTarget, C.GoalTxt, goal.X, goal.Y); // on arrival the info line has the number
            }
            if (s.HasVehicle) Drone(g, s, d, r1, has);
            if (showTgt) RimPill(g, tPill, C.GoalPill, C.GoalPillTxt, TextCache.Bearing(Geo.NormDeg(s.TargetMarkDeg - s.RotDeg)));
            if (showHdg) RimPill(g, hPill, C.Nose, C.NoseTxt, s.HeadingText);
            DrawTop(g, s);
            DrawLinkPill(g, s);
            if (s.SpanText != null) Plate(g, s.SpanText, _fSmall, C.Dim, 10 * k, s.H - 14 * k);
            if (s.ButtonsVisible) DrawMenu(g, s);
        }

        RectangleF Box(PointF[] p)
        {
            float o = 5 * _k, x0 = Math.Min(p[0].X, p[8].X), x1 = Math.Max(p[0].X, p[8].X), y0 = Math.Min(p[4].Y, Math.Min(p[0].Y, p[8].Y)), y1 = Math.Max(p[4].Y, Math.Max(p[0].Y, p[8].Y));
            return new RectangleF(x0 - o, y0 - o, x1 - x0 + 2 * o, y1 - y0 + 2 * o);
        }

        /// <summary>A waypoint too close to the edge to be drawn whole: shown like one outside the map. Flown ones may be cut.</summary>
        bool AtRim(Scene s, Dot o)
        {
            if (IsTarget(o.Kind) || o.Kind == DotKind.Done) return false;
            return Dist(new PointF(o.X, o.Y), new PointF(s.Cx, s.Cy)) > RimR(s, AngleOf(s, o.X, o.Y)) - 16 * s.K;
        }

        // ---------------------------------------------------------------- helpers

        protected static bool IsTarget(DotKind d) { return d == DotKind.Target || d == DotKind.HomeTarget; }
        protected static float Dist(PointF a, PointF b) { float x = a.X - b.X, y = a.Y - b.Y; return (float)Math.Sqrt(x * x + y * y); }
        protected static double AngleOf(Scene s, float x, float y) { return Math.Atan2(x - s.Cx, s.Cy - y) * 180 / Math.PI; }
        protected static PointF At(Scene s, double deg, float r)
        {
            double a = deg * Math.PI / 180.0;
            return new PointF(s.Cx + (float)Math.Sin(a) * r, s.Cy - (float)Math.Cos(a) * r);
        }

        protected void Disc(Graphics g, Brush b, PointF p, float r) { g.FillEllipse(b, p.X - r, p.Y - r, 2 * r, 2 * r); }
        protected void Txt(Graphics g, string t, Font f, Brush b, float x, float y) { g.DrawString(t, f, b, x, y, _mid); }
        protected void Tri(Graphics g, Pen edge, Brush b, PointF p0, PointF p1, PointF p2)
        {
            _tri[0] = p0; _tri[1] = p1; _tri[2] = p2;
            if (edge != null) g.DrawPolygon(edge, _tri);
            g.FillPolygon(b, _tri);
        }

        static string TargetText(Scene s)
        {
            for (int i = 0; i < s.DotCount; i++) if (IsTarget(s.Dots[i].Kind)) return s.Dots[i].Text;
            for (int i = 0; i < s.HintCount; i++) if (s.Hints[i].Target) return s.Hints[i].Num;
            return "";
        }

        /// <summary>Where the target goes: on the waypoint, or just inside the rim when the waypoint is off the map.</summary>
        bool FindTarget(Scene s, float z, out PointF p)
        {
            p = PointF.Empty;
            bool any = false; double deg = 0; float dist = float.MaxValue;
            for (int i = 0; i < s.DotCount && !any; i++)
                if (IsTarget(s.Dots[i].Kind)) { any = true; p = new PointF(s.Dots[i].X, s.Dots[i].Y); deg = AngleOf(s, p.X, p.Y); dist = Dist(p, new PointF(s.Cx, s.Cy)); }
            for (int i = 0; i < s.HintCount && !any; i++)
                if (s.Hints[i].Target) { any = true; deg = s.Hints[i].AngDeg + 90; }
            if (!any) return false;
            float rim = RimR(s, deg), max = Math.Max(rim * MinIn, rim - (42 + 32 * z) * s.K);
            if (dist > max) p = At(s, deg, max);
            return true;
        }

        /// <summary>Order in which legs are drawn: planned, done, future, next. The active leg is drawn by <see cref="Active"/>.</summary>
        protected static int LegPass(LegKind q) { return q == LegKind.Planned ? 0 : q == LegKind.Done ? 1 : q == LegKind.Future ? 2 : q == LegKind.Next ? 3 : -1; }

        protected void DrawLegSet(Graphics g, Scene s)
        {
            if (Mode == BackgroundMode.Transparent)
                for (int i = 0; i < s.LegCount; i++)
                    if (s.Legs[i].Kind != LegKind.Active && s.Legs[i].Kind != LegKind.Planned) g.DrawLine(_legCase, s.Legs[i].X1, s.Legs[i].Y1, s.Legs[i].X2, s.Legs[i].Y2);
            for (int pass = 0; pass < 4; pass++)
                for (int i = 0; i < s.LegCount; i++)
                {
                    if (LegPass(s.Legs[i].Kind) != pass) continue;
                    g.DrawLine(pass == 0 ? C.PlanLeg : pass == 1 ? C.DoneLeg : pass == 2 ? C.FarLeg : C.NextLeg, s.Legs[i].X1, s.Legs[i].Y1, s.Legs[i].X2, s.Legs[i].Y2);
                }
        }

        /// <summary>Predicted straight path from the drone to the rim: a ball or a tick at every time mark, arrow at the end.</summary>
        void DrawTrajectory(Graphics g, Scene s, float r1)
        {
            if (!s.CourseVisible) return;
            float k = s.K, dx = s.CourseX - s.VX, dy = s.CourseY - s.VY, len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (len < 1) return;
            float ux = dx / len, uy = dy / len, end = RimR(s, AngleOf(s, s.CourseX, s.CourseY)) - 44 * k, from = r1 + 3 * k, neck = end - 12 * k;
            if (neck < from + 6 * k) return;
            float w0 = TrajW0 * k, w1 = TrajW1 * k, h = TrajHead * k;
            _quad[0] = new PointF(s.VX + ux * from - uy * w0, s.VY + uy * from + ux * w0); _quad[1] = new PointF(s.VX + ux * neck - uy * w1, s.VY + uy * neck + ux * w1);
            _quad[2] = new PointF(s.VX + ux * neck + uy * w1, s.VY + uy * neck - ux * w1); _quad[3] = new PointF(s.VX + ux * from + uy * w0, s.VY + uy * from - ux * w0);
            _tri[0] = new PointF(s.VX + ux * end, s.VY + uy * end); _tri[1] = new PointF(s.VX + ux * (neck - 3 * k) - uy * h, s.VY + uy * (neck - 3 * k) + ux * h); _tri[2] = new PointF(s.VX + ux * (neck - 3 * k) + uy * h, s.VY + uy * (neck - 3 * k) - ux * h);
            g.DrawPolygon(_case, _quad); g.DrawPolygon(_case, _tri);
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < s.PredCount; i++)
                {
                    var p = new PointF(s.PredX[i], s.PredY[i]); float d = Dist(p, new PointF(s.VX, s.VY)), r = Math.Max(TrajBall, 8.5f - i) * k;
                    if (d < from + r || d > neck - r - 6 * k) continue;
                    if (TrajTicks) g.DrawLine(pass == 0 ? _case : C.TrajTick, p.X - uy * 8 * k, p.Y + ux * 8 * k, p.X + uy * 8 * k, p.Y - ux * 8 * k);
                    else if (pass == 0) g.DrawEllipse(_case, p.X - r, p.Y - r, 2 * r, 2 * r);
                    else Disc(g, C.Traj, p, r);
                }
                if (pass == 0) { g.FillPolygon(C.Traj, _quad); g.FillPolygon(C.Traj, _tri); }
            }
        }

        /// <summary>The navigation arrow inside the drone drop or button.</summary>
        protected void Arrow(Graphics g, Brush b, PointF d, float z, double deg)
        {
            double a = deg * Math.PI / 180.0; float sn = (float)Math.Sin(a), cs = (float)Math.Cos(a);
            for (int i = 0; i < 4; i++)
            {
                float lx = (i == 1 ? 0.72f : i == 3 ? -0.72f : 0) * z, ly = (i == 0 ? -1f : i == 2 ? 0.42f : 0.78f) * z;
                _quad[i] = new PointF(d.X + lx * cs - ly * sn, d.Y + lx * sn + ly * cs);
            }
            g.FillPolygon(b, _quad);
        }

        /// <summary>Short nose: a spike just outside the drone. Drawn before the target, so it never covers the number.</summary>
        protected void Spike(Graphics g, Scene s, Brush b, PointF d, float r1)
        {
            float k = s.K; double a = s.VAngDeg * Math.PI / 180.0; float sn = (float)Math.Sin(a), cs = (float)Math.Cos(a);
            float n0 = r1 + 2 * k, n1 = r1 + 17 * k, w = 6 * k;
            Tri(g, _caseThin, b, new PointF(d.X + sn * n1, d.Y - cs * n1), new PointF(d.X + sn * n0 + cs * w, d.Y - cs * n0 + sn * w), new PointF(d.X + sn * n0 - cs * w, d.Y - cs * n0 - sn * w));
        }

        // ---------------------------------------------------------------- rim

        PointF PillAt(Scene s, double deg)
        {
            float rim = RimR(s, deg);
            var p = At(s, deg, Math.Max(rim * MinIn, rim - PillIn * _k));
            float half = _pillW / 2 + 4 * _k;
            p.X = Math.Max(half, Math.Min(s.W - half, p.X));
            return p;
        }
        RectangleF PillBox(PointF p) { float h = 27 * _k; return new RectangleF(p.X - _pillW / 2, p.Y - h / 2, _pillW, h); }
        void TakePill(PointF p) { var r = PillBox(p); r.Inflate(2.5f * _k, 2.5f * _k); Take(r); }
        protected void Take(RectangleF r) { if (_takenCount < _taken.Length) _taken[_takenCount++] = r; }
        protected bool Free(RectangleF r) { for (int i = 0; i < _takenCount; i++) if (_taken[i].IntersectsWith(r)) return false; return true; }

        /// <summary>The number slides along the rim, away from the nose number, until both are readable; the coloured arc keeps the exact angle.</summary>
        PointF FreePill(Scene s, double deg)
        {
            double side = s.HeadingMarkVisible && Geo.DiffDeg(deg, s.HeadingMarkDeg) < 0 ? -1 : 1;
            for (int i = 0; i < 60; i++)
            {
                var p = PillAt(s, deg + side * i);
                if (Free(PillBox(p))) return p;
            }
            return PillAt(s, deg);
        }

        /// <summary>Place for a round mark of radius r on the rim: moves inward when a number is in the way. Returns its distance from the centre.</summary>
        protected float OffMapR(Scene s, double deg, float R, float r)
        {
            float min = RimR(s, deg) * MinIn;
            R = Math.Max(min, R);
            var p = At(s, deg, R);
            for (int i = 0; i < 9 && R > min && !Free(new RectangleF(p.X - r, p.Y - r, 2 * r, 2 * r)); i++) { R = Math.Max(min, R - 8 * _k); p = At(s, deg, R); }
            Take(new RectangleF(p.X - r, p.Y - r, 2 * r, 2 * r));
            return R;
        }

        void DrawRim(Graphics g, Scene s, float k)
        {
            for (int i = 0; i < 4; i++)
            {
                double a = i * 90 + s.RotDeg; var p = At(s, a, RimR(s, a) - LetterIn * k);
                if (Free(new RectangleF(p.X - 9 * k, p.Y - 9 * k, 18 * k, 18 * k))) Letter(g, s, i, p);
            }
            if (s.HeadingMarkVisible) Arc(g, s, C.NoseArc, s.HeadingMarkDeg, HdgHalf, k);
            if (s.TargetMarkVisible) Arc(g, s, C.GoalArc, s.TargetMarkDeg, TgtHalf, k); // narrower: the target colour inside the nose colour means the nose is on the target
        }

        protected PointF[] ArcPoints(Scene s, double deg, double half, float k)
        {
            half *= Math.Min(2.0, 170 * k / s.R);
            for (int i = 0; i < 9; i++) { double a = deg - half + half * i / 4; _arc[i] = At(s, a, ArcR(s, a)); }
            return _arc;
        }

        protected virtual void Arc(Graphics g, Scene s, Pen pen, double deg, double half, float k) { g.DrawLines(pen, ArcPoints(s, deg, half, k)); }

        void RimPill(Graphics g, PointF p, Brush fill, Brush text, string t)
        {
            var r = PillBox(p); float o = 2.5f * _k;
            Pill(g, _pillEdge, r.X - o, r.Y - o, r.Width + 2 * o, r.Height + 2 * o);
            Pill(g, fill, r.X, r.Y, r.Width, r.Height);
            Txt(g, t, _fRim, text, p.X, p.Y);
        }

        protected static void Pill(Graphics g, Brush b, float x, float y, float w, float h)
        {
            g.FillRectangle(b, x + h / 2, y, Math.Max(0, w - h), h); g.FillEllipse(b, x, y, h, h); g.FillEllipse(b, x + w - h, y, h, h);
        }

        // ---------------------------------------------------------------- texts

        protected float Width(Graphics g, string t, Font f)
        {
            var cache = f == _fInfo ? _widthInfo : _widthSmall;
            float w;
            if (cache.TryGetValue(t, out w)) return w;
            if (cache.Count > 4096) cache.Clear();
            return cache[t] = g.MeasureString(t, f, PointF.Empty, StringFormat.GenericTypographic).Width;
        }

        void DrawTop(Graphics g, Scene s)
        {
            float k = s.K, y = Layout.InfoLineY * k;
            if (!s.InfoVisible)
            {
                string t = s.Landing ? "LAND" : s.Link == LinkState.Lost || s.Link == LinkState.Stale ? null : s.StatusText;
                if (t == null) return;
                float tw = Width(g, t, _fInfo);
                if (Overlay) Pill(g, _plate, s.W / 2f - tw / 2 - 16 * k, y - 18 * k, tw + 32 * k, 36 * k);
                Txt(g, t, _fInfo, C.Ink, s.W / 2f, y);
                return;
            }
            float gap = 18 * k, a = Width(g, s.InfoWp, _fInfo), b = Width(g, s.InfoBrg, _fInfo), d = Width(g, s.InfoDist, _fInfo), e = Width(g, s.InfoEta, _fInfo);
            float total = a + b + d + e + 3 * gap, x = (s.W - total) / 2;
            float room = s.ButtonsVisible ? s.MenuBtn.X - s.MenuBtn.R - 8 * k : s.W - 8 * k;
            bool eta = x + total <= room || total <= room - 8 * k;                       // narrow window: move left first, then drop the time, then the waypoint number (it is in the drop)
            if (!eta) total -= e + gap;
            bool wp = total <= room - 8 * k;
            if (!wp) total -= a + gap;
            x = Math.Max(8 * k, Math.Min((s.W - total) / 2, room - total));
            if (Overlay) Pill(g, _plate, x - 16 * k, y - 18 * k, total + 32 * k, 36 * k);
            if (wp) { g.DrawString(s.InfoWp, _fInfo, C.Ink, x, y, _left); x += a + gap; }
            g.DrawString(s.InfoBrg, _fInfo, C.Accent, x, y, _left); x += b + gap;
            g.DrawString(s.InfoDist, _fInfo, C.Ink, x, y, _left); x += d + gap;
            if (eta) g.DrawString(s.InfoEta, _fInfo, C.Soft, x, y, _left);
        }

        void DrawLinkPill(Graphics g, Scene s)
        {
            string t = s.Link == LinkState.Lost ? "NO LINK" : s.Link == LinkState.Stale ? "LINK WEAK" : s.LinkBack ? "LINK BACK" : null;
            if (t == null) return;
            Brush b = s.Link == LinkState.Lost ? _red : s.Link == LinkState.Stale ? _yellow : _green;
            float k = s.K, tw = Width(g, t, _fDot) + 18 * k, x = s.Cx - tw / 2, y = s.Cy + s.R * 0.5f;
            Pill(g, _pill, x - 14 * k, y - 15 * k, tw + 28 * k, 30 * k);
            g.FillEllipse(b, x, y - 5 * k, 10 * k, 10 * k);
            g.DrawString(t, _fDot, b, x + 18 * k, y, _left);
        }

        void Plate(Graphics g, string t, Font f, Brush b, float x, float y)
        {
            if (Overlay) { float h = f.Size * 1.5f; Pill(g, _plate, x - 6 * _k, y - h / 2, Width(g, t, f) + 12 * _k, h); }
            g.DrawString(t, f, b, x, y, _left);
        }

        void DrawMenu(Graphics g, Scene s)
        {
            float k = s.K, x = s.MenuBtn.X, y = s.MenuBtn.Y, r = s.MenuBtn.R, w = 6.5f * k;
            g.FillEllipse(_btnFill, x - r, y - r, 2 * r, 2 * r);
            for (int i = -1; i <= 1; i++) g.DrawLine(_btn, x - w, y + i * 5 * k, x + w, y + i * 5 * k);
        }

        void DropStatic()
        {
            if (_static != null) { _static.Dispose(); _static = null; }
            if (_clip != null) { _clip.Dispose(); _clip = null; }
        }

        void DisposeKit() { foreach (var d in _own) d.Dispose(); _own.Clear(); _live = _grey = null; _kitReady = false; }

        public virtual void Dispose()
        {
            DisposeKit(); _mid.Dispose(); _left.Dispose();
            DropStatic();
        }
    }
}
