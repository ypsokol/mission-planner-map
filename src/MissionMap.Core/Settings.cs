using System;
using System.Globalization;
using System.Text;

namespace MissionMap.Core
{
    public enum ViewMode { Ring = 0, Focus = 1 }
    /// <summary>Solid window; transparent window (over video, ring border kept); transparent outside the ring only.</summary>
    public enum BackgroundMode { Solid = 0, Transparent = 1, RingOnly = 2 }
    public enum MapOrientation { TrackUp = 0, NorthUp = 1 }

    /// <summary>User settings. Parsing never throws; unknown or bad values fall back to defaults.</summary>
    public sealed class ViewSettings
    {
        /// <summary>View span in metres (ring diameter / focus window short side).</summary>
        public static readonly int[] ZoomSpans = { 60, 100, 150, 250, 400, 600, 1000, 1500, 2500, 4000, 6000, 10000, 15000, 25000 };
        public const int DefaultZoom = 5;
        public const int HintsAll = 99;
        public const int MinWidth = 200, MinHeight = 200, MaxSize = 8000;

        public ViewMode Mode = ViewMode.Ring;
        public MapOrientation Orient = MapOrientation.TrackUp;
        public int Hints = 2;                 // 1, 2, 3 or HintsAll
        public int ZoomIndex = DefaultZoom;
        public bool Locked;
        public bool TopMost = true;
        public bool Visible;                  // window was open at last exit
        public int X = 100, Y = 100, Width = 420, Height = 420;
        public bool HasPosition;
        /// <summary>Large one-line readout: WP, bearing, distance, ETA.</summary>
        public bool InfoLine = true;
        public BackgroundMode Background = BackgroundMode.Solid;
        /// <summary>Window uses the transparency key (Transparent or RingOnly). Setting it picks Transparent / Solid.</summary>
        public bool Overlay
        {
            get { return Background != BackgroundMode.Solid; }
            set { Background = value ? BackgroundMode.Transparent : BackgroundMode.Solid; }
        }
        /// <summary>Target pulses when closer than this (metres).</summary>
        public int ArrivalM = 30;
        /// <summary>Full screen on <see cref="Monitor"/>; X/Y/Width/Height keep the windowed bounds.</summary>
        public bool FullScreen;
        /// <summary>Device name of the monitor used for full screen (empty = the one the window is on).</summary>
        public string Monitor = "";
        /// <summary>Zoom in near waypoints (100 m → 15 m radius) and back out after them.</summary>
        public bool AutoZoom = true;

        public double ZoomSpanM { get { return ZoomSpans[ClampZoom(ZoomIndex)]; } }

        public static int ClampZoom(int i) { return i < 0 ? 0 : i >= ZoomSpans.Length ? ZoomSpans.Length - 1 : i; }

        public bool ZoomIn() { int z = ClampZoom(ZoomIndex - 1); bool ch = z != ZoomIndex; ZoomIndex = z; return ch; }
        public bool ZoomOut() { int z = ClampZoom(ZoomIndex + 1); bool ch = z != ZoomIndex; ZoomIndex = z; return ch; }

        public static int NormHints(int h) { return h == 1 || h == 2 || h == 3 ? h : h >= 4 ? HintsAll : 2; }

        public ViewSettings Clone() { return (ViewSettings)MemberwiseClone(); }

