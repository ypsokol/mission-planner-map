using System;
using MissionMap.Core;
using NUnit.Framework;

namespace MissionMap.Tests
{
    internal static class T
    {
        public const double Lat0 = 48.0, Lon0 = 35.0;

        public static void Offset(double eM, double nM, out double lat, out double lon)
        {
            lat = Lat0 + nM / 111194.9;
            lon = Lon0 + eM / (111194.9 * Math.Cos(Lat0 * Math.PI / 180));
        }

        public static RawMissionItem Wp(int seq, double eM, double nM, int cmd = 16)
        {
            double la, lo; Offset(eM, nM, out la, out lo);
            return new RawMissionItem { Seq = seq, Command = cmd, Lat = la, Lon = lo };
        }

        /// <summary>Home + 7 waypoints like the design mockup.</summary>
        public static RawMissionItem[] DesignMission()
        {
            return new[]
            {
                Wp(0, 0, 0), Wp(1, 120, 260), Wp(2, 520, 330), Wp(3, 760, 120), Wp(4, 1080, 210),
                Wp(5, 1040, 560), Wp(6, 620, 640), Wp(7, 240, 520),
            };
        }

        public static VehicleSample Vehicle(double eM, double nM, double hdg, double wpno, double gs = 12, double crs = double.NaN)
        {
            var v = VehicleSample.Unknown();
            Offset(eM, nM, out v.Lat, out v.Lon);
            v.HeadingDeg = hdg; v.CourseDeg = double.IsNaN(crs) ? hdg : crs; v.GroundSpeed = gs; v.WpNo = wpno; v.Armed = true; v.PacketStamp = 1;
            return v;
        }

        public static FrameInput Input(VehicleSample v, bool course = true)
        {
            return new FrameInput { Vehicle = v, HeadingDeg = v.HeadingDeg, CourseDeg = v.CourseDeg, GroundSpeed = v.GroundSpeed, CourseVisible = course, Link = LinkState.Live };
        }

        public static Mission Mission(RawMissionItem[] items)
        {
            var m = new Mission();
            m.Update(items, items.Length);
            return m;
        }

        public static bool Finite(float f) { return !float.IsNaN(f) && !float.IsInfinity(f); }
    }

    [TestFixture]
    public class GeoTests
    {
        [Test]
        public void BearingCardinals()
        {
            Assert.AreEqual(0, Geo.BearingDeg(48, 35, 48.01, 35), 0.01);
            Assert.AreEqual(90, Geo.BearingDeg(48, 35, 48, 35.01), 0.01);
            Assert.AreEqual(180, Geo.BearingDeg(48, 35, 47.99, 35), 0.01);
            Assert.AreEqual(270, Geo.BearingDeg(48, 35, 48, 34.99), 0.01);
            Assert.IsTrue(double.IsNaN(Geo.BearingDeg(48, 35, 48, 35)));
        }

        [Test]
        public void DistanceOneDegreeLatitude()
        {
            Assert.AreEqual(111195, Geo.DistanceM(48, 35, 49, 35), 5);
            Assert.AreEqual(0, Geo.DistanceM(48, 35, 48, 35), 1e-9);
        }

        [Test]
        public void NormAndDiff()
        {
            Assert.AreEqual(350, Geo.NormDeg(-10), 1e-9);
            Assert.AreEqual(0, Geo.NormDeg(720), 1e-9);
            Assert.AreEqual(0, Geo.NormDeg(-360), 1e-9);
            Assert.IsTrue(double.IsNaN(Geo.NormDeg(double.NaN)));
            Assert.IsTrue(double.IsNaN(Geo.NormDeg(double.PositiveInfinity)));
            Assert.AreEqual(20, Geo.DiffDeg(10, 350), 1e-9);
            Assert.AreEqual(-20, Geo.DiffDeg(350, 10), 1e-9);
            Assert.AreEqual(180, Geo.DiffDeg(180, 0), 1e-9);
        }

        [Test]
        public void ValidCoordinates()
        {
            Assert.IsFalse(Geo.IsValidLatLon(0, 0));
            Assert.IsFalse(Geo.IsValidLatLon(double.NaN, 1));
            Assert.IsFalse(Geo.IsValidLatLon(91, 1));
            Assert.IsFalse(Geo.IsValidLatLon(1, 181));
            Assert.IsTrue(Geo.IsValidLatLon(48, 35));
        }

