using System.Drawing;
using MissionMap.Plugin;

namespace MissionMap.DesignPreview
{
    /// <summary>
    /// Alternative looks used only for design previews. The plugin ships one theme (<see cref="Theme.DaylightDarkNav"/>);
    /// these live here so they are not compiled into the plugin DLL.
    /// </summary>
    internal static class PreviewThemes
    {
        /// <summary>1.0.0 look.</summary>
        public static Theme Classic()
        {
            return new Theme
            {
                Name = "Classic",
                Bg = Theme.C(20, 22, 26), Band = Color.Empty, Future = Theme.C(240, 240, 240), Done = Theme.C(125, 125, 130), Active = Theme.C(64, 216, 255),
                ActiveGlow = Color.Empty, Planned = Theme.A(110, 240, 240, 240), Target = Theme.C(64, 216, 255), Course = Theme.C(255, 90, 240),
                Heading = Theme.C(240, 240, 240), Vehicle = Theme.C(240, 240, 240), VehicleEdge = Color.Black,
                Ring = Theme.C(200, 200, 205), Tick = Theme.C(220, 220, 225), RingText = Theme.C(125, 125, 130), Cardinal = Theme.C(240, 240, 240),
                Text = Theme.C(240, 240, 240), TextDim = Theme.C(125, 125, 130), DotFill = Theme.C(24, 25, 30), DoneFill = Theme.C(58, 58, 62),
                BtnFill = Theme.C(38, 40, 46), BtnEdge = Theme.C(150, 150, 155), BtnGlyph = Theme.C(240, 240, 240), ChipFill = Color.Empty,
                HeadingBoxFill = Color.Empty, TargetMark = Theme.C(64, 216, 255), CourseMark = Theme.C(255, 90, 240),
            };
        }

        /// <summary>Fighter-HUD feel: deep navy, ice lines, glowing active leg, monospace numbers, heading box.</summary>
        public static Theme Hud()
        {
            return new Theme
            {
                Name = "HUD Glass",
                Bg = Theme.C(9, 16, 28), Band = Theme.C(13, 24, 42), Future = Theme.C(214, 232, 250), Done = Theme.C(72, 92, 118), Active = Theme.C(56, 226, 255),
                ActiveGlow = Theme.A(70, 56, 226, 255), Planned = Theme.A(90, 214, 232, 250), Target = Theme.C(56, 226, 255), Course = Theme.C(255, 96, 236),
                Heading = Theme.C(214, 232, 250), Vehicle = Theme.C(232, 244, 255), VehicleEdge = Theme.C(9, 16, 28),
                Ring = Theme.C(70, 112, 156), Tick = Theme.C(120, 160, 200), RingText = Theme.C(98, 134, 172), Cardinal = Theme.C(214, 232, 250),
                Text = Theme.C(214, 232, 250), TextDim = Theme.C(98, 134, 172), DotFill = Theme.C(9, 16, 28), DoneFill = Theme.C(22, 34, 52),
                BtnFill = Theme.C(16, 28, 48), BtnEdge = Theme.C(70, 112, 156), BtnGlyph = Theme.C(214, 232, 250), ChipFill = Color.Empty,
                HeadingBoxFill = Theme.C(9, 16, 28), HeadingBoxText = Theme.C(56, 226, 255), HeadingBoxEdge = Theme.C(56, 226, 255),
                TargetMark = Theme.C(56, 226, 255), CourseMark = Theme.C(255, 96, 236),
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
                Bg = Theme.C(0, 0, 0), Band = Theme.C(14, 14, 16), Future = Theme.C(255, 255, 255), Done = Theme.C(110, 110, 110), Active = Theme.C(255, 64, 255),
                ActiveGlow = Color.Empty, Planned = Theme.A(90, 255, 255, 255), Target = Theme.C(255, 64, 255), Course = Theme.C(64, 224, 255),
                Heading = Theme.C(255, 255, 255), Vehicle = Theme.C(255, 255, 255), VehicleEdge = Color.Black,
                Ring = Theme.C(255, 255, 255), Tick = Theme.C(255, 255, 255), RingText = Theme.C(200, 200, 200), Cardinal = Theme.C(255, 255, 255),
                Text = Theme.C(255, 255, 255), TextDim = Theme.C(150, 150, 150), DotFill = Theme.C(0, 0, 0), DoneFill = Theme.C(30, 30, 30),
                BtnFill = Theme.C(24, 24, 26), BtnEdge = Theme.C(120, 120, 120), BtnGlyph = Theme.C(255, 255, 255), ChipFill = Color.Empty,
                HeadingBoxFill = Theme.C(0, 0, 0), HeadingBoxText = Theme.C(255, 255, 255), HeadingBoxEdge = Theme.C(255, 255, 255),
                TargetMark = Theme.C(255, 64, 255), CourseMark = Theme.C(64, 224, 255),
                Diamond = true, HeadingBox = true, CourseDashed = false, Line = 1.1f,
            };
        }