        public string Serialize()
        {
            var sb = new StringBuilder(256);
            sb.Append("# Mission Map plugin settings\n");
            Add(sb, "mode", Mode == ViewMode.Focus ? "focus" : "ring");
            Add(sb, "orientation", Orient == MapOrientation.NorthUp ? "north" : "track");
            Add(sb, "hints", Hints == HintsAll ? "all" : Hints.ToString(CultureInfo.InvariantCulture));
            Add(sb, "zoom", ZoomIndex.ToString(CultureInfo.InvariantCulture));
            Add(sb, "locked", Locked ? "1" : "0");
            Add(sb, "topmost", TopMost ? "1" : "0");
            Add(sb, "visible", Visible ? "1" : "0");
            Add(sb, "infoline", InfoLine ? "1" : "0");
            Add(sb, "background", Background == BackgroundMode.Transparent ? "transparent" : Background == BackgroundMode.RingOnly ? "ring" : "solid");
            Add(sb, "arrival", ArrivalM.ToString(CultureInfo.InvariantCulture));
            Add(sb, "fullscreen", FullScreen ? "1" : "0");
            Add(sb, "autozoom", AutoZoom ? "1" : "0");
            Add(sb, "monitor", CleanName(Monitor));
            if (HasPosition)
            {
                Add(sb, "x", X.ToString(CultureInfo.InvariantCulture));
                Add(sb, "y", Y.ToString(CultureInfo.InvariantCulture));
            }
            Add(sb, "width", Width.ToString(CultureInfo.InvariantCulture));
            Add(sb, "height", Height.ToString(CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        static void Add(StringBuilder sb, string k, string v) { sb.Append(k).Append('=').Append(v).Append('\n'); }

        public static ViewSettings Parse(string text)
        {
            var s = new ViewSettings();
            if (string.IsNullOrEmpty(text)) return s;
            if (text.Length > 65536) text = text.Substring(0, 65536);
            bool hx = false, hy = false;
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                var k = line.Substring(0, eq).Trim().ToLowerInvariant();
                var rawV = line.Substring(eq + 1).Trim();
                var v = rawV.ToLowerInvariant();
                int iv;
                bool isInt = int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv);
                switch (k)
                {
                    case "mode": s.Mode = v == "focus" ? ViewMode.Focus : ViewMode.Ring; break;
                    case "orientation": s.Orient = v == "north" ? MapOrientation.NorthUp : MapOrientation.TrackUp; break;
                    case "hints": s.Hints = v == "all" ? HintsAll : isInt ? NormHints(iv) : 2; break;
                    case "zoom": if (isInt) s.ZoomIndex = ClampZoom(iv); break;
                    case "locked": s.Locked = v == "1" || v == "true"; break;
                    case "topmost": s.TopMost = !(v == "0" || v == "false"); break;
                    case "visible": s.Visible = v == "1" || v == "true"; break;
                    case "infoline": s.InfoLine = !(v == "0" || v == "false"); break;
                    case "overlay": s.Overlay = v == "1" || v == "true"; break; // 1.1–1.3 files
                    case "background": s.Background = v == "transparent" ? BackgroundMode.Transparent : v == "ring" ? BackgroundMode.RingOnly : BackgroundMode.Solid; break;
                    case "arrival": if (isInt) s.ArrivalM = Clamp(iv, 5, 500); break;
                    case "autozoom": s.AutoZoom = !(v == "0" || v == "false"); break;
                    case "fullscreen": s.FullScreen = v == "1" || v == "true"; break;
                    case "monitor": s.Monitor = CleanName(rawV); break;
                    case "x": if (isInt && iv > -100000 && iv < 100000) { s.X = iv; hx = true; } break;
                    case "y": if (isInt && iv > -100000 && iv < 100000) { s.Y = iv; hy = true; } break;
                    case "width": if (isInt) s.Width = Clamp(iv, MinWidth, MaxSize); break;
                    case "height": if (isInt) s.Height = Clamp(iv, MinHeight, MaxSize); break;
                }
            }
            s.HasPosition = hx && hy;
            return s;
        }

        /// <summary>Monitor names like \\.\DISPLAY2: printable ASCII only, at most 64 characters.</summary>
        public static string CleanName(string n)
        {
            if (string.IsNullOrEmpty(n)) return "";
            var sb = new StringBuilder(n.Length);
            foreach (char c in n) if (c >= 32 && c < 127 && c != '=') sb.Append(c);
            var r = sb.ToString().Trim();
            return r.Length > 64 ? r.Substring(0, 64) : r;
        }

        static int Clamp(int v, int lo, int hi) { return v < lo ? lo : v > hi ? hi : v; }
    }
}
