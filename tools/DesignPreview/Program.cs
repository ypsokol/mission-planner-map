using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using MissionMap.Core;
using MissionMap.Plugin;

namespace MissionMap.DesignPreview
{
    /// <summary>Renders design variants with the real plugin renderer (no window needed).</summary>
    public static partial class Program
    {
        const double Lat0 = 48.0, Lon0 = 35.0;
        static double MLon(double e) { return Lon0 + e / (111194.9 * Math.Cos(Lat0 * Math.PI / 180)); }
        static double MLat(double n) { return Lat0 + n / 111194.9; }

        static RawMissionItem Wp(int seq, double e, double n) { return new RawMissionItem { Seq = seq, Command = 16, Lat = MLat(n), Lon = MLon(e) }; }

        /// <summary>The sample mission, metres east and north of home.</summary>
        static readonly double[,] Route = { { 0, 0 }, { 120, 260 }, { 520, 330 }, { 760, 120 }, { 1080, 210 }, { 1040, 560 }, { 620, 640 }, { 240, 520 } };

        sealed class Shot
        {
            public Theme Theme; public ViewSettings Vs; public int W, H; public float K = 1f;
            public double E = 1068, N = 390, Hdg = 352, Crs = 356, Gs = 12.4; public bool LongLeg; public bool Lost, Buttons = true; public double Now; public string Mode; public int Wp = 5; public bool Stale, NoMission, Hover, NoHeading, NoGps, NoData, LinkBack, Disarmed;
            /// <summary>3.0 concept only: height of the drone and of its target (metres above home), climb rate (m/s).</summary>
            public double Alt = 60, GoalAlt = 60, Climb;
            public Shot Copy() { return (Shot)MemberwiseClone(); }
        }

        static Scene BuildScene(Shot c)
        {
            var items = new RawMissionItem[Route.GetLength(0)];
            for (int i = 0; i < items.Length; i++) items[i] = Wp(i, Route[i, 0], Route[i, 1]);
            if (c.LongLeg) items = new[] { Wp(0, 0, 0), Wp(1, 0, 3000), Wp(2, 300, 3400) }; // a 3 km leg north
            var m = new Mission(); m.Update(items, c.NoMission ? 0 : items.Length);
            var v = new VehicleSample { Lat = MLat(c.N), Lon = MLon(c.E), HeadingDeg = c.Hdg, CourseDeg = c.Crs, GroundSpeed = c.Gs, WpNo = c.Wp, Armed = !c.Disarmed, PacketStamp = 1, Mode = c.Mode, HomeLat = double.NaN, HomeLon = double.NaN };
                        var inp = new FrameInput { Vehicle = v, HeadingDeg = c.Hdg, CourseDeg = c.Crs, GroundSpeed = c.Gs, CourseVisible = !c.Lost && !c.Hover, LinkBack = c.LinkBack,
                                       Link = c.NoData ? LinkState.NoData : c.Lost ? LinkState.Lost : c.Stale ? LinkState.Stale : LinkState.Live, NowSec = c.Now };
            if (c.NoGps || c.NoData) inp.Vehicle.Lat = inp.Vehicle.Lon = double.NaN;
            if (c.NoHeading || c.NoData) inp.HeadingDeg = double.NaN;
            var s = new Scene { ButtonsVisible = c.Buttons };
            var sb = new SceneBuilder();
            double now = inp.NowSec;
            for (int i = 12; i >= 0; i--) { inp.NowSec = now - i * 0.1; sb.Build(s, m, ref inp, c.Vs, c.W, c.H, c.K); } // warm-up: smoothing, bar flow
            if (c.Lost) s.StatusText = "LINK LOST";
            return s;
        }

