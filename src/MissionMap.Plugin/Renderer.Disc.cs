using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using MissionMap.Core;

namespace MissionMap.Plugin
{
    /// <summary>Tilted disc view: ground ellipse, corridor, heading tape with course / target marks, rim letters, pills.</summary>
    internal sealed partial class Renderer
    {
        static readonly string[] TapeLabels = { "36", "3", "6", "9", "12", "15", "18", "21", "24", "27", "30", "33" };
        static readonly string[] Cardinals = { "N", "E", "S", "W" };
        const string TxtRtl = "RTL", TxtLand = "LAND";

        Theme _discBase, _discTheme;
        GraphicsPath _discClip;
        float _dcx, _dcy, _drx, _dry;
        readonly int[] _tapeEdge = new int[2];
        Bitmap _discStatic;
        Theme _discStaticTheme;
        float _dsCx, _dsCy, _dsR, _dsRy, _dsK, _dsVx, _dsVy;
        public int DiscStaticBuilds;

        /// <summary>The disc look of a base theme, made once per base theme.</summary>
        Theme DiscThemeOf(Theme b)
        {
            if (!ReferenceEquals(_discBase, b)) { _discBase = b; _discTheme = Theme.DiscOf(b); }
            return _discTheme;
        }

        void EnsureDiscClip(Scene s)
        {
            if (_discClip != null && _dcx == s.Cx && _dcy == s.Cy && _drx == s.R && _dry == s.Ry) return;
            if (_discClip != null) _discClip.Dispose();
            _discClip = new GraphicsPath();
            _discClip.AddEllipse(s.Cx - s.R, s.Cy - s.Ry, 2 * s.R, 2 * s.Ry);
            _dcx = s.Cx; _dcy = s.Cy; _drx = s.R; _dry = s.Ry;
        }

        /// <summary>
        /// Background, ground fill and the dotted range ellipses are drawn once into an opaque PArgb cache (PArgb copies about 4x
        /// faster than Rgb; as Rgb this cache was slower than drawing directly). It changes only with size, scale, theme or while the drone eases up or down.
        /// </summary>
        void EnsureDiscStatic(Scene s)
        {
            float vx = s.HasVehicle ? s.VX : s.Cx, vy = s.HasVehicle ? s.VY : s.Cy;
            if (_discStatic != null && _discStatic.Width == s.W && _discStatic.Height == s.H && ReferenceEquals(_discStaticTheme, _t)
                && _dsCx == s.Cx && _dsCy == s.Cy && _dsR == s.R && _dsRy == s.Ry && _dsK == s.K && _dsVx == vx && _dsVy == vy) return;
            if (_discStatic != null && (_discStatic.Width != s.W || _discStatic.Height != s.H)) { _discStatic.Dispose(); _discStatic = null; }
            if (_discStatic == null) _discStatic = new Bitmap(s.W, s.H, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(_discStatic))
            {
                SetQuality(g);
                g.Clear(_t.Bg);
                EnsureDiscClip(s);
                if (_kit.BDiscFill != null) g.FillEllipse(_kit.BDiscFill, s.Cx - s.R, s.Cy - s.Ry, 2 * s.R, 2 * s.Ry);
                g.SetClip(_discClip);
                DrawDiscRanges(g, s);
            }
            _discStaticTheme = _t; _dsCx = s.Cx; _dsCy = s.Cy; _dsR = s.R; _dsRy = s.Ry; _dsK = s.K; _dsVx = vx; _dsVy = vy;
            DiscStaticBuilds++;
        }

