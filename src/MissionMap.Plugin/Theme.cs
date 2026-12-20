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

        static Color C(int r, int g, int b) { return Color.FromArgb(r, g, b); }
        static Color A(int a, int r, int g, int b) { return Color.FromArgb(a, r, g, b); }

        /// <summary>1.0.0 look.</summary>
        public static Theme Classic()
        {
            return new Theme
            {
                Name = "Classic",
                Bg = C(20, 22, 26), Band = Color.Empty, Future = C(240, 240, 240), Done = C(125, 125, 130), Active = C(64, 216, 255),
                ActiveGlow = Color.Empty, Planned = A(110, 240, 240, 240), Target = C(64, 216, 255), Course = C(255, 90, 240),
                Heading = C(240, 240, 240), Vehicle = C(240, 240, 240), VehicleEdge = Color.Black,
                Ring = C(200, 200, 205), Tick = C(220, 220, 225), RingText = C(125, 125, 130), Cardinal = C(240, 240, 240),
                Text = C(240, 240, 240), TextDim = C(125, 125, 130), DotFill = C(24, 25, 30), DoneFill = C(58, 58, 62),
                BtnFill = C(38, 40, 46), BtnEdge = C(150, 150, 155), BtnGlyph = C(240, 240, 240), ChipFill = Color.Empty,
                HeadingBoxFill = Color.Empty, TargetMark = C(64, 216, 255), CourseMark = C(255, 90, 240),
            };
        }

        /// <summary>Fighter-HUD feel: deep navy, ice lines, glowing active leg, monospace numbers, heading box.</summary>
        public static Theme Hud()
        {
            return new Theme
            {
                Name = "HUD Glass",
                Bg = C(9, 16, 28), Band = C(13, 24, 42), Future = C(214, 232, 250), Done = C(72, 92, 118), Active = C(56, 226, 255),
                ActiveGlow = A(70, 56, 226, 255), Planned = A(90, 214, 232, 250), Target = C(56, 226, 255), Course = C(255, 96, 236),
                Heading = C(214, 232, 250), Vehicle = C(232, 244, 255), VehicleEdge = C(9, 16, 28),
                Ring = C(70, 112, 156), Tick = C(120, 160, 200), RingText = C(98, 134, 172), Cardinal = C(214, 232, 250),
                Text = C(214, 232, 250), TextDim = C(98, 134, 172), DotFill = C(9, 16, 28), DoneFill = C(22, 34, 52),
                BtnFill = C(16, 28, 48), BtnEdge = C(70, 112, 156), BtnGlyph = C(214, 232, 250), ChipFill = Color.Empty,
                HeadingBoxFill = C(9, 16, 28), HeadingBoxText = C(56, 226, 255), HeadingBoxEdge = C(56, 226, 255),
                TargetMark = C(56, 226, 255), CourseMark = C(255, 96, 236),
                NumberFonts = new[] { "Consolas", "DejaVu Sans Mono" }, Fonts = new[] { "Segoe UI", "DejaVu Sans" },
                HeadingBox = true, ThinRing = true, Line = 0.9f,
            };
        }

        /// <summary>Glass-cockpit convention: black, magenta active course, cyan track, diamond waypoints.</summary>
        public static Theme Avionics()
        {
            return new Theme
            {
                Name = "Avionics",
                Bg = C(0, 0, 0), Band = C(14, 14, 16), Future = C(255, 255, 255), Done = C(110, 110, 110), Active = C(255, 64, 255),
                ActiveGlow = Color.Empty, Planned = A(90, 255, 255, 255), Target = C(255, 64, 255), Course = C(64, 224, 255),
                Heading = C(255, 255, 255), Vehicle = C(255, 255, 255), VehicleEdge = Color.Black,
                Ring = C(255, 255, 255), Tick = C(255, 255, 255), RingText = C(200, 200, 200), Cardinal = C(255, 255, 255),
                Text = C(255, 255, 255), TextDim = C(150, 150, 150), DotFill = C(0, 0, 0), DoneFill = C(30, 30, 30),
                BtnFill = C(24, 24, 26), BtnEdge = C(120, 120, 120), BtnGlyph = C(255, 255, 255), ChipFill = Color.Empty,
                HeadingBoxFill = C(0, 0, 0), HeadingBoxText = C(255, 255, 255), HeadingBoxEdge = C(255, 255, 255),
                TargetMark = C(255, 64, 255), CourseMark = C(64, 224, 255),
                Diamond = true, HeadingBox = true, CourseDashed = false, Line = 1.1f,
            };
        }

        /// <summary>Low glare for night: dark, muted, only the active leg stands out.</summary>
        public static Theme Night()
        {
            return new Theme
            {
                Name = "Night",
                Bg = C(4, 5, 6), Band = Color.Empty, Future = C(150, 158, 168), Done = C(58, 63, 70), Active = C(70, 180, 230),
                ActiveGlow = Color.Empty, Planned = A(70, 150, 158, 168), Target = C(70, 180, 230), Course = C(170, 100, 175),
                Heading = C(150, 158, 168), Vehicle = C(190, 196, 204), VehicleEdge = Color.Black,
                Ring = C(48, 54, 60), Tick = C(70, 76, 84), RingText = C(70, 76, 84), Cardinal = C(130, 138, 148),
                Text = C(150, 158, 168), TextDim = C(80, 86, 94), DotFill = C(4, 5, 6), DoneFill = C(18, 20, 22),
                BtnFill = C(14, 16, 18), BtnEdge = C(48, 54, 60), BtnGlyph = C(130, 138, 148), ChipFill = Color.Empty,
                HeadingBoxFill = Color.Empty, TargetMark = C(70, 180, 230), CourseMark = C(170, 100, 175),
                ThinRing = true, Line = 0.9f,
            };
        }

        /// <summary>Modern and calm: charcoal, thicker lines, labels on chips, bigger target.</summary>
        public static Theme Clean()
        {
            return new Theme
            {
                Name = "Clean Chips",
                Bg = C(26, 29, 35), Band = C(32, 36, 44), Future = C(236, 239, 244), Done = C(96, 102, 112), Active = C(72, 210, 255),
                ActiveGlow = A(45, 72, 210, 255), Planned = A(80, 236, 239, 244), Target = C(72, 210, 255), Course = C(255, 110, 230),
                Heading = C(236, 239, 244), Vehicle = C(255, 255, 255), VehicleEdge = C(26, 29, 35),
                Ring = C(70, 76, 88), Tick = C(110, 118, 130), RingText = C(120, 128, 140), Cardinal = C(236, 239, 244),
                Text = C(236, 239, 244), TextDim = C(120, 128, 140), DotFill = C(40, 45, 54), DoneFill = C(40, 44, 50),
                BtnFill = C(40, 45, 54), BtnEdge = C(70, 76, 88), BtnGlyph = C(236, 239, 244), ChipFill = A(235, 40, 45, 54),
                HeadingBoxFill = Color.Empty, TargetMark = C(72, 210, 255), CourseMark = C(255, 110, 230),
                Line = 1.3f, DotScale = 1.15f,
            };
        }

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

        /// <summary>Engineering blueprint: blue paper, white hairlines, range rings, mono numbers.</summary>
        public static Theme Blueprint()
        {
            return new Theme
            {
                Name = "Blueprint",
                Bg = C(13, 59, 102), Band = Color.Empty, Future = C(245, 250, 255), Done = C(120, 160, 200), Active = C(150, 240, 255),
                ActiveGlow = Color.Empty, Planned = A(90, 245, 250, 255), Target = C(150, 240, 255), Course = C(255, 160, 234),
                Heading = C(245, 250, 255), Vehicle = C(245, 250, 255), VehicleEdge = C(13, 59, 102),
                Ring = C(200, 222, 245), Tick = C(200, 222, 245), RingText = C(150, 185, 220), Cardinal = C(245, 250, 255),
                Text = C(245, 250, 255), TextDim = C(150, 185, 220), DotFill = C(13, 59, 102), DoneFill = C(13, 59, 102),
                BtnFill = C(20, 72, 122), BtnEdge = C(150, 185, 220), BtnGlyph = C(245, 250, 255), ChipFill = Color.Empty,
                HeadingBoxFill = Color.Empty, TargetMark = C(150, 240, 255), CourseMark = C(255, 160, 234),
                NumberFonts = new[] { "Consolas", "DejaVu Sans Mono" },
                RangeRings = true, RangeColor = A(70, 200, 222, 245), ThinRing = true, Line = 0.8f,
            };
        }

        /// <summary>Bold outdoor: thick lines, solid waypoints, big text, only N E S W.</summary>
        public static Theme Bold()
        {
            return new Theme
            {
                Name = "Bold Outdoor",
                Bg = C(0, 0, 0), Band = Color.Empty, Future = C(255, 255, 255), Done = C(105, 105, 105), Active = C(0, 200, 255),
                ActiveGlow = Color.Empty, Planned = A(80, 255, 255, 255), Target = C(0, 200, 255), Course = C(255, 70, 230),
                Heading = C(255, 255, 255), Vehicle = C(255, 255, 255), VehicleEdge = C(0, 0, 0),
                Ring = C(255, 255, 255), Tick = C(255, 255, 255), RingText = C(255, 255, 255), Cardinal = C(255, 255, 255),
                Text = C(255, 255, 255), TextDim = C(170, 170, 170), DotFill = C(255, 255, 255), DoneFill = C(105, 105, 105),
                BtnFill = C(30, 30, 30), BtnEdge = C(255, 255, 255), BtnGlyph = C(255, 255, 255), ChipFill = Color.Empty,
                HeadingBoxFill = Color.Empty, TargetMark = C(0, 200, 255), CourseMark = C(255, 70, 230),
                DotSolid = true, RingNumbers = false, Line = 1.7f, DotScale = 1.2f, TextScale = 1.25f,
            };
        }

        /// <summary>Minimal hairline: almost nothing but the route, dashed range rings, small dots.</summary>
        public static Theme Minimal()
        {
            return new Theme
            {
                Name = "Minimal",
                Bg = C(18, 18, 18), Band = Color.Empty, Future = C(225, 225, 225), Done = C(80, 80, 80), Active = C(125, 211, 252),
                ActiveGlow = Color.Empty, Planned = A(60, 225, 225, 225), Target = C(125, 211, 252), Course = C(244, 114, 182),
                Heading = C(225, 225, 225), Vehicle = C(245, 245, 245), VehicleEdge = C(18, 18, 18),
                Ring = C(60, 60, 60), Tick = C(90, 90, 90), RingText = C(90, 90, 90), Cardinal = C(160, 160, 160),
                Text = C(200, 200, 200), TextDim = C(110, 110, 110), DotFill = C(18, 18, 18), DoneFill = C(18, 18, 18),
                BtnFill = C(28, 28, 28), BtnEdge = C(60, 60, 60), BtnGlyph = C(200, 200, 200), ChipFill = Color.Empty,
                HeadingBoxFill = Color.Empty, TargetMark = C(125, 211, 252), CourseMark = C(244, 114, 182),
                RangeRings = true, RangeColor = C(44, 44, 44), RingNumbers = false, ThinRing = true,
                Line = 0.7f, DotScale = 0.8f, LegArrows = false,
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

        /// <summary>Navigation hierarchy at maximum contrast: near-black, bold active leg, no ring band.</summary>
        public static Theme DaylightDarkHigh()
        {
            var t = DaylightDarkNav();
            t.Name = "Daylight Dark High";
            t.Bg = C(8, 9, 10); t.Band = Color.Empty; t.DotFill = C(8, 9, 10); t.VehicleEdge = C(8, 9, 10); t.HeadingBoxFill = C(8, 9, 10);
            t.Active = C(80, 176, 255); t.Target = C(80, 176, 255); t.TargetMark = C(80, 176, 255); t.ActiveGlow = A(70, 80, 176, 255);
            t.Future = C(255, 255, 255); t.FutureFar = C(130, 134, 140); t.Ring = C(200, 204, 210); t.Tick = C(200, 204, 210);
            t.RangeColor = C(46, 48, 52); t.Line = 1.45f; t.TextScale = 1.12f; t.HeadingBoxEdge = C(80, 176, 255); t.HeadingBoxText = C(80, 176, 255);
            return t;
        }

        public static Theme[] All() { return new[] { Classic(), Hud(), Avionics(), Night(), Clean(), Daylight(), Blueprint(), Bold(), Minimal(), DaylightDark(), DaylightDarkNav(), DaylightDarkHigh() }; }
    }
}