        /// <summary>Low glare for night: dark, muted, only the active leg stands out.</summary>
        public static Theme Night()
        {
            return new Theme
            {
                Name = "Night",
                Bg = Theme.C(4, 5, 6), Band = Color.Empty, Future = Theme.C(150, 158, 168), Done = Theme.C(58, 63, 70), Active = Theme.C(70, 180, 230),
                ActiveGlow = Color.Empty, Planned = Theme.A(70, 150, 158, 168), Target = Theme.C(70, 180, 230), Course = Theme.C(170, 100, 175),
                Heading = Theme.C(150, 158, 168), Vehicle = Theme.C(190, 196, 204), VehicleEdge = Color.Black,
                Ring = Theme.C(48, 54, 60), Tick = Theme.C(70, 76, 84), RingText = Theme.C(70, 76, 84), Cardinal = Theme.C(130, 138, 148),
                Text = Theme.C(150, 158, 168), TextDim = Theme.C(80, 86, 94), DotFill = Theme.C(4, 5, 6), DoneFill = Theme.C(18, 20, 22),
                BtnFill = Theme.C(14, 16, 18), BtnEdge = Theme.C(48, 54, 60), BtnGlyph = Theme.C(130, 138, 148), ChipFill = Color.Empty,
                HeadingBoxFill = Color.Empty, TargetMark = Theme.C(70, 180, 230), CourseMark = Theme.C(170, 100, 175),
                ThinRing = true, Line = 0.9f,
            };
        }

        /// <summary>Modern and calm: charcoal, thicker lines, labels on chips, bigger target.</summary>
        public static Theme Clean()
        {
            return new Theme
            {
                Name = "Clean Chips",
                Bg = Theme.C(26, 29, 35), Band = Theme.C(32, 36, 44), Future = Theme.C(236, 239, 244), Done = Theme.C(96, 102, 112), Active = Theme.C(72, 210, 255),
                ActiveGlow = Theme.A(45, 72, 210, 255), Planned = Theme.A(80, 236, 239, 244), Target = Theme.C(72, 210, 255), Course = Theme.C(255, 110, 230),
                Heading = Theme.C(236, 239, 244), Vehicle = Theme.C(255, 255, 255), VehicleEdge = Theme.C(26, 29, 35),
                Ring = Theme.C(70, 76, 88), Tick = Theme.C(110, 118, 130), RingText = Theme.C(120, 128, 140), Cardinal = Theme.C(236, 239, 244),
                Text = Theme.C(236, 239, 244), TextDim = Theme.C(120, 128, 140), DotFill = Theme.C(40, 45, 54), DoneFill = Theme.C(40, 44, 50),
                BtnFill = Theme.C(40, 45, 54), BtnEdge = Theme.C(70, 76, 88), BtnGlyph = Theme.C(236, 239, 244), ChipFill = Theme.A(235, 40, 45, 54),
                HeadingBoxFill = Color.Empty, TargetMark = Theme.C(72, 210, 255), CourseMark = Theme.C(255, 110, 230),
                Line = 1.3f, DotScale = 1.15f,
            };
        }

        /// <summary>Engineering blueprint: blue paper, white hairlines, range rings, mono numbers.</summary>
        public static Theme Blueprint()
        {
            return new Theme
            {
                Name = "Blueprint",
                Bg = Theme.C(13, 59, 102), Band = Color.Empty, Future = Theme.C(245, 250, 255), Done = Theme.C(120, 160, 200), Active = Theme.C(150, 240, 255),
                ActiveGlow = Color.Empty, Planned = Theme.A(90, 245, 250, 255), Target = Theme.C(150, 240, 255), Course = Theme.C(255, 160, 234),
                Heading = Theme.C(245, 250, 255), Vehicle = Theme.C(245, 250, 255), VehicleEdge = Theme.C(13, 59, 102),
                Ring = Theme.C(200, 222, 245), Tick = Theme.C(200, 222, 245), RingText = Theme.C(150, 185, 220), Cardinal = Theme.C(245, 250, 255),
                Text = Theme.C(245, 250, 255), TextDim = Theme.C(150, 185, 220), DotFill = Theme.C(13, 59, 102), DoneFill = Theme.C(13, 59, 102),
                BtnFill = Theme.C(20, 72, 122), BtnEdge = Theme.C(150, 185, 220), BtnGlyph = Theme.C(245, 250, 255), ChipFill = Color.Empty,
                HeadingBoxFill = Color.Empty, TargetMark = Theme.C(150, 240, 255), CourseMark = Theme.C(255, 160, 234),
                NumberFonts = new[] { "Consolas", "DejaVu Sans Mono" },
                RangeRings = true, RangeColor = Theme.A(70, 200, 222, 245), ThinRing = true, Line = 0.8f,
            };
        }

