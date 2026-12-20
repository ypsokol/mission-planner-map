using System;
using MissionMap.Core;
using NUnit.Framework;

namespace MissionMap.Tests
{
    [TestFixture]
    public class SceneTests
    {
        static Scene Build(Mission m, VehicleSample v, ViewSettings vs, int w = 480, int h = 440, float k = 1f, bool course = true)
        {
            var s = new Scene();
            var b = new SceneBuilder();
            var inp = T.Input(v, course);
            b.Build(s, m, ref inp, vs, w, h, k);
            return s;
        }

        static int FindDot(Scene s, string text)
        {
            for (int i = 0; i < s.DotCount; i++) if (s.DText[i] == text) return i;
            return -1;
        }

        [Test]
        public void RingNorthUpPutsNorthAbove()
        {
            var m = T.Mission(new[] { T.Wp(0, 0, 0), T.Wp(1, 0, 100) });
            var vs = new ViewSettings { AutoZoom = false, Orient = MapOrientation.NorthUp, ZoomIndex = 4 };
            var s = Build(m, T.Vehicle(0, 0, 30, 1), vs);
            Assert.IsTrue(s.HasVehicle);
            Assert.AreEqual(s.Cx, s.VX, 0.01); Assert.AreEqual(s.Cy, s.VY, 0.01);
            int d = FindDot(s, "1");
            Assert.IsTrue(d >= 0);
            Assert.AreEqual(s.Cx, s.DX[d], 0.5);
            double pxPerM = 2 * s.R / 400.0;
            Assert.AreEqual(s.Cy - 100 * pxPerM, s.DY[d], 1.0);
            Assert.AreEqual(DotKind.Target, s.DKind[d]);
        }

        [Test]
        public void TrackUpPutsHeadingAbove()
        {
            var m = T.Mission(new[] { T.Wp(0, 0, 0), T.Wp(1, 100, 0) }); // due east
            var s = Build(m, T.Vehicle(0, 0, 90, 1), new ViewSettings { AutoZoom = false, ZoomIndex = 4 });
            int d = FindDot(s, "1");
            Assert.AreEqual(s.Cx, s.DX[d], 0.5);
            Assert.IsTrue(s.DY[d] < s.Cy - 50);
            Assert.AreEqual(0, s.VAngDeg, 0.01);          // arrow points up
            Assert.AreEqual(0, s.HeadingMarkDeg, 0.01);    // heading mark at top
            Assert.AreEqual(-90, s.RotDeg, 0.01);
        }

        [Test]
        public void TrackUpWithoutHeadingFallsBackToNorthUp()
        {
            var m = T.Mission(new[] { T.Wp(0, 0, 0), T.Wp(1, 0, 100) });
            var s = Build(m, T.Vehicle(0, 0, double.NaN, 1), new ViewSettings { AutoZoom = false, ZoomIndex = 4 });
            Assert.AreEqual(0, s.RotDeg, 1e-6);
            Assert.IsFalse(s.HasHeading);
            Assert.IsTrue(s.HasVehicle);
        }

        [Test]
        public void NoActiveLegLabelAndKinds()
        {
            var m = T.Mission(T.DesignMission());
            var s = Build(m, T.Vehicle(1068, 390, 352, 5), new ViewSettings { AutoZoom = false, ZoomIndex = 5 });
            int active = 0, planned = 0, done = 0;
            for (int i = 0; i < s.LegCount; i++)
            {
                if (s.LKind[i] == LegKind.Active) active++;
                if (s.LKind[i] == LegKind.Planned) planned++;
                if (s.LKind[i] == LegKind.Done) done++;
            }
            Assert.AreEqual(1, active); Assert.AreEqual(1, planned); Assert.IsTrue(done >= 2);
            // 1.3.3: bearing and distance to the target only in the info line, never on the active leg
            for (int i = 0; i < s.LabelCount; i++) Assert.IsFalse(s.LbActive[i], "no label on the active leg");
            var vs2 = new ViewSettings { AutoZoom = false, ZoomIndex = 5, InfoLine = true };
            var s2 = Build(m, T.Vehicle(1068, 390, 352, 5), vs2);
            Assert.AreEqual("351°", s2.InfoBrg); Assert.AreEqual("172 m", s2.InfoDist);
            Assert.IsTrue(s.TargetMarkVisible);
        }

