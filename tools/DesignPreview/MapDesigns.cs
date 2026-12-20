using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;
using MissionMap.Core;
using MissionMap.Plugin;

namespace MissionMap.DesignPreview
{
    /// <summary>
    /// Satellite-map design study: renders the real overlay layer (transparency-key background) and writes the
    /// view transform, so a stand-in map image can be composited underneath for the previews.
    /// </summary>
    internal static class MapDesigns
    {
        const double Lat0 = 48.0, Lon0 = 35.0;
        static double MLon(double e) { return Lon0 + e / (111194.9 * Math.Cos(Lat0 * Math.PI / 180)); }
        static double MLat(double n) { return Lat0 + n / 111194.9; }
        static RawMissionItem Wp(int seq, double e, double n) { return new RawMissionItem { Seq = seq, Command = 16, Lat = MLat(n), Lon = MLon(e) }; }

        static void Shot(string dir, string name, ViewSettings vs, int w, int h, float k, double e, double n, double hdg, string mode, StringBuilder json)
        {
            var items = new[] { Wp(0, 0, 0), Wp(1, 120, 260), Wp(2, 520, 330), Wp(3, 760, 120), Wp(4, 1080, 210), Wp(5, 1040, 560), Wp(6, 620, 640), Wp(7, 240, 520) };
            var m = new Mission(); m.Update(items, items.Length);
            var v = new VehicleSample { Lat = MLat(n), Lon = MLon(e), HeadingDeg = hdg, CourseDeg = hdg + 3, GroundSpeed = 12, WpNo = 5, Armed = true, PacketStamp = 1, Mode = mode, HomeLat = double.NaN, HomeLon = double.NaN };
            var inp = new FrameInput { Vehicle = v, HeadingDeg = hdg, CourseDeg = hdg + 3, GroundSpeed = 12, CourseVisible = true, Link = LinkState.Live, NowSec = 1 };
            var s = new Scene { ButtonsVisible = w < 1000 };
            new SceneBuilder().Build(s, m, ref inp, vs, w, h, k);
            using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppRgb))
            {
                using (var g = Graphics.FromImage(bmp))
                using (var r = new Renderer { Theme = Theme.OverlayOf(Theme.DaylightDarkNav()) }) r.Draw(g, s);
                bmp.Save(Path.Combine(dir, name + ".png"), ImageFormat.Png);
            }
            double mpp = s.Mode == ViewMode.Ring ? s.SpanM / (2 * s.R) : s.SpanM / Math.Min(w, h);
            json.AppendFormat(CultureInfo.InvariantCulture,
                "\"{0}\": {{\"w\":{1},\"h\":{2},\"ax\":{3},\"ay\":{4},\"mpp\":{5},\"rot\":{6},\"ring\":{7},\"cx\":{8},\"cy\":{9},\"r\":{10},\"e\":{11},\"n\":{12},\"k\":{13}}},\n",
                name, w, h, s.VX, s.VY, mpp, s.RotDeg, s.Mode == ViewMode.Ring ? "true" : "false", s.Cx, s.Cy, s.R, e, n, k);
        }

        public static int Run(string dir)
        {
            Directory.CreateDirectory(dir);
            var json = new StringBuilder("{\n");
            Shot(dir, "ring600", new ViewSettings { AutoZoom = false }, 600, 600, 1f, 1068, 390, 352, null, json);
            Shot(dir, "focus600", new ViewSettings { AutoZoom = false, Mode = ViewMode.Focus, ZoomIndex = 4 }, 600, 600, 1f, 1068, 390, 352, null, json);
            Shot(dir, "ring1080", new ViewSettings { AutoZoom = false }, 1920, 1080, 1.5f, 1068, 390, 352, null, json);
            Shot(dir, "rtl600", new ViewSettings { AutoZoom = false, ZoomIndex = 8 }, 600, 600, 1f, 1068, 390, 240, "RTL", json);
            var t = json.ToString().TrimEnd('\n', ',') + "\n}\n";
            File.WriteAllText(Path.Combine(dir, "views.json"), t);
            Console.WriteLine("map layers done");
            return 0;
        }
    }
}
