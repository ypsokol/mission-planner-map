using System;
using System.Globalization;
using System.Text;

namespace MissionMap.Core
{
    /// <summary>Ring: compass ring. Focus: next legs full window. Disc: tilted ground disc with heading tape and corridor.</summary>
    public enum ViewMode { Ring = 0, Focus = 1, Disc = 2 }
    /// <summary>Look of the window. Original has its own views (<see cref="ViewMode"/>); the other designs always use the ring geometry.</summary>
    public enum MapDesign { Original = 0, Blob = 1, BlobPro = 2, Toy = 3, Zero = 4 }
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

        public MapDesign Design = MapDesign.Original;
        /// <summary>View of the Original design. Kept while another design is active, so going back restores it.</summary>
        public ViewMode Mode = ViewMode.Ring;
        /// <summary>The view that is really built: the new designs are drawn on the ring geometry.</summary>
        public ViewMode View { get { return Design == MapDesign.Original ? Mode : ViewMode.Ring; } }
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
        /// <summary>Corridor half width around the active leg (metres); inside it the drone is on track.</summary>
        public int CorridorM = 8;
        /// <summary>Flowing corridor bars and pulsing target ring (Disc view).</summary>
        public bool Motion = true;

        public double ZoomSpanM { get { return ZoomSpans[ClampZoom(ZoomIndex)]; } }

        public static int ClampZoom(int i) { return i < 0 ? 0 : i >= ZoomSpans.Length ? ZoomSpans.Length - 1 : i; }

        public bool ZoomIn() { int z = ClampZoom(ZoomIndex - 1); bool ch = z != ZoomIndex; ZoomIndex = z; return ch; }
        public bool ZoomOut() { int z = ClampZoom(ZoomIndex + 1); bool ch = z != ZoomIndex; ZoomIndex = z; return ch; }

        public static int NormHints(int h) { return h == 1 || h == 2 || h == 3 ? h : h >= 4 ? HintsAll : 2; }

        public ViewSettings Clone() { return (ViewSettings)MemberwiseClone(); }

        /// <summary>One persisted setting: file key, how to write it, how to read it (v lower-cased, raw as typed).</summary>
        sealed class Key
        {
            public readonly string Name;
            public readonly Func<ViewSettings, string> Write;   // null = legacy key, read only
            public readonly Action<ViewSettings, string, string> Read;
            public Key(string name, Func<ViewSettings, string> write, Action<ViewSettings, string, string> read)
            { Name = name; Write = write; Read = read; }
        }

