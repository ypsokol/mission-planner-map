using System;
using MissionMap.Core;
using NUnit.Framework;

namespace MissionMap.Tests
{
    [TestFixture]
    public class AutoZoomTests
    {
        [Test]
        public void FollowCurveValues()
        {
            // user zoom 300 m radius: radius = 1.4 x distance, from 214 m in
            Assert.AreEqual(300, AutoZoom.CurveRadius(600, 300, 0, false), 1e-9);
            Assert.AreEqual(300, AutoZoom.CurveRadius(250, 300, 0, false), 1e-9);
            Assert.AreEqual(140, AutoZoom.CurveRadius(100, 300, 0, false), 1e-9);
            Assert.AreEqual(28, AutoZoom.CurveRadius(20, 300, 0, false), 1e-9);
            Assert.AreEqual(15, AutoZoom.CurveRadius(5, 300, 0, false), 1e-9);
            Assert.AreEqual(5, AutoZoom.CurveRadius(2, 300, 0, true), 1e-9, "last waypoint / home: 5 m");
            Assert.AreEqual(7, AutoZoom.CurveRadius(5, 300, 0, true), 1e-9);
            // big user zoom (1 km radius): starts exactly at 500 m with no jump
            Assert.AreEqual(1000, AutoZoom.CurveRadius(500, 1000, 0, false), 1e-9);
            Assert.AreEqual(1000, AutoZoom.CurveRadius(499.999, 1000, 0, false), 0.01);
            Assert.AreEqual(400, AutoZoom.CurveRadius(200, 1000, 0, false), 1e-9);
            // speed floor: 15 m/s never closer than 45 m (3 s of flight)
            Assert.AreEqual(45, AutoZoom.CurveRadius(10, 300, 15, false), 1e-9);
            Assert.AreEqual(300, AutoZoom.CurveRadius(double.NaN, 300, 0, false), 1e-9);
            Assert.AreEqual(300, AutoZoom.CurveRadius(-1, 300, 0, false), 1e-9);
        }

        [Test]
        public void TargetStaysAtTheSamePartOfTheRing()
        {
            foreach (double d in new[] { 150.0, 80, 40, 20 })
            {
                double r = AutoZoom.CurveRadius(d, 300, 0, false);
                Assert.AreEqual(1 / 1.4, d / r, 1e-9, "waypoint at 71 % of the radius at " + d + " m");
            }
        }

        static double[] Fly(double speed, out double maxRatio)
        {
            // A(0) -> B(400) -> C(800) along a line at the given speed, 10 Hz; record span at d = 100, 30, 10 before and after B
            var a = new AutoZoom();
            var rec = new double[6];
            double t = 0, last = double.NaN, pos = 0;
            maxRatio = 1;
            while (pos < 700)
            {
                bool past = pos >= 400;
                double dT = past ? 800 - pos : 400 - pos, dP = past ? pos - 400 : pos;
                double v = a.Update(true, 600, dT, dP, speed, false, past ? 2 : 1, t);
                if (!double.IsNaN(last)) maxRatio = Math.Max(maxRatio, Math.Max(v / last, last / v));
                last = v;
                double before = 400 - pos, after = pos - 400;
                if (!past)
                {
                    if (before <= 100 && rec[0] == 0) rec[0] = v;
                    if (before <= 30 && rec[1] == 0) rec[1] = v;
                    if (before <= 10 && rec[2] == 0) rec[2] = v;
                }
                else
                {
                    if (after >= 10 && rec[3] == 0) rec[3] = v;
                    if (after >= 30 && rec[4] == 0) rec[4] = v;
                    if (after >= 100 && rec[5] == 0) rec[5] = v;
                }
                pos += speed * 0.1; t += 0.1;
            }
            return rec;
        }

        [Test]
        public void FastAndSymmetric()
        {
            double maxRatio;
            var r = Fly(5, out maxRatio);
            Console.WriteLine("    5 m/s, span before 100/30/10 m: " + r[0].ToString("0") + "/" + r[1].ToString("0") + "/" + r[2].ToString("0")
                              + "  after 10/30/100 m: " + r[3].ToString("0") + "/" + r[4].ToString("0") + "/" + r[5].ToString("0") + "  max step x" + maxRatio.ToString("0.000"));
            // within 12 % of the ideal curve both ways (fast smoothing)
            double[] d = { 100, 30, 10, 10, 30, 100 };
            for (int i = 0; i < 6; i++)
            {
                double ideal = 2 * AutoZoom.CurveRadius(d[i], 300, 5, false);
                Assert.IsTrue(Math.Abs(r[i] - ideal) / ideal < 0.12, "point " + i + ": " + r[i].ToString("0.0") + " vs " + ideal.ToString("0.0"));
            }
            Assert.IsTrue(maxRatio <= Math.Exp(3.0 * 0.1) + 1e-9, "rate limit x20/s");
            var f = Fly(15, out maxRatio);
            Console.WriteLine("    15 m/s, span at 10 m before: " + f[2].ToString("0") + " (speed floor 90)");
            Assert.IsTrue(f[2] >= 89);
        }

