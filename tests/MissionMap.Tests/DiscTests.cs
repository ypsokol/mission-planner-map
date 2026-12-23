using System;
using MissionMap.Core;
using NUnit.Framework;

namespace MissionMap.Tests
{
    [TestFixture]
    public class DiscTests
    {
        static ViewSettings Vs() { return new ViewSettings { Mode = ViewMode.Disc, AutoZoom = false, ZoomIndex = 5 }; }

        /// <summary>Builds frames 0.1 s apart (smoothing, flow, hysteresis need history) and returns the last scene.</summary>
        static Scene Run(SceneBuilder b, Mission m, ViewSettings vs, Func<int, VehicleSample> at, int frames, double t0 = 10, int w = 940, int h = 700)
        {
            var s = new Scene();
            for (int i = 0; i < frames; i++)
            {
                var v = at(i);
                var inp = T.Input(v, true);
                inp.NowSec = t0 + i * 0.1;
                b.Build(s, m, ref inp, vs, w, h, 1f);
            }
            return s;
        }

        // leg WP0 (0,0) -> WP1 (0,500) runs due north
        static Mission Leg() { return T.Mission(new[] { T.Wp(0, 0, 0), T.Wp(1, 0, 500), T.Wp(2, 300, 700) }); }

        static bool InsideEllipse(Scene s, double x, double y)
        {
            double ex = (x - s.Cx) / s.R, ey = (y - s.Cy) / s.Ry;
            return ex * ex + ey * ey <= 1.0001;
        }

        [Test]
        public void GroundIsAFlatEllipseAndEverythingDrawnIsInside()
        {
            var m = T.Mission(T.DesignMission());
            var s = Run(new SceneBuilder(), m, Vs(), i => T.Vehicle(1066, 330, 354, 5, 14.5, 356), 5);
            Assert.AreEqual(ViewMode.Disc, s.Mode);
            double ratio = s.Ry / s.R;
            Assert.IsTrue(ratio >= Layout.DiscMinRatio - 1e-6 && ratio <= Layout.DiscMaxRatio + 1e-6, "ratio " + ratio);
            Assert.IsTrue(s.VY > s.Cy, "flying forward: the drone sits below the middle");
            Assert.IsTrue(InsideEllipse(s, s.VX, s.VY));
            Assert.IsTrue(s.DotCount > 0);
            for (int i = 0; i < s.DotCount; i++) Assert.IsTrue(InsideEllipse(s, s.Dots[i].X, s.Dots[i].Y), "dot " + s.Dots[i].Text);
            Assert.IsTrue(InsideEllipse(s, s.HeadX, s.HeadY) && InsideEllipse(s, s.CourseX, s.CourseY), "nose and path stop inside the rim");
            Assert.IsTrue(s.HintCount > 0, "waypoints beyond the rim get pointers");
            for (int i = 0; i < s.HintCount; i++) Assert.IsTrue(InsideEllipse(s, s.Hints[i].X, s.Hints[i].Y), "pointer inside the rim");
            // the active and planned legs are replaced by the corridor
            for (int i = 0; i < s.LegCount; i++) Assert.IsTrue(s.Legs[i].Kind != LegKind.Active && s.Legs[i].Kind != LegKind.Planned);
        }

        [Test]
        public void FartherWaypointsAreDrawnSmaller()
        {
            var m = T.Mission(new[] { T.Wp(0, 0, 0), T.Wp(1, 0, 100), T.Wp(2, 0, 250) });
            var s = Run(new SceneBuilder(), m, Vs(), i => T.Vehicle(0, 0, 0, 1, 10), 3);
            float near = 0, far = 0;
            for (int i = 0; i < s.DotCount; i++) { if (s.Dots[i].Text == "1") near = s.Dots[i].Sc; if (s.Dots[i].Text == "2") far = s.Dots[i].Sc; }
            Assert.IsTrue(near > 0 && far > 0 && far < near, "near " + near + " far " + far);
        }