        /// <summary>Bold outdoor: thick lines, solid waypoints, big text, only N E S W.</summary>
        public static Theme Bold()
        {
            return new Theme
            {
                Name = "Bold Outdoor",
                Bg = Theme.C(0, 0, 0), Band = Color.Empty, Future = Theme.C(255, 255, 255), Done = Theme.C(105, 105, 105), Active = Theme.C(0, 200, 255),
                ActiveGlow = Color.Empty, Planned = Theme.A(80, 255, 255, 255), Target = Theme.C(0, 200, 255), Course = Theme.C(255, 70, 230),
                Heading = Theme.C(255, 255, 255), Vehicle = Theme.C(255, 255, 255), VehicleEdge = Theme.C(0, 0, 0),
                Ring = Theme.C(255, 255, 255), Tick = Theme.C(255, 255, 255), RingText = Theme.C(255, 255, 255), Cardinal = Theme.C(255, 255, 255),
                Text = Theme.C(255, 255, 255), TextDim = Theme.C(170, 170, 170), DotFill = Theme.C(255, 255, 255), DoneFill = Theme.C(105, 105, 105),
                BtnFill = Theme.C(30, 30, 30), BtnEdge = Theme.C(255, 255, 255), BtnGlyph = Theme.C(255, 255, 255), ChipFill = Color.Empty,
                HeadingBoxFill = Color.Empty, TargetMark = Theme.C(0, 200, 255), CourseMark = Theme.C(255, 70, 230),
                DotSolid = true, RingNumbers = false, Line = 1.7f, DotScale = 1.2f, TextScale = 1.25f,
            };
        }

        /// <summary>Minimal hairline: almost nothing but the route, dashed range rings, small dots.</summary>
        public static Theme Minimal()
        {
            return new Theme
            {
                Name = "Minimal",
                Bg = Theme.C(18, 18, 18), Band = Color.Empty, Future = Theme.C(225, 225, 225), Done = Theme.C(80, 80, 80), Active = Theme.C(125, 211, 252),
                ActiveGlow = Color.Empty, Planned = Theme.A(60, 225, 225, 225), Target = Theme.C(125, 211, 252), Course = Theme.C(244, 114, 182),
                Heading = Theme.C(225, 225, 225), Vehicle = Theme.C(245, 245, 245), VehicleEdge = Theme.C(18, 18, 18),
                Ring = Theme.C(60, 60, 60), Tick = Theme.C(90, 90, 90), RingText = Theme.C(90, 90, 90), Cardinal = Theme.C(160, 160, 160),
                Text = Theme.C(200, 200, 200), TextDim = Theme.C(110, 110, 110), DotFill = Theme.C(18, 18, 18), DoneFill = Theme.C(18, 18, 18),
                BtnFill = Theme.C(28, 28, 28), BtnEdge = Theme.C(60, 60, 60), BtnGlyph = Theme.C(200, 200, 200), ChipFill = Color.Empty,
                HeadingBoxFill = Color.Empty, TargetMark = Theme.C(125, 211, 252), CourseMark = Theme.C(244, 114, 182),
                RangeRings = true, RangeColor = Theme.C(44, 44, 44), RingNumbers = false, ThinRing = true,
                Line = 0.7f, DotScale = 0.8f, LegArrows = false,
            };
        }

        /// <summary>Navigation hierarchy at maximum contrast: near-black, bold active leg, no ring band.</summary>
        public static Theme DaylightDarkHigh()
        {
            var t = Theme.DaylightDarkNav();
            t.Name = "Daylight Dark High";
            t.Bg = Theme.C(8, 9, 10); t.Band = Color.Empty; t.DotFill = Theme.C(8, 9, 10); t.VehicleEdge = Theme.C(8, 9, 10); t.HeadingBoxFill = Theme.C(8, 9, 10);
            t.Active = Theme.C(80, 176, 255); t.Target = Theme.C(80, 176, 255); t.TargetMark = Theme.C(80, 176, 255); t.ActiveGlow = Theme.A(70, 80, 176, 255);
            t.Future = Theme.C(255, 255, 255); t.FutureFar = Theme.C(130, 134, 140); t.Ring = Theme.C(200, 204, 210); t.Tick = Theme.C(200, 204, 210);
            t.RangeColor = Theme.C(46, 48, 52); t.Line = 1.45f; t.TextScale = 1.12f; t.HeadingBoxEdge = Theme.C(80, 176, 255); t.HeadingBoxText = Theme.C(80, 176, 255);
            return t;
        }

        public static Theme[] All()
        {
            return new[]
            {
                Classic(), Hud(), Avionics(), Night(), Clean(), Theme.Daylight(), Blueprint(), Bold(), Minimal(),
                Theme.DaylightDark(), Theme.DaylightDarkNav(), DaylightDarkHigh(),
            };
        }
    }
}
