using System;
using MissionMap.Core;
using NUnit.Framework;

namespace MissionMap.Tests
{
    /// <summary>The "design" setting: saved, read back, and never able to spoil an old settings file.</summary>
    [TestFixture]
    public class DesignSettingsTests
    {
        static readonly MapDesign[] All = (MapDesign[])Enum.GetValues(typeof(MapDesign));

        [Test]
        public void EveryDesignRoundTripsWithEveryView()
        {
            foreach (var d in All)
                foreach (ViewMode m in Enum.GetValues(typeof(ViewMode)))
                {
                    var p = ViewSettings.Parse(new ViewSettings { Design = d, Mode = m }.Serialize());
                    Assert.AreEqual(d, p.Design);
                    Assert.AreEqual(m, p.Mode, d + ": the Original view is kept");
                    Assert.AreEqual(d == MapDesign.Original ? m : ViewMode.Ring, p.View, d + " " + m);
                }
        }

        [Test]
        public void FileNamesAreFixed()
        {
            // users have these words in their files: they must not change
            var names = new[] { "original", "blob", "blobpro", "toy", "zero" };
            Assert.AreEqual(names.Length, All.Length);
            for (int i = 0; i < names.Length; i++)
            {
                Assert.IsTrue(new ViewSettings { Design = (MapDesign)i }.Serialize().Contains("\ndesign=" + names[i] + "\n"), names[i]);
                Assert.AreEqual((MapDesign)i, ViewSettings.Parse("design=" + names[i].ToUpperInvariant() + " \r\n").Design);
            }
        }

        [Test]
        public void OldAndDamagedFilesOpenAsBefore()
        {
            foreach (var mode in new[] { "disc", "ring", "focus" })
            {
                var p = ViewSettings.Parse("mode=" + mode + "\nzoom=7\n"); // a 1.5.0 file
                Assert.AreEqual(MapDesign.Original, p.Design);
                Assert.AreEqual(mode, p.View.ToString().ToLowerInvariant());
                Assert.AreEqual(7, p.ZoomIndex);
            }
            foreach (var bad in new[] { "", " ", "=", "blob pro", "2", "-1", "99999999999999", "\u0000", "blob\u200b", new string('b', 60000) })
                Assert.AreEqual(MapDesign.Original, ViewSettings.Parse("design=" + bad + "\nmode=ring").Design, "bad value");
            Assert.AreEqual(MapDesign.Original, ViewSettings.Parse(null).Design, "new install");
            Assert.AreEqual(ViewMode.Disc, ViewSettings.Parse(null).View);
        }

        [Test]
        public void RandomFilesNeverThrowAndAlwaysSaveAgain()
        {
            int seed = Environment.TickCount;
            Console.WriteLine("    seed " + seed);
            var r = new Random(seed);
            const string chars = "design=blobprotyzer\n\r #=0129-\u0000\u20ac";
            for (int i = 0; i < 20000; i++)
            {
                var c = new char[r.Next(0, 60)];
                for (int k = 0; k < c.Length; k++) c[k] = chars[r.Next(chars.Length)];
                var p = ViewSettings.Parse("design=" + new string(c));
                Assert.IsTrue(Enum.IsDefined(typeof(MapDesign), p.Design));
                Assert.AreEqual(p.Design, ViewSettings.Parse(p.Serialize()).Design);
            }
        }
    }
}
