using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MissionMap.Core;
using MissionMap.Plugin;
using NUnit.Framework;
using LinkState = MissionMap.Core.LinkState;

namespace MissionMap.Plugin.Tests
{
    /// <summary>Scenes and bitmaps for the design tests, without a window (Windows limits windows to the screen size).</summary>
    internal static class D
    {
        public static readonly MapDesign[] New = { MapDesign.Blob, MapDesign.BlobPro, MapDesign.Toy, MapDesign.Zero };
        public static readonly BackgroundMode[] Backs = { BackgroundMode.Solid, BackgroundMode.Transparent, BackgroundMode.RingOnly };

        public sealed class State
        {
            public string Name;
            public double E = 1070, N = 340, Hdg = 340, Crs = 350, Gs = 14.5, Wp = 5, Now = 5;
            public string Mode;
            public LinkState Link = LinkState.Live;
            public bool LinkBack, Armed = true, Gps = true, Mission = true;
            public int Zoom = 6, Hints = 2;
            public bool AutoZoom, Info = true, NorthUp, Buttons = true;
        }

        public static State[] States()
        {
            return new[]
            {
                new State { Name = "cruise" }, new State { Name = "on target", E = 1066, N = 330, Hdg = 354, Crs = 355 }, new State { Name = "side wind", Hdg = 325, Crs = 28, Gs = 9 },
                new State { Name = "backwards", N = 390, Hdg = 172, Crs = 354 }, new State { Name = "hover", Gs = 0.1 }, new State { Name = "target off the map", N = 300, Hdg = 300, Crs = 310, Zoom = 3 },
                new State { Name = "arrival", E = 1042, N = 542, Hdg = 354, Crs = 355, Gs = 5, AutoZoom = true, Now = 0.4 }, new State { Name = "last waypoint", E = 430, N = 575, Hdg = 252, Crs = 250, Wp = 7 },
                new State { Name = "RTL", E = 420, N = 380, Hdg = 215, Crs = 222, Zoom = 7, Mode = "RTL" }, new State { Name = "LAND", Gs = 1.6, Mode = "LAND" }, new State { Name = "on the ground", E = 6, N = 4, Hdg = 30, Gs = 0, Wp = 1, Armed = false },
                new State { Name = "link weak", Link = LinkState.Stale }, new State { Name = "link lost", Link = LinkState.Lost }, new State { Name = "link back", LinkBack = true },
                new State { Name = "no mission", Mission = false }, new State { Name = "no gps", Gps = false }, new State { Name = "no heading", Hdg = double.NaN },
                new State { Name = "no data", Link = LinkState.NoData, Gps = false, Mission = false, Hdg = double.NaN },
                new State { Name = "north up", Hdg = 305, Crs = 318, NorthUp = true }, new State { Name = "zoom far, all hints", E = 620, N = 380, Hdg = 70, Crs = 74, Zoom = 8, Hints = ViewSettings.HintsAll, Wp = 4 },
                new State { Name = "zoom close, all hints", E = 700, N = 180, Hdg = 135, Crs = 140, Zoom = 0, Hints = ViewSettings.HintsAll, Wp = 3 }, new State { Name = "no info line, no button", Info = false, Buttons = false },
            };
        }

        public static Scene Build(State q, int w, int h, float k, RawMissionItem[] mission = null)
        {
            var items = mission ?? U.Design();
            var m = new Mission(); m.Update(items, q.Mission ? items.Length : 0);
            var v = U.Flying(q.E, q.N, q.Hdg, q.Crs, q.Gs, (int)q.Wp)(1);
            v.Armed = q.Armed; v.Mode = q.Mode; v.HomeLat = v.HomeLon = double.NaN;
            if (!q.Gps) v.Lat = v.Lon = double.NaN;
            var f = new FrameInput { Vehicle = v, HeadingDeg = q.Hdg, CourseDeg = q.Crs, GroundSpeed = q.Gs, CourseVisible = q.Gs > 1 && q.Link != LinkState.Lost, Link = q.Link, LinkBack = q.LinkBack };
            var vs = new ViewSettings { ZoomIndex = q.Zoom, Hints = q.Hints, AutoZoom = q.AutoZoom, InfoLine = q.Info, Orient = q.NorthUp ? MapOrientation.NorthUp : MapOrientation.TrackUp };
            var s = new Scene { ButtonsVisible = q.Buttons }; var b = new SceneBuilder();
            for (int i = 12; i >= 0; i--) { f.NowSec = q.Now - i * 0.1; b.Build(s, m, ref f, vs, w, h, k); }
            return s;
        }

        public static Bitmap Draw(DesignView v, Scene s)
        {
            var b = new Bitmap(s.W, s.H, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(b)) v.Draw(g, s);
            return b;
        }

        /// <summary>A new seed every run (printed); MM_SEED repeats a run.</summary>
        public static Random Rnd()
        {
            int seed;
            if (!int.TryParse(Environment.GetEnvironmentVariable("MM_SEED"), out seed)) seed = Environment.TickCount;
            Console.WriteLine("    seed " + seed);
            return new Random(seed);
        }

        public static object Private(DesignView v, string field) { return typeof(DesignView).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(v); }
    }

