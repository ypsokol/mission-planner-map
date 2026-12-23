using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using MissionMap.Core;

namespace MissionMap.Plugin
{
    /// <summary>
    /// Every pen, brush and font for one (theme, scale) pair, plus the text-width cache for those fonts.
    /// Built once, never changed, disposed as a whole; <see cref="Renderer"/> makes a new kit when scale or theme change.
    /// </summary>
    internal sealed class RenderKit : IDisposable
    {
        static readonly Color StatusYellow = Color.FromArgb(255, 210, 60);
        static readonly Color StatusRed = Color.FromArgb(255, 80, 70);
        static readonly Color StatusGreen = Color.FromArgb(90, 220, 120);

        public readonly SolidBrush BActive;
        public readonly SolidBrush BAmber, BCorrFill, BCorrFillDim, BCorrFillOff, BDiscFill, BDotDoneY, BDotY;
        public readonly Pen PenCorr, PenCorrBar, PenCorrDim, PenCorrOff, PenDiscFrame, PenDiscRange, PenDotEdge, PenTape, PenTapeMinor;
        /// <summary>Corridor colours by state (0 on track, 1 off track, 2 stale link): edge and fill, for fading the bars.</summary>
        public readonly Color[] CorrEdge = new Color[3], CorrFill = new Color[3];
        public readonly SolidBrush BActiveDim;
        public readonly SolidBrush BBtn;
        public readonly SolidBrush BCardinal;
        public readonly SolidBrush BChip;
        public readonly SolidBrush BCourse;
        public readonly SolidBrush BCourseMark;
        public readonly SolidBrush BDone;
        public readonly SolidBrush BDoneFill;
        public readonly SolidBrush BDotFill;
        public readonly SolidBrush BDotText;
        public readonly SolidBrush BFar;
        public readonly SolidBrush BFuture;
        public readonly SolidBrush BGreen;
        public readonly SolidBrush BHalo;
        public readonly SolidBrush BHdgText;
        public readonly SolidBrush BHeadingMark;
        public readonly SolidBrush BNoseMark;
        public readonly SolidBrush BPill;
        public readonly SolidBrush BRed;
        public readonly SolidBrush BRingText;
        public readonly SolidBrush BTargetMark;
        public readonly SolidBrush BText;
        public readonly SolidBrush BTextDim;
        public readonly SolidBrush BVehicle;
        public readonly SolidBrush BVehicleDim;
        public readonly SolidBrush BYellow;
        public readonly Font FChip;
        public readonly Font FDot;
        public readonly Font FDotBold;
        public readonly Font FHdg;
        public readonly Font FInfo;
        public readonly Font FInfoReg;
        public readonly Font FRing;
        public readonly Font FRingBold;
        public readonly Font FSmall;
        public readonly Font FStatus;
        public readonly Pen PenActive;
        public readonly Pen PenActiveDim;
        public readonly Pen PenBand;
        public readonly Pen PenBtn;
        public readonly Pen PenBtnGlyph;
        public readonly Pen PenCasing;
        public readonly Pen PenCourse;
        public readonly Pen PenDone;
        public readonly Pen PenDotDone;
        public readonly Pen PenDotFuture;
        public readonly Pen PenDotTarget;
        public readonly Pen PenDotTargetDim;
        public readonly Pen PenFar;
        public readonly Pen PenFuture;
        public readonly Pen PenGlow;
        public readonly Pen PenHalo;
        public readonly Pen PenHeading;
        public readonly Pen PenHint;
        public readonly Pen PenHintTarget;
        public readonly Pen PenHomeHint;
        public readonly Pen PenMarkEdge;
        public readonly Pen PenNext;
        public readonly Pen PenNose;
        public readonly Pen PenNoseCase;
        public readonly Pen PenNoseDim;
        public readonly Pen PenNoseGhost;
        public readonly Pen PenPlanned;
        public readonly Pen PenPred;
        public readonly Pen PenPredCase;
        public readonly Pen PenPredGhost;
        public readonly Pen PenPredTick;
        public readonly Pen PenPulse;
        public readonly Pen PenRange;
        public readonly Pen PenRing;
        public readonly Pen PenScale;
        public readonly Pen PenTick;
        public readonly Pen PenVehEdge;

        readonly List<IDisposable> _owned = new List<IDisposable>(96);
        readonly Dictionary<Font, Dictionary<string, float>> _widths = new Dictionary<Font, Dictionary<string, float>>(8);

        public readonly Theme Theme;
        public readonly float Scale;

