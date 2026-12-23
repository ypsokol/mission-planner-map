using System.Drawing;

namespace MissionMap.Plugin
{
    /// <summary>
    /// Visual style. Status colours (yellow/red) are fixed and never used by a theme for anything else.
    /// </summary>
    internal sealed class Theme
    {
        public string Name;
        /// <summary>Nose line dots (1.3.3).</summary>
        public Color Nose = Color.FromArgb(255, 204, 40);
        public Color Bg, Band, Future, Done, Active, ActiveGlow, Planned, Target, Course, Heading, Vehicle, VehicleEdge;
        public Color Ring, Tick, RingText, Cardinal, Text, TextDim, DotFill, DoneFill, BtnFill, BtnEdge, BtnGlyph;
        public Color ChipFill, HeadingBoxFill, HeadingBoxText, HeadingBoxEdge, TargetMark, CourseMark;
        public string[] Fonts = { "Segoe UI", "DejaVu Sans" };
        public string[] NumberFonts = { "Segoe UI", "DejaVu Sans" };
        public float Line = 1f;
        public float DotScale = 1f;
        public bool Diamond, HeadingBox, CourseDashed = true, ThinRing;
        /// <summary>Concentric distance rings (around the ring centre or the drone in Focus).</summary>
        public bool RangeRings;
        public Color RangeColor;
        /// <summary>Waypoints filled solid with dark numbers.</summary>
        public bool DotSolid;
        /// <summary>Show 3/6/12… on the compass ring (false: only N E S W).</summary>
        public bool RingNumbers = true;
        public float TextScale = 1f;
        /// <summary>Arrows on legs showing the direction of flight.</summary>
        public bool LegArrows = true;
        /// <summary>Legs after the next one drawn in this colour (Empty: same as Future).</summary>
        public Color FutureFar;
        /// <summary>Dark casing under route lines so they stay crisp over anything.</summary>
        public bool LegCasing;
        /// <summary>Second ring around the target waypoint.</summary>
        public bool TargetHalo;
        /// <summary>Dark outline colour for casings, text halos and mark edges (Empty: background).</summary>
        public Color Casing;
        /// <summary>Dark outline around all text (needed over video).</summary>
        public bool TextHalo;
        /// <summary>Background is the transparency key: everything not drawn shows the window behind.</summary>
        public bool IsOverlay;
        /// <summary>Free-standing text (span, scale, heading, status, N) gets a dark plate.</summary>
        public bool TextPlates;
        /// <summary>Width of the dark ring band (px at scale 1).</summary>
        public float BandWidth = 26f;
        /// <summary>Transparent window with a solid map: inside the ring (or the whole Focus view) is filled with this colour.</summary>
        public Color RingFill;

        /// <summary>Colour made transparent in overlay mode. Never used for drawing.</summary>
        public static readonly Color OverlayKey = Color.FromArgb(1, 0, 1);

        /// <summary>Same theme drawn over camera video: key background, casings and text halos, ring band kept, no range rings.</summary>
        public static Theme OverlayOf(Theme b)
        {
            var t = (Theme)b.MemberwiseClone();
            t.Name = b.Name + " Overlay";
            t.Casing = Color.FromArgb(12, 12, 14);
            t.Bg = OverlayKey;
            // the dark ring band (circle border) stays: it frames the map over the video
            t.RangeRings = false;
            t.ActiveGlow = Color.Empty;
            t.LegCasing = true;
            // text sits on small dark plates instead of halos: anti-aliased text then only ever mixes with
            // the plate, never with the transparent key colour (that mixing is the dark fringe on Windows)
            t.TextHalo = false;
            t.ChipFill = Color.FromArgb(24, 25, 28);
            t.TextPlates = true;
            t.IsOverlay = true;
            t.DotFill = Color.FromArgb(24, 25, 28);
            t.DoneFill = Color.FromArgb(34, 35, 40);
            t.VehicleEdge = Color.FromArgb(12, 12, 14);
            t.HeadingBoxFill = Color.FromArgb(24, 25, 28);
            t.Planned = Color.FromArgb(255, 150, 154, 162);
            return t;
        }

        public Color CasingColor { get { return Casing.IsEmpty ? Bg : Casing; } }

        /// <summary>Transparent only outside the ring: the map keeps its solid background and range circles.</summary>
        public static Theme RingOnlyOf(Theme b)
        {
            var t = OverlayOf(b);
            t.Name = b.Name + " Ring";
            t.RingFill = b.Bg;
            t.RangeRings = b.RangeRings;
            t.DotFill = b.DotFill;
            return t;
        }

        /// <summary>Predicted path drawn bold (dark outline, ticks at 10 s and 20 s, arrow) instead of a thin dashed line.</summary>
        public bool BoldPrediction;
        /// <summary>1.3.4 design switches. NoseMode: 0 dashes to the edge, 1 short dashes (45 % of the radius), 2 only a yellow mark on the rim.</summary>
        public int NoseMode;
        /// <summary>Predicted path and nose line drawn above the legs but under waypoints and the drone (waypoints never covered).</summary>
        public bool LinesUnder;
        /// <summary>Both lines fade to half strength after the first third of the way to the edge.</summary>
        public bool GhostTail;
        public float NoseWidth = 3.4f;

