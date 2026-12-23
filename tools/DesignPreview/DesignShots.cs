using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using MissionMap.Core;
using MissionMap.Plugin;

namespace MissionMap.DesignPreview
{
    public static partial class Program
    {
        /// <summary>One switchable design (<see cref="DesignView"/>) in every map state. The checks are in the UI tests.</summary>
        static int Designs(string dir, MapDesign design)
        {
            Func<BackgroundMode, DesignView> make = b => DesignView.Create(design, b);
            Func<int, ViewSettings> z = i => new ViewSettings { ZoomIndex = i, AutoZoom = false };
            Func<double, double, double, double, double, Shot> at = (e, n, hdg, crs, gs) => new Shot { Vs = z(6), W = 760, H = 800, E = e, N = n, Hdg = hdg, Crs = crs, Gs = gs };
            Func<Shot> fly = () => at(1070, 340, 340, 350, 14.5);
            Action<string, Shot, Action<Shot>> put = (name, c, change) => { if (change != null) change(c); DesignShot(make, dir, name, c); };
            // flying
            put("a1-cruise", fly(), null);
            put("a2-on-target", at(1066, 330, 354, 355, 14.5), null);
            put("a3-wind", at(1070, 340, 325, 28, 9), null);
            put("a4-backwards", at(1066, 390, 172, 354, 8), null);
            put("a5-hover", fly(), c => { c.Hover = true; c.Gs = 0.2; });
            put("a6-target-off-map", at(1070, 300, 300, 310, 12), c => c.Vs = z(3));
            put("a7-target-behind", at(1070, 340, 200, 205, 12), null);
            // near waypoints (auto zoom on)
            put("b1-near", at(1048, 490, 350, 352, 8), c => c.Vs = new ViewSettings { ZoomIndex = 6 });
            put("b2-arrival", at(1042, 542, 354, 355, 5), c => { c.Vs = new ViewSettings { ZoomIndex = 6 }; c.Now = 0.1; });
            put("b3-after-turn", at(1000, 568, 298, 300, 9), c => { c.Vs = new ViewSettings { ZoomIndex = 6 }; c.Wp = 6; });
            put("b4-last-waypoint", at(430, 575, 252, 250, 13), c => c.Wp = 7);
            // modes
            put("c1-rtl", at(420, 380, 215, 222, 15), c => { c.Vs = z(7); c.Mode = "RTL"; });
            put("c2-land", at(1066, 380, 354, 20, 1.6), c => { c.Vs = z(5); c.Mode = "LAND"; });
            put("c3-ready-on-ground", at(6, 4, 30, 0, 0), c => { c.Hover = true; c.Disarmed = true; c.Wp = 1; });
            // link and data
            put("d1-link-weak", fly(), c => c.Stale = true);
            put("d2-link-lost", fly(), c => c.Lost = true);
            put("d3-link-back", fly(), c => c.LinkBack = true);
            put("d4-no-mission", fly(), c => c.NoMission = true);
            put("d5-no-gps", fly(), c => c.NoGps = true);
            put("d6-no-heading", fly(), c => c.NoHeading = true);
            put("d7-no-data", fly(), c => { c.NoData = true; c.NoMission = true; });
            // map settings
            put("e1-north-up", at(1070, 340, 305, 318, 12), c => c.Vs.Orient = MapOrientation.NorthUp);
            put("e2-zoom-close", fly(), c => c.Vs = z(0));
            put("e3-zoom-far", at(620, 380, 70, 74, 14), c => { c.Vs = z(8); c.Vs.Hints = ViewSettings.HintsAll; c.Wp = 4; });
            put("e4-all-pointers", at(700, 180, 135, 140, 12), c => { c.Vs = z(3); c.Vs.Hints = ViewSettings.HintsAll; c.Wp = 3; });
            put("e5-info-line-off", fly(), c => c.Vs.InfoLine = false);
            // windows
            put("f1-window-420", fly(), c => { c.W = c.H = 420; c.Buttons = true; });
            put("f2-window-240", fly(), c => { c.W = c.H = 240; c.Buttons = true; });
            put("f3-full-hd", at(1070, 340, 325, 5, 12), c => { c.W = 1920; c.H = 1080; c.K = 1.5f; });
            DesignShot(make, dir, "f4-video-filled", new Shot { Vs = z(6), W = 1920, H = 1080, K = 1.5f, E = 1070, N = 340, Hdg = 325, Crs = 5, Gs = 12 }, BackgroundMode.RingOnly);
            DesignShot(make, dir, "f5-video-see-through", new Shot { Vs = z(6), W = 1920, H = 1080, K = 1.5f, E = 1070, N = 340, Hdg = 325, Crs = 5, Gs = 12 }, BackgroundMode.Transparent);
            foreach (int n in new[] { 250, 420, 480, 525, 548 })
                put("g-neck-" + (560 - n).ToString("000") + "m", at(1040, n, 340, 20, 10), c => { c.Vs = z(5); c.W = 420; c.H = 460; });
            return 0;
        }