        void DrawDisc(Graphics g, Scene s)
        {
            float k = s.K;
            EnsureDiscStatic(s);
            g.CompositingMode = CompositingMode.SourceCopy; // the cached background replaces the whole window
            g.DrawImage(_discStatic, new Rectangle(0, 0, s.W, s.H), new Rectangle(0, 0, s.W, s.H), GraphicsUnit.Pixel);
            g.CompositingMode = CompositingMode.SourceOver;
            EnsureDiscClip(s);
            g.SetClip(_discClip);
            DrawLegs(g, s);
            DrawCorridor(g, s);
            DrawLines(g, s);    // under the waypoints and the drone (the disc theme sets LinesUnder)
            DrawCourseTip(g, s);
            DrawDiscDots(g, s);
            DrawVehicle(g, s);
            g.ResetClip();
            if (_t.IsOverlay) g.DrawEllipse(_kit.PenDiscFrame, s.Cx - s.R, s.Cy - s.Ry, 2 * s.R, 2 * s.Ry); // dark frame over video
            g.DrawEllipse(_kit.PenRing, s.Cx - s.R, s.Cy - s.Ry, 2 * s.R, 2 * s.Ry);
            DrawRimLetters(g, s);
            DrawHints(g, s);
            DrawTape(g, s);
            DrawInfoLine(g, s);
            DrawModeTag(g, s);
            DrawDiscPills(g, s);
            DrawFooter(g, s);
            if (s.ButtonsVisible) DrawButtons(g, s);
        }

        /// <summary>Two dotted range ellipses (1/3 and 2/3 of the radius) around the drone, no labels.</summary>
        void DrawDiscRanges(Graphics g, Scene s)
        {
            if (_kit.PenDiscRange == null) return;
            float cx = s.HasVehicle ? s.VX : s.Cx, cy = s.HasVehicle ? s.VY : s.Cy;
            for (int i = 1; i <= 2; i++)
            {
                float rx = s.R * i / 3f, ry = s.Ry * i / 3f;
                g.DrawEllipse(_kit.PenDiscRange, cx - rx, cy - ry, 2 * rx, 2 * ry);
            }
        }

        /// <summary>Corridor ribbon: dark fill, edges, cross bars. Amber when outside the corridor, grey when the link is old.</summary>
        void DrawCorridor(Graphics g, Scene s)
        {
            if (!s.CorrOn) return;
            int st = s.Greyed ? 2 : s.CorrOff ? 1 : 0;
            for (int i = 0; i < 4; i++) _quad[i] = new PointF(s.CorrX[i], s.CorrY[i]);
            g.FillPolygon(st == 2 ? _kit.BCorrFillDim : st == 1 ? _kit.BCorrFillOff : _kit.BCorrFill, _quad);
            Color edge = _kit.CorrEdge[st], fill = _kit.CorrFill[st];
            for (int i = 0; i < s.CorrBarCount; i++)
            {
                float a = s.CorrBarA[i] / 255f * 0.7f;
                _kit.PenCorrBar.Color = RenderKit.Mix(edge, fill, 1f - a); // opaque colours: no fringe over video
                g.DrawLine(_kit.PenCorrBar, s.CorrBarX1[i], s.CorrBarY1[i], s.CorrBarX2[i], s.CorrBarY2[i]);
            }
            Pen pen = st == 2 ? _kit.PenCorrDim : st == 1 ? _kit.PenCorrOff : _kit.PenCorr;
            g.DrawLine(pen, s.CorrX[0], s.CorrY[0], s.CorrX[3], s.CorrY[3]);
            g.DrawLine(pen, s.CorrX[1], s.CorrY[1], s.CorrX[2], s.CorrY[2]);
        }

        /// <summary>Waypoints: yellow disc with a dark number, smaller further away; target = blue double ring that pulses.</summary>
        void DrawDiscDots(Graphics g, Scene s)
        {
            for (int i = 0; i < s.DotCount; i++)
            {
                float x = s.Dots[i].X, y = s.Dots[i].Y, k = s.K * s.Dots[i].Sc;
                DotKind kind = s.Dots[i].Kind;
                bool target = kind == DotKind.Target || kind == DotKind.HomeTarget, home = kind == DotKind.Home || kind == DotKind.HomeTarget;
                Brush fill = s.Greyed || (s.ReturningHome && kind == DotKind.Done) ? _kit.BDone : kind == DotKind.Done ? _kit.BDotDoneY : _kit.BDotY; // RTL: every waypoint grey
                float r = (target ? 13f : home ? 11f : 11.5f) * k;
                if (target)
                {
                    g.DrawEllipse(s.Greyed ? _kit.PenDotTargetDim : _kit.PenDotTarget, x - r - 7 * k, y - r - 7 * k, 2 * (r + 7 * k), 2 * (r + 7 * k));
                    if ((s.Arrival || s.PulseOn) && !s.Greyed)
                    {
                        float pr = (r + (8 + 14 * s.Pulse) * k);
                        Color c = s.Arrival ? Color.FromArgb(77, 255, 166) : _t.Active;
                        float f = s.Arrival ? 0.7f * s.Pulse : 0.2f + 0.7f * s.Pulse;
                        _kit.PenPulse.Color = _t.IsOverlay ? RenderKit.Mix(c, _t.CasingColor, f) : Color.FromArgb((int)(255 * (1 - f)), c);
                        g.DrawEllipse(_kit.PenPulse, x - pr, y - pr, 2 * pr, 2 * pr);
                    }
                }
                if (home) { g.FillRectangle(fill, x - r, y - r, 2 * r, 2 * r); g.DrawRectangle(_kit.PenDotEdge, x - r, y - r, 2 * r, 2 * r); }
                else { g.FillEllipse(fill, x - r, y - r, 2 * r, 2 * r); g.DrawEllipse(_kit.PenDotEdge, x - r, y - r, 2 * r, 2 * r); }
                Txt(g, s.Dots[i].Text, target ? _kit.FDotBold : _kit.FDot, _kit.BDotText, x, y, _sfCenter);
            }
        }