        [Test]
        public void EdgeHintsPinOnRingAndSkipVisible()
        {
            var m = T.Mission(T.DesignMission());
            var vs = new ViewSettings { AutoZoom = false, ZoomIndex = 4, Hints = 2 }; // 400 m ring
            var s = Build(m, T.Vehicle(1068, 390, 352, 5), vs);
            Assert.IsTrue(s.HintCount >= 1);
            for (int i = 0; i < s.HintCount; i++)
            {
                double r = Math.Sqrt((s.HX[i] - s.Cx) * (s.HX[i] - s.Cx) + (s.HY[i] - s.Cy) * (s.HY[i] - s.Cy));
                Assert.AreEqual(s.R - 34, r, 0.6);
                Assert.IsFalse(s.HNum[i] == "5", "target 5 is visible, no hint for it");
            }
            // zoomed far out: everything visible, no hints
            vs.ZoomIndex = 9;
            s = Build(m, T.Vehicle(1068, 390, 352, 5), vs);
            Assert.AreEqual(0, s.HintCount);
        }

        [Test]
        public void HintCountSetting()
        {
            var m = T.Mission(T.DesignMission());
            var vs = new ViewSettings { AutoZoom = false, ZoomIndex = 1, Hints = 1, Orient = MapOrientation.NorthUp }; // 100 m: all off-screen
            var s = Build(m, T.Vehicle(1068, 390, 352, 5), vs);
            Assert.AreEqual(2, WpHints(s)); // target + 1
            vs.Hints = ViewSettings.HintsAll;
            s = Build(m, T.Vehicle(1068, 390, 352, 5), vs);
            Assert.AreEqual(3, WpHints(s)); // 5,6,7 (overlap rule may only drop, never add)
        }

        static int WpHints(Scene s)
        {
            int n = 0;
            for (int i = 0; i < s.HintCount; i++) if (!s.HHome[i]) n++;
            return n;
        }

        [Test]
        public void FocusShowsOnlyNextLegs()
        {
            var m = T.Mission(T.DesignMission());
            var vs = new ViewSettings { AutoZoom = false, Mode = ViewMode.Focus, ZoomIndex = 9 };
            var s = Build(m, T.Vehicle(1068, 390, 352, 5), vs);
            for (int i = 0; i < s.DotCount; i++) Assert.IsTrue(s.DText[i] == "5" || s.DText[i] == "6", "dot " + s.DText[i]);
            for (int i = 0; i < s.LegCount; i++) Assert.IsFalse(s.LKind[i] == LegKind.Done);
            Assert.IsTrue(s.ScaleVisible);
            Assert.AreEqual(s.W / 2f, s.VX, 0.01);
            Assert.AreEqual(s.H * 0.68f, s.VY, 0.5);
        }

        [Test]
        public void HugeCoordinatesAreClippedAndFinite()
        {
            var items = new RawMissionItem[50];
            for (int i = 0; i < items.Length; i++) items[i] = T.Wp(i, (i % 7) * 30000 - 90000, (i % 5) * 40000 - 80000);
            var m = T.Mission(items);
            foreach (var mode in new[] { ViewMode.Ring, ViewMode.Focus })
            {
                var s = Build(m, T.Vehicle(10, 10, 17, 9), new ViewSettings { AutoZoom = false, Mode = mode, ZoomIndex = 0 });
                for (int i = 0; i < s.LegCount; i++)
                {
                    Assert.IsTrue(T.Finite(s.LX1[i]) && T.Finite(s.LY2[i]));
                    Assert.IsTrue(Math.Abs(s.LX1[i]) < 2000 && Math.Abs(s.LY1[i]) < 2000 && Math.Abs(s.LX2[i]) < 2000 && Math.Abs(s.LY2[i]) < 2000);
                }
                for (int i = 0; i < s.HintCount; i++) Assert.IsTrue(T.Finite(s.HX[i]) && T.Finite(s.HY[i]));
            }
        }

