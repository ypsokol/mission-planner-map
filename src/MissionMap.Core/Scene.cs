namespace MissionMap.Core
{
    public enum LegKind : byte { Done = 0, Planned = 1, Active = 2, Future = 3, Next = 4 }
    public enum DotKind : byte { Done = 0, Target = 1, Future = 2, Home = 3, HomeTarget = 4 }
    public enum Hit { None = 0, Menu = 1, ZoomIn = 2, ZoomOut = 3 }

    public struct Btn
    {
        public float X, Y, R;
        public bool Contains(float px, float py, float slop)
        {
            float dx = px - X, dy = py - Y, r = R + slop;
            return dx * dx + dy * dy <= r * r;
        }
    }

    /// <summary>
    /// Everything the renderer draws, in screen pixels. Fixed-capacity arrays; they grow only when a
    /// bigger mission arrives. The renderer only draws; all decisions are made by <see cref="SceneBuilder"/>.
    /// </summary>
    public sealed class Scene
    {
        public int W, H;
        public float K = 1f;
        public ViewMode Mode;
        public MapOrientation Orient;
        public LinkState Link;
        /// <summary>True when values are old (link stale or lost): draw greyed.</summary>
        public bool Greyed;
        /// <summary>Screen rotation of the world, degrees clockwise. Bearing b is drawn at screen angle b + RotDeg.</summary>
        public float RotDeg;

        // ring
        public float Cx, Cy, R;
        public bool HeadingMarkVisible, TargetMarkVisible, CourseMarkVisible;
        public float HeadingMarkDeg, TargetMarkDeg, CourseMarkDeg; // screen angles, clockwise from up

        // legs
        public int LegCount;
        public float[] LX1 = new float[64], LY1 = new float[64], LX2 = new float[64], LY2 = new float[64];
        public LegKind[] LKind = new LegKind[64];

        // dots
        public int DotCount;
        public float[] DX = new float[64], DY = new float[64];
        public DotKind[] DKind = new DotKind[64];
        public string[] DText = new string[64];

        // leg labels "A  B": LbSide +1 = text starts at X, -1 = text ends at X, 0 = centred on X
        public int LabelCount;
        public float[] LbX = new float[64], LbY = new float[64];
        public sbyte[] LbSide = new sbyte[64];
        public string[] LbA = new string[64], LbB = new string[64];
        public bool[] LbActive = new bool[64];

        // edge hints
        public int HintCount;
        public float[] HX = new float[64], HY = new float[64], HAngDeg = new float[64];
        public float[] HBX = new float[64], HBY = new float[64]; // number badge centre
        public float[] HLX = new float[64], HLY = new float[64]; // distance text centre
        public string[] HNum = new string[64], HDist = new string[64];
        public bool[] HTarget = new bool[64];
        public bool[] HHome = new bool[64];

        // vehicle
        public bool HasVehicle, HasHeading;
        public float VX, VY, VAngDeg;
        public float HeadX, HeadY;
        public bool CourseVisible;
        public float CourseX, CourseY;

        // decorations
        public float NorthX, NorthY;
        public bool ScaleVisible;
        public float ScaleX, ScaleY, ScaleLen;
        public string ScaleText, SpanText, StatusText;
        /// <summary>Heading readout like "352°", null when unknown.</summary>
        public string HeadingText;
        /// <summary>View span in metres (ring diameter / focus short side).</summary>
        public double SpanM;
        /// <summary>Range-ring labels (1/3 and 2/3 of the ring radius, or 1x/2x/3x the scale bar).</summary>
        public string Range1Text, Range2Text, Range3Text;

        public Btn MenuBtn, ZoomInBtn, ZoomOutBtn;
        /// <summary>Set by the window: buttons fade out when the mouse is away.</summary>
        public bool ButtonsVisible = true;

        // pilot readouts
        public bool InfoVisible;
        public string InfoWp, InfoBrg, InfoDist, InfoEta;
        public bool TurnVisible;
        /// <summary>-1 turn left, +1 turn right, 0 on course.</summary>
        public int TurnDir;
        public string TurnText;
        public bool Arrival;
        /// <summary>0..1 pulse phase while arriving.</summary>
        public float Pulse;
        /// <summary>Signed degrees to turn toward the target (negative = left); NaN when unknown.</summary>
        public float TurnDeg = float.NaN;

        // predicted straight path, 1 s steps up to 20 s
        public const int PredMax = 21;
        public int PredCount;
        /// <summary>Seconds between the ticks in PredX/PredY (10, 30 or 60; 0 = no ticks). The path itself ends at CourseX/Y.</summary>
        public int PredStepSec;
        public readonly float[] PredX = new float[PredMax], PredY = new float[PredMax];

        // flight mode
        public string ModeText;
        public bool ReturningHome, Landing;

        /// <summary>Packets came back a moment ago (green "LINK BACK").</summary>
        public bool LinkBack;

        public long Hash;

        internal void EnsureLegs(int n)
        {
            if (LX1.Length >= n) return;
            int c = Grow(LX1.Length, n);
            LX1 = new float[c]; LY1 = new float[c]; LX2 = new float[c]; LY2 = new float[c]; LKind = new LegKind[c];
        }

        internal void EnsureDots(int n)
        {
            if (DX.Length >= n) return;
            int c = Grow(DX.Length, n);
            DX = new float[c]; DY = new float[c]; DKind = new DotKind[c]; DText = new string[c];
        }

        internal void EnsureLabels(int n)
        {
            if (LbX.Length >= n) return;
            int c = Grow(LbX.Length, n);
            LbX = new float[c]; LbY = new float[c]; LbSide = new sbyte[c]; LbA = new string[c]; LbB = new string[c]; LbActive = new bool[c];
        }

        internal void EnsureHints(int n)
        {
            if (HX.Length >= n) return;
            int c = Grow(HX.Length, n);
            HX = new float[c]; HY = new float[c]; HAngDeg = new float[c]; HBX = new float[c]; HBY = new float[c];
            HLX = new float[c]; HLY = new float[c]; HNum = new string[c]; HDist = new string[c]; HTarget = new bool[c]; HHome = new bool[c];
        }

        static int Grow(int cur, int n) { int c = cur < 16 ? 16 : cur; while (c < n) c *= 2; return c; }

        public Hit HitTest(float x, float y)
        {
            float slop = 4 * K;
            if (MenuBtn.Contains(x, y, slop)) return Hit.Menu;
            if (ZoomInBtn.Contains(x, y, slop)) return Hit.ZoomIn;
            if (ZoomOutBtn.Contains(x, y, slop)) return Hit.ZoomOut;
            return Hit.None;
        }
    }

    /// <summary>Window non-client hit-testing (move and resize of the borderless window).</summary>
    public static class WindowHit
    {
        public const int HTCLIENT = 1, HTCAPTION = 2, HTLEFT = 10, HTRIGHT = 11, HTTOP = 12, HTTOPLEFT = 13,
            HTTOPRIGHT = 14, HTBOTTOM = 15, HTBOTTOMLEFT = 16, HTBOTTOMRIGHT = 17;

        public static int Classify(int x, int y, int w, int h, float k, bool locked, bool overButton)
        {
            if (locked || overButton) return HTCLIENT;
            int b = (int)(8 * k);
            if (b < 5) b = 5;
            int corner = b * 2;
            bool l = x < b, r = x >= w - b, t = y < b, bt = y >= h - b;
            bool lc = x < corner, rc = x >= w - corner, tc = y < corner, bc = y >= h - corner;
            if ((t && lc) || (l && tc)) return HTTOPLEFT;
            if ((t && rc) || (r && tc)) return HTTOPRIGHT;
            if ((bt && lc) || (l && bc)) return HTBOTTOMLEFT;
            if ((bt && rc) || (r && bc)) return HTBOTTOMRIGHT;
            if (l) return HTLEFT;
            if (r) return HTRIGHT;
            if (t) return HTTOP;
            if (bt) return HTBOTTOM;
            return HTCAPTION;
        }
    }
}
