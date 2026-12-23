using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using MissionMap.Core;

namespace MissionMap.Plugin
{
    /// <summary>Heads-up layer: info line, link pill, north arrow, heading, footer, menu button.</summary>
    internal sealed partial class Renderer
    {
        void DrawInfoLine(Graphics g, Scene s)
        {
            if (!s.InfoVisible) return;
            bool disc = s.Mode == ViewMode.Disc;
            float k = s.K, gap = Layout.InfoSegmentGap * k, y = (disc ? 24f : Layout.InfoLineY) * k;
            float w1 = Width(g, s.InfoWp, _kit.FInfo), w2 = Width(g, s.InfoBrg, _kit.FInfo);
            float w3 = Width(g, s.InfoDist, _kit.FInfo), w4 = Width(g, s.InfoEta, _kit.FInfoReg);
            float total = w1 + w2 + w3 + w4 + 3 * gap;
            float x = s.W / 2f - total / 2;
            if (!disc || _t.IsOverlay) Pill(g, _kit.BPill, x - Layout.InfoPillPadX * k, y - Layout.InfoPillHalfHeight * k, total + 2 * Layout.InfoPillPadX * k, 2 * Layout.InfoPillHalfHeight * k);
            Brush main = s.Greyed ? _kit.BDone : _kit.BText, acc = s.Greyed ? _kit.BActiveDim : _kit.BActive;
            Txt(g, s.InfoWp, _kit.FInfo, main, x, y, _sfLeft); x += w1 + gap;
            Txt(g, s.InfoBrg, _kit.FInfo, acc, x, y, _sfLeft); x += w2 + gap;
            Txt(g, s.InfoDist, _kit.FInfo, s.Arrival ? acc : main, x, y, _sfLeft); x += w3 + gap;
            Txt(g, s.InfoEta, _kit.FInfoReg, main, x, y, _sfLeft);
        }

        /// <summary>Link state as a small pill under the info line (no timer): LINK WEAK / NO LINK / LINK BACK.</summary>
        void DrawLink(Graphics g, Scene s)
        {
            if (s.Link == LinkState.Lost) StatusPill(g, s, _kit.BRed, TxtNoLink);
            else if (s.Link == LinkState.Stale) StatusPill(g, s, _kit.BYellow, TxtLinkWeak);
            else if (s.LinkBack) StatusPill(g, s, _kit.BGreen, TxtLinkBack);
        }

        void StatusPill(Graphics g, Scene s, Brush dot, string word)
        {
            StatusPillAt(g, s, dot, word, s.W / 2f, (s.InfoVisible ? Layout.LinkPillYBelowInfo : Layout.LinkPillY) * s.K);
        }

        void StatusPillAt(Graphics g, Scene s, Brush dot, string word, float cx, float y)
        {
            float k = s.K;
            float tw = 18 * k + Width(g, word, _kit.FChip);
            Pill(g, _kit.BPill, cx - tw / 2 - 14 * k, y - 14 * k, tw + 28 * k, 28 * k);
            float x = cx - tw / 2;
            g.FillEllipse(dot, x, y - 5 * k, 10 * k, 10 * k);
            Txt0(g, word, _kit.FChip, dot, x + 18 * k, y, _sfLeft);
        }

        void DrawNorth(Graphics g, Scene s)
        {
            float k = s.K;
            double a = s.RotDeg * Math.PI / 180.0;
            float sn = (float)Math.Sin(a), cs = (float)Math.Cos(a), z = 12 * k;
            SetRot(0, 0, -z, sn, cs, s.NorthX, s.NorthY);
            SetRot(1, 0.55f * z, 0.45f * z, sn, cs, s.NorthX, s.NorthY);
            SetRot(2, 0, 0.1f * z, sn, cs, s.NorthX, s.NorthY);
            SetRot(3, -0.55f * z, 0.45f * z, sn, cs, s.NorthX, s.NorthY);
            g.FillPolygon(_kit.BCardinal, _quad);
            g.DrawPolygon(_kit.PenMarkEdge, _quad);
            PlateTxt(g, RingLabels[0], _kit.FRingBold, _kit.BCardinal, s.NorthX, s.NorthY + 20 * k, _sfCenter);
        }

        /// <summary>Heading (azimuth) as plain bold text, no box.</summary>
        void DrawHeadingBox(Graphics g, Scene s)
        {
            if (!_t.HeadingBox || s.HeadingText == null) return;
            if (s.Mode == ViewMode.Disc) return; // the heading tape shows it
            if (s.Mode == ViewMode.Ring && s.R < 160 * s.K) return; // small window: the rim marks are enough
            float k = s.K;
            float x = s.Mode == ViewMode.Ring ? s.Cx : s.W / 2f;
            float y = s.Mode == ViewMode.Ring ? s.Cy + s.R - Layout.HeadingFromRingBottom * k : s.InfoVisible ? Layout.HeadingYBelowInfo * k : Layout.HeadingY * k;
            PlateTxt(g, s.HeadingText, _kit.FHdg, s.Greyed ? _kit.BDone : _kit.BHdgText, x, y, _sfCenter);
        }

        void DrawFooter(Graphics g, Scene s)
        {
            float k = s.K;
            if (s.ScaleVisible && s.ScaleLen > 2 && s.ScaleLen < s.W)
            {
                g.DrawLine(_kit.PenScale, s.ScaleX, s.ScaleY, s.ScaleX + s.ScaleLen, s.ScaleY);
                g.DrawLine(_kit.PenScale, s.ScaleX, s.ScaleY - 4 * k, s.ScaleX, s.ScaleY);
                g.DrawLine(_kit.PenScale, s.ScaleX + s.ScaleLen, s.ScaleY - 4 * k, s.ScaleX + s.ScaleLen, s.ScaleY);
                PlateTxt(g, s.ScaleText, _kit.FSmall, _kit.BText, s.ScaleX + s.ScaleLen / 2, s.ScaleY - 11 * k, _sfCenter);
            }
            if (s.SpanText != null)
            {
                if (s.Mode != ViewMode.Focus) PlateTxt(g, s.SpanText, _kit.FSmall, _kit.BTextDim, 8 * k, s.H - 6 * k, _sfBottomLeft);
                else PlateTxt(g, s.SpanText, _kit.FSmall, _kit.BTextDim, s.W - 8 * k, s.H - 6 * k, _sfBottomRight);
            }
            // LOST / STALE are shown by the link pill (DrawLink), not here
            if (s.StatusText != null && s.Link != LinkState.Lost && s.Link != LinkState.Stale)
                PlateTxt(g, s.StatusText, _kit.FStatus, _kit.BText, 8 * k, 7 * k, _sfTopLeft);
        }

        void DrawButtons(Graphics g, Scene s)
        {
            Btn(g, s.MenuBtn);
            float k = s.K, x = s.MenuBtn.X, y = s.MenuBtn.Y, w = 6.5f * k;
            g.DrawLine(_kit.PenBtnGlyph, x - w, y - 5 * k, x + w, y - 5 * k);
            g.DrawLine(_kit.PenBtnGlyph, x - w, y, x + w, y);
            g.DrawLine(_kit.PenBtnGlyph, x - w, y + 5 * k, x + w, y + 5 * k);
        }

        void Btn(Graphics g, Btn b)
        {
            g.FillEllipse(_kit.BBtn, b.X - b.R, b.Y - b.R, 2 * b.R, 2 * b.R);
            g.DrawEllipse(_kit.PenBtn, b.X - b.R, b.Y - b.R, 2 * b.R, 2 * b.R);
        }
    }
}
