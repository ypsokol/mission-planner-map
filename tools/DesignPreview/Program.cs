using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using MissionMap.Core;
using MissionMap.Plugin;

namespace MissionMap.DesignPreview
{
    /// <summary>Renders design variants with the real plugin renderer (no window needed).</summary>
    public static class Program
    {
        const double Lat0 = 48.0, Lon0 = 35.0;
        static double MLon(double e) { return Lon0 + e / (111194.9 * Math.Cos(Lat0 * Math.PI / 180)); }
        static double MLat(double n) { return Lat0 + n / 111194.9; }

        static RawMissionItem Wp(int seq, double e, double n) { return new RawMissionItem { Seq = seq, Command = 16, Lat = MLat(n), Lon = MLon(e) }; }

        sealed class Shot
        {
            public Theme Theme; public ViewSettings Vs; public int W, H; public float K = 1f;
            public double E = 1068, N = 390, Hdg = 352, Crs = 356, Gs = 12.4; public bool Lost, Buttons = true; public double Now;
        }

        static Bitmap Render(Shot c)
        {
            var items = new[] { Wp(0, 0, 0), Wp(1, 120, 260), Wp(2, 520, 330), Wp(3, 760, 120), Wp(4, 1080, 210), Wp(5, 1040, 560), Wp(6, 620, 640), Wp(7, 240, 520) };
            var m = new Mission(); m.Update(items, items.Length);
            var v = new VehicleSample { Lat = MLat(c.N), Lon = MLon(c.E), HeadingDeg = c.Hdg, CourseDeg = c.Crs, GroundSpeed = c.Gs, WpNo = 5, Armed = true, PacketStamp = 1 };
            double dist = Geo.DistanceM(v.Lat, v.Lon, items[5].Lat, items[5].Lon);
            var inp = new FrameInput { Vehicle = v, HeadingDeg = c.Hdg, CourseDeg = c.Crs, GroundSpeed = c.Gs, CourseVisible = !c.Lost,
                                       Link = c.Lost ? LinkState.Lost : LinkState.Live, NowSec = c.Now };
            var s = new Scene { ButtonsVisible = c.Buttons };
            new SceneBuilder().Build(s, m, ref inp, c.Vs, c.W, c.H, c.K);
            if (c.Lost) s.StatusText = "LINK LOST";
            var bmp = new Bitmap(c.W, c.H, PixelFormat.Format32bppRgb);
            using (var g = Graphics.FromImage(bmp))
            using (var r = new Renderer { Theme = c.Theme }) r.Draw(g, s);
            return bmp;
        }

        public static int Main(string[] args)
        {
            string dir = args.Length > 0 ? args[0] : "design";
            Directory.CreateDirectory(dir);
            if (args.Length > 1 && args[1] == "pilot") return Pilot(dir);
            if (args.Length > 1 && args[1] == "map") return MapDesigns.Run(dir);
            if (args.Length > 1 && args[1] == "clutter") return Clutter(dir);
            foreach (var t in PreviewThemes.All())
            {
                if (args.Length > 1 && Array.IndexOf(args, t.Name.Replace(" ", "")) < 0) continue;
                string n = t.Name.Replace(" ", "");
                Save(new Shot { Theme = t, Vs = new ViewSettings { InfoLine = false }, W = 440, H = 440 }, dir, n + "-ring");
                Save(new Shot { Theme = t, Vs = new ViewSettings { InfoLine = false, ZoomIndex = 7 }, W = 440, H = 440 }, dir, n + "-wide");
                Save(new Shot { Theme = t, Vs = new ViewSettings { InfoLine = false, Mode = ViewMode.Focus }, W = 440, H = 440 }, dir, n + "-focus");
                Save(new Shot { Theme = t, Vs = new ViewSettings { InfoLine = false }, W = 240, H = 240 }, dir, n + "-small");
                Console.WriteLine("rendered " + t.Name);
            }
            return 0;
        }