        [Test]
        public void CorridorHalfWidthDecidesOnTrack()
        {
            var vs = Vs(); // corridor ±8 m
            var b = new SceneBuilder(); var m = Leg();
            var s = Run(b, m, vs, i => T.Vehicle(7.9, 200, 0, 1), 3);
            Assert.IsTrue(s.CorrOn); Assert.IsFalse(s.CorrOff); Assert.IsTrue(s.OffText == null);
            s = Run(b, m, vs, i => T.Vehicle(8.1, 200, 0, 1), 3, 11);
            Assert.IsTrue(s.CorrOff, "8.1 m is outside ±8 m");
            Assert.AreEqual("OFF TRACK 8 m", s.OffText);
            s = Run(b, m, vs, i => T.Vehicle(7.5, 200, 0, 1), 3, 12);
            Assert.IsTrue(s.CorrOff, "hysteresis: 7.5 m does not flip back at once");
            s = Run(b, m, vs, i => T.Vehicle(6.5, 200, 0, 1), 3, 13);
            Assert.IsFalse(s.CorrOff, "6.5 m is clearly back inside");
            s = Run(b, m, vs, i => T.Vehicle(-9, 200, 0, 1), 3, 14);
            Assert.IsTrue(s.CorrOff, "the left side counts the same");
        }

        [Test]
        public void CorridorSettingChangesTheWidth()
        {
            var vs = Vs(); vs.CorridorM = 20;
            var s = Run(new SceneBuilder(), Leg(), vs, i => T.Vehicle(15, 200, 0, 1), 3);
            Assert.IsFalse(s.CorrOff, "15 m is inside ±20 m");
            Assert.AreEqual(20, ViewSettings.Parse("corridor=20").CorridorM);
            Assert.AreEqual(50, ViewSettings.Parse("corridor=900").CorridorM);
            Assert.AreEqual(2, ViewSettings.Parse("corridor=0").CorridorM);
        }

        [Test]
        public void CorridorGeometryFollowsTheLeg()
        {
            var s = Run(new SceneBuilder(), Leg(), Vs(), i => T.Vehicle(0, 200, 0, 1), 3);
            Assert.IsTrue(s.CorrOn);
            // heading north, leg north: the ribbon runs straight up; its end is above its start, left edge left of the right edge
            Assert.IsTrue(s.CorrY[2] < s.CorrY[1] - 20, "end above start");
            Assert.AreEqual(s.CorrX[0], s.CorrX[3], 0.5);
            Assert.IsTrue(s.CorrX[0] < s.CorrX[1] - 2, "has width");
            Assert.IsTrue(s.CorrBarCount > 3 && s.CorrBarCount <= Layout.CorridorBarMax);
            for (int i = 0; i < s.CorrBarCount; i++) Assert.IsTrue(T.Finite(s.CorrBarX1[i]) && s.CorrBarA[i] > 0);
        }

        [Test]
        public void ReturnHomeCorridorRunsToHome()
        {
            var vs = Vs();
            var m = T.Mission(T.DesignMission());
            var b = new SceneBuilder();
            var s = Run(b, m, vs, i => { var v = T.Vehicle(560, 380, 285, 5, 15); v.Mode = "RTL"; return v; }, 4);
            Assert.IsTrue(s.ReturningHome && s.CorrOn);
            Assert.IsFalse(s.CorrOff, "the leg starts where the return began, so the drone is on it");
            for (int i = 0; i < s.LegCount; i++) Assert.IsTrue(s.Legs[i].Kind != LegKind.Active);
        }

        [Test]
        public void TapeMarksFollowCourseAndTarget()
        {
            // heading east, leg north: the target is 90° to the left, the course (east) is dead ahead
            var s = Run(new SceneBuilder(), Leg(), Vs(), i => T.Vehicle(0, 200, 90, 1, 10, 90), 3);
            Assert.IsTrue(s.TapeOn);
            Assert.AreEqual(90, s.TapeHdg, 0.01);
            Assert.IsTrue(s.TapeCourseOn); Assert.AreEqual(0, s.TapeCourseRel, 0.01);
            Assert.IsTrue(s.TapeTargetOn); Assert.AreEqual(-90, s.TapeTargetRel, 0.6); Assert.AreEqual(0, s.TapeTargetDeg, 0.6);
            s = Run(new SceneBuilder(), Leg(), Vs(), i => T.Vehicle(0, 200, double.NaN, 1, 0), 3);
            Assert.IsFalse(s.TapeOn, "no heading, no tape marks");
        }

