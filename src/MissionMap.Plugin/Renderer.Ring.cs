using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using MissionMap.Core;

namespace MissionMap.Plugin
{
    /// <summary>Ring band, range circles, rim marks and the static cache.</summary>
    internal sealed partial class Renderer
    {
        Bitmap _static;
        Theme _staticTheme;
        float _sCx, _sCy, _sR, _sK;
        public int StaticBuilds;

        void PaintStatic(Graphics g, Scene s)
        {
            SetQuality(g);
            g.Clear(_t.Bg);
            if (!_t.RingFill.IsEmpty)
                using (var fill = new SolidBrush(_t.RingFill)) g.FillEllipse(fill, s.Cx - s.R, s.Cy - s.R, 2 * s.R, 2 * s.R);
            if (_kit.PenBand != null) { float hb = _t.BandWidth / 2 * s.K; g.DrawEllipse(_kit.PenBand, s.Cx - s.R + hb, s.Cy - s.R + hb, 2 * s.R - 2 * hb, 2 * s.R - 2 * hb); }
            if (_kit.PenRange != null)
                for (int i = 1; i <= 2; i++)
                {
                    float r = s.R * i / 3f;
                    g.DrawEllipse(_kit.PenRange, s.Cx - r, s.Cy - r, 2 * r, 2 * r);
                }
        }

        /// <summary>Background, ring band and range circles never rotate: drawn once into an opaque cache.</summary>
        void EnsureStatic(Scene s)
        {
            if (_static != null && _static.Width == s.W && _static.Height == s.H && ReferenceEquals(_staticTheme, _t)
                && _sCx == s.Cx && _sCy == s.Cy && _sR == s.R && _sK == s.K) return;
            if (_static != null) _static.Dispose();
            _static = new Bitmap(s.W, s.H, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(_static)) PaintStatic(g, s);
            _staticTheme = _t; _sCx = s.Cx; _sCy = s.Cy; _sR = s.R; _sK = s.K;
            StaticBuilds++;
        }

        void DrawRangeRings(Graphics g, Scene s)
        {
            if (_kit.PenRange == null) return;
            float k = s.K;
            if (s.HasVehicle && s.ScaleLen > 4)
            {
                for (int i = 1; i <= 3; i++)
                {
                    float r = s.ScaleLen * i;
                    g.DrawEllipse(_kit.PenRange, s.VX - r, s.VY - r, 2 * r, 2 * r);
                }
            }
        }

        void EnsureRingClip(Scene s)
        {
            if (_ringClip != null && _clipCx == s.Cx && _clipCy == s.Cy && _clipR == s.R) return;
            if (_ringClip != null) _ringClip.Dispose();
            _ringClip = new GraphicsPath();
            _ringClip.AddEllipse(s.Cx - s.R, s.Cy - s.R, 2 * s.R, 2 * s.R);
            _clipCx = s.Cx; _clipCy = s.Cy; _clipR = s.R;
        }

        void DrawRing(Graphics g, Scene s)
        {
            float k = s.K, cx = s.Cx, cy = s.Cy, R = s.R;
            g.DrawEllipse(_kit.PenRing, cx - R, cy - R, 2 * R, 2 * R);
            double rot = s.RotDeg * Math.PI / 180.0;
            float rs = (float)Math.Sin(rot), rc = (float)Math.Cos(rot);
            for (int i = 0; i < 36; i++)
            {
                float sn = Sin36[i] * rc + Cos36[i] * rs;
                float cs = Cos36[i] * rc - Sin36[i] * rs;
                bool major = i % 3 == 0;
                float L = (major ? 11 : 6) * k;
                g.DrawLine(_kit.PenTick, cx + sn * R, cy - cs * R, cx + sn * (R - L), cy - cs * (R - L));
                if (major)
                {
                    int li = i / 3;
                    bool card = li % 3 == 0;
                    if (!card && !_t.RingNumbers) continue;
                    // transparent modes: numbers a little further out so they sit fully on the band (never on the see-through area)
                    float lr = R - (_t.IsOverlay ? 19 : 22) * k;
                    Txt(g, RingLabels[li], card ? _kit.FRingBold : _kit.FRing, card ? _kit.BCardinal : _kit.BRingText, cx + sn * lr, cy - cs * lr, _sfCenter);
                }
            }
            DrawRimMarks(g, s);
        }

        // rim marks, outermost first: heading, course, target. A mark that would touch one already placed moves one
        // step inward, so marks at the same bearing stack as separate, outlined arrows instead of covering each other.
        readonly float[] _rmDeg = new float[3];
        readonly int[] _rmLevel = new int[3];
        readonly bool[] _rmOn = new bool[3];

        void DrawRimMarks(Graphics g, Scene s)
        {
            float k = s.K;
            float half = RimHalf * k, height = RimHeight * k;
            _rmOn[0] = s.HeadingMarkVisible; _rmDeg[0] = s.HeadingMarkDeg;
            _rmOn[1] = s.CourseMarkVisible; _rmDeg[1] = s.CourseMarkDeg;
            _rmOn[2] = s.TargetMarkVisible; _rmDeg[2] = s.TargetMarkDeg;
            // angular width of one arrow at the rim, plus a small gap
            float span = (float)(2 * Math.Atan2(half + 2.5f * k, Math.Max(1f, s.R)) * 180 / Math.PI);
            for (int i = 0; i < 3; i++)
            {
                _rmLevel[i] = 0;
                if (!_rmOn[i]) continue;
                for (int level = 0; level < 3; level++)
                {
                    bool clash = false;
                    for (int j = 0; j < i; j++)
                        if (_rmOn[j] && _rmLevel[j] == level && Math.Abs(Geo.DiffDeg(_rmDeg[i], _rmDeg[j])) < span) clash = true;
                    if (!clash) { _rmLevel[i] = level; break; }
                    _rmLevel[i] = level + 1;
                }
            }
            // inner ones first, so an outer arrow's outline stays crisp
            for (int level = 2; level >= 0; level--)
                for (int i = 2; i >= 0; i--)
                {
                    if (!_rmOn[i] || _rmLevel[i] != level) continue;
                    Brush b = i == 0 ? (s.Greyed ? _kit.BDone : _t.NoseMode == 2 ? _kit.BNoseMark : _kit.BHeadingMark)
                            : i == 1 ? _kit.BCourseMark : (s.Greyed ? _kit.BActiveDim : _kit.BTargetMark);
                    RimMark(g, s, _rmDeg[i], half, height, level * (height + 3f * k), b);
                }
        }

        const float RimHalf = 11f, RimHeight = 17f;

        /// <summary>Arrow on the rim pointing outward: tip <paramref name="inset"/> inside the outer edge, dark outline.</summary>
        void RimMark(Graphics g, Scene s, float deg, float half, float height, float inset, Brush b)
        {
            double a = deg * Math.PI / 180.0;
            float sn = (float)Math.Sin(a), cs = (float)Math.Cos(a);
            float r0 = s.R - 1.5f * s.K - inset, r1 = r0 - height;
            float size = half;
            float tx = s.Cx + sn * r0, ty = s.Cy - cs * r0;
            float bx = s.Cx + sn * r1, by = s.Cy - cs * r1;
            _tri[0] = new PointF(tx, ty);
            _tri[1] = new PointF(bx + cs * size, by + sn * size);
            _tri[2] = new PointF(bx - cs * size, by - sn * size);
            g.FillPolygon(b, _tri);
            g.DrawPolygon(_kit.PenMarkEdge, _tri);
        }
    }
}