        /// <summary>1.3.4 design study: the owner's photo — nose toward the next waypoint, flying backwards onto the target.</summary>
        static int Clutter(string dir)
        {
            // WP5 (target) 80 m behind the drone, WP6 ahead on the nose; course = backwards
            double h = 280.8, e = 1040 - 78.6, n = 575;
            foreach (int zi in new[] { 5, 7 })
            {
                var vs = new ViewSettings { ZoomIndex = zi, AutoZoom = false, InfoLine = true };
                string z = zi == 5 ? "" : "-wide";
                Func<Theme> baseT = Theme.DaylightDarkNav;
                Save(new Shot { Theme = baseT(), Vs = vs, W = 900, H = 900, K = 1.2f, E = e, N = n, Hdg = h, Crs = h - 180 + 3, Gs = 8, Buttons = false }, dir, "c0-now" + z);
                var a = baseT(); a.LinesUnder = true; a.NoseWidth = 2.4f;
                Save(new Shot { Theme = a, Vs = vs, W = 900, H = 900, K = 1.2f, E = e, N = n, Hdg = h, Crs = h - 180 + 3, Gs = 8, Buttons = false }, dir, "c1-layered" + z);
                var b = baseT(); b.LinesUnder = true; b.NoseWidth = 2.8f; b.NoseMode = 1;
                Save(new Shot { Theme = b, Vs = vs, W = 900, H = 900, K = 1.2f, E = e, N = n, Hdg = h, Crs = h - 180 + 3, Gs = 8, Buttons = false }, dir, "c2-short-nose" + z);
                var c = baseT(); c.LinesUnder = true; c.NoseMode = 2;
                Save(new Shot { Theme = c, Vs = vs, W = 900, H = 900, K = 1.2f, E = e, N = n, Hdg = h, Crs = h - 180 + 3, Gs = 8, Buttons = false }, dir, "c3-rim-heading" + z);
                var d = baseT(); d.LinesUnder = true; d.NoseWidth = 2.8f; d.GhostTail = true;
                Save(new Shot { Theme = d, Vs = vs, W = 900, H = 900, K = 1.2f, E = e, N = n, Hdg = h, Crs = h - 180 + 3, Gs = 8, Buttons = false }, dir, "c4-ghost-tails" + z);
            }
            // rim arrows: heading, course and target at nearly the same bearing (stacked), and apart
            Save(new Shot { Theme = Theme.DaylightDarkNav(), Vs = new ViewSettings { ZoomIndex = 5, AutoZoom = false }, W = 900, H = 900, K = 1.2f, E = e, N = n, Hdg = h, Crs = h - 180 + 3, Gs = 8, Buttons = false }, dir, "r1-backwards");
            Save(new Shot { Theme = Theme.DaylightDarkNav(), Vs = new ViewSettings { ZoomIndex = 5, AutoZoom = false }, W = 900, H = 900, K = 1.2f, Hdg = 352, Crs = 354, Buttons = false }, dir, "r2-all-ahead");
            Save(new Shot { Theme = Theme.OverlayOf(Theme.DaylightDarkNav()), Vs = new ViewSettings { ZoomIndex = 5, AutoZoom = false, Overlay = true }, W = 900, H = 900, K = 1.2f, Hdg = 330, Crs = 352, Buttons = false }, dir, "r3-overlay-apart");
            Console.WriteLine("clutter study done");
            return 0;
        }

        static void Save(Shot c, string dir, string name)
        {
            using (var b = Render(c)) b.Save(Path.Combine(dir, name + ".png"), ImageFormat.Png);
        }

        static int Pilot(string dir)
        {
            var e2 = Theme.DaylightDarkNav();
            var ov = Theme.OverlayOf(e2);
            // a drone 14° right of the target bearing: cue says turn left
            Save(new Shot { Theme = e2, Vs = new ViewSettings(), W = 1920, H = 1080, K = 1.5f, Hdg = 5, Crs = 8, Buttons = false }, dir, "p1-ring-solid");
            Save(new Shot { Theme = ov, Vs = new ViewSettings { Overlay = true }, W = 1920, H = 1080, K = 1.5f, Hdg = 5, Crs = 8, Buttons = false }, dir, "p2-ring-overlay");
            // arriving: 18 m before WP5, on course
            double ex = 1040 + (1068 - 1040) * 18 / 172.0, ny = 560 - (560 - 390) * 18 / 172.0;
            Save(new Shot { Theme = ov, Vs = new ViewSettings { Overlay = true, ZoomIndex = 3 }, W = 1920, H = 1080, K = 1.5f, E = ex, N = ny, Hdg = 351, Crs = 351, Now = 0.17, Buttons = false }, dir, "p3-arrival-overlay");
            Save(new Shot { Theme = e2, Vs = new ViewSettings { Mode = ViewMode.Focus }, W = 1920, H = 1080, K = 1.5f, Hdg = 343, Crs = 346, Buttons = false }, dir, "p4-focus-solid");
            Save(new Shot { Theme = ov, Vs = new ViewSettings { Overlay = true }, W = 1920, H = 1080, K = 1.5f, Lost = true, Buttons = false }, dir, "p5-lost-overlay");
            Save(new Shot { Theme = e2, Vs = new ViewSettings { InfoLine = false }, W = 600, H = 600, K = 1f, Buttons = true }, dir, "p6-window-info-off");
            Save(new Shot { Theme = e2, Vs = new ViewSettings(), W = 600, H = 600, K = 1f, Hdg = 5, Crs = 8, Buttons = true }, dir, "p7-window-info-on");
            Console.WriteLine("pilot previews done");
            return 0;
        }
    }
}