    /// <summary>What the pictures of the four designs must always fulfil.</summary>
    [TestFixture]
    public class DesignPictureTests
    {
        /// <summary>Every state, background, size and scale: no error, every pixel solid; over video only flat colours (a mixed pixel would stay as a dark rim on Windows).</summary>
        static void Check(IEnumerable<D.State> states, int w, int h, float k)
        {
            int pictures = 0, most = 0;
            foreach (var d in D.New)
                foreach (var bg in D.Backs)
                    using (var v = DesignView.Create(d, bg))
                        foreach (var q in states)
                        {
                            string what = d + ", " + bg + ", " + q.Name + ", " + w + "x" + h + " @" + k;
                            using (var b = D.Draw(v, D.Build(q, w, h, k)))
                            {
                                var px = U.Pixels(b); var colours = new HashSet<int>(); int key = Theme.OverlayKey.ToArgb(), clear = 0, last = 0;
                                foreach (int p in px)
                                {
                                    if ((p >> 24 & 255) != 255) Assert.IsTrue(false, what + ": a pixel is not solid");
                                    if (p == key) clear++;
                                    if (p != last && bg != BackgroundMode.Solid) { colours.Add(p); last = p; }
                                }
                                if (bg == BackgroundMode.Solid) Assert.AreEqual(0, clear, what + ": see-through colour in the solid window");
                                else
                                {
                                    Assert.IsTrue(colours.Count <= 24, what + ": " + colours.Count + " colours, some edge is mixed");
                                    Assert.IsTrue(clear > px.Length / (bg == BackgroundMode.Transparent ? 3 : 20), what + ": video is visible: " + clear);
                                    most = Math.Max(most, colours.Count);
                                }
                            }
                            pictures++;
                        }
            Console.WriteLine("    " + pictures + " pictures " + w + "x" + h + " @" + k + ", at most " + most + " colours over video (limit 24)");
        }

        [Test] public void AllStatesTinyWindow() { Check(D.States(), 200, 200, 1f); }
        [Test] public void AllStatesNormalWindow() { Check(D.States(), 420, 420, 1f); }
        [Test] public void AllStatesTallWindow() { Check(D.States(), 260, 620, 1.5f); }
        [Test] public void AllStatesWideWindowScale2() { Check(D.States(), 900, 480, 2f); }
        [Test] public void AllStatesFullHd() { Check(D.States().Where((q, i) => i % 4 == 0), 1920, 1080, 1.5f); }
        [Test] public void FourK() { Check(D.States().Take(2), 3840, 2160, 2.2f); }

        [Test]
        public void HostileWindowSizesDoNotThrow()
        {
            foreach (var d in D.New)
                using (var v = DesignView.Create(d, BackgroundMode.Transparent))
                    foreach (var z in new[] { new Size(1, 1), new Size(39, 500), new Size(41, 41), new Size(60, 700), new Size(700, 60), new Size(120, 90) })
                        foreach (var q in D.States()) using (D.Draw(v, D.Build(q, z.Width, z.Height, 1f))) { }
        }

        [Test]
        public void SameStateSamePictureAfterOtherStates()
        {
            foreach (var d in D.New)
                foreach (var bg in D.Backs)
                    using (var v = DesignView.Create(d, bg))
                    {
                        var s = D.Build(D.States()[0], 480, 440, 1f);
                        using (var first = D.Draw(v, s))
                        {
                            foreach (var q in D.States()) using (D.Draw(v, D.Build(q, 300, 380, 1.3f))) { }
                            using (var again = D.Draw(v, s)) Assert.AreEqual(0, U.Diff(first, again), d + " " + bg);
                            // same window size, link lost and back: also the cached background must follow
                            var lost = D.Build(D.States().Single(q => q.Name == "link lost"), 480, 440, 1f);
                            using (var fresh = DesignView.Create(d, bg)) using (var a = D.Draw(fresh, lost)) using (var b = D.Draw(v, lost)) Assert.AreEqual(0, U.Diff(a, b), d + " " + bg + ": link lost");
                            using (var again = D.Draw(v, s)) Assert.AreEqual(0, U.Diff(first, again), d + " " + bg + ": link back");
                        }
                    }
        }

        [Test]
        public void LinkColoursAreOnlyForTheLink()
        {
            var pill = new[] { Color.FromArgb(255, 80, 70), Color.FromArgb(255, 210, 60), Color.FromArgb(90, 220, 120) }; // lost, weak, back
            foreach (var d in D.New)
                foreach (var q in D.States())
                    using (var v = DesignView.Create(d, BackgroundMode.Transparent)) // flat colours: exact counts
                    using (var b = D.Draw(v, D.Build(q, 480, 440, 1f)))
                        for (int c = 0; c < 3; c++)
                        {
                            bool expected = c == 0 ? q.Link == LinkState.Lost : c == 1 ? q.Link == LinkState.Stale : q.LinkBack;
                            Assert.AreEqual(expected, U.CountColor(b, pill[c], 0) > 20, d + " " + q.Name + ": link colour " + c);
                        }
        }