        static void DesignShot(Func<BackgroundMode, DesignView> make, string dir, string name, Shot c, BackgroundMode back = BackgroundMode.Solid)
        {
            if (c.W > 420) c.Buttons = false;
            using (var v = make(back)) Shoot(dir, name, c, back, g => v.Draw(g, BuildScene(c)));
        }

        /// <summary>Saves one picture; the see-through modes are laid over the video frame.</summary>
        static void Shoot(string dir, string name, Shot c, BackgroundMode back, Action<Graphics> draw)
        {
            using (var bmp = new Bitmap(c.W, c.H, PixelFormat.Format32bppPArgb))
            {
                using (var g = Graphics.FromImage(bmp)) draw(g);
                if (back == BackgroundMode.Solid) { bmp.Save(Path.Combine(dir, name + ".png"), ImageFormat.Png); return; }
                using (var frame = new Bitmap(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test-video-frame.png")))
                using (var g = Graphics.FromImage(frame))
                {
                    bmp.MakeTransparent(Theme.OverlayKey); // what Windows does with the TransparencyKey
                    g.DrawImage(bmp, new Rectangle(0, 0, c.W, c.H), 0, 0, c.W, c.H, GraphicsUnit.Pixel);
                    frame.Save(Path.Combine(dir, name + ".png"), ImageFormat.Png);
                }
            }
        }

        /// <summary>Every design against the shipped disc view, interleaved frame by frame (only the ratios count).</summary>
        static int DesignPerf()
        {
            var designs = new[] { MapDesign.Blob, MapDesign.BlobPro, MapDesign.Toy, MapDesign.Zero };
            foreach (var bg in new[] { BackgroundMode.Solid, BackgroundMode.Transparent })
            foreach (var size in new[] { new { W = 940, H = 700, K = 1f }, new { W = 1920, H = 1080, K = 1.5f } })
            {
                const int N = 150;
                var t = new double[designs.Length + 1][];
                for (int v = 0; v < t.Length; v++) t[v] = new double[N];
                using (var buf = new Bitmap(size.W, size.H, PixelFormat.Format32bppPArgb))
                using (var g0 = Graphics.FromImage(buf))
                using (var disc = new Renderer { Theme = bg == BackgroundMode.Solid ? Theme.DaylightDarkNav() : Theme.OverlayOf(Theme.DaylightDarkNav()) })
                {
                    var views = Array.ConvertAll(designs, d => DesignView.Create(d, bg));
                    var scenes = new Scene[20, 2];
                    for (int i = 0; i < 20; i++)
                        for (int m = 0; m < 2; m++)
                            scenes[i, m] = BuildScene(new Shot { Vs = new ViewSettings { ZoomIndex = 6, AutoZoom = false, Mode = m == 0 ? ViewMode.Ring : ViewMode.Disc }, W = size.W, H = size.H, K = size.K, E = 1070, N = 330 + i * 3, Hdg = 330 + 2 * i, Crs = 350 + i, Gs = 14, Buttons = false });
                    int gc = 0;
                    for (int i = -20; i < N; i++)
                    {
                        if (i == 0) gc = GC.CollectionCount(0);
                        int q = (i + 20) % 20;
                        for (int o = 0; o < t.Length; o++)
                        {
                            int v = (o + i + 20) % t.Length;
                            long t0 = Stopwatch.GetTimestamp();
                            using (var g = Graphics.FromImage(buf)) { if (v < views.Length) views[v].Draw(g, scenes[q, 0]); else disc.Draw(g, scenes[q, 1]); }
                            if (i >= 0) t[v][i] = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
                        }
                    }
                    gc = GC.CollectionCount(0) - gc;
                    double d0 = Med(t[designs.Length]);
                    Console.Write(string.Format("{0,-11} {1}x{2}: disc {3:0.00} ms", bg, size.W, size.H, d0));
                    for (int v = 0; v < views.Length; v++) { Console.Write(string.Format(" | {0} {1:0.00} ms ({2:0.00})", designs[v], Med(t[v]), Med(t[v]) / d0)); views[v].Dispose(); }
                    Console.WriteLine(" | GCs " + gc);
                }
            }
            return 0;
        }
    }
}