        [Test]
        public void StatusTexts()
        {
            var m = T.Mission(T.DesignMission());
            var s = new Scene();
            var b = new SceneBuilder();
            var inp = new FrameInput { Vehicle = VehicleSample.Unknown(), HeadingDeg = double.NaN, Link = LinkState.NoData };
            b.Build(s, m, ref inp, new ViewSettings { AutoZoom = false }, 400, 400, 1);
            Assert.AreEqual("NO DATA", s.StatusText);
            Assert.IsFalse(s.HasVehicle);
            Assert.IsTrue(s.DotCount > 0, "mission still drawn without vehicle");
            inp.Link = LinkState.Live;
            b.Build(s, m, ref inp, new ViewSettings { AutoZoom = false }, 400, 400, 1);
            Assert.AreEqual("NO GPS", s.StatusText);
            var v = T.Vehicle(0, 0, 0, 1);
            inp = T.Input(v); inp.Link = LinkState.Lost;
            b.Build(s, m, ref inp, new ViewSettings { AutoZoom = false }, 400, 400, 1);
            Assert.AreEqual("LINK LOST", s.StatusText);
            Assert.IsTrue(s.Greyed);
            inp.Link = LinkState.Live;
            b.Build(s, new Mission(), ref inp, new ViewSettings { AutoZoom = false }, 400, 400, 1);
            Assert.AreEqual("NO MISSION", s.StatusText);
        }

        [Test]
        public void HashStableAndSensitive()
        {
            var m = T.Mission(T.DesignMission());
            var vs = new ViewSettings { AutoZoom = false };
            var a = Build(m, T.Vehicle(1068, 390, 352, 5), vs).Hash;
            var b = Build(m, T.Vehicle(1068, 390, 352, 5), vs).Hash;
            var c = Build(m, T.Vehicle(1068, 390, 353, 5), vs).Hash;
            Assert.AreEqual(a, b);
            Assert.IsTrue(a != c);
        }

        [Test]
        public void OnlyTheMenuButtonAcrossDpi()
        {
            var m = T.Mission(T.DesignMission());
            foreach (float k in new[] { 1f, 1.5f, 2f })
            {
                var s = Build(m, T.Vehicle(0, 0, 0, 1), new ViewSettings { AutoZoom = false }, (int)(480 * k), (int)(440 * k), k);
                Assert.AreEqual(Hit.Menu, s.HitTest(s.MenuBtn.X, s.MenuBtn.Y));
                Assert.AreEqual(Hit.None, s.HitTest(s.MenuBtn.X, s.MenuBtn.Y + 36 * k), "no + button any more");
                Assert.AreEqual(Hit.None, s.HitTest(s.MenuBtn.X, s.MenuBtn.Y + 68 * k), "no - button any more");
                Assert.AreEqual(Hit.None, s.HitTest(s.Cx, s.Cy));
            }
        }

        [Test]
        public void TinyAndZeroWindowsDoNotThrow()
        {
            var m = T.Mission(T.DesignMission());
            foreach (var wh in new[] { 0, 1, 39, 41, 100 })
            {
                var s = Build(m, T.Vehicle(0, 0, 0, 1), new ViewSettings { AutoZoom = false }, wh, wh);
                Assert.IsTrue(s.LegCount >= 0);
            }
        }

