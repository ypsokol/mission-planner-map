using System;
using MissionMap.Core;
using NUnit.Framework;

namespace MissionMap.Tests
{
    [TestFixture]
    public class PilotTests
    {
        static Scene Build(SceneBuilder b, Mission m, VehicleSample v, ViewSettings vs, double now = 0, int w = 600, int h = 600)
        {
            var s = new Scene();
            var inp = T.Input(v);
            inp.NowSec = now;
            b.Build(s, m, ref inp, vs, w, h, 1f);
            return s;
        }

        [Test]
        public void InfoLineContent()
        {
            var m = T.Mission(T.DesignMission());
            var s = Build(new SceneBuilder(), m, T.Vehicle(1068, 390, 352, 5, 12.4), new ViewSettings());
            Assert.IsTrue(s.InfoVisible);
            Assert.AreEqual("WP 5", s.InfoWp);
            Assert.AreEqual("351°", s.InfoBrg);
            Assert.AreEqual("172 m", s.InfoDist);
            Assert.AreEqual("0:14", s.InfoEta);
            s = Build(new SceneBuilder(), m, T.Vehicle(1068, 390, 352, 5, 12.4), new ViewSettings { InfoLine = false });
            Assert.IsFalse(s.InfoVisible);
            s = Build(new SceneBuilder(), m, T.Vehicle(1068, 390, 352, 5, 0.2), new ViewSettings());
            Assert.AreEqual("--:--", s.InfoEta, "hovering: ETA unknown");
        }

        [Test]
        public void TurnCueDirectionAndOnCourse()
        {
            var m = T.Mission(T.DesignMission());
            var b = new SceneBuilder();
            var s = Build(b, m, T.Vehicle(1068, 390, 5, 5), new ViewSettings());       // target at 351°, nose 5°
            Assert.IsTrue(s.TurnVisible); Assert.AreEqual(-1, s.TurnDir); Assert.AreEqual("14°", s.TurnText);
            s = Build(b, m, T.Vehicle(1068, 390, 340, 5), new ViewSettings());
            Assert.AreEqual(1, s.TurnDir); Assert.AreEqual("11°", s.TurnText);
            s = Build(b, m, T.Vehicle(1068, 390, 352, 5), new ViewSettings());
            Assert.AreEqual(0, s.TurnDir, "within 2° counts as on course");
            s = Build(b, m, T.Vehicle(1068, 390, double.NaN, 5), new ViewSettings());
            Assert.IsFalse(s.TurnVisible);
            s = Build(b, m, T.Vehicle(1068, 390, 171, 5), new ViewSettings());          // target behind
            Assert.AreEqual("180°", s.TurnText);
        }

        [Test]
        public void ArrivalPulseInsideDistance()
        {
            var m = T.Mission(T.DesignMission());
            var b = new SceneBuilder();
            // 20 m south of WP5 (1040,560)
            var s = Build(b, m, T.Vehicle(1040, 540, 0, 5), new ViewSettings(), 0.1);
            Assert.IsTrue(s.Arrival);
            float p1 = s.Pulse;
            s = Build(b, m, T.Vehicle(1040, 540, 0, 5), new ViewSettings(), 0.4);
            Assert.IsTrue(Math.Abs(s.Pulse - p1) > 0.05, "pulse moves with time");
            s = Build(b, m, T.Vehicle(1040, 520, 0, 5), new ViewSettings(), 0.4);       // 40 m
            Assert.IsFalse(s.Arrival);
            s = Build(b, m, T.Vehicle(1040, 520, 0, 5), new ViewSettings { ArrivalM = 50 }, 0.4);
            Assert.IsTrue(s.Arrival);
        }

        [Test]
        public void HomeHintWhenOffScreen()
        {
            var m = T.Mission(T.DesignMission());
            var s = Build(new SceneBuilder(), m, T.Vehicle(1068, 390, 352, 5), new ViewSettings { AutoZoom = false, ZoomIndex = 4 });
            int home = -1;
            for (int i = 0; i < s.HintCount; i++) if (s.HHome[i]) home = i;
            Assert.IsTrue(home >= 0, "home hinted");
            Assert.AreEqual("H", s.HNum[home]);
            Assert.AreEqual("1.1 km", s.HDist[home]);
            Assert.IsFalse(s.HTarget[home]);
            // zoomed out so home is inside the ring: drawn as the H dot, no hint
            s = Build(new SceneBuilder(), m, T.Vehicle(1068, 390, 352, 5), new ViewSettings { AutoZoom = false, ZoomIndex = 9 });
            for (int i = 0; i < s.HintCount; i++) Assert.IsFalse(s.HHome[i]);
            // Focus never draws the H dot, so home is always a hint
            s = Build(new SceneBuilder(), m, T.Vehicle(1068, 390, 352, 5), new ViewSettings { AutoZoom = false, ZoomIndex = 9, Mode = ViewMode.Focus });
            bool h = false;
            for (int i = 0; i < s.HintCount; i++) h |= s.HHome[i];
            Assert.IsTrue(h);
        }