        /// <summary>Arrowhead at the end of the predicted path (the path itself stops under it).</summary>
        void DrawCourseTip(Graphics g, Scene s)
        {
            if (!s.HasVehicle || !s.CourseVisible) return;
            float k = s.K, dx = s.CourseX - s.VX, dy = s.CourseY - s.VY, len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (len < 20 * k) return;
            float ux = dx / len, uy = dy / len, nx = -uy * 8 * k, ny = ux * 8 * k;
            float bx = s.CourseX - ux * 12 * k, by = s.CourseY - uy * 12 * k;
            _tri[0] = new PointF(s.CourseX + ux * 4 * k, s.CourseY + uy * 4 * k); _tri[1] = new PointF(bx + nx, by + ny); _tri[2] = new PointF(bx - nx, by - ny);
            g.FillPolygon(s.Greyed ? _kit.BDone : _kit.BCourse, _tri);
            g.DrawPolygon(_kit.PenMarkEdge, _tri);
        }

        /// <summary>N, E, S, W on the rim (just inside the line), turning with the map.</summary>
        void DrawRimLetters(Graphics g, Scene s)
        {
            float k = s.K, ky = s.R > 1 ? s.Ry / s.R : 1f;
            for (int i = 0; i < 4; i++)
            {
                double a = (i * 90 + s.RotDeg) * Math.PI / 180.0;
                float x = s.Cx + (float)Math.Sin(a) * (s.R - 12 * k), y = s.Cy - (float)Math.Cos(a) * (s.Ry - 12 * k * ky);
                PlateTxt(g, Cardinals[i], _kit.FRingBold, _kit.BCardinal, x, y, _sfCenter);
            }
        }