        [Test]
        public void UserZoomChangesAreNotAnimatedWhenFar()
        {
            var a = new AutoZoom();
            a.Update(true, 600, 900, 900, 5, false, 1, 0);
            Assert.AreEqual(1000, a.Update(true, 1000, 900, 900, 5, false, 1, 0.1), 1e-9);
            Assert.IsFalse(a.Active);
        }

        [Test]
        public void ManualZoomHoldsUntilNextTarget()
        {
            var a = new AutoZoom();
            for (int i = 0; i < 30; i++) a.Update(true, 600, 20, 300, 2, false, 5, i * 0.1);
            Assert.IsTrue(a.Active);
            double s0 = a.SpanM;
            Assert.IsTrue(a.Nudge(true));
            Assert.AreEqual(s0 / 1.5, a.SpanM, 1e-6);
            Assert.AreEqual(s0 / 1.5, a.Update(true, 600, 8, 300, 2, false, 5, 3.1), 1e-6);
            for (int i = 0; i < 20; i++) a.Nudge(true);
            Assert.AreEqual(10, a.SpanM, 1e-6, "hand zoom floor 5 m radius");
            a.Update(true, 600, 150, 5, 2, false, 6, 3.2);
            Assert.IsFalse(a.Held);
            Assert.IsTrue(a.Active);
            var b = new AutoZoom();
            b.Update(true, 600, 900, 900, 2, false, 1, 0);
            Assert.IsFalse(b.Nudge(true));
        }

        [Test]
        public void DisabledOrBadInput()
        {
            var a = new AutoZoom();
            for (int i = 0; i < 30; i++) a.Update(true, 600, 10, 300, 1, false, 5, i * 0.1);
            Assert.AreEqual(600, a.Update(false, 600, 10, 300, 1, false, 5, 3.1), 1e-9);
            Assert.AreEqual(600, a.Update(true, 600, double.NaN, double.NaN, 1, false, 5, 3.2), 1e-9);
            Assert.AreEqual(600, a.Update(true, 600, 10, 300, 1, false, 5, double.NaN), 1e-9);
            a.Update(true, 600, 10, 300, 1, false, 5, 10);
            Assert.AreEqual(30, a.Update(true, 600, 10, 300, 1, false, 5, 1), 1e-6, "time back: snaps");
        }

        [Test]
        public void SceneUsesFinalRadiusAtLastWaypoint()
        {
            var m = T.Mission(T.DesignMission());
            var b = new SceneBuilder();
            var s = new Scene();
            // 2 m from WP7 (240,520), the last waypoint, hovering
            for (int i = 0; i < 40; i++)
            {
                var v = T.Vehicle(240, 518, 0, 7, 0.2);
                var inp = T.Input(v); inp.NowSec = i * 0.1;
                b.Build(s, m, ref inp, new ViewSettings(), 600, 600, 1f);
            }
            Console.WriteLine("    2 m from the last waypoint: " + s.SpanText);
            Assert.AreEqual(10, s.SpanM, 0.2);
            Assert.IsTrue(s.SpanText.EndsWith(" m AUTO"));
        }

        [Test]
        public void SettingAndText()
        {
            Assert.IsFalse(ViewSettings.Parse("autozoom=0").AutoZoom);
            Assert.IsTrue(ViewSettings.Parse("").AutoZoom);
            Assert.AreEqual("Ø 45 m AUTO", TextCache.SpanAuto(45.3));
        }
    }

    [TestFixture]
    public class ModeTests
    {
        static Scene Build(VehicleSample v, ViewSettings vs = null, Mission m = null)
        {
            var b = new SceneBuilder();
            var s = new Scene();
            var inp = T.Input(v);
            b.Build(s, m ?? T.Mission(T.DesignMission()), ref inp, vs ?? new ViewSettings { ZoomIndex = 9 }, 600, 600, 1f);
            return s;
        }

        [Test]
        public void RtlRetargetsEverythingToHome()
        {
            var v = T.Vehicle(1068, 390, 250, 5); v.Mode = "RTL";
            var s = Build(v);
            Assert.IsTrue(s.ReturningHome);
            Assert.AreEqual("RTL  ›  HOME", s.ModeText);
            Assert.AreEqual("HOME", s.InfoWp);
            Assert.AreEqual("1.1 km", s.InfoDist);
            int active = 0, other = 0;
            for (int i = 0; i < s.LegCount; i++) { if (s.LKind[i] == LegKind.Active) active++; else if (s.LKind[i] != LegKind.Done) other++; }
            Assert.AreEqual(1, active, "one blue line: to home");
            Assert.AreEqual(0, other, "all mission legs grey");
            bool homeTarget = false, wpTarget = false;
            for (int i = 0; i < s.DotCount; i++) { if (s.DKind[i] == DotKind.HomeTarget) homeTarget = true; if (s.DKind[i] == DotKind.Target) wpTarget = true; }
            Assert.IsTrue(homeTarget); Assert.IsFalse(wpTarget);
            Assert.IsTrue(s.TurnVisible);
        }