        [Test]
        public void NumbersOverVideoStandOnSolidPlates()
        {
            int key = Theme.OverlayKey.ToArgb();
            foreach (var d in D.New)
                using (var v = DesignView.Create(d, BackgroundMode.Transparent))
                {
                    var s = D.Build(D.States()[2], 700, 640, 1f);
                    using (var b = D.Draw(v, s))
                    {
                        var box = ((RectangleF[])D.Private(v, "_taken")).Take(2).ToList(); // nose and target numbers
                        for (int i = 0; i < 2; i++) box[i] = RectangleF.Inflate(box[i], -12, -4);
                        box.Add(new RectangleF(s.W / 2f - 100, Layout.InfoLineY - 14, 200, 28)); // top line
                        foreach (var a in box)
                            for (int y = (int)a.Top; y < a.Bottom; y++) for (int x = (int)a.Left; x < a.Right; x++)
                                if (b.GetPixel(x, y).ToArgb() == key) Assert.IsTrue(false, d + ": video shows through a number at " + x + "," + y);
                    }
                }
        }

        [Test]
        public void OldLinkTurnsTheTargetGrey()
        {
            foreach (var d in D.New)
                using (var v = DesignView.Create(d, BackgroundMode.Transparent))
                {
                    var st = D.States();
                    using (var b = D.Draw(v, D.Build(st[0], 480, 440, 1f))) Assert.IsTrue(U.CountColor(b, v.GoalC, 0) > 500 && U.CountColor(b, v.TrajC, 0) > 100, d + ": colours while live");
                    foreach (var q in st.Where(x => x.Link == LinkState.Stale || x.Link == LinkState.Lost))
                        using (var b = D.Draw(v, D.Build(q, 480, 440, 1f))) Assert.IsTrue(U.CountColor(b, v.GoalC, 0) == 0 && U.CountColor(b, v.TrajC, 0) == 0, d + " " + q.Name + ": no live colours");
                }
        }

        // ---------------------------------------------------------------- directions, read back from the picture

        /// <summary>Mean direction (degrees clockwise from up) of the pixels of one colour between two distances from the centre (the rim of Blob is not a circle).</summary>
        static double Direction(int[] px, Scene s, Color c, Func<double, float> r0, Func<double, float> r1, out int n)
        {
            double sx = 0, sy = 0; n = 0; int want = c.ToArgb();
            for (int y = 0; y < s.H; y++)
                for (int x = 0; x < s.W; x++)
                {
                    if (px[y * s.W + x] != want) continue;
                    double dx = x + 0.5 - s.Cx, dy = y + 0.5 - s.Cy, r = Math.Sqrt(dx * dx + dy * dy);
                    double at = Math.Atan2(dx, -dy) * 180 / Math.PI;
                    if (r < r0(at) || r > r1(at)) continue;
                    sx += dx / r; sy += dy / r; n++;
                }
            return Math.Atan2(sx, -sy) * 180 / Math.PI;
        }

        [Test]
        public void DirectionsInThePictureAreRight()
        {
            var r = D.Rnd();
            double worstNose = 0, worstTarget = 0, worstLine = 0, worstPath = 0;
            for (int i = 0; i < 60; i++)
            {
                double nose = r.Next(360), target = nose + 40 + r.Next(280), course;
                do course = r.Next(360); while (Math.Abs(Geo.DiffDeg(course, target)) < 30 || Math.Abs(Geo.DiffDeg(course, nose)) < 12);
                double a = target * Math.PI / 180;
                var mission = new[] { U.Wp(1, 250 * Math.Sin(a), 250 * Math.Cos(a)) }; // one waypoint, no home: nothing else on the rim
                bool north = i % 2 == 1; double rot = north ? 0 : -nose;
                var s = D.Build(new D.State { E = 0, N = 0, Hdg = nose, Crs = course, Wp = 1, Zoom = 6, NorthUp = north, Info = false, Buttons = false }, 760, 760, 1f, mission);
                foreach (var d in D.New)
                    using (var v = DesignView.Create(d, BackgroundMode.Transparent)) // flat colours
                    using (var b = D.Draw(v, s))
                    {
                        string what = d + " nose " + nose + " target " + target % 360 + " course " + course + (north ? " north up" : " heading up");
                        var px = U.Pixels(b); int n;
                        double e = Math.Abs(Geo.DiffDeg(Direction(px, s, v.NoseC, x => v.ArcR(s, x) - 1, x => v.ArcR(s, x) + 1, out n), nose + rot));
                        Assert.IsTrue(n > 20 && e <= 1.5, what + ": nose mark off by " + e + " (" + n + " px)"); worstNose = Math.Max(worstNose, e);
                        e = Math.Abs(Geo.DiffDeg(Direction(px, s, v.GoalC, x => v.ArcR(s, x) - 1, x => v.ArcR(s, x) + 1, out n), target + rot));
                        Assert.IsTrue(n > 10 && e <= 1.5, what + ": target mark off by " + e + " (" + n + " px)"); worstTarget = Math.Max(worstTarget, e);
                        e = Math.Abs(Geo.DiffDeg(Direction(px, s, v.GoalC, x => 60, x => s.R * 0.62f, out n), target + rot));
                        Assert.IsTrue(n > 500 && e <= 1.5, what + ": way to the target off by " + e); worstLine = Math.Max(worstLine, e);
                        e = Math.Abs(Geo.DiffDeg(Direction(px, s, v.TrajC, x => 60, x => s.R, out n), course + rot));
                        Assert.IsTrue(n > 200 && e <= 1.5, what + ": trajectory off by " + e); worstPath = Math.Max(worstPath, e);
                    }
            }
            Console.WriteLine(string.Format("    worst error over 240 pictures: nose {0:0.00}, target mark {1:0.00}, way {2:0.00}, trajectory {3:0.00} degrees (limit 1.5)", worstNose, worstTarget, worstLine, worstPath));
        }