        [Test]
        public void LocalFrameMatchesGreatCircle()
        {
            var f = LocalFrame.At(T.Lat0, T.Lon0);
            double la, lo; T.Offset(3000, 4000, out la, out lo);
            double e, n; f.ToLocal(la, lo, out e, out n);
            Assert.AreEqual(3000, e, 3);
            Assert.AreEqual(4000, n, 3);
            Assert.AreEqual(5000, Geo.DistanceM(T.Lat0, T.Lon0, la, lo), 15);
        }
    }

    [TestFixture]
    public class MissionTests
    {
        [Test]
        public void FiltersAndSorts()
        {
            var items = new[]
            {
                T.Wp(3, 30, 30), T.Wp(0, 0, 0), T.Wp(1, 10, 10), T.Wp(2, 20, 20, 178 /* DO_CHANGE_SPEED */),
                new RawMissionItem { Seq = 4, Command = 22, Lat = 0, Lon = 0 }, // takeoff without position
                new RawMissionItem { Seq = 5, Command = 16, Lat = double.NaN, Lon = 3 },
                T.Wp(6, 60, 60, 82), T.Wp(6, 70, 70), // duplicate seq
            };
            var m = T.Mission(items);
            Assert.IsTrue(m.HasHome);
            Assert.AreEqual(3, m.Count);
            Assert.AreEqual(1, m.Seq[0]); Assert.AreEqual(3, m.Seq[1]); Assert.AreEqual(6, m.Seq[2]);
        }

        [Test]
        public void SignatureOnlyChangesOnContent()
        {
            var items = T.DesignMission();
            var m = new Mission();
            Assert.IsTrue(m.Update(items, items.Length));
            int v = m.Version;
            Assert.IsFalse(m.Update(items, items.Length));
            Assert.AreEqual(v, m.Version);
            items[3].Lat += 1e-5;
            Assert.IsTrue(m.Update(items, items.Length));
            Assert.IsTrue(m.Version > v);
        }

        [Test]
        public void ResolveTarget()
        {
            var items = new[] { T.Wp(0, 0, 0), T.Wp(1, 10, 10), T.Wp(3, 30, 30), T.Wp(4, 40, 40) };
            var m = T.Mission(items);
            Assert.AreEqual(0, m.ResolveTarget(1));
            Assert.AreEqual(1, m.ResolveTarget(2)); // seq 2 is not a nav point -> next one
            Assert.AreEqual(2, m.ResolveTarget(4));
            Assert.AreEqual(-1, m.ResolveTarget(5));
            Assert.AreEqual(-1, m.ResolveTarget(double.NaN));
            Assert.AreEqual(-1, m.ResolveTarget(-3));
        }

        [Test]
        public void GrowsForLargeMissionAndHandlesNull()
        {
            var items = new RawMissionItem[700];
            for (int i = 0; i < items.Length; i++) items[i] = T.Wp(i, i * 10, i * 5);
            var m = T.Mission(items);
            Assert.AreEqual(699, m.Count);
            Assert.IsTrue(m.Update(null, 5));
            Assert.AreEqual(0, m.Count);
            Assert.IsFalse(m.Update(items, -4) && m.Count != 0);
        }
    }

    [TestFixture]
    public class TelemetryTests
    {
        [Test]
        public void LinkStates()
        {
            var l = new LinkTracker();
            Assert.AreEqual(LinkState.NoData, l.Update(0, 1));
            Assert.AreEqual(LinkState.Live, l.Update(111, 2));
            Assert.AreEqual(LinkState.Live, l.Update(111, 3.4));
            Assert.AreEqual(LinkState.Stale, l.Update(111, 4));
            Assert.AreEqual(LinkState.Lost, l.Update(111, 7.1));
            Assert.AreEqual(LinkState.Live, l.Update(222, 7.2));
            // clock going back: no throw, age restarts
            Assert.AreEqual(LinkState.Live, l.Update(222, 1.0));
            Assert.AreEqual(0, l.AgeSec, 1e-9);
        }

        [Test]
        public void SmootherTakesShortWayAcrossNorth()
        {
            var s = new AngleSmoother();
            s.Update(350, 0);
            double v = s.Update(10, 0.1);
            Assert.IsTrue(v > 350 || v < 10, "went the short way: " + v);
            for (int i = 2; i < 30; i++) v = s.Update(10, i * 0.1);
            Assert.AreEqual(10, v, 0.05);
        }