        [Test]
        public void FlyingBackwardsMovesTheDroneUp()
        {
            var b = new SceneBuilder(); var m = Leg();
            var fwd = Run(b, m, Vs(), i => T.Vehicle(0, 200, 0, 1, 8, 0), 30);
            float vyFwd = fwd.VY;
            var back = Run(b, m, Vs(), i => T.Vehicle(0, 200, 180, 1, 8, 0), 40, 14);
            Assert.IsTrue(back.VY < back.Cy, "backwards: above the middle, room behind");
            Assert.IsTrue(back.VY < vyFwd - 40, "moved up by a good margin");
            // and it eases: one frame after the turn it has not jumped all the way
            var b2 = new SceneBuilder();
            Run(b2, m, Vs(), i => T.Vehicle(0, 200, 0, 1, 8, 0), 30);
            var one = Run(b2, m, Vs(), i => T.Vehicle(0, 200, 180, 1, 8, 0), 1, 13.1);
            Assert.IsTrue(one.VY > back.VY + 20, "eased, not jumped");
        }

        [Test]
        public void BarsFlowWhileFlyingAndStopWhenHovering()
        {
            var vs = Vs(); var m = Leg();
            var b = new SceneBuilder();
            var s = Run(b, m, vs, i => T.Vehicle(0, 100, 0, 1, 12, 0), 3);
            float a0 = s.CorrBarY1[0];
            long h0 = s.Hash;
            s = Run(b, m, vs, i => T.Vehicle(0, 100, 0, 1, 12, 0), 4, 10.3);
            Assert.IsTrue(Math.Abs(s.CorrBarY1[0] - a0) > 0.5 || s.Hash != h0, "bars moved");
            s = Run(b, m, vs, i => T.Vehicle(0, 100, 0, 1, 0.3, 0), 3, 11);
            float hoverY = s.CorrBarY1[0];
            s = Run(b, m, vs, i => T.Vehicle(0, 100, 0, 1, 0.3, 0), 10, 11.3);
            Assert.AreEqual(hoverY, s.CorrBarY1[0], 0.01, "hovering: the bars stand still");
            // motion off: same state, no flow at all
            var off = Vs(); off.Motion = false;
            var b2 = new SceneBuilder();
            var p = Run(b2, m, off, i => T.Vehicle(0, 100, 0, 1, 12, 0), 3);
            long hp = p.Hash;
            p = Run(b2, m, off, i => T.Vehicle(0, 100, 0, 1, 12, 0), 10, 10.3);
            Assert.AreEqual(hp, p.Hash, "motion off: still picture");
            Assert.IsFalse(p.PulseOn);
        }

        [Test]
        public void BarSpacingStaysFixedOnLongLegs()
        {
            var shortLeg = Leg();
            var longLeg = T.Mission(new[] { T.Wp(0, 0, 0), T.Wp(1, 0, 3000) });
            var a = Run(new SceneBuilder(), shortLeg, Vs(), i => T.Vehicle(0, 100, 0, 1, 12, 0), 3);
            var b = Run(new SceneBuilder(), longLeg, Vs(), i => T.Vehicle(0, 100, 0, 1, 12, 0), 3);
            Assert.IsTrue(a.CorrBarCount > 3 && b.CorrBarCount > 3, "bars " + a.CorrBarCount + " / " + b.CorrBarCount);
            float da = Math.Abs(a.CorrBarY1[1] - a.CorrBarY1[2]), db = Math.Abs(b.CorrBarY1[1] - b.CorrBarY1[2]);
            Assert.AreEqual(da, db, 0.5, "same spacing on a 500 m and a 3000 m leg");
            for (int q = 0; q < 4; q++) Assert.IsTrue(Math.Abs(b.CorrY[q]) < 20000, "corner stays near the screen");
        }

        [Test]
        public void NorthUpAnchorFollowsTheScreenCourse()
        {
            var vs = Vs(); vs.Orient = MapOrientation.NorthUp;
            // nose points south, the drone moves north = up the screen: forward, so the drone stays below the middle
            var s = Run(new SceneBuilder(), Leg(), vs, i => T.Vehicle(0, 100, 180, 1, 12, 0), 40);
            Assert.IsTrue(s.VY > s.Cy, "north-up, course up the screen: forward anchor");
            // moving south on the screen: backwards anchor, drone above the middle
            s = Run(new SceneBuilder(), Leg(), vs, i => T.Vehicle(0, 100, 180, 1, 12, 180), 40);
            Assert.IsTrue(s.VY < s.Cy, "course down the screen: backwards anchor");
        }