        public RenderKit(Theme theme, float k)
        {
            Theme = theme;
            Scale = k;
            var t = theme;
            float L = t.Line * k;
            var text = PickFamily(t.Fonts);
            var num = PickFamily(t.NumberFonts); // families are only needed while the fonts are made: disposed below
            float ts = t.TextScale;
            FDot = Own(MakeFont(text, 11f * k * t.DotScale, FontStyle.Bold));
            FDotBold = Own(MakeFont(text, 12.5f * k * t.DotScale, FontStyle.Bold));
            FRing = Own(MakeFont(text, 11.5f * k * ts, FontStyle.Regular));
            FRingBold = Own(MakeFont(text, 13f * k * ts, FontStyle.Bold));
            FSmall = Own(MakeFont(num, 11f * k * ts, FontStyle.Regular));
            FStatus = Own(MakeFont(text, 12f * k, FontStyle.Bold));
            FHdg = Own(MakeFont(num, 15f * k, FontStyle.Bold));

            PenDone = Own(RoundPen(t.Done, 2f * L));
            PenFuture = Own(RoundPen(t.Future, 2.2f * L));
            PenNext = Own(RoundPen(t.Future, 2.6f * L));
            PenFar = Own(RoundPen(t.FutureFar.IsEmpty ? t.Future : t.FutureFar, 2.0f * L));
            BFar = Own(new SolidBrush(t.FutureFar.IsEmpty ? t.Future : t.FutureFar));
            PenCasing = Own(t.LegCasing ? RoundPen(t.CasingColor, 6.5f * L) : null);
            PenPred = Own(RoundPen(t.Course, 3f * L));
            PenPredCase = Own(RoundPen(t.CasingColor, 7f * L));
            PenPredTick = Own(RoundPen(t.Course, 2.4f * L));
            BGreen = Own(new SolidBrush(StatusGreen));
            FChip = Own(MakeFont(text, 13f * k, FontStyle.Bold));
            PenHalo = Own(t.TargetHalo ? new Pen(t.IsOverlay ? Mix(t.Target, t.CasingColor, 0.45f) : Color.FromArgb(110, t.Target), 1.6f * k) : null);
            PenPlanned = Own(RoundPen(t.Planned, 1.3f * L));
            PenActive = Own(RoundPen(t.Active, 3.4f * L));
            PenActiveDim = Own(RoundPen(Mix(t.Active, t.Bg, 0.45f), 3.4f * L));
            PenGlow = Own(t.ActiveGlow.IsEmpty ? null : RoundPen(t.ActiveGlow, 11f * L));
            PenNose = Own(new Pen(t.Nose, t.NoseWidth * L)); PenNoseDim = Own(new Pen(t.Done, t.NoseWidth * L)); PenNoseCase = Own(new Pen(Color.FromArgb(12, 12, 14), (t.NoseWidth + 3.2f) * L));
            Color gbg = t.RingFill.IsEmpty ? (t.IsOverlay ? Color.FromArgb(24, 25, 28) : t.Bg) : t.RingFill;
            PenNoseGhost = Own(new Pen(Mix(t.Nose, gbg, 0.5f), t.NoseWidth * L));
            PenPredGhost = Own(RoundPen(Mix(t.Course, gbg, 0.5f), 3f * L));
            BNoseMark = Own(new SolidBrush(t.Nose));
            PenHeading = Own(RoundPen(t.Heading, 2f * L));
            PenCourse = Own(RoundPen(t.Course, 2f * L));
            if (t.CourseDashed) { PenCourse.DashPattern = new[] { 3f, 2f }; PenCourse.DashCap = DashCap.Flat; }
            PenRing = Own(new Pen(t.Ring, (t.ThinRing ? 1.1f : 1.5f) * k));
            PenTick = Own(new Pen(t.Tick, (t.ThinRing ? 1.1f : 1.4f) * k));
            PenBand = Own(t.Band.IsEmpty ? null : new Pen(t.Band, t.BandWidth * k));
            PenDotFuture = Own(new Pen(t.Future, 2f * L));
            PenDotDone = Own(new Pen(t.Done, 2f * L));
            PenDotTarget = Own(new Pen(t.Target, 3f * L));
            PenDotTargetDim = Own(new Pen(Mix(t.Target, t.Bg, 0.45f), 3f * L));
            PenHint = Own(new Pen(t.Future, 1.8f * k) { DashPattern = new[] { 2f, 1.5f } });
            PenHintTarget = Own(new Pen(t.Target, 1.8f * k) { DashPattern = new[] { 2f, 1.5f } });
            PenVehEdge = Own(new Pen(t.VehicleEdge, 1.8f * k) { LineJoin = LineJoin.Round });
            PenBtn = Own(new Pen(t.BtnEdge, 1.2f * k));
            PenBtnGlyph = Own(RoundPen(t.BtnGlyph, 2f * k));
            PenScale = Own(new Pen(t.Text, 2f * k));
            PenMarkEdge = Own(new Pen(Color.FromArgb(10, 10, 12), 2.5f * k) { LineJoin = LineJoin.Miter });
            PenRange = Own(t.RangeRings ? new Pen(t.RangeColor, 1f * k) { DashPattern = new[] { 4f, 4f } } : null);
            BDotText = Own(new SolidBrush(t.IsOverlay ? t.CasingColor : t.Bg));
            BHalo = Own(new SolidBrush(t.CasingColor));
            BPill = Own(new SolidBrush(Color.FromArgb(t.IsOverlay ? 255 : 235, 24, 25, 28)));
            PenPulse = Own(new Pen(t.Active, 3f * k));
            PenHomeHint = Own(new Pen(t.Future, 1.8f * k));
            FInfo = Own(MakeFont(num, 22f * k, FontStyle.Bold));
            FInfoReg = Own(MakeFont(num, 20f * k, FontStyle.Regular));

            BFuture = Own(new SolidBrush(t.Future)); BDone = Own(new SolidBrush(t.Done)); BActive = Own(new SolidBrush(t.Active));
            BActiveDim = Own(new SolidBrush(Mix(t.Active, t.Bg, 0.45f))); BCourse = Own(new SolidBrush(t.Course));
            BDotFill = Own(new SolidBrush(t.DotFill)); BDoneFill = Own(new SolidBrush(t.DoneFill)); BBtn = Own(new SolidBrush(t.BtnFill));
            Color dbg = !t.DiscFill.IsEmpty ? t.DiscFill : t.IsOverlay ? Color.FromArgb(24, 25, 28) : t.Bg;
            CorrEdge[0] = t.Active; CorrEdge[1] = Theme.Amber; CorrEdge[2] = t.Done;
            CorrFill[0] = Mix(t.Active, dbg, 0.78f); CorrFill[1] = Mix(Theme.Amber, dbg, 0.82f); CorrFill[2] = Mix(t.Done, dbg, 0.7f);
            BCorrFill = Own(new SolidBrush(CorrFill[0])); BCorrFillOff = Own(new SolidBrush(CorrFill[1])); BCorrFillDim = Own(new SolidBrush(CorrFill[2]));
            PenCorr = Own(RoundPen(CorrEdge[0], 2f * k)); PenCorrOff = Own(RoundPen(CorrEdge[1], 2f * k)); PenCorrDim = Own(RoundPen(CorrEdge[2], 2f * k));
            PenCorrBar = Own(new Pen(CorrEdge[0], 2f * k));
            BAmber = Own(new SolidBrush(Theme.Amber));
            BDiscFill = Own(t.DiscFill.IsEmpty ? null : new SolidBrush(t.DiscFill));
            BDotY = Own(new SolidBrush(t.DotYellow.IsEmpty ? t.Future : t.DotYellow));
            BDotDoneY = Own(new SolidBrush(t.DotDoneYellow.IsEmpty ? t.Done : t.DotDoneYellow));
            PenDotEdge = Own(new Pen(t.CasingColor, 2.2f * k) { LineJoin = LineJoin.Round });
            PenDiscFrame = Own(new Pen(t.CasingColor, 7f * k));
            PenDiscRange = Own(t.RangeRings ? new Pen(t.RangeColor, 1.6f * k) { DashPattern = new[] { 0.6f, 4f }, DashCap = DashCap.Round, StartCap = LineCap.Round, EndCap = LineCap.Round } : null);
            PenTape = Own(new Pen(Color.FromArgb(43, 45, 52), 1.2f * k));
            PenTapeMinor = Own(new Pen(Mix(t.Tick, dbg, 0.55f), 1f * k));
            BYellow = Own(new SolidBrush(StatusYellow)); BRed = Own(new SolidBrush(StatusRed));
            BText = Own(new SolidBrush(t.Text)); BTextDim = Own(new SolidBrush(t.TextDim));
            BVehicle = Own(new SolidBrush(t.Vehicle)); BVehicleDim = Own(new SolidBrush(t.Done));
            BRingText = Own(new SolidBrush(t.RingText)); BCardinal = Own(new SolidBrush(t.Cardinal));
            BChip = Own(t.ChipFill.IsEmpty ? null : new SolidBrush(t.ChipFill));
            BHdgText = Own(new SolidBrush(t.HeadingBoxText.IsEmpty ? t.Text : t.HeadingBoxText));
            BTargetMark = Own(new SolidBrush(t.TargetMark)); BCourseMark = Own(new SolidBrush(t.CourseMark)); BHeadingMark = Own(new SolidBrush(t.Heading));
            text.Dispose(); num.Dispose();
        }

        /// <summary>Width of <paramref name="text"/> in <paramref name="f"/>, measured once and cached per font (bounded).</summary>
        public float Width(Graphics g, string text, Font f)
        {
            if (text == null) return 0;
            Dictionary<string, float> cache;
            if (!_widths.TryGetValue(f, out cache)) { cache = new Dictionary<string, float>(64); _widths[f] = cache; }
            float w;
            if (cache.TryGetValue(text, out w)) return w;
            if (cache.Count > 4096) cache.Clear();
            w = g.MeasureString(text, f, PointF.Empty, StringFormat.GenericTypographic).Width;
            cache[text] = w;
            return w;
        }

        /// <summary>Registers a GDI object made for this kit; <see cref="Dispose"/> releases it.</summary>
        T Own<T>(T d) where T : class, IDisposable
        {
            if (d != null) _owned.Add(d);
            return d;
        }

        public void Dispose()
        {
            foreach (var d in _owned) d.Dispose();
            _owned.Clear();
        }

        public static Color Mix(Color a, Color b, float f)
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
    }
}