        [Test]
        public void WaypointIsDrawnWhereItIs()
        {
            var r = D.Rnd();
            for (int i = 0; i < 25; i++)
            {
                double a = r.NextDouble() * 2 * Math.PI, dist = 150 + r.Next(150);
                var s = D.Build(new D.State { E = 0, N = 0, Hdg = r.Next(360), Gs = 0, Wp = 1, Zoom = 6, Info = false, Buttons = false }, 700, 700, 1f, new[] { U.Wp(1, dist * Math.Sin(a), dist * Math.Cos(a)) });
                double sa = a + s.RotDeg * Math.PI / 180, px = dist / 1000 * 2 * s.R; // view 1000 m wide
                float x = s.Cx + (float)(Math.Sin(sa) * px), y = s.Cy - (float)(Math.Cos(sa) * px);
                Assert.IsTrue(s.DotCount == 1 && Math.Abs(s.Dots[0].X - x) < 1.5 && Math.Abs(s.Dots[0].Y - y) < 1.5, "scene position");
                foreach (var d in D.New)
                    using (var v = DesignView.Create(d, BackgroundMode.Transparent))
                    using (var b = D.Draw(v, s))
                    {
                        int ring = 0; // the edge of the target must be in its colour all round
                        float rr = d == MapDesign.Toy ? 25 : 23;
                        for (int t = 0; t < 36; t++) if (b.GetPixel((int)(x + rr * Math.Sin(t * 0.1745)), (int)(y + rr * Math.Cos(t * 0.1745))).ToArgb() == v.GoalC.ToArgb()) ring++;
                        Assert.IsTrue(ring >= 26, d + ": target circle at the waypoint, " + ring + " of 36 points");
                    }
            }
        }

        [Test]
        public void NumbersOnTheRimNeverOverlap()
        {
            foreach (var d in D.New)
                foreach (int size in new[] { 420, 700 })
                    using (var v = DesignView.Create(d, BackgroundMode.Solid))
                        foreach (bool north in new[] { false, true })
                            for (int off = 0; off < 360; off += 3)
                            {
                                double a = (77 + off) * Math.PI / 180;
                                var s = D.Build(new D.State { E = 0, N = 0, Hdg = 77, Wp = 1, NorthUp = north }, size, size, 1f, new[] { U.Wp(1, 250 * Math.Sin(a), 250 * Math.Cos(a)) });
                                using (D.Draw(v, s)) { }
                                var box = (RectangleF[])D.Private(v, "_taken");
                                Assert.IsTrue((int)D.Private(v, "_takenCount") >= 2 && box[0].Width > 20 && box[1].Width > 20, "both numbers are drawn");
                                box[0].Inflate(-2.6f, -2.6f); // the numbers themselves, without the edge around them
                                Assert.IsFalse(box[0].IntersectsWith(box[1]), d + " " + size + (north ? " north up" : "") + ": numbers overlap at " + off);
                                Assert.IsTrue(box[0].Left >= 0 && box[0].Right <= size && box[1].Left >= 0 && box[1].Right <= size, d + ": numbers inside the window at " + off);
                            }
        }
    }

    /// <summary>The menu, the settings and the window around the designs.</summary>
    [TestFixture]
    public class DesignSwitchTests
    {
        static readonly string[] Names = { "Original (disc, ring, focus)", "Blob", "Blob Pro", "Toy", "Zero" };

        static ToolStripMenuItem Item(MapWindow w, string text)
        {
            var it = w.PopupMenu.Items.OfType<ToolStripMenuItem>().SingleOrDefault(i => i.Text == text);
            Assert.IsTrue(it != null, "menu item: " + text);
            return it;
        }

        [Test]
        public void MenuPicksTheDesignAndShowsIt()
        {
            var vs = new ViewSettings { Mode = ViewMode.Focus, AutoZoom = false };
            var w = U.Make(vs, 480, 440, 1f, U.Default());
            var type = new[] { null, typeof(BlobDesign), typeof(BlobDesign), typeof(ToyDesign), typeof(ZeroDesign) };
            using (var original = U.Snap(w))
            {
                var seen = new List<Bitmap>();
                foreach (int i in new[] { 1, 2, 3, 4, 0, 3, 0 })
                {
                    int renders = w.Renders;
                    Item(w, Names[i]).PerformClick();
                    Assert.AreEqual((MapDesign)i, vs.Design);
                    Assert.IsTrue(w.Renders > renders, "changes at once");
                    Assert.IsTrue(i == 0 ? w.CurrentDesign == null : w.CurrentDesign.GetType() == type[i], Names[i]);
                    w.SyncMenu();
                    for (int n = 0; n < 5; n++) Assert.AreEqual(n == i, Item(w, Names[n]).Checked, "tick of " + Names[n]);
                    foreach (var t in new[] { "Tilted disc (tape, corridor)", "Compass ring", "Focus (next legs)", "Motion (flowing corridor, pulse)" })
                        Assert.AreEqual(i == 0, Item(w, t).Enabled, t + " with " + Names[i]);
                    foreach (var t in new[] { "Track-up", "North-up", "Next 2 waypoints", "Zoom in (wheel up)", "Auto zoom near waypoint", "Solid", "Transparent (over video)", "Full screen (double-click)", "Close" })
                        Assert.IsTrue(Item(w, t).Enabled, t + " with " + Names[i]);
                    Assert.AreEqual(ViewMode.Focus, vs.Mode, "the old view is kept");
                    var b = U.Snap(w);
                    if (i == 0) Assert.AreEqual(0, U.Diff(original, b), "back to exactly the old picture");
                    else foreach (var o in seen.Take(4)) if (seen.Count < 4) Assert.IsTrue(U.Diff(o, b) > 2000, Names[i] + " looks different from the others");
                    seen.Add(b);
                }
                seen.ForEach(b => b.Dispose());
            }
            Assert.AreEqual(0, w.InputFaults);
            U.Close(w);
        }