        [Test]
        public void NoIdlePulseWhileDisarmed()
        {
            Func<int, VehicleSample> ground = i => { var v = T.Vehicle(0, 100, 0, 1, 0, 0); v.Armed = false; return v; };
            var s = Run(new SceneBuilder(), Leg(), Vs(), ground, 3);
            Assert.IsFalse(s.PulseOn);
            long h = s.Hash;
            var b = new SceneBuilder();
            Run(b, Leg(), Vs(), ground, 3);
            s = Run(b, Leg(), Vs(), ground, 20, 10.3);
            Assert.AreEqual(h, s.Hash, "disarmed on the ground: the picture does not change, so no repaint");
        }

        [Test]
        public void HashTracksTheDiscState()
        {
            var b = new SceneBuilder(); var m = Leg();
            var a = Run(b, m, Vs(), i => T.Vehicle(0, 200, 0, 1, 12, 0), 3);
            long ha = a.Hash;
            var c = Run(b, m, Vs(), i => T.Vehicle(12, 200, 0, 1, 12, 0), 3, 10.3);
            Assert.IsTrue(c.Hash != ha, "off-track state changes the picture");
        }

        [Test]
        public void SettingsMigrateAndRoundTrip()
        {
            Assert.AreEqual(ViewMode.Disc, ViewSettings.Parse("").Mode, "no file: the new view");
            Assert.AreEqual(ViewMode.Disc, ViewSettings.Parse("x=1").Mode);
            Assert.AreEqual(ViewMode.Ring, ViewSettings.Parse("mode=ring").Mode, "an explicit choice is kept");
            Assert.AreEqual(ViewMode.Focus, ViewSettings.Parse("mode=focus").Mode);
            var s = new ViewSettings { Mode = ViewMode.Disc, Motion = false, CorridorM = 12 };
            var p = ViewSettings.Parse(s.Serialize());
            Assert.AreEqual(ViewMode.Disc, p.Mode); Assert.IsFalse(p.Motion); Assert.AreEqual(12, p.CorridorM);
            Assert.IsTrue(ViewSettings.Parse("motion=1").Motion);
        }

        [Test]
        public void HostileInputNeverThrowsAndStaysFinite()
        {
            var r = new Random(5);
            var b = new SceneBuilder(); var m = T.Mission(T.DesignMission());
            var vs = Vs();
            var s = new Scene();
            foreach (int size in new[] { 40, 120, 300, 940, 3000 })
                for (int i = 0; i < 400; i++)
                {
                    var v = T.Vehicle((r.NextDouble() - 0.5) * 4000, (r.NextDouble() - 0.5) * 4000, r.NextDouble() * 720 - 180, r.Next(0, 9), r.NextDouble() * 30, r.NextDouble() * 360);
                    if (r.Next(10) == 0) v.HeadingDeg = double.NaN;
                    if (r.Next(12) == 0) v.Mode = "RTL";
                    var inp = T.Input(v, r.Next(5) != 0);
                    inp.NowSec = r.Next(20) == 0 ? double.NaN : i * 0.1;
                    vs.ZoomIndex = r.Next(-1, 16); vs.CorridorM = r.Next(1, 60);
                    b.Build(s, m, ref inp, vs, size, size * 3 / 4, 0.5f + (float)r.NextDouble() * 2.5f);
                    if (s.CorrOn) for (int q = 0; q < 4; q++) Assert.IsTrue(T.Finite(s.CorrX[q]) && T.Finite(s.CorrY[q]));
                    Assert.IsTrue(s.CorrBarCount >= 0 && s.CorrBarCount <= Layout.CorridorBarMax);
                    for (int q = 0; q < s.CorrBarCount; q++) Assert.IsTrue(T.Finite(s.CorrBarX1[q]) && T.Finite(s.CorrBarY2[q]));
                    if (s.HasVehicle) Assert.IsTrue(T.Finite(s.VX) && T.Finite(s.VY));
                }
        }
    }
}
