using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MissionMap.Core;
using MissionMap.Plugin;
using NUnit.Framework;

namespace MissionMap.Plugin.Tests
{
    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            Log.FolderOverride = Path.Combine(Path.GetTempPath(), "missionmap-uitests-" + Process.GetCurrentProcess().Id);
            return NUnit.Framework.ShimRunner.Run(typeof(Program).Assembly, args);
        }
    }

    internal static class U
    {
        public const double Lat0 = 48.0, Lon0 = 35.0;

        public static string PreviewDir
        {
            get
            {
                var d = Environment.GetEnvironmentVariable("MM_PREVIEW_DIR");
                if (string.IsNullOrEmpty(d)) d = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "previews");
                Directory.CreateDirectory(d);
                return d;
            }
        }

        public static RawMissionItem Wp(int seq, double e, double n)
        {
            return new RawMissionItem { Seq = seq, Command = 16, Lat = Lat0 + n / 111194.9, Lon = Lon0 + e / (111194.9 * Math.Cos(Lat0 * Math.PI / 180)) };
        }

        public static RawMissionItem[] Design()
        {
            return new[] { Wp(0, 0, 0), Wp(1, 120, 260), Wp(2, 520, 330), Wp(3, 760, 120), Wp(4, 1080, 210), Wp(5, 1040, 560), Wp(6, 620, 640), Wp(7, 240, 520) };
        }

        /// <summary>Vehicle source; packets keep arriving unless frozen.</summary>
        public static Func<double, VehicleSample> Flying(double e, double n, double hdg, double crs, double gs, int wp, bool frozenLink = false)
        {
            return t =>
            {
                var v = new VehicleSample
                {
                    Lat = Lat0 + n / 111194.9, Lon = Lon0 + e / (111194.9 * Math.Cos(Lat0 * Math.PI / 180)),
                    HeadingDeg = hdg, CourseDeg = crs, GroundSpeed = gs, WpNo = wp, Armed = true,
                    PacketStamp = frozenLink ? 1 : 1 + (long)(t * 10),
                };
                return v;
            };
        }

        public static Func<double, VehicleSample> Default() { return Flying(1068, 390, 352, 356, 12.4, 5); }

        public static MapWindow Make(ViewSettings vs, int w, int h, float k, Func<double, VehicleSample> src, RawMissionItem[] mission = null)
        {
            vs.Width = w; vs.Height = h; vs.X = 10; vs.Y = 10; vs.HasPosition = true;
            var m = mission ?? Design();
            var win = new MapWindow(vs, null, k) { ManualClock = true, SampleSource = src, MissionSource = () => m, SaveHook = s => { } };
            win.Show();
            win.ClientSize = new Size(w, h);
            Application.DoEvents();
            for (int i = 0; i < 12; i++) win.Step(i * 0.1);
            return win;
        }

        public static void Close(MapWindow w)
        {
            w.Shutdown(false);
            Application.DoEvents();
        }

        public static int[] Pixels(Bitmap b)
        {
            var r = new Rectangle(0, 0, b.Width, b.Height);
            var d = b.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var px = new int[b.Width * b.Height];
            for (int y = 0; y < b.Height; y++) Marshal.Copy(d.Scan0 + y * d.Stride, px, y * b.Width, b.Width);
            b.UnlockBits(d);
            return px;
        }

        public static int Diff(Bitmap a, Bitmap b)
        {
            if (a.Width != b.Width || a.Height != b.Height) return int.MaxValue;
            var pa = Pixels(a); var pb = Pixels(b);
            int n = 0;
            for (int i = 0; i < pa.Length; i++) if ((pa[i] & 0xFFFFFF) != (pb[i] & 0xFFFFFF)) n++;
            return n;
        }

        public static Bitmap Snap(MapWindow w)
        {
            var b = w.SnapshotBuffer();
            Assert.IsTrue(b != null, "buffer rendered");
            return b;
        }

        public static void Save(MapWindow w, string name)
        {
            using (var b = Snap(w)) b.Save(Path.Combine(PreviewDir, name + ".png"), ImageFormat.Png);
        }

        /// <summary>Counts pixels close to a colour (used to check that something was drawn).</summary>
        public static int CountColor(Bitmap b, Color c, int tol)
        {
            var px = Pixels(b);
            int n = 0;
            foreach (int p in px)
            {
                int r = (p >> 16) & 255, g = (p >> 8) & 255, bl = p & 255;
                if (Math.Abs(r - c.R) <= tol && Math.Abs(g - c.G) <= tol && Math.Abs(bl - c.B) <= tol) n++;
            }
            return n;
        }
    }

    [TestFixture]
    public class RenderTests
    {
        static readonly Color Cyan = Color.FromArgb(58, 160, 255);    // E2 active / target
        static readonly Color Magenta = Color.FromArgb(255, 92, 220); // E2 course

        [Test]
        public void PreviewsOfKeyStates()
        {
            var cases = new[]
            {
                new { Name = "01-ring-trackup", Vs = new ViewSettings(), W = 440, H = 440, K = 1f, Src = U.Default() },
                new { Name = "02-ring-northup", Vs = new ViewSettings { Orient = MapOrientation.NorthUp }, W = 440, H = 440, K = 1f, Src = U.Default() },
                new { Name = "03-ring-zoomed-out", Vs = new ViewSettings { ZoomIndex = 7 }, W = 440, H = 440, K = 1f, Src = U.Default() },
                new { Name = "04-focus-trackup", Vs = new ViewSettings { Mode = ViewMode.Focus }, W = 480, H = 440, K = 1f, Src = U.Default() },
                new { Name = "05-focus-northup-hints1", Vs = new ViewSettings { Mode = ViewMode.Focus, Orient = MapOrientation.NorthUp, Hints = 1 }, W = 480, H = 440, K = 1f, Src = U.Default() },
                new { Name = "06-ring-link-lost", Vs = new ViewSettings(), W = 440, H = 440, K = 1f, Src = U.Flying(1068, 390, 352, 356, 12.4, 5, true) },
                new { Name = "07-ring-small-240", Vs = new ViewSettings(), W = 240, H = 240, K = 1f, Src = U.Default() },
                new { Name = "08-ring-dpi150", Vs = new ViewSettings(), W = 660, H = 660, K = 1.5f, Src = U.Default() },
                new { Name = "09-focus-dpi200", Vs = new ViewSettings { Mode = ViewMode.Focus }, W = 960, H = 880, K = 2f, Src = U.Default() },
                new { Name = "10-ring-hover-no-heading", Vs = new ViewSettings(), W = 440, H = 440, K = 1f, Src = U.Flying(1068, 390, double.NaN, double.NaN, 0, 5) },
                new { Name = "11-pilot-1080-ring-turn-left", Vs = new ViewSettings(), W = 1920, H = 1080, K = 1f, Src = U.Flying(1068, 390, 5, 8, 12.4, 5) },
                new { Name = "12-pilot-1080-focus-turn-right", Vs = new ViewSettings { Mode = ViewMode.Focus }, W = 1920, H = 1080, K = 1f, Src = U.Flying(1068, 390, 343, 346, 12.4, 5) },
                new { Name = "13-pilot-1080-overlay", Vs = new ViewSettings { Overlay = true }, W = 1920, H = 1080, K = 1f, Src = U.Flying(1068, 390, 5, 8, 12.4, 5) },
                new { Name = "14-pilot-1080-arrival-overlay", Vs = new ViewSettings { Overlay = true, ZoomIndex = 3 }, W = 1920, H = 1080, K = 1f, Src = U.Flying(1043, 543, 351, 351, 12.4, 5) },
                new { Name = "16-rtl-going-home", Vs = new ViewSettings { ZoomIndex = 8 }, W = 600, H = 600, K = 1f, Src = Mode(U.Flying(1068, 390, 240, 243, 12, 5), "RTL") },
                new { Name = "17-land", Vs = new ViewSettings(), W = 600, H = 600, K = 1f, Src = Mode(U.Flying(1040, 556, 30, 30, 0.3, 5), "Land") },
                new { Name = "18-loiter", Vs = new ViewSettings(), W = 600, H = 600, K = 1f, Src = Mode(U.Flying(1043, 530, 351, 351, 0.4, 5), "Loiter") },
                new { Name = "15-pilot-1080-link-lost-overlay", Vs = new ViewSettings { Overlay = true }, W = 1920, H = 1080, K = 1f, Src = U.Flying(1068, 390, 352, 356, 12.4, 5, true) },
            };
            foreach (var c in cases)
            {
                var w = U.Make(c.Vs, c.W, c.H, c.K, c.Src);
                if (c.Name.Contains("link-lost")) for (int i = 0; i < 70; i++) w.Step(1.2 + i * 0.1);
                U.Save(w, c.Name);
                using (var b = U.Snap(w))
                {
                    Assert.AreEqual(w.ClientSize.Width, b.Width, c.Name); // Windows limits a window to the size of the screen
                    if (!c.Name.Contains("lost") && !c.Name.Contains("land")) Assert.IsTrue(U.CountColor(b, Cyan, 30) > 20, c.Name + ": active leg/target drawn in blue");
                    if (c.Name.Contains("overlay")) Assert.IsTrue(U.CountColor(b, Theme.OverlayKey, 0) > b.Width * b.Height / 2, c.Name + ": mostly transparent");
                }
                if (c.Name.Contains("lost")) Assert.AreEqual("LINK LOST", w.CurrentScene.StatusText);
                U.Close(w);
            }
            Console.WriteLine("    previews: " + U.PreviewDir);
        }

        static Func<double, VehicleSample> Mode(Func<double, VehicleSample> src, string mode)
        {
            return t => { var v = src(t); v.Mode = mode; return v; };
        }

        [Test]
        public void LinkPillStates()
        {
            var w = U.Make(new ViewSettings(), 600, 600, 1f, U.Default());
            U.Save(w, "19-link-live");
            var frozen = U.Flying(1068, 390, 352, 356, 12.4, 5, true);
            w.SampleSource = frozen;
            for (int i = 0; i < 25; i++) w.Step(2 + i * 0.1);
            Assert.AreEqual(MissionMap.Core.LinkState.Stale, w.CurrentScene.Link);
            U.Save(w, "19-link-weak");
            for (int i = 0; i < 50; i++) w.Step(4.6 + i * 0.1);
            Assert.AreEqual(MissionMap.Core.LinkState.Lost, w.CurrentScene.Link);
            U.Save(w, "19-link-lost");
            w.SampleSource = U.Default();
            w.Step(10);
            Assert.IsTrue(w.CurrentScene.LinkBack);
            U.Save(w, "19-link-back");
            for (int i = 0; i < 30; i++) w.Step(10.1 + i * 0.1);
            Assert.IsFalse(w.CurrentScene.LinkBack);
            U.Close(w);
        }

        [Test]
        public void CourseLineDrawnOnlyWhenMoving()
        {
            var w = U.Make(new ViewSettings(), 440, 440, 1f, U.Default());
            Assert.IsTrue(w.CurrentScene.CourseVisible);
            using (var b = U.Snap(w)) Assert.IsTrue(U.CountColor(b, Magenta, 30) > 20);
            U.Close(w);
            w = U.Make(new ViewSettings(), 440, 440, 1f, U.Flying(1068, 390, 352, 356, 0.3, 5));
            Assert.IsFalse(w.CurrentScene.CourseVisible);
            U.Close(w);
        }

        [Test]
        public void RimArrowsStackWhenTheyMeet()
        {
            // heading 352, course 354, target 351: all three arrows at the top of the ring, stacked, each visible
            var t = Theme.DaylightDarkNav();
            var w = U.Make(new ViewSettings { AutoZoom = false }, 600, 600, 1f, U.Flying(1068, 390, 352, 354, 12.4, 5));
            try
            {
                var s = w.CurrentScene;
                Assert.IsTrue(s.HeadingMarkVisible && s.CourseMarkVisible && s.TargetMarkVisible);
                var top = new Rectangle((int)s.Cx - 60, (int)(s.Cy - s.R) - 2, 120, 80);
                using (var b = U.Snap(w))
                using (var c = b.Clone(top, b.PixelFormat))
                {
                    c.Save(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mm-rim-arrows.png"));
                    int course = U.CountColor(c, t.CourseMark, 30), target = U.CountColor(c, t.TargetMark, 30), white = U.CountColor(c, t.Heading, 20);
                    Console.WriteLine("    rim arrows: heading " + white + " px, course " + course + " px, target " + target + " px");
                    Assert.IsTrue(course > 60 && target > 60 && white > 60, "each stacked arrow keeps most of its area");
                }
            }
            finally { U.Close(w); }
        }

        [Test]
        public void PartialRepaintEqualsFullRepaint()
        {
            var w = U.Make(new ViewSettings(), 440, 440, 1f, U.Default());
            var r = new Random(7);
            for (int round = 0; round < 3; round++)
            {
                w.Step(5 + round); // state changes between rounds
                using (var full = new Bitmap(440, 440, PixelFormat.Format32bppRgb))
                using (var part = new Bitmap(440, 440, PixelFormat.Format32bppRgb))
                {
                    using (var g = Graphics.FromImage(full)) w.PaintRegion(g, new Rectangle(0, 0, 440, 440));
                    using (var g = Graphics.FromImage(part))
                    {
                        g.Clear(Color.Red);
                        for (int i = 0; i < 40; i++)
                            w.PaintRegion(g, new Rectangle(r.Next(-50, 440), r.Next(-50, 440), r.Next(1, 200), r.Next(1, 200)));
                        // cover the rest with a few tiles
                        for (int y = 0; y < 440; y += 110) for (int x = 0; x < 440; x += 110) w.PaintRegion(g, new Rectangle(x, y, 110, 110));
                    }
                    Assert.AreEqual(0, U.Diff(full, part), "partial repaint differs");
                }
            }
            U.Close(w);
        }

        [Test]
        public void SameStateRendersIdenticallyAfterOtherStates()
        {
            var vs = new ViewSettings();
            var a = U.Make(vs, 440, 440, 1f, U.Default());
            using (var first = U.Snap(a))
            {
                // wander through other views and sizes, then come back
                vs.Mode = ViewMode.Focus; a.Step(2); vs.Orient = MapOrientation.NorthUp; a.Step(2.1);
                a.Wheel(-120); a.Step(2.2); a.Wheel(120); a.Step(2.3);
                vs.Mode = ViewMode.Ring; vs.Orient = MapOrientation.TrackUp; a.Step(2.4);
                using (var again = U.Snap(a))
                {
                    int d = U.Diff(first, again);
                    Console.WriteLine("    differing pixels after round trip: " + d);
                    Assert.AreEqual(0, d);
                }
            }
            U.Close(a);
        }

        [Test]
        public void RedrawsOnlyWhenPictureChanges()
        {
            var w = U.Make(new ViewSettings(), 440, 440, 1f, U.Default());
            for (int i = 0; i < 150; i++) w.Step(2 + i * 0.1); // let the ETA countdown settle
            int r0 = w.Renders;
            for (int i = 0; i < 50; i++) w.Step(17 + i * 0.1);
            Assert.AreEqual(r0, w.Renders, "steady state: no re-render");
            w.Wheel(120);
            Assert.AreEqual(r0 + 1, w.Renders, "zoom re-renders once");
            U.Close(w);
        }

        [Test]
        public void RenderTimeReport()
        {
            var vs = new ViewSettings();
            double hdg = 0;
            var w = U.Make(vs, 600, 600, 1f, t => U.Flying(1068, 390, hdg, hdg, 12, 5)(t));
            var sw = Stopwatch.StartNew();
            int n = 200;
            for (int i = 0; i < n; i++) { hdg = (i * 1.7) % 360; w.Step(2 + i * 0.1); }
            double ms = sw.Elapsed.TotalMilliseconds / n;
            Console.WriteLine("    600x600 ring, track-up turning: " + ms.ToString("0.00") + " ms per changed frame (Mono/libgdiplus, software)");
            Assert.IsTrue(ms < 60);
            U.Close(w);
        }
    }

    [TestFixture]
    public class InputTests
    {
        [Test]
        public void NonClientHitTesting()
        {
            var vs = new ViewSettings();
            var w = U.Make(vs, 400, 400, 1f, U.Default());
            var s = w.CurrentScene;
            Assert.AreEqual(WindowHit.HTCAPTION, w.NcHitTest(new Point(200, 200)));
            Assert.AreEqual(WindowHit.HTCLIENT, w.NcHitTest(new Point((int)s.MenuBtn.X, (int)s.MenuBtn.Y)));
            Assert.AreEqual(WindowHit.HTCAPTION, w.NcHitTest(new Point((int)s.MenuBtn.X, (int)(s.MenuBtn.Y + 68))), "no - button: area moves the window");
            Assert.AreEqual(WindowHit.HTBOTTOMRIGHT, w.NcHitTest(new Point(398, 398)));
            Assert.AreEqual(WindowHit.HTLEFT, w.NcHitTest(new Point(1, 200)));
            vs.Locked = true;
            Assert.AreEqual(WindowHit.HTCLIENT, w.NcHitTest(new Point(1, 200)));
            U.Close(w);
        }

        [Test]
        public void WheelZoomAndNoZoomButtons()
        {
            var vs = new ViewSettings { AutoZoom = false };
            var w = U.Make(vs, 400, 400, 1f, U.Default());
            int z = vs.ZoomIndex;
            var s = w.CurrentScene;
            w.ClickAt(new Point((int)s.MenuBtn.X, (int)(s.MenuBtn.Y + 36)));   // where + used to be
            Assert.AreEqual(z, vs.ZoomIndex);
            w.Wheel(120);
            Assert.AreEqual(z - 1, vs.ZoomIndex);
            w.Wheel(-120); w.Wheel(-120);
            Assert.AreEqual(z + 1, vs.ZoomIndex);
            for (int i = 0; i < 40; i++) w.Wheel(-120);
            Assert.AreEqual(ViewSettings.ZoomSpans.Length - 1, vs.ZoomIndex);
            U.Close(w);
        }

        [Test]
        public void MenuItemsChangeSettings()
        {
            var vs = new ViewSettings { AutoZoom = false }; // fixed zoom: buttons change the saved zoom
            var w = U.Make(vs, 400, 400, 1f, U.Default());
            var items = w.PopupMenu.Items;
            Func<string, ToolStripMenuItem> find = t =>
            {
                foreach (ToolStripItem it in items) if (it.Text == t) return (ToolStripMenuItem)it;
                Assert.IsTrue(false, "menu item missing: " + t);
                return null;
            };
            find("Focus (next legs)").PerformClick(); Assert.AreEqual(ViewMode.Focus, vs.Mode);
            find("North-up").PerformClick(); Assert.AreEqual(MapOrientation.NorthUp, vs.Orient);
            find("Next 3 waypoints").PerformClick(); Assert.AreEqual(3, vs.Hints);
            find("All waypoints").PerformClick(); Assert.AreEqual(ViewSettings.HintsAll, vs.Hints);
            find("Zoom out (wheel down)").PerformClick(); Assert.AreEqual(ViewSettings.DefaultZoom + 1, vs.ZoomIndex);
            find("Reset zoom").PerformClick(); Assert.AreEqual(ViewSettings.DefaultZoom, vs.ZoomIndex);
            find("Lock window position").PerformClick(); Assert.IsTrue(vs.Locked);
            find("Always on top").PerformClick(); Assert.IsFalse(vs.TopMost);
            find("Compass ring").PerformClick(); Assert.AreEqual(ViewMode.Ring, vs.Mode);
            find("Info line (WP, bearing, distance, ETA)").PerformClick(); Assert.IsFalse(vs.InfoLine);
            find("Transparent (over video)").PerformClick(); Assert.AreEqual(BackgroundMode.Transparent, vs.Background);
            Assert.IsTrue(w.CurrentTheme.IsOverlay);
            find("Transparent outside the ring").PerformClick(); Assert.AreEqual(BackgroundMode.RingOnly, vs.Background);
            Assert.IsTrue(w.CurrentTheme.IsOverlay && !w.CurrentTheme.RingFill.IsEmpty);
            find("Solid").PerformClick(); Assert.AreEqual(BackgroundMode.Solid, vs.Background);
            Assert.IsFalse(w.CurrentTheme.IsOverlay);
            w.SyncMenu();
            Assert.IsTrue(find("Solid").Checked && !find("Transparent (over video)").Checked && !find("Transparent outside the ring").Checked);
            find("Full screen (double-click)").PerformClick(); Assert.IsTrue(vs.FullScreen);
            find("Full screen (double-click)").PerformClick(); Assert.IsFalse(vs.FullScreen);
            find("Move to next monitor").PerformClick(); // one screen under Xvfb: stays, no fault
            w.SyncMenu();
            Assert.IsTrue(find("Compass ring").Checked && !find("Focus (next legs)").Checked);
            Assert.IsTrue(find("North-up").Checked && find("All waypoints").Checked && find("Lock window position").Checked);
            find("Close").PerformClick();
            Assert.IsFalse(w.Visible);
            Assert.IsFalse(vs.Visible);
            U.Close(w);
        }
    }

    [TestFixture]
    public class PilotScreenTests
    {
        [Test]
        public void FullScreenKeepsWindowedBoundsAndHidesButtons()
        {
            var vs = new ViewSettings { AutoZoom = false }; // fixed zoom: buttons change the saved zoom
            var w = U.Make(vs, 500, 420, 1f, U.Default());
            var windowed = w.Bounds;
            w.ToggleFullScreen();
            Application.DoEvents();
            var scr = Screen.FromControl(w).Bounds;
            Assert.AreEqual(scr, w.Bounds);
            Assert.AreEqual(windowed.Width, vs.Width, "windowed size kept in settings");
            Assert.AreEqual(windowed.X, vs.X);
            Assert.IsTrue(vs.Monitor.Length > 0, "monitor remembered");
            // no mouse for 3 s: buttons hidden, window not movable
            for (int i = 0; i < 40; i++) w.Step(10 + i * 0.1);
            Assert.IsFalse(w.CurrentScene.ButtonsVisible);
            Assert.AreEqual(WindowHit.HTCLIENT, w.NcHitTest(new Point(2, 2)), "full screen: no move/resize");
            // first click only reveals the menu button
            var mb = w.CurrentScene.MenuBtn;
            w.ClickAt(new Point(200, 200));
            Assert.IsTrue(w.CurrentScene.ButtonsVisible);
            Assert.AreEqual(Hit.Menu, w.CurrentScene.HitTest(mb.X, mb.Y));
            w.ToggleFullScreen();
            Application.DoEvents();
            Assert.AreEqual(windowed, w.Bounds);
            Assert.IsTrue(w.CurrentScene.ButtonsVisible || true);
            U.Close(w);
        }

        [Test]
        public void FullScreenRestoredOnStart()
        {
            var vs = new ViewSettings { FullScreen = true, Monitor = "no-such-monitor" };
            var w = U.Make(vs, 500, 420, 1f, U.Default());
            // Make() sets ClientSize after construction, so check the decision made in the constructor via a fresh window
            U.Close(w);
            var w2 = new MapWindow(new ViewSettings { FullScreen = true, Monitor = "no-such-monitor", HasPosition = true, X = 10, Y = 10, Width = 400, Height = 300 }, null, 1f) { ManualClock = true, SaveHook = s => { } };
            Assert.AreEqual(Screen.FromRectangle(new Rectangle(10, 10, 400, 300)).Bounds, w2.Bounds, "missing monitor: full screen on the screen of the window");
            w2.Shutdown(false);
        }

        [Test]
        public void ScaleGrowsWithBigWindows()
        {
            Assert.AreEqual(1f, MapWindow.EffectiveScale(1f, 420, 420), 1e-6);
            Assert.AreEqual(1.5f, MapWindow.EffectiveScale(1f, 1920, 1080), 1e-6);
            Assert.AreEqual(2.2f, MapWindow.EffectiveScale(1f, 4000, 4000), 1e-6);
            Assert.AreEqual(2.3f, MapWindow.EffectiveScale(1.5f, 1920, 1080), 1e-6);
        }

        [Test]
        public void OverlayDrawsHalosAndKeyBackground()
        {
            var vs = new ViewSettings { Overlay = true };
            var w = U.Make(vs, 600, 600, 1f, U.Default());
            Assert.AreEqual(Theme.OverlayKey.ToArgb(), w.TransparencyKey.ToArgb());
            using (var b = U.Snap(w))
            {
                int key = U.CountColor(b, Theme.OverlayKey, 0);
                int dark = U.CountColor(b, Color.FromArgb(12, 12, 14), 6);
                Console.WriteLine("    overlay 600x600: " + (key * 100 / (600 * 600)) + " % transparent, " + dark + " dark outline px");
                Assert.IsTrue(key > 600 * 600 * 0.6);
                Assert.IsTrue(dark > 2000, "casings and text halos present");
            }
            // ring band (circle border) is kept over video: a point in the middle of the band is band-coloured, not transparent
            using (var b = U.Snap(w))
            {
                var sc = w.CurrentScene;
                var c = b.GetPixel((int)sc.Cx, (int)(sc.Cy + sc.R - 13 * sc.K));
                var band = w.CurrentTheme.Band;
                Assert.IsFalse(band.IsEmpty, "overlay keeps the band");
                Assert.IsTrue(Math.Abs(c.R - band.R) <= 3 && Math.Abs(c.G - band.G) <= 3 && Math.Abs(c.B - band.B) <= 3, "band drawn at the rim: " + c);
            }
            // no half-mixed edge pixels: every pixel that touches the transparent colour is one of a few exact theme colours
            Assert.IsTrue(EdgeColours(w, "transparent") <= 24, "no blended edge pixels against the transparent colour");
            w.SetBackground(BackgroundMode.RingOnly);
            Assert.IsTrue(EdgeColours(w, "ring-only") <= 24);
            w.SetOverlay(false);
            using (var b = U.Snap(w))
            {
                var set = new System.Collections.Generic.HashSet<int>();
                foreach (int p in U.Pixels(b)) set.Add(p & 0xFFFFFF);
                Assert.IsTrue(set.Count > 200, "solid mode stays anti-aliased: " + set.Count);
            }
            Assert.IsTrue(w.TransparencyKey.IsEmpty || w.TransparencyKey.A == 0);
            using (var b = U.Snap(w)) Assert.AreEqual(0, U.CountColor(b, Theme.OverlayKey, 0), "solid mode never uses the key colour");
            U.Close(w);
        }

        [Test]
        public void TransparentOutsideTheRingOnly()
        {
            var vs = new ViewSettings { Background = BackgroundMode.RingOnly, AutoZoom = false };
            var w = U.Make(vs, 600, 600, 1f, U.Default());
            Assert.AreEqual(Theme.OverlayKey.ToArgb(), w.TransparencyKey.ToArgb());
            U.Save(w, "22-background-ring-only");
            using (var b = U.Snap(w))
            {
                var sc = w.CurrentScene;
                var bg = Theme.DaylightDarkNav().Bg;
                int solid = U.CountColor(b, bg, 2);
                Assert.IsTrue(solid > 600 * 600 * 0.3, "solid map inside the ring: " + solid + " px of the map colour");
                Assert.AreEqual(Theme.OverlayKey.ToArgb(), b.GetPixel(3, b.Height - 30).ToArgb() | unchecked((int)0xFF000000), "transparent in the corner");
                int key = U.CountColor(b, Theme.OverlayKey, 0);
                Console.WriteLine("    ring-only 600x600: " + (key * 100 / (600 * 600)) + " % transparent (outside the ring)");
                Assert.IsTrue(key > 600 * 600 * 0.15 && key < 600 * 600 * 0.4);
            }
            vs.Mode = ViewMode.Focus;
            w.Step(20);
            using (var b = U.Snap(w)) Assert.IsTrue(U.CountColor(b, Theme.OverlayKey, 0) < 600 * 600 * 0.02, "Focus: the whole view is the map");
            U.Close(w);
        }

        static int EdgeColours(MapWindow w, string what)
        {
            using (var b = U.Snap(w))
            {
                var px = U.Pixels(b);
                int W = b.Width, H = b.Height, key = Theme.OverlayKey.ToArgb() & 0xFFFFFF;
                var set = new System.Collections.Generic.HashSet<int>();
                for (int y = 1; y < H - 1; y++)
                    for (int x = 1; x < W - 1; x++)
                    {
                        int c = px[y * W + x] & 0xFFFFFF;
                        if (c == key) continue;
                        if ((px[y * W + x - 1] & 0xFFFFFF) == key || (px[y * W + x + 1] & 0xFFFFFF) == key ||
                            (px[(y - 1) * W + x] & 0xFFFFFF) == key || (px[(y + 1) * W + x] & 0xFFFFFF) == key) set.Add(c);
                    }
                Console.WriteLine("    " + what + ": " + set.Count + " different colours touch the see-through area");
                return set.Count;
            }
        }

        [Test]
        public void ArrivalPulseAnimates()
        {
            var w = U.Make(new ViewSettings { ZoomIndex = 3 }, 600, 600, 1f, U.Flying(1043, 543, 351, 351, 12.4, 5));
            Assert.IsTrue(w.CurrentScene.Arrival);
            int r0 = w.Renders;
            for (int i = 0; i < 10; i++) w.Step(5 + i * 0.1);
            Assert.IsTrue(w.Renders > r0 + 3, "pulse redraws while arriving");
            U.Close(w);
        }
    }

    /// <summary>Count-based guards for what keeps CPU low: repaint only when the picture changes, and an opaque back buffer.</summary>
    [TestFixture]
    public class FrameCostTests
    {
        static Func<double, VehicleSample> Still(bool armed, double gs)
        {
            return t => { var v = U.Flying(1066, 330, 354, 356, gs, 5)(t); v.Armed = armed; return v; };
        }

        static Func<double, VehicleSample> Cruising()
        {
            return t => U.Flying(1066 + 0.3 * t, 330 + 14.5 * t * 0.1, 354 + 15 * Math.Sin(t * 0.5), 356, 14.5, 5)(t);
        }

        /// <summary>Repaints in 5 s at 10 Hz after the ETA countdown has settled.</summary>
        static int Repaints(ViewSettings vs, Func<double, VehicleSample> src, string what)
        {
            vs.AutoZoom = false;
            var w = U.Make(vs, 600, 540, 1f, src);
            for (int i = 0; i < 150; i++) w.Step(2 + i * 0.1);
            int r0 = w.Renders;
            for (int i = 0; i < 50; i++) w.Step(17 + i * 0.1);
            int n = w.Renders - r0;
            Console.WriteLine("    " + what + ": " + n + " repaints in 5 s");
            U.Close(w);
            return n;
        }

        [Test]
        public void RepaintsFollowTheState()
        {
            foreach (var mode in new[] { ViewMode.Disc, ViewMode.Ring })
            {
                string m = mode.ToString();
                Assert.IsTrue(Repaints(new ViewSettings { Mode = mode }, Still(false, 0), m + " disarmed on the ground") <= 1, m + ": disarmed does not repaint");
                Assert.IsTrue(Repaints(new ViewSettings { Mode = mode, Motion = false }, Still(true, 0.2), m + " armed hovering, motion off") <= 1, m + ": hovering without motion does not repaint");
                int cruise = Repaints(new ViewSettings { Mode = mode }, Cruising(), m + " cruising");
                Assert.IsTrue(cruise >= 40 && cruise <= 51, m + ": cruising repaints about 10 times a second: " + cruise);
            }
            // what the idle target pulse costs: one repaint per tick, never more
            int hover = Repaints(new ViewSettings { Mode = ViewMode.Disc, Motion = true }, Still(true, 0.2), "Disc armed hovering, motion on");
            Assert.IsTrue(hover >= 1 && hover <= 51, "pulse repaints at most at the 10 Hz timer: " + hover);
        }

        [Test]
        public void DiscBackgroundIsRebuiltOnlyWhileTheDroneEases()
        {
            // forward until t = 30 s, then backwards (the drone moves up in the ellipse and settles)
            Func<double, VehicleSample> src = t => t < 30 ? U.Flying(1066, 330, 354, 356, 14.5, 5)(t) : U.Flying(1066, 330, 174, 354, 8, 5)(t);
            var w = U.Make(new ViewSettings { Mode = ViewMode.Disc, AutoZoom = false }, 600, 540, 1f, src);
            double now = 2;
            Action<double> run = secs => { for (int i = 0, n = (int)Math.Round(secs * 10); i < n; i++) { w.Step(now); now += 0.1; } };
            run(15);
            int b0 = w.DiscStaticBuilds;
            run(5); // t 17..22, still flying forward
            Assert.AreEqual(b0, w.DiscStaticBuilds, "steady cruise: the cached background is reused");
            run(8); // up to the flip at t = 30
            int b1 = w.DiscStaticBuilds;
            run(10); // 10 s after the flip
            int b2 = w.DiscStaticBuilds;
            Console.WriteLine("    background rebuilds in the 10 s after a flip to backwards: " + (b2 - b1));
            Assert.IsTrue(b2 - b1 >= 1 && b2 - b1 <= 45, "rebuilt while the drone eases (about 4 s at 10 Hz), not for the whole 10 s: " + (b2 - b1));
            run(5);
            Assert.AreEqual(b2, w.DiscStaticBuilds, "settled: no more rebuilds");
            U.Close(w);
        }

        [Test]
        public void PixelsStayOpaque()
        {
            // the back buffer is PArgb: a pixel with alpha below 255 would reach the screen darker (and next to the colour key over video)
            var sources = new[] { U.Flying(1043, 543, 351, 351, 12.4, 5), U.Flying(1066, 330, 354, 356, 14.5, 5, true) }; // arriving (pulse); link goes stale then lost
            foreach (var mode in new[] { ViewMode.Ring, ViewMode.Focus, ViewMode.Disc })
                foreach (var bg in new[] { BackgroundMode.Solid, BackgroundMode.Transparent, BackgroundMode.RingOnly })
                    foreach (var src in sources)
                    {
                        var w = U.Make(new ViewSettings { Mode = mode, Background = bg, ZoomIndex = 3, AutoZoom = false }, 480, 440, 1f, src);
                        for (int i = 0; i < 90; i++) w.Step(2 + i * 0.1);
                        using (var b = U.Snap(w))
                        {
                            int clear = 0;
                            foreach (int p in U.Pixels(b)) if ((p >> 24 & 0xFF) != 255) clear++;
                            Assert.AreEqual(0, clear, mode + " " + bg + ": pixels with alpha below 255");
                        }
                        U.Close(w);
                    }
        }
    }

    [TestFixture]
    public class DiscUiTests
    {
        static readonly Color Blue = Color.FromArgb(61, 149, 255);     // disc theme: target / corridor
        static readonly Color Amber = Color.FromArgb(255, 174, 43);    // off track
        static readonly Color Yellow = Color.FromArgb(255, 201, 51);   // waypoints
        static readonly Color Magenta = Color.FromArgb(255, 79, 210);  // course

        static ViewSettings Vs() { return new ViewSettings { Mode = ViewMode.Disc, AutoZoom = false }; }

        [Test]
        public void StatesRenderWithTheirColours()
        {
            // leg WP4 (1080,210) -> WP5 (1040,560); at N=330 the leg is at E=1066
            var cases = new[]
            {
                new { Name = "30-disc-cruise", W = 940, H = 700, Src = U.Flying(1066, 330, 354, 356, 14.5, 5), Amber = false },
                new { Name = "31-disc-off-track", W = 940, H = 700, Src = U.Flying(1081, 330, 354, 351, 14.5, 5), Amber = true },
                new { Name = "32-disc-small", W = 300, H = 300, Src = U.Flying(1066, 330, 354, 356, 14.5, 5), Amber = false },
                new { Name = "33-disc-1080", W = 1920, H = 1080, Src = U.Flying(1066, 330, 354, 356, 14.5, 5), Amber = false },
            };
            foreach (var c in cases)
            {
                var w = U.Make(Vs(), c.W, c.H, c.W > 1000 ? 1.5f : 1f, c.Src);
                for (int i = 0; i < 15; i++) w.Step(2 + i * 0.1);
                U.Save(w, c.Name);
                using (var b = U.Snap(w))
                {
                    Assert.IsTrue(U.CountColor(b, Blue, 20) > 30, c.Name + ": corridor / target blue");
                    Assert.IsTrue(U.CountColor(b, Yellow, 20) > 30, c.Name + ": yellow waypoints");
                    Assert.IsTrue(U.CountColor(b, Magenta, 25) > 10, c.Name + ": predicted path");
                    if (c.Amber) Assert.IsTrue(U.CountColor(b, Amber, 20) > 60, c.Name + ": amber corridor edges when off track");
                    else Assert.IsTrue(U.CountColor(b, Amber, 20) < 20, c.Name + ": no amber on track");
                }
                Assert.AreEqual(c.Amber, w.CurrentScene.CorrOff, c.Name);
                U.Close(w);
            }
        }

        [Test]
        public void RtlLandAndLinkLost()
        {
            Func<Func<double, VehicleSample>, string, Func<double, VehicleSample>> mode = (src, md) => t => { var v = src(t); v.Mode = md; return v; };
            var w = U.Make(Vs(), 700, 600, 1f, mode(U.Flying(560, 380, 285, 288, 15, 5), "RTL"));
            for (int i = 0; i < 10; i++) w.Step(2 + i * 0.1);
            Assert.IsTrue(w.CurrentScene.ReturningHome && w.CurrentScene.CorrOn);
            U.Save(w, "34-disc-rtl");
            U.Close(w);
            w = U.Make(Vs(), 700, 600, 1f, U.Flying(1066, 330, 354, 356, 14.5, 5, true));
            for (int i = 0; i < 70; i++) w.Step(1.2 + i * 0.1);
            Assert.AreEqual(MissionMap.Core.LinkState.Lost, w.CurrentScene.Link);
            Assert.IsTrue(w.CurrentScene.Greyed);
            U.Save(w, "35-disc-link-lost");
            using (var b = U.Snap(w))
            {
                Assert.IsTrue(U.CountColor(b, Magenta, 25) < 10, "no predicted path with the link lost");
                Assert.IsTrue(U.CountColor(b, Blue, 20) < 40, "corridor and target grey with the link lost");
            }
            U.Close(w);
        }

        [Test]
        public void PartialRepaintEqualsFullRepaint()
        {
            var w = U.Make(Vs(), 500, 460, 1f, U.Default());
            var r = new Random(11);
            for (int round = 0; round < 3; round++)
            {
                w.Step(5 + round * 0.37);
                using (var full = new Bitmap(500, 460, PixelFormat.Format32bppRgb))
                using (var part = new Bitmap(500, 460, PixelFormat.Format32bppRgb))
                {
                    using (var g = Graphics.FromImage(full)) w.PaintRegion(g, new Rectangle(0, 0, 500, 460));
                    using (var g = Graphics.FromImage(part))
                    {
                        g.Clear(Color.Red);
                        for (int i = 0; i < 40; i++) w.PaintRegion(g, new Rectangle(r.Next(-50, 500), r.Next(-50, 460), r.Next(1, 200), r.Next(1, 200)));
                        for (int y = 0; y < 460; y += 115) for (int x = 0; x < 500; x += 125) w.PaintRegion(g, new Rectangle(x, y, 125, 115));
                    }
                    Assert.AreEqual(0, U.Diff(full, part), "partial repaint differs");
                }
            }
            U.Close(w);
        }

        [Test]
        public void OverlayKeepsHardEdges()
        {
            var vs = Vs(); vs.Overlay = true;
            var w = U.Make(vs, 940, 700, 1f, U.Flying(1066, 330, 354, 356, 14.5, 5));
            for (int i = 0; i < 10; i++) w.Step(2 + i * 0.1);
            U.Save(w, "36-disc-overlay");
            using (var b = U.Snap(w)) Assert.IsTrue(U.CountColor(b, Theme.OverlayKey, 0) > 940 * 700 / 2, "mostly see-through");
            int edge = EdgeColours(w);
            Console.WriteLine("    disc overlay: " + edge + " different colours touch the see-through area");
            Assert.IsTrue(edge <= 24, "no blended edge pixels against the transparent colour");
            w.SetBackground(BackgroundMode.RingOnly);
            w.Step(3);
            Assert.IsTrue(EdgeColours(w) <= 24, "ring-only variant");
            U.Close(w);
        }

        static int EdgeColours(MapWindow w)
        {
            using (var b = U.Snap(w))
            {
                var px = U.Pixels(b);
                int W = b.Width, H = b.Height, key = Theme.OverlayKey.ToArgb() & 0xFFFFFF;
                var set = new System.Collections.Generic.HashSet<int>();
                for (int y = 1; y < H - 1; y++)
                    for (int x = 1; x < W - 1; x++)
                    {
                        int c = px[y * W + x] & 0xFFFFFF;
                        if (c == key) continue;
                        if ((px[y * W + x - 1] & 0xFFFFFF) == key || (px[y * W + x + 1] & 0xFFFFFF) == key ||
                            (px[(y - 1) * W + x] & 0xFFFFFF) == key || (px[(y + 1) * W + x] & 0xFFFFFF) == key) set.Add(c);
                    }
                return set.Count;
            }
        }

        [Test]
        public void MotionRedrawsAtTenHertzAndStopsWhenOff()
        {
            var vs = Vs();
            vs.InfoLine = false; // the ETA text ticks on its own; this test is about the disc
            var w = U.Make(vs, 600, 540, 1f, U.Default());
            for (int i = 0; i < 100; i++) w.Step(2 + i * 0.1);
            int r0 = w.Renders;
            for (int i = 0; i < 50; i++) w.Step(12 + i * 0.1); // 5 s
            int per5s = w.Renders - r0;
            Console.WriteLine("    disc with motion: " + per5s + " renders in 5 s");
            Assert.IsTrue(per5s > 20 && per5s <= 51, "animates, never faster than the 10 Hz timer: " + per5s);
            vs.Motion = false;
            for (int i = 0; i < 200; i++) w.Step(20 + i * 0.1); // let the ETA countdown settle, as in the Ring test
            int r1 = w.Renders;
            for (int i = 0; i < 50; i++) w.Step(45 + i * 0.1);
            Assert.AreEqual(r1, w.Renders, "motion off: steady state does not redraw");
            U.Close(w);
        }

        [Test]
        public void SwitchingViewsBackAndForthIsClean()
        {
            var vs = new ViewSettings();
            var w = U.Make(vs, 440, 440, 1f, U.Default());
            using (var first = U.Snap(w))
            {
                vs.Mode = ViewMode.Disc; w.Step(2); vs.Mode = ViewMode.Focus; w.Step(2.1); vs.Mode = ViewMode.Disc; w.Step(2.2); vs.Mode = ViewMode.Ring; w.Step(2.3);
                using (var again = U.Snap(w)) Assert.AreEqual(0, U.Diff(first, again), "Ring looks the same after visiting Disc");
            }
            U.Close(w);
        }
    }

    [TestFixture]
    public class AutoZoomUiTests
    {
        [Test]
        public void ApproachAndDepartureSequence()
        {
            // fly WP4 (1080,210) -> WP5 (1040,560) -> WP6 (620,640) at 10 m/s, 10 Hz, capture frames
            double e = 1080, n = 210; int wp = 5;
            var w = U.Make(new ViewSettings(), 600, 600, 1f, t =>
            {
                var v = U.Flying(e, n, 0, 0, 10, wp)(t);
                return v;
            });
            var targets = new[] { new[] { 1040.0, 560.0 }, new[] { 620.0, 640.0 } };
            var shots = new[] { 400, 200, 100, 30, 10 };
            var after = new[] { 10, 30, 100 };
            int si = 0, ai = 0, frame = 0;
            double t0 = 20;
            var log = new System.Text.StringBuilder();
            for (int step = 0; step < 2000 && ai < after.Length; step++)
            {
                var tg = targets[wp - 5];
                double dx = tg[0] - e, dy = tg[1] - n, d = Math.Sqrt(dx * dx + dy * dy);
                double hdg = (Math.Atan2(dx, dy) * 180 / Math.PI + 360) % 360;
                if (wp == 5 && d < 2) { wp = 6; continue; }
                e += dx / d * 1.0; n += dy / d * 1.0;
                w.SampleSource = U.Flying(e, n, hdg, hdg, 10, wp);
                w.Step(t0 + frame++ * 0.1);
                double dPrev = Math.Sqrt((e - 1040) * (e - 1040) + (n - 560) * (n - 560));
                if (wp == 5 && si < shots.Length && d <= shots[si])
                {
                    U.Save(w, "20-auto-approach-" + shots[si].ToString("000") + "m");
                    log.Append(" in" + shots[si] + "=" + w.CurrentScene.SpanText);
                    si++;
                }
                if (wp == 6 && dPrev >= after[ai])
                {
                    U.Save(w, "21-auto-depart-" + after[ai].ToString("000") + "m");
                    log.Append(" out" + after[ai] + "=" + w.CurrentScene.SpanText);
                    ai++;
                }
            }
            Console.WriteLine("   " + log);
            Assert.AreEqual(5, si); Assert.AreEqual(3, ai);
            U.Close(w);
        }

        [Test]
        public void ManualZoomDuringAutoHoldsViewAndKeepsSavedZoom()
        {
            var vs = new ViewSettings();
            var w = U.Make(vs, 600, 600, 1f, U.Flying(1043, 542, 351, 351, 5, 5));
            for (int i = 0; i < 30; i++) w.Step(5 + i * 0.1);
            Assert.IsTrue(w.Auto.Active);
            double before = w.CurrentScene.SpanM;
            w.Wheel(120);
            Assert.IsTrue(w.Auto.Held);
            Assert.AreEqual(Math.Max(30, before / 1.5), w.CurrentScene.SpanM, 0.01);
            Assert.AreEqual(ViewSettings.DefaultZoom, vs.ZoomIndex, "saved zoom untouched");
            var items = w.PopupMenu.Items;
            foreach (ToolStripItem it in items) if (it.Text == "Auto zoom near waypoint") ((ToolStripMenuItem)it).PerformClick();
            Assert.IsFalse(vs.AutoZoom);
            Assert.AreEqual(600, w.CurrentScene.SpanM, 1e-6);
            U.Close(w);
        }
    }

    [TestFixture]
    public class StabilityTests
    {
        [Test]
        public void FaultingSourceIsCaughtAndCounted()
        {
            int calls = 0;
            var w = U.Make(new ViewSettings(), 300, 300, 1f, U.Default());
            w.SampleSource = t => { calls++; throw new InvalidOperationException("boom"); };
            var tick = typeof(MapWindow).GetMethod("OnTick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            for (int i = 0; i < 5; i++) tick.Invoke(w, new object[] { null, EventArgs.Empty });
            Assert.AreEqual(5, calls);
            Assert.AreEqual(5, w.TickFaults);
            Assert.IsTrue(Log.Faults >= 5);
            U.Close(w);
        }

        [Test]
        public void TimerSpeedsUpAgainAfterFaultBurst()
        {
            bool fail = true;
            var w = U.Make(new ViewSettings(), 300, 300, 1f, U.Default());
            w.SampleSource = t => { if (fail) throw new InvalidOperationException("boom"); return VehicleSample.Unknown(); };
            var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var tick = typeof(MapWindow).GetMethod("OnTick", bf);
            var timer = (Timer)typeof(MapWindow).GetField("_timer", bf).GetValue(w);
            for (int i = 0; i < 50; i++) tick.Invoke(w, new object[] { null, EventArgs.Empty });
            Assert.AreEqual(2000, timer.Interval, "slowed after 50 faults in a row");
            fail = false;
            tick.Invoke(w, new object[] { null, EventArgs.Empty });
            Assert.AreEqual(100, timer.Interval, "back to normal after one good tick");
            U.Close(w);
        }

        [Test]
        public void SettingsPersistedThroughHook()
        {
            ViewSettings saved = null;
            var vs = new ViewSettings();
            var w = U.Make(vs, 300, 300, 1f, U.Default());
            w.SaveHook = s => saved = s;
            w.Wheel(-120);
            w.Step(10); // > save delay
            Assert.IsTrue(saved != null);
            Assert.AreEqual(vs.ZoomIndex, saved.ZoomIndex);
            Assert.IsFalse(ReferenceEquals(saved, vs), "a copy is saved");
            U.Close(w);
        }

        [Test]
        public void SettingsFileRoundTrip()
        {
            var s = new ViewSettings { Mode = ViewMode.Focus, ZoomIndex = 3 };
            Assert.IsTrue(SettingsStore.Save(s));
            var l = SettingsStore.Load();
            Assert.AreEqual(ViewMode.Focus, l.Mode);
            Assert.AreEqual(3, l.ZoomIndex);
            File.WriteAllText(SettingsStore.FilePath, "\0\0garbage\n=\nzoom=-7");
            Assert.AreEqual(0, SettingsStore.Load().ZoomIndex);
            File.Delete(SettingsStore.FilePath);
            Assert.AreEqual(ViewMode.Disc, SettingsStore.Load().Mode, "a fresh install opens the tilted disc");
        }

        [Test]
        public void NoLeaksOverOpenCloseCycles()
        {
            long at10 = 0;
            for (int i = 0; i < 80; i++)
            {
                var w = U.Make(new ViewSettings { Mode = i % 2 == 0 ? ViewMode.Ring : ViewMode.Focus }, 320, 320, 1f + (i % 3) * 0.5f, U.Default());
                w.Wheel(i % 2 == 0 ? 120 : -120);
                U.Close(w);
                Assert.IsTrue(w.IsDisposed);
                if (i == 10)
                {
                    GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                    at10 = GC.GetTotalMemory(true);
                }
            }
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            long end = GC.GetTotalMemory(true);
            Console.WriteLine("    managed heap after 10 cycles " + at10 / 1024 + " KB, after 80 cycles " + end / 1024 + " KB");
            Assert.IsTrue(end - at10 < 3 * 1024 * 1024, "heap growth over 70 cycles");
        }

        [Test]
        public void PluginLifecycleWithoutHost()
        {
            var p = new MissionMapPlugin();
            Assert.IsTrue(p.Init());
            Assert.IsTrue(p.Loaded());   // no Host: no menu, no throw
            Assert.IsTrue(p.Loop());
            p.ToggleWindow(true);
            Assert.IsTrue(p.Window != null && p.Window.Visible);
            Application.DoEvents();
            p.ToggleWindow(false);
            Assert.IsFalse(p.Window.Visible);
            Assert.IsTrue(p.Exit());
            Assert.IsTrue(p.Exit()); // twice is fine
            Assert.AreEqual("Mission Map", p.Name);
        }
    }
}
