namespace MissionMap.Core
{
    public enum LegKind : byte { Done = 0, Planned = 1, Active = 2, Future = 3, Next = 4 }
    public enum DotKind : byte { Done = 0, Target = 1, Future = 2, Home = 3, HomeTarget = 4 }
    public enum Hit { None = 0, Menu = 1 }

    /// <summary>One leg segment, already clipped, in screen pixels.</summary>
    public struct Leg
    {
        public float X1, Y1, X2, Y2;
        public LegKind Kind;
    }

    /// <summary>One waypoint (or home) dot in screen pixels with its label text.</summary>
    public struct Dot
    {
        public float X, Y;
        public DotKind Kind;
        public string Text;
        /// <summary>Size factor (Disc view: dots further away are drawn smaller). 1 elsewhere.</summary>
        public float Sc;
    }

    /// <summary>Edge hint for a waypoint that is off screen: pointer tip, angle and the number badge.</summary>
    public struct Hint
    {
        public float X, Y, AngDeg;
        /// <summary>Number badge centre.</summary>
        public float BadgeX, BadgeY;
        public string Num;
        public bool Target, Home;
    }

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
        /// <summary>Disc view: vertical radius of the ground ellipse (R is the horizontal one).</summary>
        public float Ry;
        public bool HeadingMarkVisible, TargetMarkVisible, CourseMarkVisible;
        public float HeadingMarkDeg, TargetMarkDeg, CourseMarkDeg; // screen angles, clockwise from up

        // legs, dots and edge hints: fixed-capacity arrays, only the first *Count items are valid
        public int LegCount;
        public Leg[] Legs = new Leg[64];

        public int DotCount;
        public Dot[] Dots = new Dot[64];

        public int HintCount;
        public Hint[] Hints = new Hint[64];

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

        public Btn MenuBtn;
        /// <summary>Set by the window: buttons fade out when the mouse is away.</summary>
        public bool ButtonsVisible = true;

        // pilot readouts
        public bool InfoVisible;
        public string InfoWp, InfoBrg, InfoDist, InfoEta;
        public bool Arrival;
        /// <summary>Disc view: the target ring pulses slowly while flying (motion on).</summary>
        public bool PulseOn;
        /// <summary>0..1 pulse phase while arriving.</summary>
        public float Pulse;

        // predicted straight path, 1 s steps up to 20 s
        public const int PredMax = 21;
        public int PredCount;
        /// <summary>Seconds between the ticks in PredX/PredY (10, 30 or 60; 0 = no ticks). The path itself ends at CourseX/Y.</summary>
        public int PredStepSec;
        public readonly float[] PredX = new float[PredMax], PredY = new float[PredMax];

        // flight mode
        public bool ReturningHome, Landing;

        /// <summary>Packets came back a moment ago (green "LINK BACK").</summary>
        public bool LinkBack;

        // Disc view: heading tape and its marks (degrees; Rel = relative to the heading, -180..180)
        public bool TapeOn;
        public float TapeHdg;
        public bool TapeCourseOn, TapeTargetOn;
        public float TapeCourseRel, TapeCourseDeg, TapeTargetRel, TapeTargetDeg;

        // Disc view: corridor around the active leg. Corners: start-left, start-right, end-right, end-left.
        public bool CorrOn, CorrOff;
        public readonly float[] CorrX = new float[4], CorrY = new float[4];
        public int CorrBarCount;
        public readonly float[] CorrBarX1 = new float[Layout.CorridorBarMax], CorrBarY1 = new float[Layout.CorridorBarMax];
        public readonly float[] CorrBarX2 = new float[Layout.CorridorBarMax], CorrBarY2 = new float[Layout.CorridorBarMax];
        /// <summary>Bar strength 0..255 (fades in at the start and out at the target).</summary>
        public readonly byte[] CorrBarA = new byte[Layout.CorridorBarMax];
        /// <summary>"OFF TRACK 15 m" while outside the corridor, else null.</summary>
        public string OffText;
        public bool Motion;

        public long Hash;

        public Hit HitTest(float x, float y)
        {
            float slop = 4 * K;
            if (MenuBtn.Contains(x, y, slop)) return Hit.Menu;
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