        [Test]
        public void SavedAndReopened()
        {
            foreach (MapDesign d in Enum.GetValues(typeof(MapDesign)))
            {
                string file = null;
                var w = U.Make(new ViewSettings { Mode = ViewMode.Disc }, 420, 420, 1f, U.Default());
                w.SaveHook = s => file = s.Serialize();
                Item(w, Names[(int)d]).PerformClick();
                w.Step(10); w.Step(20);
                Assert.IsTrue(file != null && file.Contains("design="), "saved without closing");
                U.Close(w);
                var w2 = U.Make(ViewSettings.Parse(file), 420, 420, 1f, U.Default());
                Assert.AreEqual(d, w2.Settings.Design);
                Assert.AreEqual(d == MapDesign.Original, w2.CurrentDesign == null);
                Assert.AreEqual(d == MapDesign.Original ? ViewMode.Disc : ViewMode.Ring, w2.CurrentScene.Mode);
                U.Close(w2);
            }
        }

        [Test]
        public void EveryDesignWithEveryBackgroundInTheWindow()
        {
            var w = U.Make(new ViewSettings { AutoZoom = false }, 460, 440, 1f, U.Default());
            foreach (MapDesign d in Enum.GetValues(typeof(MapDesign)))
                foreach (var bg in D.Backs)
                {
                    w.SetDesign(d); w.SetBackground(bg);
                    Assert.AreEqual(bg != BackgroundMode.Solid, w.TransparencyKey.ToArgb() == Theme.OverlayKey.ToArgb(), d + " " + bg);
                    using (var b = U.Snap(w))
                    {
                        bool corner = b.GetPixel(2, 2).ToArgb() == Theme.OverlayKey.ToArgb();
                        Assert.AreEqual(bg != BackgroundMode.Solid, corner, d + " " + bg + ": video in the corner");
                        if (d != MapDesign.Original) Assert.AreEqual(bg, w.CurrentDesign.Mode);
                    }
                }
            U.Close(w);
        }

        [Test]
        public void SwitchingInFlightKeepsTheFlightState()
        {
            Func<string, bool, Func<double, VehicleSample>> src = (mode, frozen) => t => { var v = U.Flying(560, 380, 285, 288, 15, 5, frozen)(t); v.Mode = mode; return v; };
            foreach (var c in new[] { new { Mode = "RTL", Frozen = false }, new { Mode = "LAND", Frozen = false }, new { Mode = "Auto", Frozen = true } })
            {
                var w = U.Make(new ViewSettings { AutoZoom = false }, 500, 460, 1f, src(c.Mode, c.Frozen));
                double now = 2; for (int i = 0; i < 80; i++) { w.Step(now); now += 0.1; }
                foreach (MapDesign d in Enum.GetValues(typeof(MapDesign)))
                {
                    w.SetDesign(d); w.Step(now += 0.1);
                    var s = w.CurrentScene;
                    Assert.AreEqual(c.Mode == "RTL", s.ReturningHome, d + " " + c.Mode);
                    Assert.AreEqual(c.Mode == "LAND", s.Landing, d + " " + c.Mode);
                    Assert.AreEqual(c.Frozen ? LinkState.Lost : LinkState.Live, s.Link, d + " " + c.Mode);
                    if (c.Frozen && d != MapDesign.Original) using (var b = U.Snap(w)) Assert.IsTrue(U.CountColor(b, Color.FromArgb(255, 80, 70), 4) > 20, d + ": NO LINK is visible");
                }
                U.Close(w);
            }
        }

