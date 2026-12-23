using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using MissionMap.Core;

namespace MissionMap.Plugin
{
    /// <summary>Map layer: legs, waypoints, drone, prediction and nose line, edge hints.</summary>
    internal sealed partial class Renderer
    {
        void DrawLegs(Graphics g, Scene s)
        {
            float k = s.K;
            // order: casing under everything, then done, planned, far, next, active on top
            if (_kit.PenCasing != null)
                for (int i = 0; i < s.LegCount; i++)
                    if (s.Legs[i].Kind != LegKind.Planned) g.DrawLine(_kit.PenCasing, s.Legs[i].X1, s.Legs[i].Y1, s.Legs[i].X2, s.Legs[i].Y2);
            for (int pass = 0; pass < 5; pass++)
            {
                for (int i = 0; i < s.LegCount; i++)
                {
                    var kind = s.Legs[i].Kind;
                    int p = kind == LegKind.Done ? 0 : kind == LegKind.Planned ? 1 : kind == LegKind.Future ? 2 : kind == LegKind.Next ? 3 : 4;
                    if (p != pass) continue;
                    Pen pen;
                    Brush arrow;
                    switch (kind)
                    {
                        case LegKind.Done: pen = _kit.PenDone; arrow = _kit.BDone; break;
                        case LegKind.Planned: pen = _kit.PenPlanned; arrow = null; break;
                        case LegKind.Active:
                            pen = s.Greyed ? _kit.PenActiveDim : _kit.PenActive; arrow = s.Greyed ? _kit.BActiveDim : _kit.BActive;
                            if (_kit.PenGlow != null && !s.Greyed) g.DrawLine(_kit.PenGlow, s.Legs[i].X1, s.Legs[i].Y1, s.Legs[i].X2, s.Legs[i].Y2);
                            break;
                        case LegKind.Next: pen = s.Greyed ? _kit.PenDone : _kit.PenNext; arrow = s.Greyed ? _kit.BDone : _kit.BFuture; break;
                        default: pen = s.Greyed ? _kit.PenDone : _kit.PenFar; arrow = s.Greyed ? _kit.BDone : _kit.BFar; break;
                    }
                    g.DrawLine(pen, s.Legs[i].X1, s.Legs[i].Y1, s.Legs[i].X2, s.Legs[i].Y2);
                    if (arrow != null && _t.LegArrows) MidArrow(g, s.Legs[i].X1, s.Legs[i].Y1, s.Legs[i].X2, s.Legs[i].Y2, 6.5f * k * _t.Line, arrow);
                }
            }
        }

        void MidArrow(Graphics g, float x1, float y1, float x2, float y2, float size, Brush b)
        {
            float dx = x2 - x1, dy = y2 - y1;
            float len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (len < size * 5) return;
            dx /= len; dy /= len;
            float mx = (x1 + x2) / 2, my = (y1 + y2) / 2;
            _tri[0] = new PointF(mx + dx * size, my + dy * size);
            _tri[1] = new PointF(mx - dx * size * 0.7f - dy * size * 0.75f, my - dy * size * 0.7f + dx * size * 0.75f);
            _tri[2] = new PointF(mx - dx * size * 0.7f + dy * size * 0.75f, my - dy * size * 0.7f - dx * size * 0.75f);
            g.FillPolygon(b, _tri);
        }

