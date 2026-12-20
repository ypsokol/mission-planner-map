using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using MissionMap.Core;

namespace MissionMap.Plugin
{
    /// <summary>
    /// Draws a <see cref="Scene"/> with GDI+ in a <see cref="Theme"/>. Pens, brushes, fonts and point buffers
    /// are created once per scale/theme; drawing a frame allocates nothing (text widths are cached).
    /// </summary>
    internal sealed class Renderer : IDisposable
    {
        public static readonly Color Bg = Color.FromArgb(20, 22, 26);
        static readonly Color StatusYellow = Color.FromArgb(255, 210, 60);
        static readonly Color StatusRed = Color.FromArgb(255, 80, 70);

        static readonly string[] RingLabels = { "N", "3", "6", "E", "12", "15", "S", "21", "24", "W", "30", "33" };
        static readonly float[] Sin36 = new float[36], Cos36 = new float[36];

        Theme _t = Theme.DaylightDarkNav();
        Theme _builtFor;
        float _k = -1;
        Font _fLabel, _fLabelBold, _fDot, _fDotBold, _fRing, _fRingBold, _fSmall, _fStatus, _fHdg;
        Pen _penDone, _penFuture, _penPlanned, _penActive, _penActiveDim, _penGlow, _penHeading, _penCourse, _penRing, _penTick, _penBand,
            _penDotFuture, _penDotDone, _penDotTarget, _penDotTargetDim, _penHint, _penHintTarget, _penVehEdge, _penBtn, _penBtnGlyph,
            _penScale, _penMarkEdge, _penRange, _penNext, _penFar, _penCasing, _penHalo, _penPulse, _penHomeHint;
        SolidBrush _bFuture, _bDone, _bActive, _bActiveDim, _bCourse, _bDotFill, _bDoneFill, _bBtn, _bYellow, _bRed, _bText, _bTextDim,
            _bVehicle, _bVehicleDim, _bRingText, _bCardinal, _bChip, _bHdgText, _bTargetMark, _bCourseMark, _bHeadingMark, _bRange, _bDotText, _bFar, _bHalo, _bPill;
        Font _fInfo, _fInfoReg, _fChip;
        Pen _penPred, _penPredCase, _penPredTick;
        SolidBrush _bGreen;
        Pen _penNose, _penNoseDim, _penNoseCase, _penNoseGhost, _penPredGhost;
        SolidBrush _bNoseMark;
        readonly Dictionary<string, float> _wChip = new Dictionary<string, float>(32);
        static readonly Color StatusGreen = Color.FromArgb(90, 220, 120);
        const string TxtLinkWeak = "LINK WEAK", TxtNoLink = "NO LINK", TxtLinkBack = "LINK BACK";
        readonly Dictionary<string, float> _wInfo = new Dictionary<string, float>(64), _wInfoReg = new Dictionary<string, float>(64);
        readonly StringFormat _sfCenter, _sfLeft, _sfTopLeft, _sfBottomLeft, _sfBottomRight;
        readonly Dictionary<string, float> _wRegular = new Dictionary<string, float>(256);
        readonly Dictionary<string, float> _wBold = new Dictionary<string, float>(256);
        readonly PointF[] _tri = new PointF[3];
        readonly PointF[] _quad = new PointF[4];
        GraphicsPath _ringClip;
        float _clipCx, _clipCy, _clipR;

        public int FramesDrawn;

        static Renderer()
        {
            for (int i = 0; i < 36; i++)
            {
                double a = i * 10 * Math.PI / 180.0;
                Sin36[i] = (float)Math.Sin(a); Cos36[i] = (float)Math.Cos(a);
            }
        }