        [Test]
        public void NiceScaleLengths()
        {
            Assert.AreEqual(100, SceneBuilder.NiceLength(120), 1e-9);
            Assert.AreEqual(200, SceneBuilder.NiceLength(260), 1e-9);
            Assert.AreEqual(500, SceneBuilder.NiceLength(420), 1e-9);
            Assert.AreEqual(1000, SceneBuilder.NiceLength(800), 1e-9);
        }

        [Test]
        public void NoAllocationsAfterWarmUp()
        {
            var m = T.Mission(T.DesignMission());
            var vs = new ViewSettings { AutoZoom = false, ZoomIndex = 5 };
            var s = new Scene();
            var b = new SceneBuilder();
            var f = new TelemetryFilter();
            Action<int> run = n =>
            {
                for (int i = 0; i < n; i++)
                {
                    double t = (i % 2000) * 0.1;
                    var v = T.Vehicle(1000 + (i % 2000) * 0.2, 300 + (i % 2000) * 0.15, (i * 0.7) % 360, 5);
                    v.PacketStamp = i + 1;
                    var inp = f.Process(v, i * 0.1);
                    vs.Mode = (i & 1024) == 0 ? ViewMode.Ring : ViewMode.Focus;
                    b.Build(s, m, ref inp, vs, 480, 440, 1f);
                }
            };
            run(4000); // warm-up fills the text cache for this trajectory
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            int g0 = GC.CollectionCount(0);
            long mem0 = GC.GetTotalMemory(false);
            run(60000);
            int g1 = GC.CollectionCount(0);
            long mem1 = GC.GetTotalMemory(false);
            Console.WriteLine("    60000 frames: gen0 collections " + (g1 - g0) + ", heap growth " + (mem1 - mem0) + " bytes");
            Assert.AreEqual(0, g1 - g0, "no garbage collections while building frames");
            Assert.IsTrue(mem1 - mem0 < 64 * 1024);
        }
    }

    [TestFixture]
    [Category("Long")]
    public class SoakTests
    {
        static double Hostile(Random r, double normal)
        {
            switch (r.Next(12))
            {
                case 0: return double.NaN;
                case 1: return double.PositiveInfinity;
                case 2: return double.NegativeInfinity;
                case 3: return (r.NextDouble() - 0.5) * 1e12;
                case 4: return 0;
                case 5: return -normal;
                default: return normal;
            }
        }