        void DrawDots(Graphics g, Scene s)
        {
            float k = s.K * _t.DotScale;
            for (int i = 0; i < s.DotCount; i++)
            {
                float x = s.Dots[i].X, y = s.Dots[i].Y;
                switch (s.Dots[i].Kind)
                {
                    case DotKind.HomeTarget:
                        {
                            float h = 13 * k;
                            if (_kit.PenHalo != null && !s.Greyed) g.DrawRectangle(_kit.PenHalo, x - h - 6 * k, y - h - 6 * k, 2 * h + 12 * k, 2 * h + 12 * k);
                            g.FillRectangle(_kit.BDotFill, x - h, y - h, 2 * h, 2 * h);
                            g.DrawRectangle(s.Greyed ? _kit.PenDotTargetDim : _kit.PenDotTarget, x - h, y - h, 2 * h, 2 * h);
                            Txt(g, s.Dots[i].Text, _kit.FDotBold, s.Greyed ? _kit.BActiveDim : _kit.BActive, x, y, _sfCenter);
                            break;
                        }
                    case DotKind.Home:
                        {
                            float h = 9 * k;
                            g.FillRectangle(_kit.BDotFill, x - h, y - h, 2 * h, 2 * h);
                            g.DrawRectangle(_kit.PenDotFuture, x - h, y - h, 2 * h, 2 * h);
                            Txt(g, s.Dots[i].Text, _kit.FDot, _kit.BText, x, y, _sfCenter);
                            break;
                        }
                    case DotKind.Target:
                        {
                            var b = s.Greyed ? _kit.BActiveDim : _kit.BActive;
                            if (_kit.PenHalo != null && !s.Greyed) g.DrawEllipse(_kit.PenHalo, x - 19 * k, y - 19 * k, 38 * k, 38 * k);
                            if (s.Arrival && !s.Greyed)
                            {
                                float pr = (20 + 16 * s.Pulse) * k;
                                _kit.PenPulse.Color = _t.IsOverlay ? RenderKit.Mix(_t.Active, _t.CasingColor, 0.7f * s.Pulse) // opaque: no fringe over video
                                                              : Color.FromArgb((int)(255 * (1 - 0.7f * s.Pulse)), _t.Active);
                                g.DrawEllipse(_kit.PenPulse, x - pr, y - pr, 2 * pr, 2 * pr);
                            }
                            Marker(g, x, y, 13 * k, _t.DotSolid ? b : _kit.BDotFill, s.Greyed ? _kit.PenDotTargetDim : _kit.PenDotTarget);
                            Txt(g, s.Dots[i].Text, _kit.FDotBold, _t.DotSolid ? _kit.BDotText : b, x, y, _sfCenter);
                            break;
                        }
                    case DotKind.Done:
                        Marker(g, x, y, 10 * k, _kit.BDoneFill, _kit.PenDotDone);
                        Txt(g, s.Dots[i].Text, _kit.FDot, _t.DotSolid ? _kit.BDotText : _kit.BDone, x, y, _sfCenter);
                        break;
                    default:
                        {
                            var b = s.Greyed ? _kit.BDone : _kit.BText;
                            Marker(g, x, y, 10.5f * k, _t.DotSolid ? (s.Greyed ? _kit.BDone : _kit.BFuture) : _kit.BDotFill, s.Greyed ? _kit.PenDotDone : _kit.PenDotFuture);
                            Txt(g, s.Dots[i].Text, _kit.FDot, _t.DotSolid ? _kit.BDotText : b, x, y, _sfCenter);
                            break;
                        }
                }
            }
        }

        void DrawVehicle(Graphics g, Scene s)
        {
            if (!s.HasVehicle) return;
            float k = s.K;
            if (!_t.LinesUnder) DrawLines(g, s);
            Brush fill = s.Greyed ? _kit.BVehicleDim : _kit.BVehicle;
            if (!s.HasHeading)
            {
                float r = 8 * k;
                g.FillEllipse(fill, s.VX - r, s.VY - r, 2 * r, 2 * r);
                g.DrawEllipse(_kit.PenVehEdge, s.VX - r, s.VY - r, 2 * r, 2 * r);
                return;
            }
            double a = s.VAngDeg * Math.PI / 180.0;
            float sn = (float)Math.Sin(a), cs = (float)Math.Cos(a), z = 16 * k;
            SetRot(0, 0, -z, sn, cs, s.VX, s.VY);
            SetRot(1, 0.7f * z, 0.75f * z, sn, cs, s.VX, s.VY);
            SetRot(2, 0, 0.35f * z, sn, cs, s.VX, s.VY);
            SetRot(3, -0.7f * z, 0.75f * z, sn, cs, s.VX, s.VY);
            g.FillPolygon(fill, _quad);
            g.DrawPolygon(_kit.PenVehEdge, _quad);
        }

        /// <summary>Predicted path and nose line; called under or over the waypoints depending on the design.</summary>
        void DrawLines(Graphics g, Scene s)
        {
            if (!s.HasVehicle) return;
            if (s.CourseVisible)
            {
                if (_t.BoldPrediction) DrawPrediction(g, s);
                else
                {
                    g.DrawLine(_kit.PenCourse, s.VX, s.VY, s.CourseX, s.CourseY);
                    float r = 3.5f * s.K;
                    g.FillEllipse(_kit.BCourse, s.CourseX - r, s.CourseY - r, 2 * r, 2 * r);
                }
            }
            if (s.HasHeading && _t.NoseMode != 2) DrawNose(g, s);
        }