        [Test]
        public void ZoomOrientationHintsAndFullScreenWork()
        {
            foreach (var d in D.New)
            {
                var vs = new ViewSettings { Design = d, AutoZoom = false };
                var w = U.Make(vs, 460, 440, 1f, U.Default());
                int z = vs.ZoomIndex; w.Wheel(-120); Assert.AreEqual(z + 1, vs.ZoomIndex, d + ": wheel"); w.Wheel(120);
                using (var a = U.Snap(w)) { Item(w, "North-up").PerformClick(); using (var b = U.Snap(w)) Assert.IsTrue(U.Diff(a, b) > 1000, d + ": north up"); }
                Item(w, "Track-up").PerformClick();
                using (var a = U.Snap(w)) { Item(w, "Next 1 waypoint").PerformClick(); using (var b = U.Snap(w)) Assert.IsTrue(U.Diff(a, b) > 50, d + ": hints"); }
                using (var a = U.Snap(w)) { Item(w, "Info line (WP, bearing, distance, ETA)").PerformClick(); using (var b = U.Snap(w)) Assert.IsTrue(U.Diff(a, b) > 1000, d + ": info line"); }
                var before = w.Bounds;
                w.ToggleFullScreen(); w.Step(9);
                using (var b = U.Snap(w)) Assert.AreEqual(w.ClientSize.Width, b.Width, d + ": full screen");
                w.SetDesign(MapDesign.Original); w.SetDesign(d);
                w.ToggleFullScreen(); w.Step(9.1);
                Assert.AreEqual(before, w.Bounds, d + ": back from full screen");
                Assert.AreEqual(WindowHit.HTCLIENT, w.NcHitTest(new Point((int)w.CurrentScene.MenuBtn.X, (int)w.CurrentScene.MenuBtn.Y)), d + ": menu button");
                Assert.AreEqual(WindowHit.HTBOTTOMRIGHT, w.NcHitTest(new Point(458, 438)), d + ": resize corner");
                U.Close(w);
            }
        }

        [Test]
        public void PartialRepaintEqualsFullRepaint()
        {
            var r = D.Rnd();
            foreach (var d in D.New)
            {
                var w = U.Make(new ViewSettings { Design = d }, 440, 440, 1f, U.Default());
                using (var full = new Bitmap(440, 440, PixelFormat.Format32bppRgb))
                using (var part = new Bitmap(440, 440, PixelFormat.Format32bppRgb))
                {
                    using (var g = Graphics.FromImage(full)) w.PaintRegion(g, new Rectangle(0, 0, 440, 440));
                    using (var g = Graphics.FromImage(part))
                    {
                        g.Clear(Color.Red);
                        for (int i = 0; i < 30; i++) w.PaintRegion(g, new Rectangle(r.Next(-50, 440), r.Next(-50, 440), r.Next(1, 200), r.Next(1, 200)));
                        for (int y = 0; y < 440; y += 110) for (int x = 0; x < 440; x += 110) w.PaintRegion(g, new Rectangle(x, y, 110, 110));
                    }
                    Assert.AreEqual(0, U.Diff(full, part), d.ToString());
                }
                U.Close(w);
            }
        }

        [Test]
        public void MenuFitsOrScrollsOnASmallScreen()
        {
            var w = U.Make(new ViewSettings(), 420, 420, 1f, U.Default());
            int h = w.PopupMenu.GetPreferredSize(Size.Empty).Height, screen = Screen.PrimaryScreen.WorkingArea.Height;
            Console.WriteLine("    menu " + h + " px high, screen " + screen + " px");
            Assert.IsTrue(w.PopupMenu.AutoSize && w.PopupMenu.Items.OfType<ToolStripMenuItem>().First().Text == Names[0], "the design section is on top, always reachable");
            U.Close(w);
        }

        [Test]
        public void NothingIsRedrawnWhileNothingChanges()
        {
            foreach (var d in D.New)
                foreach (bool armed in new[] { false, true })
                {
                    Func<double, VehicleSample> src = t => { var v = U.Flying(1066, 330, 354, 356, armed ? 0.2 : 0, 5)(t); v.Armed = armed; return v; };
                    var w = U.Make(new ViewSettings { Design = d }, 500, 460, 1f, src);
                    for (int i = 0; i < 150; i++) w.Step(2 + i * 0.1);
                    int r0 = w.Renders, s0 = w.CurrentDesign.StaticBuilds;
                    for (int i = 0; i < 100; i++) w.Step(17 + i * 0.1);
                    Assert.IsTrue(w.Renders - r0 <= 1, d + (armed ? " hovering: " : " on the ground: ") + (w.Renders - r0) + " redraws in 10 s");
                    Assert.AreEqual(s0, w.CurrentDesign.StaticBuilds);
                    U.Close(w);
                }
        }
    }

    /// <summary>A design that fails must never leave the pilot without a moving map.</summary>
    [TestFixture]
    public class DesignFallbackTests
    {
        /// <summary>Draws half a frame, sets a clip and then throws while <see cref="Fail"/> is on.</summary>
        sealed class Broken : DesignView
        {
            public bool Fail = true; public int Calls, Disposed;
            public Broken() : base(BackgroundMode.Solid) { }
            public override Color BackColor { get { return Color.Black; } }
            public override Color GoalC { get { return Color.Red; } }
            public override Color TrajC { get { return Color.Red; } }
            public override Color NoseC { get { return Color.Red; } }
            protected override Color PulseTo { get { return Color.Red; } }
            protected override void MakeKit(float k) { _pill = _plate = _pillEdge = _btnFill = Br(Color.Black); _btn = _case = _caseThin = _legCase = Round(Color.Black, 2); }
            protected override Set MakeSet(Func<Color, Color> f, float k)
            {
                var b = Br(Color.Red); var p = Round(Color.Red, 3);
                return new Set { Goal = b, GoalTxt = b, Traj = b, Nose = b, NoseTxt = b, GoalPill = b, GoalPillTxt = b, Ink = b, Accent = b, Soft = b, Dim = b, GoalArc = p, NoseArc = p, Pulse = p, TrajTick = p };
            }
            protected override void Background(Graphics g, Scene s, Func<Color, Color> f) { g.Clear(Color.Red); }
            protected override void Legs(Graphics g, Scene s) { Calls++; g.SetClip(new Rectangle(0, 0, 30, 30)); if (Fail) throw new InvalidOperationException("test: design fails on purpose"); }
            protected override void Waypoint(Graphics g, Scene s, PointF p, DotKind kind, string text, float z) { }
            protected override void Active(Graphics g, Scene s, PointF d, float r1, PointF goal, float r2, float z) { }
            protected override void Goal(Graphics g, Scene s, PointF p, float r) { }
            protected override void Drone(Graphics g, Scene s, PointF d, float r, bool has) { }
            protected override void OffMap(Graphics g, Scene s, double deg, string num, bool home, float z) { }
            protected override void Letter(Graphics g, Scene s, int i, PointF p) { }
            public override void Dispose() { Disposed++; base.Dispose(); }
        }