        [Test]
        public void SmootherCatchUpAndWobble()
        {
            // catch-up: a 90° turn must be 95 % shown within 0.4 s
            var s = new AngleSmoother();
            s.Update(0, 0);
            double t = 0, v = 0;
            while (t < 0.4) { t += 0.1; v = s.Update(90, t); }
            Console.WriteLine("    90° step after 0.4 s: " + v.ToString("0.0") + "°");
            Assert.IsTrue(v > 85.5);
            // wobble: ±3° noise gives less than ±3° on screen
            var rnd = new Random(1);
            s.Reset();
            double maxDev = 0;
            for (int i = 0; i < 300; i++)
            {
                v = s.Update(45 + (rnd.NextDouble() * 6 - 3), i * 0.1);
                if (i > 10) maxDev = Math.Max(maxDev, Math.Abs(v - 45));
            }
            Console.WriteLine("    wobble from ±3° noise: ±" + maxDev.ToString("0.00") + "°");
            Assert.IsTrue(maxDev < 3.0);
        }

        [Test]
        public void SmootherResetsOnGapAndTimeBack()
        {
            var s = new AngleSmoother();
            s.Update(0, 0);
            Assert.AreEqual(180, s.Update(180, 5), 1e-9);  // gap > 1 s: jump
            Assert.AreEqual(90, s.Update(90, 1), 1e-9);    // time back: jump
            Assert.AreEqual(90, s.Update(double.NaN, 2), 1e-9);
        }

        [Test]
        public void CourseLineHysteresis()
        {
            var h = new Hysteresis(1.5, 0.8, 2.0);
            Assert.IsFalse(h.Update(1.0, 0));
            Assert.IsTrue(h.Update(1.6, 1));
            Assert.IsTrue(h.Update(1.0, 2));      // between thresholds: stays
            Assert.IsTrue(h.Update(0.5, 3));      // below: starts hold
            Assert.IsTrue(h.Update(0.5, 4.9));
            Assert.IsFalse(h.Update(0.5, 5.1));   // held 2 s: hides
            Assert.IsFalse(h.Update(double.NaN, 6));
        }

        [Test]
        public void FilterKeepsLastValuesWhenLinkLost()
        {
            var f = new TelemetryFilter();
            var v = T.Vehicle(100, 100, 45, 3);
            v.PacketStamp = 10;
            var a = f.Process(v, 0);
            Assert.AreEqual(LinkState.Live, a.Link);
            var bad = VehicleSample.Unknown();
            bad.PacketStamp = 10; // no new packets
            var b = f.Process(bad, 6);
            Assert.AreEqual(LinkState.Lost, b.Link);
            Assert.AreEqual(v.Lat, b.Vehicle.Lat, 1e-12);
            Assert.AreEqual(3, b.Vehicle.WpNo, 1e-12);
            Assert.IsFalse(b.CourseVisible);
        }

        [Test]
        public void FilterResetsOnDisarm()
        {
            var f = new TelemetryFilter();
            var v = T.Vehicle(0, 0, 10, 1);
            v.PacketStamp = 1;
            f.Process(v, 0);
            int r = f.Resets;
            v.Armed = false; v.PacketStamp = 2;
            f.Process(v, 0.1);
            Assert.IsTrue(f.Resets > r);
        }

        [Test]
        public void SanitizeRejectsHostileValues()
        {
            var v = new VehicleSample { Lat = 1e9, Lon = 3, HeadingDeg = double.PositiveInfinity, CourseDeg = -90, GroundSpeed = -5, WpNo = 1e12 };
            var s = TelemetryFilter.Sanitize(v);
            Assert.IsTrue(double.IsNaN(s.Lat));
            Assert.IsTrue(double.IsNaN(s.HeadingDeg));
            Assert.AreEqual(270, s.CourseDeg, 1e-9);
            Assert.IsTrue(double.IsNaN(s.GroundSpeed));
            Assert.IsTrue(double.IsNaN(s.WpNo));
        }
    }