        static string B(bool b) { return b ? "1" : "0"; }
        static string I(int i) { return i.ToString(CultureInfo.InvariantCulture); }
        static bool IsOn(string v) { return v == "1" || v == "true"; }
        static bool IsNotOff(string v) { return !(v == "0" || v == "false"); }
        static bool Int(string v, out int i) { return int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out i); }

        /// <summary>File values of <see cref="MapDesign"/>, same order.</summary>
        static readonly string[] DesignNames = { "original", "blob", "blobpro", "toy", "zero" };

        // Order = order in the file. Adding a setting: one field plus one entry here.
        static readonly Key[] Keys =
        {
            new Key("mode", s => s.Mode == ViewMode.Focus ? "focus" : s.Mode == ViewMode.Disc ? "disc" : "ring", (s, v, r) => s.Mode = v == "focus" ? ViewMode.Focus : v == "ring" ? ViewMode.Ring : ViewMode.Disc),
            new Key("design", s => DesignNames[(int)s.Design], (s, v, r) => s.Design = (MapDesign)Math.Max(0, Array.IndexOf(DesignNames, v))), // unknown = Original
            new Key("orientation", s => s.Orient == MapOrientation.NorthUp ? "north" : "track", (s, v, r) => s.Orient = v == "north" ? MapOrientation.NorthUp : MapOrientation.TrackUp),
            new Key("hints", s => s.Hints == HintsAll ? "all" : I(s.Hints), (s, v, r) => { int i; s.Hints = v == "all" ? HintsAll : Int(v, out i) ? NormHints(i) : 2; }),
            new Key("zoom", s => I(s.ZoomIndex), (s, v, r) => { int i; if (Int(v, out i)) s.ZoomIndex = ClampZoom(i); }),
            new Key("locked", s => B(s.Locked), (s, v, r) => s.Locked = IsOn(v)),
            new Key("topmost", s => B(s.TopMost), (s, v, r) => s.TopMost = IsNotOff(v)),
            new Key("visible", s => B(s.Visible), (s, v, r) => s.Visible = IsOn(v)),
            new Key("infoline", s => B(s.InfoLine), (s, v, r) => s.InfoLine = IsNotOff(v)),
            new Key("overlay", null, (s, v, r) => s.Overlay = IsOn(v)), // 1.1–1.3 files
            new Key("background", s => s.Background == BackgroundMode.Transparent ? "transparent" : s.Background == BackgroundMode.RingOnly ? "ring" : "solid",
                (s, v, r) => s.Background = v == "transparent" ? BackgroundMode.Transparent : v == "ring" ? BackgroundMode.RingOnly : BackgroundMode.Solid),
            new Key("arrival", s => I(s.ArrivalM), (s, v, r) => { int i; if (Int(v, out i)) s.ArrivalM = Clamp(i, 5, 500); }),
            new Key("fullscreen", s => B(s.FullScreen), (s, v, r) => s.FullScreen = IsOn(v)),
            new Key("corridor", s => I(s.CorridorM), (s, v, r) => { int i; if (Int(v, out i)) s.CorridorM = Clamp(i, 2, 50); }),
            new Key("motion", s => B(s.Motion), (s, v, r) => s.Motion = IsNotOff(v)),
            new Key("autozoom", s => B(s.AutoZoom), (s, v, r) => s.AutoZoom = IsNotOff(v)),
            new Key("monitor", s => CleanName(s.Monitor), (s, v, r) => s.Monitor = CleanName(r)),
            new Key("x", s => s.HasPosition ? I(s.X) : null, (s, v, r) => { int i; if (Int(v, out i) && i > -100000 && i < 100000) { s.X = i; s._gotX = true; } }),
            new Key("y", s => s.HasPosition ? I(s.Y) : null, (s, v, r) => { int i; if (Int(v, out i) && i > -100000 && i < 100000) { s.Y = i; s._gotY = true; } }),
            new Key("width", s => I(s.Width), (s, v, r) => { int i; if (Int(v, out i)) s.Width = Clamp(i, MinWidth, MaxSize); }),
            new Key("height", s => I(s.Height), (s, v, r) => { int i; if (Int(v, out i)) s.Height = Clamp(i, MinHeight, MaxSize); }),
        };

        static readonly System.Collections.Generic.Dictionary<string, Key> ByName = BuildIndex();
        static System.Collections.Generic.Dictionary<string, Key> BuildIndex()
        {
            var d = new System.Collections.Generic.Dictionary<string, Key>(Keys.Length);
            foreach (var k in Keys) d[k.Name] = k;
            return d;
        }

        bool _gotX, _gotY; // x and y both present in the parsed text

        public string Serialize()
        {
            var sb = new StringBuilder(256);
            sb.Append("# Mission Map plugin settings\n");
            foreach (var k in Keys)
            {
                if (k.Write == null) continue;
                var v = k.Write(this);
                if (v != null) sb.Append(k.Name).Append('=').Append(v).Append('\n');
            }
            return sb.ToString();
        }

        public static ViewSettings Parse(string text)
        {
            var s = new ViewSettings { Mode = ViewMode.Disc }; // a file without a mode (new install) opens the tilted disc
            if (string.IsNullOrEmpty(text)) return s;
            if (text.Length > 65536) text = text.Substring(0, 65536);
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                Key key;
                if (!ByName.TryGetValue(line.Substring(0, eq).Trim().ToLowerInvariant(), out key)) continue;
                var rawV = line.Substring(eq + 1).Trim();
                key.Read(s, rawV.ToLowerInvariant(), rawV);
            }
            s.HasPosition = s._gotX && s._gotY;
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