        // tilted disc view (ViewMode.Disc), see DiscOf
        /// <summary>Waypoints yellow with dark numbers, thin legs, dotted range ellipses.</summary>
        public bool DiscLook;
        /// <summary>Ground ellipse fill (Empty: not filled, the window shows through in overlay mode).</summary>
        public Color DiscFill;
        public Color DotYellow, DotDoneYellow;
        public static readonly Color Amber = Color.FromArgb(255, 174, 43);

        /// <summary>
        /// The tilted-disc look made from a base theme: yellow waypoints, blue target, magenta course, thin white legs.
        /// Overlay and ring-only variants keep their transparency key, casings and plates.
        /// </summary>
        public static Theme DiscOf(Theme b)
        {
            var t = (Theme)b.MemberwiseClone();
            t.Name = b.Name + " Disc";
            t.DiscLook = true;
            t.DiscFill = b.IsOverlay && b.RingFill.IsEmpty ? Color.Empty : C(31, 33, 39);
            t.Ring = C(212, 215, 222);
            t.Future = C(236, 238, 242); t.FutureFar = C(236, 238, 242);
            t.Done = C(120, 124, 134);
            t.Active = C(61, 149, 255); t.Target = C(61, 149, 255); t.TargetMark = C(61, 149, 255);
            t.Course = C(255, 79, 210); t.CourseMark = C(255, 79, 210);
            t.ActiveGlow = Color.Empty; t.TargetHalo = false;
            t.DotYellow = C(255, 201, 51); t.DotDoneYellow = C(168, 154, 90);
            t.NoseWidth = 2.2f; t.Line = 0.8f; t.DotScale = 1f;
            t.BoldPrediction = true; t.LinesUnder = true; t.NoseMode = 0; t.GhostTail = false;
            t.RangeRings = !b.IsOverlay || !b.RingFill.IsEmpty; t.RangeColor = C(104, 108, 118);
            t.HeadingBox = false;
            return t;
        }

        internal static Color C(int r, int g, int b) { return Color.FromArgb(r, g, b); }
        internal static Color A(int a, int r, int g, int b) { return Color.FromArgb(a, r, g, b); }

        /// <summary>Light paper look for bright sun.</summary>
        public static Theme Daylight()
        {
            return new Theme
            {
                Name = "Daylight",
                Bg = C(242, 241, 236), Band = C(228, 226, 218), Future = C(30, 34, 40), Done = C(160, 164, 170), Active = C(0, 112, 214),
                ActiveGlow = A(50, 0, 112, 214), Planned = A(90, 30, 34, 40), Target = C(0, 112, 214), Course = C(196, 24, 155),
                Heading = C(30, 34, 40), Vehicle = C(30, 34, 40), VehicleEdge = C(242, 241, 236),
                Ring = C(30, 34, 40), Tick = C(60, 64, 70), RingText = C(110, 114, 120), Cardinal = C(30, 34, 40),
                Text = C(30, 34, 40), TextDim = C(110, 114, 120), DotFill = C(255, 255, 255), DoneFill = C(232, 231, 226),
                BtnFill = C(255, 255, 255), BtnEdge = C(170, 170, 165), BtnGlyph = C(30, 34, 40), ChipFill = Color.Empty,
                HeadingBoxFill = Color.Empty, TargetMark = C(0, 112, 214), CourseMark = C(196, 24, 155),
                RangeRings = true, RangeColor = C(205, 202, 192), Line = 1.15f,
            };
        }

        /// <summary>Daylight structure on a dark background.</summary>
        public static Theme DaylightDark()
        {
            var t = Daylight();
            t.Name = "Daylight Dark";
            t.Bg = C(24, 25, 28); t.Band = C(34, 35, 40); t.Future = C(236, 238, 242); t.Done = C(92, 96, 104);
            t.Active = C(58, 160, 255); t.ActiveGlow = A(60, 58, 160, 255); t.Planned = A(80, 236, 238, 242); t.Target = C(58, 160, 255);
            t.Course = C(255, 92, 220); t.Heading = C(236, 238, 242); t.Vehicle = C(250, 250, 252); t.VehicleEdge = C(24, 25, 28);
            t.Ring = C(150, 154, 162); t.Tick = C(150, 154, 162); t.RingText = C(118, 122, 130); t.Cardinal = C(236, 238, 242);
            t.Text = C(236, 238, 242); t.TextDim = C(118, 122, 130); t.DotFill = C(24, 25, 28); t.DoneFill = C(34, 35, 40);
            t.BtnFill = C(40, 42, 48); t.BtnEdge = C(92, 96, 104); t.BtnGlyph = C(236, 238, 242);
            t.TargetMark = C(58, 160, 255); t.CourseMark = C(255, 92, 220); t.RangeColor = C(58, 60, 66);
            return t;
        }

        /// <summary>Daylight Dark with a clear navigation hierarchy: active > next > later > done.</summary>
        public static Theme DaylightDarkNav()
        {
            var t = DaylightDark();
            t.Name = "Daylight Dark Nav";
            t.BoldPrediction = true;
            t.LinesUnder = true;   // 1.3.4 design A: lines above legs, under waypoints and the drone
            t.NoseWidth = 2.4f;
            t.FutureFar = C(140, 144, 152);
            t.LegCasing = true;
            t.TargetHalo = true;
            t.HeadingBox = true; t.HeadingBoxFill = C(24, 25, 28); t.HeadingBoxText = C(236, 238, 242); t.HeadingBoxEdge = C(150, 154, 162);
            t.Line = 1.25f; t.DotScale = 1.1f;
            return t;
        }
    }
}