    [TestFixture]
    public class SettingsTests
    {
        [Test]
        public void RoundTrip()
        {
            var s = new ViewSettings { Mode = ViewMode.Focus, Orient = MapOrientation.NorthUp, Hints = ViewSettings.HintsAll, ZoomIndex = 9, Locked = true, TopMost = false, Visible = true, X = -50, Y = 30, Width = 640, Height = 500, HasPosition = true };
            var p = ViewSettings.Parse(s.Serialize());
            Assert.AreEqual(ViewMode.Focus, p.Mode);
            Assert.AreEqual(MapOrientation.NorthUp, p.Orient);
            Assert.AreEqual(ViewSettings.HintsAll, p.Hints);
            Assert.AreEqual(9, p.ZoomIndex);
            Assert.IsTrue(p.Locked); Assert.IsFalse(p.TopMost); Assert.IsTrue(p.Visible);
            Assert.AreEqual(-50, p.X); Assert.AreEqual(30, p.Y); Assert.AreEqual(640, p.Width); Assert.AreEqual(500, p.Height);
            Assert.IsTrue(p.HasPosition);
        }

        [Test]
        public void HostileInputFallsBackToDefaults()
        {
            foreach (var txt in new[] { null, "", "====", "zoom=99999999999999", "width=-5\nheight=abc\nhints=7\nx=1", "\0\0\0mode", new string('x', 200000) })
            {
                var p = ViewSettings.Parse(txt);
                Assert.IsTrue(p.ZoomIndex >= 0 && p.ZoomIndex < ViewSettings.ZoomSpans.Length);
                Assert.IsTrue(p.Width >= ViewSettings.MinWidth && p.Height >= ViewSettings.MinHeight);
                Assert.IsTrue(p.Hints == 1 || p.Hints == 2 || p.Hints == 3 || p.Hints == ViewSettings.HintsAll);
            }
            var q = ViewSettings.Parse("width=-5\nhints=7\nx=1");
            Assert.AreEqual(ViewSettings.MinWidth, q.Width);
            Assert.AreEqual(ViewSettings.HintsAll, q.Hints);
            Assert.IsFalse(q.HasPosition); // x without y
        }

        [Test]
        public void ZoomClamps()
        {
            var s = new ViewSettings { ZoomIndex = 0 };
            Assert.IsFalse(s.ZoomIn());
            Assert.IsTrue(s.ZoomOut());
            s.ZoomIndex = ViewSettings.ZoomSpans.Length - 1;
            Assert.IsFalse(s.ZoomOut());
        }
    }

    [TestFixture]
    public class TextTests
    {
        [Test]
        public void Formats()
        {
            Assert.AreEqual("172 m", TextCache.Distance(172.2));
            Assert.AreEqual("1.0 km", TextCache.Distance(999.6));
            Assert.AreEqual("1.2 km", TextCache.Distance(1234));
            Assert.AreEqual("--", TextCache.Distance(double.NaN));
            Assert.AreEqual("far", TextCache.Distance(5e6));
            Assert.AreEqual("000°", TextCache.Bearing(359.7));
            Assert.AreEqual("090°", TextCache.Bearing(90));
            Assert.AreEqual("Ø 600 m", TextCache.Span(5));
            Assert.AreEqual("Ø 1.5 km", TextCache.Span(7));
        }

        [Test]
        public void CachedStringsAreReused()
        {
            Assert.IsTrue(ReferenceEquals(TextCache.Distance(321), TextCache.Distance(321.2)));
            Assert.IsTrue(ReferenceEquals(TextCache.Bearing(12), TextCache.Bearing(12.3)));
        }
    }

    [TestFixture]
    public class WindowHitTests
    {
        [Test]
        public void EdgesCornersCaption()
        {
            Assert.AreEqual(WindowHit.HTTOPLEFT, WindowHit.Classify(2, 2, 400, 400, 1, false, false));
            Assert.AreEqual(WindowHit.HTBOTTOMRIGHT, WindowHit.Classify(398, 398, 400, 400, 1, false, false));
            Assert.AreEqual(WindowHit.HTLEFT, WindowHit.Classify(2, 200, 400, 400, 1, false, false));
            Assert.AreEqual(WindowHit.HTBOTTOM, WindowHit.Classify(200, 397, 400, 400, 1, false, false));
            Assert.AreEqual(WindowHit.HTCAPTION, WindowHit.Classify(200, 200, 400, 400, 1, false, false));
            Assert.AreEqual(WindowHit.HTCLIENT, WindowHit.Classify(200, 200, 400, 400, 1, true, false));
            Assert.AreEqual(WindowHit.HTCLIENT, WindowHit.Classify(2, 2, 400, 400, 1, false, true));
            // DPI 2.0: wider grip
            Assert.AreEqual(WindowHit.HTRIGHT, WindowHit.Classify(386, 200, 400, 400, 2, false, false));
        }
    }
}