        /// <summary>The drone turns all the time: every update is a new picture.</summary>
        static FramePipeline Pipe(DesignView d)
        {
            var p = new FramePipeline(null) { SampleSource = t => U.Flying(1068, 390, (352 + t * 20) % 360, 356, 12.4, 5)(t), MissionSource = U.Design };
            p.SetLook(Theme.DaylightDarkNav(), d);
            return p;
        }

        static readonly ViewSettings Vs = new ViewSettings { Design = MapDesign.Toy, Mode = ViewMode.Focus, AutoZoom = false };

        [Test]
        public void FailedFrameIsDrawnByTheOriginalRing()
        {
            var bad = new Broken();
            using (var a = Pipe(bad)) using (var good = Pipe(null))
            {
                int faults = Log.Faults;
                for (int i = 0; i < 8; i++)
                {
                    Assert.IsTrue(a.Update(i * 0.1, Vs, 420, 400, 1f, true) && good.Update(i * 0.1, Vs, 420, 400, 1f, true), "the map keeps moving, frame " + i);
                    using (var x = a.Snapshot()) using (var y = good.Snapshot()) Assert.AreEqual(0, U.Diff(x, y), "frame " + i + " is the complete ring picture");
                }
                Assert.AreEqual(3, bad.Calls, "tried three times, then switched off");
                Assert.AreEqual(1, bad.Disposed, "released once");
                Assert.IsTrue(a.Design == null);
                Assert.AreEqual(faults + 3, Log.Faults, "each failure is counted in the log");
                a.SetLook(Theme.DaylightDarkNav(), DesignView.Create(MapDesign.Toy, BackgroundMode.Solid)); // the pilot picks a design again
                a.Update(1, Vs, 420, 400, 1f, true);
                Assert.IsTrue(a.Design is ToyDesign);
                using (var x = a.Snapshot()) Assert.IsTrue(U.CountColor(x, a.Design.BackColor, 0) > 1000);
            }
            Log.ResetForTests();
        }

        [Test]
        public void OneFailureDoesNotSwitchTheDesignOff()
        {
            var bad = new Broken();
            using (var a = Pipe(bad))
            {
                for (int i = 0; i < 30; i++) { bad.Fail = i % 3 != 2; a.Update(i * 0.1, Vs, 300, 300, 1f, true); } // two failures, one good frame, ...
                Assert.IsTrue(a.Design == bad, "only three failures in a row switch it off");
                Assert.AreEqual(30, bad.Calls);
            }
            Assert.AreEqual(1, bad.Disposed);
            Log.ResetForTests();
        }
    }

    /// <summary>Long use: random switching, hostile data, no leaks, no garbage per frame.</summary>
    [TestFixture]
    public class DesignLongUseTests
    {
        [DllImport("user32.dll")] static extern int GetGuiResources(IntPtr process, int kind);
        static int Handles() { return GetGuiResources(Process.GetCurrentProcess().Handle, 0); }

        static double Odd(Random r, double normal)
        {
            switch (r.Next(12))
            {
                case 0: return double.NaN;
                case 1: return double.PositiveInfinity;
                case 2: return -1e300;
                case 3: return 1e9;
                case 4: return 0;
                default: return normal;
            }
        }