        static Bitmap Render(Shot c)
        {
            var s = BuildScene(c);
            var bmp = new Bitmap(c.W, c.H, Environment.GetEnvironmentVariable("MM_RGB") != null ? PixelFormat.Format32bppRgb : PixelFormat.Format32bppPArgb); // PArgb is what the plugin ships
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
            if (args.Length > 1 && args[1] == "disc") return Disc(dir);
            if (args.Length > 1 && args[1] == "concepts") return Concepts(dir);
            MapDesign design;
            if (args.Length > 1 && args[1] == "design-perf") return DesignPerf();
            if (args.Length > 1 && Enum.TryParse(args[1], true, out design) && design != MapDesign.Original) return Designs(dir, design);
            if (args.Length > 1 && args[1] == "perf") return Perf();
            if (args.Length > 3 && args[1] == "diff") return DiffDirs(args[2], args[3]);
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

        /// <summary>Tilted disc view in its states, drawn by the real renderer.</summary>
        static int Disc(string dir)
        {
            var e2 = Theme.DaylightDarkNav();
            Func<ViewSettings> vs = () => new ViewSettings { Mode = ViewMode.Disc, ZoomIndex = 5, AutoZoom = false };
            // leg WP4 (1080,210) -> WP5 (1040,560) heads 354 deg; on the line at N=330 the drone is at E=1066
            Save(new Shot { Theme = e2, Vs = vs(), W = 940, H = 700, E = 1066, N = 330, Hdg = 354, Crs = 356, Gs = 14.5, Now = 20.3, Buttons = false }, dir, "d1-cruise");
            Save(new Shot { Theme = e2, Vs = vs(), W = 940, H = 700, E = 1081, N = 330, Hdg = 354, Crs = 351, Gs = 14.5, Now = 20.3, Buttons = false }, dir, "d2-offtrack");
            Save(new Shot { Theme = e2, Vs = new ViewSettings { Mode = ViewMode.Disc, ZoomIndex = 1, AutoZoom = false }, W = 940, H = 700, E = 1042, N = 534, Hdg = 354, Crs = 355, Gs = 5, Now = 20.3, Buttons = false }, dir, "d3-arrival");
            Save(new Shot { Theme = e2, Vs = vs(), W = 940, H = 700, E = 1066, N = 330, Hdg = 174, Crs = 354, Gs = 8, Now = 20.3, Buttons = false }, dir, "d4-backwards");
            Save(new Shot { Theme = e2, Vs = vs(), W = 940, H = 700, E = 560, N = 380, Hdg = 285, Crs = 288, Gs = 15, Now = 20.3, Mode = "RTL", Buttons = false }, dir, "d5-rtl");
            Save(new Shot { Theme = e2, Vs = vs(), W = 940, H = 700, E = 1066, N = 330, Hdg = 354, Crs = 356, Gs = 14.5, Now = 20.3, Lost = true, Buttons = false }, dir, "d6-lost");
            var ov = Theme.OverlayOf(e2);
            var ovs = vs(); ovs.Background = BackgroundMode.Transparent;
            Save(new Shot { Theme = ov, Vs = ovs, W = 940, H = 700, E = 1066, N = 330, Hdg = 354, Crs = 356, Gs = 14.5, Now = 20.3, Buttons = false }, dir, "d7-overlay");
            Save(new Shot { Theme = e2, Vs = vs(), W = 420, H = 420, K = 1f, E = 1066, N = 330, Hdg = 354, Crs = 356, Gs = 14.5, Now = 20.3 }, dir, "d8-small");
            Save(new Shot { Theme = e2, Vs = vs(), W = 1920, H = 1080, K = 1.5f, E = 1066, N = 330, Hdg = 354, Crs = 356, Gs = 14.5, Now = 20.3, Buttons = false }, dir, "d9-1080");
            Save(new Shot { Theme = e2, Vs = vs(), W = 1920, H = 1080, K = 1.5f, E = 3, N = 1200, Hdg = 0, Crs = 0, Gs = 14.5, Now = 20.3, Wp = 1, LongLeg = true, Buttons = false }, dir, "d10-longleg");
            var nu = vs(); nu.Orient = MapOrientation.NorthUp;
            Save(new Shot { Theme = e2, Vs = nu, W = 940, H = 700, E = 1066, N = 330, Hdg = 174, Crs = 174, Gs = 8, Now = 20.3, Buttons = false }, dir, "d11-northup-backwards");
            Save(new Shot { Theme = e2, Vs = nu, W = 940, H = 700, E = 1066, N = 330, Hdg = 174, Crs = 354, Gs = 8, Now = 20.3, Buttons = false }, dir, "d12-northup-up");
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

        sealed class Variant
        {
            public string Name; public ViewMode Mode; public PixelFormat Fmt; public int StaticMode; public bool NoTape;
            public Renderer R; public Bitmap Buf; public double[] Draw, Blit;
        }

        /// <summary>
        /// Timing study: variants run interleaved frame by frame (start order rotates), so drift hits all of them equally.
        /// Reports the median ms of draw and blit, and the median of the per-frame total ratio against the first variant of the set.
        /// </summary>
        static int Perf()
        {
            var items = new[] { Wp(0, 0, 0), Wp(1, 120, 260), Wp(2, 520, 330), Wp(3, 760, 120), Wp(4, 1080, 210), Wp(5, 1040, 560), Wp(6, 620, 640), Wp(7, 240, 520) };
            var m = new Mission(); m.Update(items, items.Length);
            double tk = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            foreach (var cfg in new[] { new { W = 940, H = 700, K = 1f }, new { W = 1920, H = 1080, K = 1.5f } })
            {
                var sets = new[]
                {
                    new[] { V("Disc Rgb buffer", ViewMode.Disc, PixelFormat.Format32bppRgb, 0), V("Disc PArgb buffer", ViewMode.Disc, PixelFormat.Format32bppPArgb, 0) },
                    new[] { V("Ring Rgb buffer", ViewMode.Ring, PixelFormat.Format32bppRgb, 0), V("Ring PArgb buffer", ViewMode.Ring, PixelFormat.Format32bppPArgb, 0) },
                };
                const int N = 240;
                foreach (var set in sets)
                {
                    var target = new Bitmap(cfg.W, cfg.H, PixelFormat.Format32bppRgb);
                    var rc = new Rectangle(0, 0, cfg.W, cfg.H);
                    foreach (var v in set)
                    {
                        v.R = new Renderer { Theme = Theme.DaylightDarkNav() };
                        v.Buf = new Bitmap(cfg.W, cfg.H, v.Fmt); v.Draw = new double[N]; v.Blit = new double[N];
                    }
                    var vs = new ViewSettings { Mode = set[0].Mode, ZoomIndex = 5, AutoZoom = false };
                    var sb = new SceneBuilder(); var s = new Scene { ButtonsVisible = false };
                    for (int i = 0; i < N + 20; i++)
                    {
                        double hdg = 352 + 25 * Math.Sin(i * 0.05), now = 20 + i * 0.1;
                        var veh = new VehicleSample { Lat = MLat(330 + i), Lon = MLon(1066), HeadingDeg = hdg, CourseDeg = hdg + 3, GroundSpeed = 14.5, WpNo = 5, Armed = true, PacketStamp = 1, HomeLat = double.NaN, HomeLon = double.NaN };
                        var inp = new FrameInput { Vehicle = veh, HeadingDeg = hdg, CourseDeg = hdg + 3, GroundSpeed = 14.5, CourseVisible = true, Link = LinkState.Live, NowSec = now };
                        sb.Build(s, m, ref inp, vs, cfg.W, cfg.H, cfg.K);
                        for (int q = 0; q < set.Length; q++)
                        {
                            var v = set[(q + i) % set.Length];
                            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                            bool tp = s.TapeOn; if (v.NoTape) s.TapeOn = false;
                            using (var g = Graphics.FromImage(v.Buf)) v.R.Draw(g, s);
                            s.TapeOn = tp;
                            long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
                            using (var g = Graphics.FromImage(target))
                            {
                                g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy; g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                                g.DrawImage(v.Buf, rc, rc, GraphicsUnit.Pixel);
                            }
                            long t2 = System.Diagnostics.Stopwatch.GetTimestamp();
                            if (i >= 20) { v.Draw[i - 20] = (t1 - t0) * tk; v.Blit[i - 20] = (t2 - t1) * tk; }
                        }
                    }
                    foreach (var v in set)
                    {
                        var ratio = new double[N];
                        for (int i = 0; i < N; i++) ratio[i] = (v.Draw[i] + v.Blit[i]) / (set[0].Draw[i] + set[0].Blit[i]);
                        Console.WriteLine(string.Format("{0}x{1}@{2} {3,-22} draw {4:0.00} blit {5:0.00} total {6:0.00} ms | ratio to {7}: {8:0.00}",
                            cfg.W, cfg.H, cfg.K, v.Name, Med(v.Draw), Med(v.Blit), Med(v.Draw) + Med(v.Blit), set[0].Name, Med(ratio)));
                        v.R.Dispose(); v.Buf.Dispose();
                    }
                    target.Dispose();
                }
            }
            return 0;
        }

        /// <summary>Compares same-named PNGs of two folders: differing pixels, largest channel difference, any alpha below 255.</summary>
        static int DiffDirs(string a, string b)
        {
            int bad = 0;
            foreach (var fa in Directory.GetFiles(a, "*.png"))
            {
                var fb = Path.Combine(b, Path.GetFileName(fa));
                if (!File.Exists(fb)) continue;
                using (var x = new Bitmap(fa)) using (var y = new Bitmap(fb))
                {
                    if (x.Size != y.Size) { Console.WriteLine(Path.GetFileName(fa) + ": size differs"); bad++; continue; }
                    int diff = 0, max = 0, alpha = 0;
                    for (int j = 0; j < x.Height; j++)
                        for (int i = 0; i < x.Width; i++)
                        {
                            Color p = x.GetPixel(i, j), q = y.GetPixel(i, j);
                            int d = Math.Max(Math.Abs(p.R - q.R), Math.Max(Math.Abs(p.G - q.G), Math.Abs(p.B - q.B)));
                            if (d > 0) { diff++; if (d > max) max = d; }
                            if (q.A != 255) alpha++;
                        }
                    Console.WriteLine(string.Format("{0,-22} differing {1,7} px  max channel diff {2,3}  alpha<255 {3}", Path.GetFileName(fa), diff, max, alpha));
                    if (diff > 0) bad++;
                }
            }
            return 0;
        }

        static Variant V(string name, ViewMode mode, PixelFormat fmt, int st, bool noTape = false) { return new Variant { Name = name, Mode = mode, Fmt = fmt, StaticMode = st, NoTape = noTape }; }

        static double Med(double[] a) { var c = (double[])a.Clone(); Array.Sort(c); return c[c.Length / 2]; }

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