        /// <summary>Nose line: yellow dashes on a dark outline from the drone's nose towards the edge. Greyed with the link.</summary>
        void DrawNose(Graphics g, Scene s)
        {
            float k = s.K;
            float dx = s.HeadX - s.VX, dy = s.HeadY - s.VY;
            float len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (len < 24 * k) return;
            float ux = dx / len, uy = dy / len;
            if (_t.NoseMode == 1) len = Math.Max(24 * k, Math.Min(len, (s.Mode == ViewMode.Ring ? s.R : len) * 0.45f));
            float ghostAt = _t.GhostTail ? len / 3f : float.MaxValue;
            float dash = 14 * k, gap = 9 * k, d = 20 * k; // first dash just past the drone's nose
            for (int i = 0; d < len && i < 200; i++)
            {
                float e = Math.Min(len, d + dash);
                Pen pen = s.Greyed ? _kit.PenNoseDim : d >= ghostAt ? _kit.PenNoseGhost : _kit.PenNose;
                float x1 = s.VX + ux * d, y1 = s.VY + uy * d, x2 = s.VX + ux * e, y2 = s.VY + uy * e;
                if (d < ghostAt) g.DrawLine(_kit.PenNoseCase, x1 - ux * 1.5f * k, y1 - uy * 1.5f * k, x2 + ux * 1.5f * k, y2 + uy * 1.5f * k);
                g.DrawLine(pen, x1, y1, x2, y2);
                d = e + gap;
            }
        }

        /// <summary>Bold straight predicted path from the drone to the edge of the map, time ticks, arrow tip at the end.</summary>
        void DrawPrediction(Graphics g, Scene s)
        {
            float k = s.K;
            float dx = s.CourseX - s.VX, dy = s.CourseY - s.VY;
            float len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (len < 1f) return;
            float ux = dx / len, uy = dy / len;
            float ex = s.CourseX - ux * 16 * k, ey = s.CourseY - uy * 16 * k; // line stops under the arrow
            if (_t.GhostTail)
            {
                float gx = s.VX + dx / 3f, gy = s.VY + dy / 3f;
                g.DrawLine(_kit.PenPredCase, s.VX, s.VY, gx, gy);
                g.DrawLine(_kit.PenPred, s.VX, s.VY, gx, gy);
                g.DrawLine(_kit.PenPredGhost, gx, gy, ex, ey);
            }
            else
            {
                g.DrawLine(_kit.PenPredCase, s.VX, s.VY, ex, ey);
                g.DrawLine(_kit.PenPred, s.VX, s.VY, ex, ey);
            }
            float nx = -uy * 7 * k, ny = ux * 7 * k;
            for (int i = 0; i < s.PredCount; i++)
            {
                if (_t.GhostTail && i > 0) break; // only the first time tick when the tail is faded
                g.DrawLine(_kit.PenPredCase, s.PredX[i] - nx, s.PredY[i] - ny, s.PredX[i] + nx, s.PredY[i] + ny);
                g.DrawLine(_kit.PenPredTick, s.PredX[i] - nx, s.PredY[i] - ny, s.PredX[i] + nx, s.PredY[i] + ny);
            }
            MidArrow(g, s.CourseX - ux * 20 * k, s.CourseY - uy * 20 * k, s.CourseX, s.CourseY, 8 * k, _kit.BCourse);
        }

        void DrawHints(Graphics g, Scene s)
        {
            float k = s.K;
            for (int i = 0; i < s.HintCount; i++)
            {
                bool tg = s.Hints[i].Target;
                Brush b = s.Greyed ? _kit.BDone : tg ? _kit.BActive : _t.DiscLook ? _kit.BDotY : _kit.BText;
                double a = s.Hints[i].AngDeg * Math.PI / 180.0;
                float dx = (float)Math.Cos(a), dy = (float)Math.Sin(a);
                float tx = s.Hints[i].X, ty = s.Hints[i].Y, sz = 9 * k;
                _tri[0] = new PointF(tx + dx * 3 * k, ty + dy * 3 * k);
                _tri[1] = new PointF(tx - dx * 10 * k - dy * sz, ty - dy * 10 * k + dx * sz);
                _tri[2] = new PointF(tx - dx * 10 * k + dy * sz, ty - dy * 10 * k - dx * sz);
                g.FillPolygon(b, _tri);
                g.DrawPolygon(_kit.PenMarkEdge, _tri);
                float r = 11 * k, bx = s.Hints[i].BadgeX, by = s.Hints[i].BadgeY;
                if (s.Hints[i].Home)
                {
                    g.FillRectangle(_kit.BDotFill, bx - r * 0.85f, by - r * 0.85f, r * 1.7f, r * 1.7f);
                    g.DrawRectangle(_kit.PenHomeHint, bx - r * 0.85f, by - r * 0.85f, r * 1.7f, r * 1.7f);
                }
                else
                {
                    g.FillEllipse(_t.DotSolid ? _kit.BDotText : _kit.BDotFill, bx - r, by - r, 2 * r, 2 * r);
                    g.DrawEllipse(s.Greyed ? _kit.PenDotDone : tg ? _kit.PenHintTarget : _kit.PenHint, bx - r, by - r, 2 * r, 2 * r);
                }
                Txt(g, s.Hints[i].Num, _kit.FDot, b, bx, by, _sfCenter);
                // 1.3.4: no distance under edge hints (no distances inside the map)
            }
        }
    }
}