        [Test]
        public void RingLeavesRoomForInfoLine()
        {
            var m = T.Mission(T.DesignMission());
            var a = Build(new SceneBuilder(), m, T.Vehicle(1068, 390, 352, 5), new ViewSettings { InfoLine = true });
            var b = Build(new SceneBuilder(), m, T.Vehicle(1068, 390, 352, 5), new ViewSettings { InfoLine = false });
            Assert.IsTrue(a.Cy - a.R >= 52 - 0.01, "ring top below the info line");
            Assert.IsTrue(a.R < b.R);
        }

        [Test]
        public void NextLegKind()
        {
            var m = T.Mission(T.DesignMission());
            var s = Build(new SceneBuilder(), m, T.Vehicle(1068, 390, 352, 5), new ViewSettings { ZoomIndex = 9 });
            int next = 0, far = 0;
            for (int i = 0; i < s.LegCount; i++) { if (s.LKind[i] == LegKind.Next) next++; if (s.LKind[i] == LegKind.Future) far++; }
            Assert.AreEqual(1, next);
            Assert.AreEqual(1, far);
        }

        [Test]
        public void CountdownRunsDownAndCatchesUp()
        {
            var c = new Countdown();
            Assert.AreEqual(100, c.Update(100, 0, 5), 1e-9);
            double v = 0;
            for (int i = 1; i <= 10; i++) v = c.Update(100 - i * 0.1, i * 0.1, 5); // estimate consistent with flying
            Assert.AreEqual(99, v, 0.05);
            // wobble: ±3 s noise on the estimate, shown value must move less than 1.5 s per update
            var r = new Random(4);
            double last = v, maxStep = 0, t = 1;
            for (int i = 0; i < 300; i++)
            {
                t += 0.1;
                double est = 99 - (t - 1) + (r.NextDouble() * 6 - 3);
                v = c.Update(est, t, 5);
                maxStep = Math.Max(maxStep, Math.Abs(v - last));
                last = v;
            }
            Console.WriteLine("    ETA wobble from ±3 s noise: max step " + maxStep.ToString("0.00") + " s per 0.1 s");
            Assert.IsTrue(maxStep < 0.6);
            // speed drops: estimate doubles -> taken at once
            v = c.Update(last * 2 + 20, t + 0.1, 5);
            Assert.AreEqual(last * 2 + 20, v, 1e-6);
            // new target resets
            Assert.AreEqual(7, c.Update(7, t + 0.2, 6), 1e-9);
            // catch-up: estimate 10 s lower (small change) is mostly taken within 3 s
            c.Reset(); c.Update(60, 0, 1);
            double tt = 0, val = 60;
            while (tt < 3) { tt += 0.1; val = c.Update(50 - tt, tt, 1); }
            Console.WriteLine("    ETA catch-up of a 10 s correction after 3 s: " + (val - (50 - tt)).ToString("0.00") + " s left");
            Assert.IsTrue(Math.Abs(val - (50 - tt)) < 1.5);
            Assert.IsTrue(double.IsNaN(c.Update(double.NaN, tt + 0.1, 1)));
            Assert.IsTrue(double.IsNaN(c.Value));
        }

        [Test]
        public void TextFormats()
        {
            Assert.AreEqual("0:14", TextCache.Clock(14.4));
            Assert.AreEqual("12:05", TextCache.Clock(725));
            Assert.AreEqual("1:02:03", TextCache.Clock(3723));
            Assert.AreEqual("--:--", TextCache.Clock(double.NaN));
            Assert.AreEqual("--:--", TextCache.Clock(40000));
            Assert.AreEqual("14°", TextCache.Deg(-14));
            Assert.AreEqual("180°", TextCache.Deg(999));
            Assert.AreEqual("WP 12", TextCache.Wp(12));
            Assert.IsTrue(ReferenceEquals(TextCache.Clock(14.2), TextCache.Clock(13.8)));
        }

        [Test]
        public void SettingsNewKeys()
        {
            var s = new ViewSettings { FullScreen = true, Monitor = "\\\\.\\DISPLAY2", Overlay = true, InfoLine = false, ArrivalM = 45 };
            var p = ViewSettings.Parse(s.Serialize());
            Assert.IsTrue(p.FullScreen); Assert.AreEqual("\\\\.\\DISPLAY2", p.Monitor);
            Assert.IsTrue(p.Overlay); Assert.IsFalse(p.InfoLine); Assert.AreEqual(45, p.ArrivalM);
            var q = ViewSettings.Parse("monitor=" + new string('x', 300) + "\u0001\narrival=1\n");
            Assert.AreEqual(64, q.Monitor.Length);
            Assert.AreEqual(5, q.ArrivalM);
            Assert.AreEqual(BackgroundMode.RingOnly, ViewSettings.Parse(new ViewSettings { Background = BackgroundMode.RingOnly }.Serialize()).Background);
            Assert.AreEqual(BackgroundMode.Transparent, ViewSettings.Parse("overlay=1").Background, "1.3 settings file still works");
            Assert.AreEqual(BackgroundMode.Solid, ViewSettings.Parse("background=bogus").Background);
            var d = new ViewSettings();
            Assert.IsTrue(d.InfoLine); Assert.IsFalse(d.Overlay); Assert.IsFalse(d.FullScreen); Assert.AreEqual(30, d.ArrivalM);
        }
    }
}