        public Renderer()
        {
            _sfCenter = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            _sfLeft = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center };
            _sfTopLeft = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Near };
            _sfBottomLeft = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Far };
            _sfBottomRight = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Far };
            foreach (var sf in new[] { _sfCenter, _sfLeft, _sfTopLeft, _sfBottomLeft, _sfBottomRight })
                sf.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
        }

        public Theme Theme
        {
            get { return _t; }
            set { if (value != null) _t = value; }
        }

        public Color Background { get { return _t.Bg; } }

        void EnsureScale(float k)
        {
            if (Math.Abs(k - _k) < 0.001f && ReferenceEquals(_builtFor, _t)) return;
            DisposeScaled();
            _k = k;
            _builtFor = _t;
            _wRegular.Clear(); _wBold.Clear();
            var t = _t;
            float L = t.Line * k;
            var text = PickFamily(t.Fonts);
            var num = PickFamily(t.NumberFonts);
            float ts = t.TextScale;
            _fLabel = MakeFont(num, 12f * k * ts, FontStyle.Regular);
            _fLabelBold = MakeFont(num, 12.5f * k * ts, FontStyle.Bold);
            _fDot = MakeFont(text, 11f * k * t.DotScale, FontStyle.Bold);
            _fDotBold = MakeFont(text, 12.5f * k * t.DotScale, FontStyle.Bold);
            _fRing = MakeFont(text, 11.5f * k * ts, FontStyle.Regular);
            _fRingBold = MakeFont(text, 13f * k * ts, FontStyle.Bold);
            _fSmall = MakeFont(num, 11f * k * ts, FontStyle.Regular);
            _fStatus = MakeFont(text, 12f * k, FontStyle.Bold);
            _fHdg = MakeFont(num, 15f * k, FontStyle.Bold);

            _penDone = RoundPen(t.Done, 2f * L);
            _penFuture = RoundPen(t.Future, 2.2f * L);
            _penNext = RoundPen(t.Future, 2.6f * L);
            _penFar = RoundPen(t.FutureFar.IsEmpty ? t.Future : t.FutureFar, 2.0f * L);
            _bFar = new SolidBrush(t.FutureFar.IsEmpty ? t.Future : t.FutureFar);
            _penCasing = t.LegCasing ? RoundPen(t.CasingColor, 6.5f * L) : null;
            _penPred = RoundPen(t.Course, 3f * L);
            _penPredCase = RoundPen(t.CasingColor, 7f * L);
            _penPredTick = RoundPen(t.Course, 2.4f * L);
            _bGreen = new SolidBrush(StatusGreen);
            _fChip = MakeFont(text, 13f * k, FontStyle.Bold);
            _wChip.Clear();
            _penHalo = t.TargetHalo ? new Pen(t.IsOverlay ? Mix(t.Target, t.CasingColor, 0.45f) : Color.FromArgb(110, t.Target), 1.6f * k) : null;
            _penPlanned = RoundPen(t.Planned, 1.3f * L);
            _penActive = RoundPen(t.Active, 3.4f * L);
            _penActiveDim = RoundPen(Mix(t.Active, t.Bg, 0.45f), 3.4f * L);
            _penGlow = t.ActiveGlow.IsEmpty ? null : RoundPen(t.ActiveGlow, 11f * L);
            _penNose = new Pen(t.Nose, t.NoseWidth * L); _penNoseDim = new Pen(t.Done, t.NoseWidth * L); _penNoseCase = new Pen(Color.FromArgb(12, 12, 14), (t.NoseWidth + 3.2f) * L);
            Color gbg = t.RingFill.IsEmpty ? (t.IsOverlay ? Color.FromArgb(24, 25, 28) : t.Bg) : t.RingFill;
            _penNoseGhost = new Pen(Mix(t.Nose, gbg, 0.5f), t.NoseWidth * L);
            _penPredGhost = RoundPen(Mix(t.Course, gbg, 0.5f), 3f * L);
            _bNoseMark = new SolidBrush(t.Nose);
            _penHeading = RoundPen(t.Heading, 2f * L);
            _penCourse = RoundPen(t.Course, 2f * L);
            if (t.CourseDashed) { _penCourse.DashPattern = new[] { 3f, 2f }; _penCourse.DashCap = DashCap.Flat; }
            _penRing = new Pen(t.Ring, (t.ThinRing ? 1.1f : 1.5f) * k);
            _penTick = new Pen(t.Tick, (t.ThinRing ? 1.1f : 1.4f) * k);
            _penBand = t.Band.IsEmpty ? null : new Pen(t.Band, t.BandWidth * k);
            _penDotFuture = new Pen(t.Future, 2f * L);
            _penDotDone = new Pen(t.Done, 2f * L);
            _penDotTarget = new Pen(t.Target, 3f * L);
            _penDotTargetDim = new Pen(Mix(t.Target, t.Bg, 0.45f), 3f * L);
            _penHint = new Pen(t.Future, 1.8f * k) { DashPattern = new[] { 2f, 1.5f } };
            _penHintTarget = new Pen(t.Target, 1.8f * k) { DashPattern = new[] { 2f, 1.5f } };
            _penVehEdge = new Pen(t.VehicleEdge, 1.8f * k) { LineJoin = LineJoin.Round };
            _penBtn = new Pen(t.BtnEdge, 1.2f * k);
            _penBtnGlyph = RoundPen(t.BtnGlyph, 2f * k);
            _penScale = new Pen(t.Text, 2f * k);
            _penMarkEdge = new Pen(Color.FromArgb(10, 10, 12), 2.5f * k) { LineJoin = LineJoin.Miter };
            _penRange = t.RangeRings ? new Pen(t.RangeColor, 1f * k) { DashPattern = new[] { 4f, 4f } } : null;
            _bRange = t.RangeRings ? new SolidBrush(t.RangeColor.A < 200 ? Color.FromArgb(255, t.RangeColor) : t.RangeColor) : null;
            _bDotText = new SolidBrush(t.IsOverlay ? t.CasingColor : t.Bg);
            _bHalo = new SolidBrush(t.CasingColor);
            _bPill = new SolidBrush(Color.FromArgb(t.IsOverlay ? 255 : 235, 24, 25, 28));
            _penPulse = new Pen(t.Active, 3f * k);
            _penHomeHint = new Pen(t.Future, 1.8f * k);
            _fInfo = MakeFont(num, 22f * k, FontStyle.Bold);
            _fInfoReg = MakeFont(num, 20f * k, FontStyle.Regular);
            _wInfo.Clear(); _wInfoReg.Clear(); _plateWidths.Clear();

            _bFuture = new SolidBrush(t.Future); _bDone = new SolidBrush(t.Done); _bActive = new SolidBrush(t.Active);
            _bActiveDim = new SolidBrush(Mix(t.Active, t.Bg, 0.45f)); _bCourse = new SolidBrush(t.Course);
            _bDotFill = new SolidBrush(t.DotFill); _bDoneFill = new SolidBrush(t.DoneFill); _bBtn = new SolidBrush(t.BtnFill);
            _bYellow = new SolidBrush(StatusYellow); _bRed = new SolidBrush(StatusRed);
            _bText = new SolidBrush(t.Text); _bTextDim = new SolidBrush(t.TextDim);
            _bVehicle = new SolidBrush(t.Vehicle); _bVehicleDim = new SolidBrush(t.Done);
            _bRingText = new SolidBrush(t.RingText); _bCardinal = new SolidBrush(t.Cardinal);
            _bChip = t.ChipFill.IsEmpty ? null : new SolidBrush(t.ChipFill);
            _bHdgText = new SolidBrush(t.HeadingBoxText.IsEmpty ? t.Text : t.HeadingBoxText);
            _bTargetMark = new SolidBrush(t.TargetMark); _bCourseMark = new SolidBrush(t.CourseMark); _bHeadingMark = new SolidBrush(t.Heading);
        }

        static Color Mix(Color a, Color b, float f)
        {
            return Color.FromArgb(a.A, (int)(a.R + (b.R - a.R) * f), (int)(a.G + (b.G - a.G) * f), (int)(a.B + (b.B - a.B) * f));
        }

        static FontFamily PickFamily(string[] names)
        {
            foreach (var n in names)
            {
                try
                {
                    var f = new FontFamily(n);
                    if (string.Equals(f.Name, n, StringComparison.OrdinalIgnoreCase)) return f;
                    f.Dispose();
                }
                catch (ArgumentException) { }
            }
            return FontFamily.GenericSansSerif;
        }

        static Font MakeFont(FontFamily fam, float px, FontStyle st)
        {
            if (px < 4) px = 4;
            try { return new Font(fam, px, st, GraphicsUnit.Pixel); }
            catch (ArgumentException) { return new Font(FontFamily.GenericSansSerif, px, st, GraphicsUnit.Pixel); }
        }

        static Pen RoundPen(Color c, float w)
        {
            return new Pen(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        }

        public void Draw(Graphics g, Scene s)
        {
            EnsureScale(s.K);
            FramesDrawn++;
            SetQuality(g);
            if (s.W < 40 || s.H < 40) { g.Clear(_t.Bg); DrawButtons(g, s); return; }

            bool ring = s.Mode == ViewMode.Ring;
            if (ring)
            {
                // background, ring band and range circles never rotate: drawn once into an opaque cache
                EnsureStatic(s);
                g.DrawImage(_static, new Rectangle(0, 0, s.W, s.H), new Rectangle(0, 0, s.W, s.H), GraphicsUnit.Pixel);
                // 1.3.4: no distance labels inside the map (scale is in the footer)
                EnsureRingClip(s);
                g.SetClip(_ringClip);
            }
            else
            {
                g.Clear(_t.RingFill.IsEmpty ? _t.Bg : _t.RingFill); // Focus: the whole view is the map
                DrawRangeRings(g, s);
            }
            DrawLegs(g, s);
            if (_t.LinesUnder) DrawLines(g, s); // above the legs, under waypoints and the drone
            DrawDots(g, s);
            DrawVehicle(g, s);
            if (ring) { g.ResetClip(); DrawRing(g, s); }
            DrawHints(g, s);
            if (!ring) DrawNorth(g, s);
            DrawHeadingBox(g, s);
            DrawFooter(g, s);
            DrawInfoLine(g, s);
            DrawLink(g, s);
            if (s.ButtonsVisible) DrawButtons(g, s);
        }

        void DrawInfoLine(Graphics g, Scene s)
        {
            if (!s.InfoVisible) return;
            float k = s.K, gap = 22 * k, y = 26 * k;
            float w1 = Width(g, s.InfoWp, _fInfo, _wInfo), w2 = Width(g, s.InfoBrg, _fInfo, _wInfo);
            float w3 = Width(g, s.InfoDist, _fInfo, _wInfo), w4 = Width(g, s.InfoEta, _fInfoReg, _wInfoReg);
            float total = w1 + w2 + w3 + w4 + 3 * gap;
            float x = s.W / 2f - total / 2;
            Pill(g, _bPill, x - 16 * k, y - 18 * k, total + 32 * k, 36 * k);
            Brush main = s.Greyed ? _bDone : _bText, acc = s.Greyed ? _bActiveDim : _bActive;
            Txt(g, s.InfoWp, _fInfo, main, x, y, _sfLeft); x += w1 + gap;
            Txt(g, s.InfoBrg, _fInfo, acc, x, y, _sfLeft); x += w2 + gap;
            Txt(g, s.InfoDist, _fInfo, s.Arrival ? acc : main, x, y, _sfLeft); x += w3 + gap;
            Txt(g, s.InfoEta, _fInfoReg, main, x, y, _sfLeft);
        }

        Bitmap _static;
        Theme _staticTheme;
        float _sCx, _sCy, _sR, _sK;
        public int StaticBuilds;

        /// <summary>Background, ring band and range circles never rotate: drawn once into an opaque cache.</summary>
        void EnsureStatic(Scene s)
        {
            if (_static != null && _static.Width == s.W && _static.Height == s.H && ReferenceEquals(_staticTheme, _t)
                && _sCx == s.Cx && _sCy == s.Cy && _sR == s.R && _sK == s.K) return;
            if (_static != null) _static.Dispose();
            _static = new Bitmap(s.W, s.H, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            using (var g = Graphics.FromImage(_static))
            {
                SetQuality(g);
                g.Clear(_t.Bg);
                if (!_t.RingFill.IsEmpty)
                    using (var fill = new SolidBrush(_t.RingFill)) g.FillEllipse(fill, s.Cx - s.R, s.Cy - s.R, 2 * s.R, 2 * s.R);
                if (_penBand != null) { float hb = _t.BandWidth / 2 * s.K; g.DrawEllipse(_penBand, s.Cx - s.R + hb, s.Cy - s.R + hb, 2 * s.R - 2 * hb, 2 * s.R - 2 * hb); }
                if (_penRange != null)
                    for (int i = 1; i <= 2; i++)
                    {
                        float r = s.R * i / 3f;
                        g.DrawEllipse(_penRange, s.Cx - r, s.Cy - r, 2 * r, 2 * r);
                    }
            }
            _staticTheme = _t; _sCx = s.Cx; _sCy = s.Cy; _sR = s.R; _sK = s.K;
            StaticBuilds++;
        }

        /// <summary>Range labels are text: drawn on the frame each time (never baked into a cached bitmap).</summary>
        void DrawRangeLabels(Graphics g, Scene s)
        {
            if (_penRange == null) return;
            float k = s.K;
            for (int i = 1; i <= 2; i++)
            {
                float r = s.R * i / 3f;
                Txt(g, i == 1 ? s.Range1Text : s.Range2Text, _fSmall, _bRange, s.Cx + r * 0.7071f + 4 * k, s.Cy + r * 0.7071f + 4 * k, _sfTopLeft);
            }
        }

        void DrawRangeRings(Graphics g, Scene s)
        {
            if (_penRange == null) return;
            float k = s.K;
            if (s.HasVehicle && s.ScaleLen > 4)
            {
                for (int i = 1; i <= 3; i++)
                {
                    float r = s.ScaleLen * i;
                    g.DrawEllipse(_penRange, s.VX - r, s.VY - r, 2 * r, 2 * r);
                }
            }
        }

        /// <summary>
        /// Solid themes: anti-aliased. Transparent themes: no anti-aliasing at all, because Windows makes only the exact
        /// key colour see-through; half-mixed edge pixels would stay as a dark rim around everything.
        /// </summary>
        void SetQuality(Graphics g)
        {
            if (_t.IsOverlay)
            {
                g.SmoothingMode = SmoothingMode.None;
                g.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
                g.PixelOffsetMode = PixelOffsetMode.None;
            }
            else
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.PixelOffsetMode = PixelOffsetMode.Half;
            }
        }

        void EnsureRingClip(Scene s)
        {
            if (_ringClip != null && _clipCx == s.Cx && _clipCy == s.Cy && _clipR == s.R) return;
            if (_ringClip != null) _ringClip.Dispose();
            _ringClip = new GraphicsPath();
            _ringClip.AddEllipse(s.Cx - s.R, s.Cy - s.R, 2 * s.R, 2 * s.R);
            _clipCx = s.Cx; _clipCy = s.Cy; _clipR = s.R;
        }

        void DrawLegs(Graphics g, Scene s)
        {
            float k = s.K;
            // order: casing under everything, then done, planned, far, next, active on top
            if (_penCasing != null)
                for (int i = 0; i < s.LegCount; i++)
                    if (s.LKind[i] != LegKind.Planned) g.DrawLine(_penCasing, s.LX1[i], s.LY1[i], s.LX2[i], s.LY2[i]);
            for (int pass = 0; pass < 5; pass++)
            {
                for (int i = 0; i < s.LegCount; i++)
                {
                    var kind = s.LKind[i];
                    int p = kind == LegKind.Done ? 0 : kind == LegKind.Planned ? 1 : kind == LegKind.Future ? 2 : kind == LegKind.Next ? 3 : 4;
                    if (p != pass) continue;
                    Pen pen;
                    Brush arrow;
                    switch (kind)
                    {
                        case LegKind.Done: pen = _penDone; arrow = _bDone; break;
                        case LegKind.Planned: pen = _penPlanned; arrow = null; break;
                        case LegKind.Active:
                            pen = s.Greyed ? _penActiveDim : _penActive; arrow = s.Greyed ? _bActiveDim : _bActive;
                            if (_penGlow != null && !s.Greyed) g.DrawLine(_penGlow, s.LX1[i], s.LY1[i], s.LX2[i], s.LY2[i]);
                            break;
                        case LegKind.Next: pen = s.Greyed ? _penDone : _penNext; arrow = s.Greyed ? _bDone : _bFuture; break;
                        default: pen = s.Greyed ? _penDone : _penFar; arrow = s.Greyed ? _bDone : _bFar; break;
                    }
                    g.DrawLine(pen, s.LX1[i], s.LY1[i], s.LX2[i], s.LY2[i]);
                    if (arrow != null && _t.LegArrows) MidArrow(g, s.LX1[i], s.LY1[i], s.LX2[i], s.LY2[i], 6.5f * k * _t.Line, arrow);
                }
            }
        }

        void MidArrow(Graphics g, float x1, float y1, float x2, float y2, float size, Brush b)
        {
            float dx = x2 - x1, dy = y2 - y1;
            float len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (len < size * 5) return;
            dx /= len; dy /= len;
            float mx = (x1 + x2) / 2, my = (y1 + y2) / 2;
            _tri[0] = new PointF(mx + dx * size, my + dy * size);
            _tri[1] = new PointF(mx - dx * size * 0.7f - dy * size * 0.75f, my - dy * size * 0.7f + dx * size * 0.75f);
            _tri[2] = new PointF(mx - dx * size * 0.7f + dy * size * 0.75f, my - dy * size * 0.7f - dx * size * 0.75f);
            g.FillPolygon(b, _tri);
        }

        void DrawLabels(Graphics g, Scene s)
        {
            float k = s.K, gap = 5f * k;
            for (int i = 0; i < s.LabelCount; i++)
            {
                bool act = s.LbActive[i];
                var f = act ? _fLabelBold : _fLabel;
                var widths = act ? _wBold : _wRegular;
                var b = s.Greyed ? _bDone : act ? _bActive : _bText;
                float wa = Width(g, s.LbA[i], f, widths), wb = Width(g, s.LbB[i], f, widths);
                float total = wa + gap + wb;
                float x = s.LbSide[i] > 0 ? s.LbX[i] : s.LbSide[i] < 0 ? s.LbX[i] - total : s.LbX[i] - total / 2;
                float y = s.LbY[i];
                if (_bChip != null) Pill(g, _bChip, x - 6 * k, y - 10 * k, total + 12 * k, 20 * k);
                Txt(g, s.LbA[i], f, b, x, y, _sfLeft);
                Txt(g, s.LbB[i], f, b, x + wa + gap, y, _sfLeft);
            }
        }

        /// <summary>Text, with a dark halo when the theme asks for it (over video).</summary>
        void Txt(Graphics g, string text, Font f, Brush b, float x, float y, StringFormat sf)
        {
            if (text == null) return;
            if (_t.TextHalo)
            {
                float o = Math.Max(1f, f.Size * 0.09f);
                g.DrawString(text, f, _bHalo, x - o, y, sf);
                g.DrawString(text, f, _bHalo, x + o, y, sf);
                g.DrawString(text, f, _bHalo, x, y - o, sf);
                g.DrawString(text, f, _bHalo, x, y + o, sf);
            }
            g.DrawString(text, f, b, x, y, sf);
        }

        readonly Dictionary<Font, Dictionary<string, float>> _plateWidths = new Dictionary<Font, Dictionary<string, float>>(8);

        /// <summary>Text that stands on its own: on a dark plate when the theme asks (transparent modes), else normal.</summary>
        void PlateTxt(Graphics g, string text, Font f, Brush b, float x, float y, StringFormat sf)
        {
            if (text == null) return;
            if (_t.TextPlates && _bChip != null)
            {
                Dictionary<string, float> cache;
                if (!_plateWidths.TryGetValue(f, out cache)) { cache = new Dictionary<string, float>(64); _plateWidths[f] = cache; }
                float w = Width(g, text, f, cache), h = f.Size * 1.3f, pad = f.Size * 0.4f;
                float left = sf.Alignment == StringAlignment.Center ? x - w / 2 : sf.Alignment == StringAlignment.Far ? x - w : x;
                float top = sf.LineAlignment == StringAlignment.Center ? y - h / 2 : sf.LineAlignment == StringAlignment.Far ? y - h : y;
                Pill(g, _bChip, left - pad, top - f.Size * 0.05f, w + 2 * pad, h);
            }
            Txt(g, text, f, b, x, y, sf);
        }

        static void Pill(Graphics g, Brush b, float x, float y, float w, float h)
        {
            float r = h / 2;
            g.FillRectangle(b, x + r, y, Math.Max(0, w - h), h);
            g.FillEllipse(b, x, y, h, h);
            g.FillEllipse(b, x + w - h, y, h, h);
        }

        static float Width(Graphics g, string text, Font f, Dictionary<string, float> cache)
        {
            if (text == null) return 0;
            float w;
            if (cache.TryGetValue(text, out w)) return w;
            if (cache.Count > 4096) cache.Clear();
            w = g.MeasureString(text, f, PointF.Empty, StringFormat.GenericTypographic).Width;
            cache[text] = w;
            return w;
        }

        void Marker(Graphics g, float x, float y, float r, Brush fill, Pen edge)
        {
            if (_t.Diamond)
            {
                float d = r * 1.3f;
                _quad[0] = new PointF(x, y - d); _quad[1] = new PointF(x + d, y); _quad[2] = new PointF(x, y + d); _quad[3] = new PointF(x - d, y);
                g.FillPolygon(fill, _quad);
                g.DrawPolygon(edge, _quad);
            }
            else
            {
                g.FillEllipse(fill, x - r, y - r, 2 * r, 2 * r);
                g.DrawEllipse(edge, x - r, y - r, 2 * r, 2 * r);
            }
        }

        void DrawDots(Graphics g, Scene s)
        {
            float k = s.K * _t.DotScale;
            for (int i = 0; i < s.DotCount; i++)
            {
                float x = s.DX[i], y = s.DY[i];
                switch (s.DKind[i])
                {
                    case DotKind.HomeTarget:
                        {
                            float h = 13 * k;
                            if (_penHalo != null && !s.Greyed) g.DrawRectangle(_penHalo, x - h - 6 * k, y - h - 6 * k, 2 * h + 12 * k, 2 * h + 12 * k);
                            g.FillRectangle(_bDotFill, x - h, y - h, 2 * h, 2 * h);
                            g.DrawRectangle(s.Greyed ? _penDotTargetDim : _penDotTarget, x - h, y - h, 2 * h, 2 * h);
                            Txt(g, s.DText[i], _fDotBold, s.Greyed ? _bActiveDim : _bActive, x, y, _sfCenter);
                            break;
                        }
                    case DotKind.Home:
                        {
                            float h = 9 * k;
                            g.FillRectangle(_bDotFill, x - h, y - h, 2 * h, 2 * h);
                            g.DrawRectangle(_penDotFuture, x - h, y - h, 2 * h, 2 * h);
                            Txt(g, s.DText[i], _fDot, _bText, x, y, _sfCenter);
                            break;
                        }
                    case DotKind.Target:
                        {
                            var b = s.Greyed ? _bActiveDim : _bActive;
                            if (_penHalo != null && !s.Greyed) g.DrawEllipse(_penHalo, x - 19 * k, y - 19 * k, 38 * k, 38 * k);
                            if (s.Arrival && !s.Greyed)
                            {
                                float pr = (20 + 16 * s.Pulse) * k;
                                _penPulse.Color = _t.IsOverlay ? Mix(_t.Active, _t.CasingColor, 0.7f * s.Pulse) // opaque: no fringe over video
                                                              : Color.FromArgb((int)(255 * (1 - 0.7f * s.Pulse)), _t.Active);
                                g.DrawEllipse(_penPulse, x - pr, y - pr, 2 * pr, 2 * pr);
                            }
                            Marker(g, x, y, 13 * k, _t.DotSolid ? b : _bDotFill, s.Greyed ? _penDotTargetDim : _penDotTarget);
                            Txt(g, s.DText[i], _fDotBold, _t.DotSolid ? _bDotText : b, x, y, _sfCenter);
                            break;
                        }
                    case DotKind.Done:
                        Marker(g, x, y, 10 * k, _bDoneFill, _penDotDone);
                        Txt(g, s.DText[i], _fDot, _t.DotSolid ? _bDotText : _bDone, x, y, _sfCenter);
                        break;
                    default:
                        {
                            var b = s.Greyed ? _bDone : _bText;
                            Marker(g, x, y, 10.5f * k, _t.DotSolid ? (s.Greyed ? _bDone : _bFuture) : _bDotFill, s.Greyed ? _penDotDone : _penDotFuture);
                            Txt(g, s.DText[i], _fDot, _t.DotSolid ? _bDotText : b, x, y, _sfCenter);
                            break;
                        }
                }
            }
        }

        void DrawVehicle(Graphics g, Scene s)
        {
            if (!s.HasVehicle) return;
            float k = s.K;
            if (!_t.LinesUnder) DrawLines(g, s);
            Brush fill = s.Greyed ? _bVehicleDim : _bVehicle;
            if (!s.HasHeading)

            {
                float r = 8 * k;
                g.FillEllipse(fill, s.VX - r, s.VY - r, 2 * r, 2 * r);
                g.DrawEllipse(_penVehEdge, s.VX - r, s.VY - r, 2 * r, 2 * r);
                return;
            }
            double a = s.VAngDeg * Math.PI / 180.0;
            float sn = (float)Math.Sin(a), cs = (float)Math.Cos(a), z = 16 * k;
            SetRot(0, 0, -z, sn, cs, s.VX, s.VY);
            SetRot(1, 0.7f * z, 0.75f * z, sn, cs, s.VX, s.VY);
            SetRot(2, 0, 0.35f * z, sn, cs, s.VX, s.VY);
            SetRot(3, -0.7f * z, 0.75f * z, sn, cs, s.VX, s.VY);
            g.FillPolygon(fill, _quad);
            g.DrawPolygon(_penVehEdge, _quad);
        }

        /// <summary>Predicted path and nose line; called under or over the waypoints depending on the design.</summary>
        void DrawLines(Graphics g, Scene s)
        {
            if (!s.HasVehicle) return;
            if (s.CourseVisible)
            {
                if (_t.BoldPrediction) DrawPrediction(g, s);
                else
                {
                    g.DrawLine(_penCourse, s.VX, s.VY, s.CourseX, s.CourseY);
                    float r = 3.5f * s.K;
                    g.FillEllipse(_bCourse, s.CourseX - r, s.CourseY - r, 2 * r, 2 * r);
                }
            }
            if (s.HasHeading && _t.NoseMode != 2) DrawNose(g, s);
        }

        /// <summary>Nose line: yellow dashes on a dark outline from the drone's nose towards the edge. Greyed with the link.</summary>
        void DrawNose(Graphics g, Scene s)
        {
            float k = s.K;
            float dx = s.HeadX - s.VX, dy = s.HeadY - s.VY;
            float len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (len < 24 * k) return;
            float ux = dx / len, uy = dy / len;
            if (_t.NoseMode == 1) len = Math.Max(24 * k, Math.Min(len, (s.Mode == ViewMode.Ring ? s.R : len) * 0.45f));
            float ghostAt = _t.GhostTail ? len / 3f : float.MaxValue;
            float dash = 14 * k, gap = 9 * k, d = 20 * k; // first dash just past the drone's nose
            for (int i = 0; d < len && i < 200; i++)
            {
                float e = Math.Min(len, d + dash);
                Pen pen = s.Greyed ? _penNoseDim : d >= ghostAt ? _penNoseGhost : _penNose;
                float x1 = s.VX + ux * d, y1 = s.VY + uy * d, x2 = s.VX + ux * e, y2 = s.VY + uy * e;
                if (d < ghostAt) g.DrawLine(_penNoseCase, x1 - ux * 1.5f * k, y1 - uy * 1.5f * k, x2 + ux * 1.5f * k, y2 + uy * 1.5f * k);
                g.DrawLine(pen, x1, y1, x2, y2);
                d = e + gap;
            }
        }

        /// <summary>Bold straight predicted path from the drone to the edge of the map, time ticks, arrow tip at the end.</summary>
        void DrawPrediction(Graphics g, Scene s)
        {
            float k = s.K;
            float dx = s.CourseX - s.VX, dy = s.CourseY - s.VY;
            float len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (len < 1f) return;
            float ux = dx / len, uy = dy / len;
            float ex = s.CourseX - ux * 16 * k, ey = s.CourseY - uy * 16 * k; // line stops under the arrow
            if (_t.GhostTail)
            {
                float gx = s.VX + dx / 3f, gy = s.VY + dy / 3f;
                g.DrawLine(_penPredCase, s.VX, s.VY, gx, gy);
                g.DrawLine(_penPred, s.VX, s.VY, gx, gy);
                g.DrawLine(_penPredGhost, gx, gy, ex, ey);
            }
            else
            {
                g.DrawLine(_penPredCase, s.VX, s.VY, ex, ey);
                g.DrawLine(_penPred, s.VX, s.VY, ex, ey);
            }
            float nx = -uy * 7 * k, ny = ux * 7 * k;
            for (int i = 0; i < s.PredCount; i++)
            {
                if (_t.GhostTail && i > 0) break; // only the first time tick when the tail is faded
                g.DrawLine(_penPredCase, s.PredX[i] - nx, s.PredY[i] - ny, s.PredX[i] + nx, s.PredY[i] + ny);
                g.DrawLine(_penPredTick, s.PredX[i] - nx, s.PredY[i] - ny, s.PredX[i] + nx, s.PredY[i] + ny);
            }
            MidArrow(g, s.CourseX - ux * 20 * k, s.CourseY - uy * 20 * k, s.CourseX, s.CourseY, 8 * k, _bCourse);
        }

        /// <summary>Text without halo (on solid chips).</summary>
        void Txt0(Graphics g, string text, Font f, Brush b, float x, float y, StringFormat sf)
        {
            if (text != null) g.DrawString(text, f, b, x, y, sf);
        }

        /// <summary>Link state as a small pill under the info line (no timer): LINK WEAK / NO LINK / LINK BACK.</summary>
        void DrawLink(Graphics g, Scene s)
        {
            if (s.Link == LinkState.Lost) StatusPill(g, s, _bRed, TxtNoLink, null);
            else if (s.Link == LinkState.Stale) StatusPill(g, s, _bYellow, TxtLinkWeak, null);
            else if (s.LinkBack) StatusPill(g, s, _bGreen, TxtLinkBack, null);
        }

        void StatusPill(Graphics g, Scene s, Brush dot, string word, string age)
        {
            float k = s.K, cx = s.W / 2f, y = (s.InfoVisible ? 68 : 22) * k;
            float w1 = Width(g, word, _fChip, _wChip), w2 = age == null ? 0 : Width(g, age, _fChip, _wChip);
            float tw = 18 * k + w1 + (age == null ? 0 : 10 * k + w2);
            Pill(g, _bPill, cx - tw / 2 - 14 * k, y - 14 * k, tw + 28 * k, 28 * k);
            float x = cx - tw / 2;
            g.FillEllipse(dot, x, y - 5 * k, 10 * k, 10 * k);
            Txt0(g, word, _fChip, dot, x + 18 * k, y, _sfLeft);
            if (age != null) Txt0(g, age, _fChip, _bText, x + 28 * k + w1, y, _sfLeft);
        }

        void SetRot(int i, float lx, float ly, float sn, float cs, float ox, float oy)
        {
            _quad[i] = new PointF(ox + lx * cs - ly * sn, oy + lx * sn + ly * cs);
        }

        void DrawRing(Graphics g, Scene s)
        {
            float k = s.K, cx = s.Cx, cy = s.Cy, R = s.R;
            g.DrawEllipse(_penRing, cx - R, cy - R, 2 * R, 2 * R);
            double rot = s.RotDeg * Math.PI / 180.0;
            float rs = (float)Math.Sin(rot), rc = (float)Math.Cos(rot);
            for (int i = 0; i < 36; i++)
            {
                float sn = Sin36[i] * rc + Cos36[i] * rs;
                float cs = Cos36[i] * rc - Sin36[i] * rs;
                bool major = i % 3 == 0;
                float L = (major ? 11 : 6) * k;
                g.DrawLine(_penTick, cx + sn * R, cy - cs * R, cx + sn * (R - L), cy - cs * (R - L));
                if (major)
                {
                    int li = i / 3;
                    bool card = li % 3 == 0;
                    if (!card && !_t.RingNumbers) continue;
                    // transparent modes: numbers a little further out so they sit fully on the band (never on the see-through area)
                    float lr = R - (_t.IsOverlay ? 19 : 22) * k;
                    Txt(g, RingLabels[li], card ? _fRingBold : _fRing, card ? _bCardinal : _bRingText, cx + sn * lr, cy - cs * lr, _sfCenter);
                }
            }
            DrawRimMarks(g, s);
        }

        // rim marks, outermost first: heading, course, target. A mark that would touch one already placed moves one
        // step inward, so marks at the same bearing stack as separate, outlined arrows instead of covering each other.
        readonly float[] _rmDeg = new float[3];
        readonly int[] _rmLevel = new int[3];
        readonly bool[] _rmOn = new bool[3];

        void DrawRimMarks(Graphics g, Scene s)
        {
            float k = s.K;
            float half = RimHalf * k, height = RimHeight * k;
            _rmOn[0] = s.HeadingMarkVisible; _rmDeg[0] = s.HeadingMarkDeg;
            _rmOn[1] = s.CourseMarkVisible; _rmDeg[1] = s.CourseMarkDeg;
            _rmOn[2] = s.TargetMarkVisible; _rmDeg[2] = s.TargetMarkDeg;
            // angular width of one arrow at the rim, plus a small gap
            float span = (float)(2 * Math.Atan2(half + 2.5f * k, Math.Max(1f, s.R)) * 180 / Math.PI);
            for (int i = 0; i < 3; i++)
            {
                _rmLevel[i] = 0;
                if (!_rmOn[i]) continue;
                for (int level = 0; level < 3; level++)
                {
                    bool clash = false;
                    for (int j = 0; j < i; j++)
                        if (_rmOn[j] && _rmLevel[j] == level && Math.Abs(DiffDeg(_rmDeg[i], _rmDeg[j])) < span) clash = true;
                    if (!clash) { _rmLevel[i] = level; break; }
                    _rmLevel[i] = level + 1;
                }
            }
            // inner ones first, so an outer arrow's outline stays crisp
            for (int level = 2; level >= 0; level--)
                for (int i = 2; i >= 0; i--)
                {
                    if (!_rmOn[i] || _rmLevel[i] != level) continue;
                    Brush b = i == 0 ? (s.Greyed ? _bDone : _t.NoseMode == 2 ? _bNoseMark : _bHeadingMark)
                            : i == 1 ? _bCourseMark : (s.Greyed ? _bActiveDim : _bTargetMark);
                    RimMark(g, s, _rmDeg[i], half, height, level * (height + 3f * k), b);
                }
        }

        const float RimHalf = 11f, RimHeight = 17f;

        static float DiffDeg(float a, float b)
        {
            float d = (a - b) % 360f;
            if (d > 180f) d -= 360f; else if (d < -180f) d += 360f;
            return d;
        }

        /// <summary>Arrow on the rim pointing outward: tip <paramref name="inset"/> inside the outer edge, dark outline.</summary>
        void RimMark(Graphics g, Scene s, float deg, float half, float height, float inset, Brush b)
        {
            double a = deg * Math.PI / 180.0;
            float sn = (float)Math.Sin(a), cs = (float)Math.Cos(a);
            float r0 = s.R - 1.5f * s.K - inset, r1 = r0 - height;
            float size = half;
            float tx = s.Cx + sn * r0, ty = s.Cy - cs * r0;
            float bx = s.Cx + sn * r1, by = s.Cy - cs * r1;
            _tri[0] = new PointF(tx, ty);
            _tri[1] = new PointF(bx + cs * size, by + sn * size);
            _tri[2] = new PointF(bx - cs * size, by - sn * size);
            g.FillPolygon(b, _tri);
            g.DrawPolygon(_penMarkEdge, _tri);
        }

        void DrawHints(Graphics g, Scene s)
        {
            float k = s.K;
            for (int i = 0; i < s.HintCount; i++)
            {
                bool tg = s.HTarget[i];
                Brush b = s.Greyed ? _bDone : tg ? _bActive : _bText;
                double a = s.HAngDeg[i] * Math.PI / 180.0;
                float dx = (float)Math.Cos(a), dy = (float)Math.Sin(a);
                float tx = s.HX[i], ty = s.HY[i], sz = 9 * k;
                _tri[0] = new PointF(tx + dx * 3 * k, ty + dy * 3 * k);
                _tri[1] = new PointF(tx - dx * 10 * k - dy * sz, ty - dy * 10 * k + dx * sz);
                _tri[2] = new PointF(tx - dx * 10 * k + dy * sz, ty - dy * 10 * k - dx * sz);
                g.FillPolygon(b, _tri);
                g.DrawPolygon(_penMarkEdge, _tri);
                float r = 11 * k, bx = s.HBX[i], by = s.HBY[i];
                if (s.HHome[i])
                {
                    g.FillRectangle(_bDotFill, bx - r * 0.85f, by - r * 0.85f, r * 1.7f, r * 1.7f);
                    g.DrawRectangle(_penHomeHint, bx - r * 0.85f, by - r * 0.85f, r * 1.7f, r * 1.7f);
                }
                else
                {
                    g.FillEllipse(_t.DotSolid ? _bDotText : _bDotFill, bx - r, by - r, 2 * r, 2 * r);
                    g.DrawEllipse(s.Greyed ? _penDotDone : tg ? _penHintTarget : _penHint, bx - r, by - r, 2 * r, 2 * r);
                }
                Txt(g, s.HNum[i], _fDot, b, bx, by, _sfCenter);
                // 1.3.4: no distance under edge hints (no distances inside the map)
            }
        }

        void DrawNorth(Graphics g, Scene s)
        {
            float k = s.K;
            double a = s.RotDeg * Math.PI / 180.0;
            float sn = (float)Math.Sin(a), cs = (float)Math.Cos(a), z = 12 * k;
            SetRot(0, 0, -z, sn, cs, s.NorthX, s.NorthY);
            SetRot(1, 0.55f * z, 0.45f * z, sn, cs, s.NorthX, s.NorthY);
            SetRot(2, 0, 0.1f * z, sn, cs, s.NorthX, s.NorthY);
            SetRot(3, -0.55f * z, 0.45f * z, sn, cs, s.NorthX, s.NorthY);
            g.FillPolygon(_bCardinal, _quad);
            g.DrawPolygon(_penMarkEdge, _quad);
            PlateTxt(g, RingLabels[0], _fRingBold, _bCardinal, s.NorthX, s.NorthY + 20 * k, _sfCenter);
        }

        /// <summary>Heading (azimuth) as plain bold text, no box.</summary>
        void DrawHeadingBox(Graphics g, Scene s)
        {
            if (!_t.HeadingBox || s.HeadingText == null) return;
            if (s.Mode == ViewMode.Ring && s.R < 160 * s.K) return; // small window: the rim marks are enough
            float k = s.K;
            float x = s.Mode == ViewMode.Ring ? s.Cx : s.W / 2f;
            float y = s.Mode == ViewMode.Ring ? s.Cy + s.R - 52 * k : s.InfoVisible ? 70 * k : 18 * k;
            PlateTxt(g, s.HeadingText, _fHdg, s.Greyed ? _bDone : _bHdgText, x, y, _sfCenter);
        }

        void DrawFooter(Graphics g, Scene s)
        {
            float k = s.K;
            if (s.ScaleVisible && s.ScaleLen > 2 && s.ScaleLen < s.W)
            {
                g.DrawLine(_penScale, s.ScaleX, s.ScaleY, s.ScaleX + s.ScaleLen, s.ScaleY);
                g.DrawLine(_penScale, s.ScaleX, s.ScaleY - 4 * k, s.ScaleX, s.ScaleY);
                g.DrawLine(_penScale, s.ScaleX + s.ScaleLen, s.ScaleY - 4 * k, s.ScaleX + s.ScaleLen, s.ScaleY);
                PlateTxt(g, s.ScaleText, _fSmall, _bText, s.ScaleX + s.ScaleLen / 2, s.ScaleY - 11 * k, _sfCenter);
            }
            if (s.SpanText != null)
            {
                if (s.Mode == ViewMode.Ring) PlateTxt(g, s.SpanText, _fSmall, _bTextDim, 8 * k, s.H - 6 * k, _sfBottomLeft);
                else PlateTxt(g, s.SpanText, _fSmall, _bTextDim, s.W - 8 * k, s.H - 6 * k, _sfBottomRight);
            }
            bool linkDrawnElsewhere = s.Link == LinkState.Stale || s.Link == LinkState.Lost;
            if (s.StatusText != null && s.Link != LinkState.Lost && !linkDrawnElsewhere)
            {
                Brush b = s.Link == LinkState.Lost ? _bRed : s.Link == LinkState.Stale ? _bYellow : _bText;
                PlateTxt(g, s.StatusText, _fStatus, b, 8 * k, 7 * k, _sfTopLeft);
            }
        }

        void DrawButtons(Graphics g, Scene s)
        {
            Btn(g, s.MenuBtn);
            float k = s.K, x = s.MenuBtn.X, y = s.MenuBtn.Y, w = 6.5f * k;
            g.DrawLine(_penBtnGlyph, x - w, y - 5 * k, x + w, y - 5 * k);
            g.DrawLine(_penBtnGlyph, x - w, y, x + w, y);
            g.DrawLine(_penBtnGlyph, x - w, y + 5 * k, x + w, y + 5 * k);
        }

        void Btn(Graphics g, Btn b)
        {
            g.FillEllipse(_bBtn, b.X - b.R, b.Y - b.R, 2 * b.R, 2 * b.R);
            g.DrawEllipse(_penBtn, b.X - b.R, b.Y - b.R, 2 * b.R, 2 * b.R);
        }

        void DisposeScaled()
        {
            IDisposable[] all =
            {
                _fLabel, _fLabelBold, _fDot, _fDotBold, _fRing, _fRingBold, _fSmall, _fStatus, _fHdg,
                _penDone, _penFuture, _penPlanned, _penActive, _penActiveDim, _penGlow, _penHeading, _penCourse, _penRing, _penTick, _penBand,
                _penDotFuture, _penDotDone, _penDotTarget, _penDotTargetDim, _penHint, _penHintTarget, _penVehEdge, _penBtn, _penBtnGlyph,
                _penScale, _penMarkEdge, _penRange, _bRange, _bDotText, _penNext, _penFar, _penCasing, _penHalo, _bFar, _bHalo, _bPill, _penPulse, _penHomeHint, _fInfo, _fInfoReg, _fChip,
                _penPred, _penPredCase, _penPredTick, _bGreen, _penNose, _penNoseDim, _penNoseCase, _penNoseGhost, _penPredGhost, _bNoseMark,
                _bFuture, _bDone, _bActive, _bActiveDim, _bCourse, _bDotFill, _bDoneFill, _bBtn, _bYellow, _bRed, _bText, _bTextDim,
                _bVehicle, _bVehicleDim, _bRingText, _bCardinal, _bChip, _bHdgText, _bTargetMark, _bCourseMark, _bHeadingMark,
            };
            foreach (var d in all) if (d != null) d.Dispose();
            _k = -1;
            _builtFor = null;
        }

        public void Dispose()
        {
            DisposeScaled();
            _sfCenter.Dispose(); _sfLeft.Dispose(); _sfTopLeft.Dispose(); _sfBottomLeft.Dispose(); _sfBottomRight.Dispose();
            if (_ringClip != null) { _ringClip.Dispose(); _ringClip = null; }
            if (_static != null) { _static.Dispose(); _static = null; }
        }
    }
}