        /// <summary>Random clicks, sizes, zooms, modes and broken telemetry through the real frame path.</summary>
        static void Soak(int frames)
        {
            var r = D.Rnd();
            Log.ResetForTests();
            var items = U.Design();
            var vs = new ViewSettings(); var sample = VehicleSample.Unknown(); long stamp = 1; double now = 0; int w = 420, h = 420; float k = 1f;
            using (var p = new FramePipeline(null) { SampleSource = t => sample, MissionSource = () => items })
            {
                Action look = () => p.SetLook(vs.Overlay ? Theme.OverlayOf(Theme.DaylightDarkNav()) : Theme.DaylightDarkNav(), DesignView.Create(vs.Design, vs.Background));
                look();
                for (int i = 0; i < frames; i++)
                {
                    switch (r.Next(24))
                    {
                        case 0: vs.Design = (MapDesign)r.Next(5); look(); break;
                        case 1: vs.Background = (BackgroundMode)r.Next(3); look(); break;
                        case 2: vs.Mode = (ViewMode)r.Next(3); break;
                        case 3: vs.Orient = (MapOrientation)r.Next(2); break;
                        case 4: vs.ZoomIndex = r.Next(ViewSettings.ZoomSpans.Length); break;
                        case 5: vs.Hints = ViewSettings.NormHints(r.Next(1, 6)); vs.InfoLine = r.Next(3) > 0; vs.AutoZoom = r.Next(2) == 0; break;
                        case 6: w = r.Next(1, 700); h = r.Next(1, 700); k = 1 + r.Next(13) / 10f; break;
                        case 7:
                            items = new RawMissionItem[r.Next(0, 90)];
                            for (int q = 0; q < items.Length; q++) { items[q] = U.Wp(q, r.Next(-3000, 3000), r.Next(-3000, 3000)); if (r.Next(20) == 0) items[q].Lat = Odd(r, 48); }
                            break;
                        case 8: now += r.Next(-5, 12); break; // clock jumps and gaps
                    }
                    if (r.Next(40) > 0) stamp++;
                    sample = U.Flying(Odd(r, r.Next(-500, 1500)), Odd(r, r.Next(-500, 1500)), Odd(r, r.Next(360)), Odd(r, r.Next(360)), Odd(r, r.Next(30)), r.Next(-2, 95))(0);
                    sample.PacketStamp = stamp; sample.Armed = r.Next(10) > 0; sample.Mode = r.Next(4) == 0 ? new[] { null, "RTL", "LAND", "x" }[r.Next(4)] : "Auto";
                    p.Update(now += 0.1, vs, w, h, k, r.Next(2) == 0);
                    if (Log.Faults > 0) Assert.IsTrue(false, "fault at frame " + i + ", see " + Log.Folder);
                    if (i % 50 == 0) using (var b = p.Snapshot()) if (b != null) foreach (int px in U.Pixels(b)) if ((px >> 24 & 255) != 255) { Assert.IsTrue(false, "pixel not solid at frame " + i); }
                }
                Console.WriteLine("    " + frames + " random frames, " + p.Renders + " drawn, 0 faults");
            }
        }

        [Test] public void RandomUse() { Soak(3000); }
        [Test, Category("Long")] public void RandomUseLong() { Soak(40000); }

        static void Leaks(int rounds)
        {
            var w = U.Make(new ViewSettings { AutoZoom = false }, 420, 420, 1f, U.Default());
            Action<int> run = n =>
            {
                for (int i = 0; i < n; i++)
                {
                    w.SetDesign((MapDesign)(i % 5)); w.SetBackground((BackgroundMode)(i % 3));
                    w.ClientSize = new Size(300 + i % 7 * 30, 300 + i % 5 * 40);
                    if (i % 20 == 0) Application.DoEvents();
                }
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            };
            run(420); // every design, background and size once: the caches are full from here on
            long priv = Private(); int gdi = Handles(); // first: the process query keeps a buffer of about 700 KB on the heap
            long mem = GC.GetTotalMemory(true);
            run(rounds);
            long dMem = GC.GetTotalMemory(true) - mem, dPriv = Private() - priv; int dGdi = Handles() - gdi;
            Console.WriteLine("    " + rounds + " switches: heap " + dMem / 1024 + " KB, process " + dPriv / 1048576 + " MB, GDI handles " + dGdi);
            Assert.IsTrue(dMem < 100 * 1024 && dGdi <= 4 && dPriv < 40 * 1048576, "nothing piles up");
            U.Close(w);
        }
        static long Private() { using (var p = Process.GetCurrentProcess()) return p.PrivateMemorySize64; }

        [Test] public void SwitchingDoesNotLeak() { Leaks(400); }
        [Test, Category("Long")] public void SwitchingDoesNotLeakLong() { Leaks(3000); }

        [Test]
        public void AFrameMakesAlmostNoGarbage()
        {
            AppDomain.MonitoringIsEnabled = true;
            var scenes = Enumerable.Range(0, 20).Select(i => D.Build(new D.State { N = 300 + 4 * i, Hdg = 330 + i, Crs = 350 + i }, 420, 420, 1f)).ToArray();
            using (var b = new Bitmap(420, 420, PixelFormat.Format32bppPArgb)) using (var g = Graphics.FromImage(b))
            {
                Func<Action<Scene>, double> perFrame = draw =>
                {
                    for (int i = 0; i < 60; i++) draw(scenes[i % 20]);
                    GC.Collect(); long a = AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
                    for (int i = 0; i < 500; i++) draw(scenes[i % 20]);
                    GC.Collect(); return (AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize - a) / 500.0;
                };
                double ring;
                using (var rd = new Renderer { Theme = Theme.DaylightDarkNav() }) ring = perFrame(s => rd.Draw(g, s));
                foreach (var d in D.New)
                    using (var v = DesignView.Create(d, BackgroundMode.Solid))
                    {
                        double x = perFrame(s => v.Draw(g, s));
                        Console.WriteLine(string.Format("    {0}: {1:0} bytes per frame inside GDI+ calls (Original ring {2:0})", d, x, ring));
                        Assert.IsTrue(x <= ring * 1.5 + 256, d + ": garbage per frame");
                    }
            }
        }
    }
}