        [Test]
        public void RandomHostileInputNeverThrows()
        {
            var r = new Random(12345);
            var m = new Mission();
            var b = new SceneBuilder();
            var s = new Scene();
            var f = new TelemetryFilter();
            var vs = new ViewSettings { AutoZoom = false };
            var items = new RawMissionItem[600];
            double t = 0;
            for (int iter = 0; iter < 300000; iter++)
            {
                if (iter % 500 == 0)
                {
                    int n = r.Next(0, items.Length);
                    for (int i = 0; i < n; i++)
                    {
                        double la, lo; T.Offset((r.NextDouble() - 0.5) * 60000, (r.NextDouble() - 0.5) * 60000, out la, out lo);
                        items[i] = new RawMissionItem { Seq = r.Next(-3, 700), Command = r.Next(0, 4) == 0 ? r.Next(0, 300) : 16, Lat = Hostile(r, la), Lon = Hostile(r, lo) };
                    }
                    m.Update(items, n);
                    vs.Mode = (ViewMode)r.Next(2);
                    vs.Orient = (MapOrientation)r.Next(2);
                    vs.Hints = r.Next(0, 6);
                    vs.ZoomIndex = r.Next(-2, 20);
                }
                // clock: mostly forward, sometimes jumps back or far ahead
                int c = r.Next(100);
                t += c == 0 ? -50 : c == 1 ? 3600 : 0.1;
                double vla, vlo; T.Offset((r.NextDouble() - 0.5) * 20000, (r.NextDouble() - 0.5) * 20000, out vla, out vlo);
                var v = new VehicleSample
                {
                    Lat = Hostile(r, vla), Lon = Hostile(r, vlo), HeadingDeg = Hostile(r, r.NextDouble() * 720 - 360),
                    CourseDeg = Hostile(r, r.NextDouble() * 360), GroundSpeed = Hostile(r, r.NextDouble() * 40),
                    WpNo = Hostile(r, r.Next(0, 700)), Armed = r.Next(10) > 0, PacketStamp = r.Next(4) == 0 ? 0 : r.Next(1, 50),
                };
                var inp = f.Process(v, Hostile(r, t));
                int w = r.Next(20) == 0 ? r.Next(-10, 60) : r.Next(100, 3000);
                int h = r.Next(20) == 0 ? r.Next(-10, 60) : r.Next(100, 3000);
                float k = r.Next(20) == 0 ? (float)Hostile(r, 1) : (float)(0.75 + r.NextDouble() * 2);
                b.Build(s, m, ref inp, vs, w, h, k);
                for (int i = 0; i < s.LegCount; i++)
                    if (!T.Finite(s.LX1[i]) || !T.Finite(s.LY1[i]) || !T.Finite(s.LX2[i]) || !T.Finite(s.LY2[i])) Assert.IsTrue(false, "non-finite leg at iteration " + iter);
                for (int i = 0; i < s.DotCount; i++)
                    if (!T.Finite(s.DX[i]) || !T.Finite(s.DY[i])) Assert.IsTrue(false, "non-finite dot at iteration " + iter);
                for (int i = 0; i < s.HintCount; i++)
                    if (!T.Finite(s.HX[i]) || !T.Finite(s.HBX[i]) || !T.Finite(s.HLX[i])) Assert.IsTrue(false, "non-finite hint at iteration " + iter);
                if (s.HasVehicle && (!T.Finite(s.VX) || !T.Finite(s.CourseX) || !T.Finite(s.HeadX))) Assert.IsTrue(false, "non-finite vehicle at iteration " + iter);
            }
        }

        [Test]
        public void LongFlightTrajectoryStaysConsistent()
        {
            // 2 hours at 10 Hz flying the design mission in a loop; target always drawn or hinted
            var m = T.Mission(T.DesignMission());
            var b = new SceneBuilder();
            var s = new Scene();
            var f = new TelemetryFilter();
            var vs = new ViewSettings { AutoZoom = false, ZoomIndex = 3, Hints = 1 };
            double e = 120, n = 260;
            int wp = 2, missing = 0;
            for (int i = 0; i < 72000; i++)
            {
                var tgt = T.DesignMission()[wp];
                double te, tn; ToLocal(tgt, out te, out tn);
                double dx = te - e, dy = tn - n, d = Math.Sqrt(dx * dx + dy * dy);
                if (d < 5) { wp = wp >= 7 ? 1 : wp + 1; continue; }
                e += dx / d * 1.2; n += dy / d * 1.2;
                var v = T.Vehicle(e, n, Math.Atan2(dx, dy) * 180 / Math.PI, wp);
                v.PacketStamp = i + 1;
                var inp = f.Process(v, i * 0.1);
                vs.Mode = (i / 3000) % 2 == 0 ? ViewMode.Ring : ViewMode.Focus;
                b.Build(s, m, ref inp, vs, 420, 420, 1f);
                bool seen = false;
                for (int q = 0; q < s.DotCount; q++) if (s.DKind[q] == DotKind.Target) seen = true;
                for (int q = 0; q < s.HintCount; q++) if (s.HTarget[q]) seen = true;
                if (!seen) missing++;
            }
            Console.WriteLine("    frames without target shown: " + missing);
            Assert.AreEqual(0, missing);
        }

        static void ToLocal(RawMissionItem it, out double e, out double n)
        {
            var f = LocalFrame.At(T.Lat0, T.Lon0);
            f.ToLocal(it.Lat, it.Lon, out e, out n);
        }
    }
}