        [Test]
        public void RtlUsesTheVehicleHomeOverTheMissionHome()
        {
            var v = T.Vehicle(1068, 390, 250, 5); v.Mode = "SmartRTL";
            double la, lo; T.Offset(1000, 300, out la, out lo); v.HomeLat = la; v.HomeLon = lo;
            var s = Build(v);
            Assert.IsTrue(s.ReturningHome);
            Assert.AreEqual("113 m", s.InfoDist);
        }

        [Test]
        public void RtlFarFromHomeShowsHomeHintAsTarget()
        {
            var v = T.Vehicle(1068, 390, 250, 5); v.Mode = "RTL";
            var s = Build(v, new ViewSettings { ZoomIndex = 4 });
            bool hint = false;
            for (int i = 0; i < s.HintCount; i++) if (s.HHome[i]) { hint = true; Assert.IsTrue(s.HTarget[i]); }
            Assert.IsTrue(hint);
            for (int i = 0; i < s.HintCount; i++) Assert.IsTrue(s.HHome[i], "no waypoint hints in RTL");
        }

        [Test]
        public void LandAndOtherModes()
        {
            var v = T.Vehicle(1040, 556, 30, 5, 0.3); v.Mode = "Land";
            var s = Build(v);
            Assert.IsTrue(s.Landing); Assert.AreEqual("LAND", s.ModeText);
            Assert.IsFalse(s.InfoVisible); Assert.IsFalse(s.TurnVisible);
            for (int i = 0; i < s.LegCount; i++) Assert.AreEqual(LegKind.Done, s.LKind[i]);
            v.Mode = "Loiter";
            s = Build(v);
            Assert.AreEqual("LOITER", s.ModeText); Assert.IsFalse(s.ReturningHome);
            Assert.AreEqual("WP 5", s.InfoWp);
            v.Mode = "Auto";
            Assert.IsTrue(Build(v).ModeText == null, "AUTO: no chip");
            v.Mode = null;
            Assert.IsTrue(Build(v).ModeText == null);
        }

        [Test]
        public void StraightBoldPrediction()
        {
            var v = T.Vehicle(1068, 390, 350, 5, 12, 345);
            var s = Build(v, new ViewSettings { ZoomIndex = 7 });
            // 1.3.3: path and nose line both end at the edge of the map (inside the ring band)
            double cl = Math.Sqrt((s.CourseX - s.VX) * (s.CourseX - s.VX) + (s.CourseY - s.VY) * (s.CourseY - s.VY));
            double hl = Math.Sqrt((s.HeadX - s.VX) * (s.HeadX - s.VX) + (s.HeadY - s.VY) * (s.HeadY - s.VY));
            Assert.AreEqual(s.R - 30, cl, 0.5, "path to the edge");
            Assert.AreEqual(s.R - 30, hl, 0.5, "nose line to the edge");
            // ticks collinear with the path, one per step, step * speed apart
            Assert.IsTrue(s.PredCount >= 1 && s.PredStepSec > 0);
            double dx = s.CourseX - s.VX, dy = s.CourseY - s.VY;
            double mpp = s.SpanM / (2 * s.R);
            for (int i = 0; i < s.PredCount; i++)
            {
                double cross = (s.PredX[i] - s.VX) * dy - (s.PredY[i] - s.VY) * dx;
                Assert.IsTrue(Math.Abs(cross) / cl < 0.05);
                double di = Math.Sqrt((s.PredX[i] - s.VX) * (s.PredX[i] - s.VX) + (s.PredY[i] - s.VY) * (s.PredY[i] - s.VY));
                Assert.AreEqual(12.0 * s.PredStepSec * (i + 1), di * mpp, 1.0, "tick " + i);
            }
            Console.WriteLine("    ticks every " + s.PredStepSec + " s, " + s.PredCount + " in the ring");
            // Focus: to the window edge
            var f = Build(v, new ViewSettings { ZoomIndex = 7, Mode = ViewMode.Focus });
            Assert.IsTrue(f.CourseX < 6 || f.CourseX > f.W - 6 || f.CourseY < 6 || f.CourseY > f.H - 6, "Focus path reaches the window edge");
            Assert.IsTrue(f.HeadX < 6 || f.HeadX > f.W - 6 || f.HeadY < 6 || f.HeadY > f.H - 6, "Focus nose line reaches the window edge");
        }

        [Test]
        public void LinkBackForTwoSeconds()
        {
            var f = new TelemetryFilter();
            var v = T.Vehicle(0, 0, 0, 1); v.PacketStamp = 1;
            f.Process(v, 0);
            var lost = f.Process(v, 6);
            Assert.AreEqual(LinkState.Lost, lost.Link); Assert.IsFalse(lost.LinkBack);
            v.PacketStamp = 2;
            Assert.IsTrue(f.Process(v, 6.5).LinkBack);
            v.PacketStamp = 3;
            Assert.IsTrue(f.Process(v, 8.0).LinkBack);
            v.PacketStamp = 4;
            Assert.IsFalse(f.Process(v, 8.6).LinkBack);
        }
    }
}