        /// <summary>Heading tape across the top with the heading pointer; course (magenta) and target (blue) marks under it.</summary>
        void DrawTape(Graphics g, Scene s)
        {
            float k = s.K, x0 = Layout.TapeInset * k, x1 = s.W - x0, y0 = Layout.TapeTop * k, h = Layout.TapeHeight * k, y1 = y0 + h;
            g.FillRectangle(_kit.BPill, x0, y0, x1 - x0, h);
            g.DrawRectangle(_kit.PenTape, x0, y0, x1 - x0, h);
            if (!s.TapeOn) return;
            float cx = s.W / 2f, ppd = (x1 - x0) / (2f * Layout.TapeHalfSpanDeg);
            int baseDeg = (int)Math.Floor(s.TapeHdg), span = (int)Layout.TapeHalfSpanDeg + 2;
            bool minor = ppd >= 3.2f * k;
            for (int d = -span; d <= span; d++)
            {
                int ab = baseDeg + d;
                float x = cx + (ab - s.TapeHdg) * ppd;
                if (x < x0 + 3 * k || x > x1 - 3 * k) continue;
                int m = ((ab % 360) + 360) % 360;
                if (m % 30 == 0)
                {
                    g.DrawLine(_kit.PenTick, x, y1 - 11 * k, x, y1 - 2 * k);
                    Txt(g, TapeLabels[m / 30], _kit.FRing, _kit.BRingText, x, y0 + 10 * k, _sfCenter);
                }
                else if (m % 5 == 0) g.DrawLine(_kit.PenTick, x, y1 - 7 * k, x, y1 - 2 * k);
                else if (minor) g.DrawLine(_kit.PenTapeMinor, x, y1 - 4 * k, x, y1 - 2 * k);
            }
            _tri[0] = new PointF(cx - 8 * k, y0 - 7 * k); _tri[1] = new PointF(cx + 8 * k, y0 - 7 * k); _tri[2] = new PointF(cx, y0 + 4 * k);
            g.FillPolygon(s.Greyed ? _kit.BDone : _kit.BHeadingMark, _tri);
            g.DrawPolygon(_kit.PenMarkEdge, _tri);
            // marks under the tape, course first; a mark close to the first one goes one row lower; behind: listed at the tape end
            _tapeEdge[0] = _tapeEdge[1] = 0;
            float onX = float.NaN;
            for (int i = 0; i < 2; i++)
            {
                bool on = i == 0 ? s.TapeCourseOn : s.TapeTargetOn;
                if (!on) continue;
                float rel = i == 0 ? s.TapeCourseRel : s.TapeTargetRel;
                float deg = i == 0 ? s.TapeCourseDeg : s.TapeTargetDeg;
                Brush b = s.Greyed ? _kit.BDone : i == 0 ? _kit.BCourseMark : _kit.BTargetMark;
                if (Math.Abs(rel) > Layout.TapeHalfSpanDeg - 5)
                {
                    int side = rel < 0 ? 0 : 1, row = _tapeEdge[side]++;
                    float y = y1 + (14 + row * 18) * k;
                    float sg = side == 0 ? 1f : -1f, ex = side == 0 ? x0 + 3 * k : x1 - 3 * k;
                    _tri[0] = new PointF(ex, y); _tri[1] = new PointF(ex + sg * 10 * k, y - 6 * k); _tri[2] = new PointF(ex + sg * 10 * k, y + 6 * k);
                    g.FillPolygon(b, _tri); g.DrawPolygon(_kit.PenMarkEdge, _tri);
                    Txt(g, TextCache.Bearing(deg), _kit.FChip, b, ex + sg * 15 * k, y, side == 0 ? _sfLeft : _sfRight);
                    continue;
                }
                float mx = cx + rel * ppd, my = y1 + 12 * k;
                if (!float.IsNaN(onX) && Math.Abs(mx - onX) < 16 * k) my += 15 * k;
                if (float.IsNaN(onX)) onX = mx;
                _tri[0] = new PointF(mx - 8 * k, my + 7 * k); _tri[1] = new PointF(mx + 8 * k, my + 7 * k); _tri[2] = new PointF(mx, my - 6 * k);
                g.FillPolygon(b, _tri); g.DrawPolygon(_kit.PenMarkEdge, _tri);
            }
        }

        /// <summary>RTL / LAND tag at the top right, left of the menu button.</summary>
        void DrawModeTag(Graphics g, Scene s)
        {
            string tag = s.ReturningHome ? TxtRtl : s.Landing ? TxtLand : null;
            if (tag == null) return;
            PlateTxt(g, tag, _kit.FChip, s.Greyed ? _kit.BActiveDim : _kit.BActive, s.W - 46 * s.K, 24 * s.K, _sfRight);
        }

        /// <summary>Under the drone: OFF TRACK (outside the corridor) above the link pill; with no vehicle the link pill sits under the tape.</summary>
        void DrawDiscPills(Graphics g, Scene s)
        {
            float k = s.K, x = s.HasVehicle ? s.VX : s.W / 2f;
            float y = s.HasVehicle ? s.VY + 40 * k : (Layout.TapeTop + Layout.TapeHeight + Layout.TapeMarkBand + 14) * k;
            if (s.OffText != null) { StatusPillAt(g, s, _kit.BAmber, s.OffText, x, y); y += 34 * k; }
            if (s.Link == LinkState.Lost) StatusPillAt(g, s, _kit.BRed, TxtNoLink, x, y);
            else if (s.Link == LinkState.Stale) StatusPillAt(g, s, _kit.BYellow, TxtLinkWeak, x, y);
            else if (s.LinkBack) StatusPillAt(g, s, _kit.BGreen, TxtLinkBack, x, y);
        }
    }
}
