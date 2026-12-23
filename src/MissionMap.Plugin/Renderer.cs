using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using MissionMap.Core;

namespace MissionMap.Plugin
{
    /// <summary>
    /// Draws a <see cref="Scene"/> with GDI+ in a <see cref="Theme"/>. Pens, brushes, fonts and point buffers
    /// are created once per scale/theme; drawing a frame allocates nothing (text widths are cached).
    /// </summary>
    internal sealed partial class Renderer : IDisposable
    {
        static readonly Color StatusYellow = Color.FromArgb(255, 210, 60);
        static readonly Color StatusRed = Color.FromArgb(255, 80, 70);

        static readonly string[] RingLabels = { "N", "3", "6", "E", "12", "15", "S", "21", "24", "W", "30", "33" };
        static readonly float[] Sin36 = new float[36], Cos36 = new float[36];

        Theme _t = Theme.DaylightDarkNav();
        RenderKit _kit;
        const string TxtLinkWeak = "LINK WEAK", TxtNoLink = "NO LINK", TxtLinkBack = "LINK BACK";
        readonly StringFormat _sfCenter, _sfLeft, _sfTopLeft, _sfBottomLeft, _sfBottomRight, _sfRight;
        readonly PointF[] _tri = new PointF[3];
        readonly PointF[] _quad = new PointF[4];
        GraphicsPath _ringClip;
        float _clipCx, _clipCy, _clipR;

        public int FramesDrawn;

        static Renderer()
        {
            for (int i = 0; i < 36; i++)
            {
                double a = i * 10 * Math.PI / 180.0;
                Sin36[i] = (float)Math.Sin(a); Cos36[i] = (float)Math.Cos(a);
            }
        }

        public Renderer()
        {
            _sfCenter = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            _sfLeft = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center };
            _sfTopLeft = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Near };
            _sfBottomLeft = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Far };
            _sfBottomRight = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Far };
            _sfRight = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };
            foreach (var sf in new[] { _sfCenter, _sfLeft, _sfTopLeft, _sfBottomLeft, _sfBottomRight, _sfRight })
                sf.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
        }

        public Theme Theme
        {
            get { return _t; }
            set { if (value != null) _t = value; }
        }

        public Color Background { get { return _t.Bg; } }

        void EnsureScale(float k)
        {
            if (_kit != null && Math.Abs(k - _kit.Scale) < 0.001f && ReferenceEquals(_kit.Theme, _t)) return;
            if (_kit != null) _kit.Dispose();
            _kit = new RenderKit(_t, k);
        }

        public void Draw(Graphics g, Scene s)
        {
            var baseTheme = _t;
            if (s.Mode == ViewMode.Disc) _t = DiscThemeOf(baseTheme); // the disc look is a derived theme, so no window code has to know
            try { DrawCore(g, s); }
            finally { _t = baseTheme; }
        }

        void DrawCore(Graphics g, Scene s)
        {
            EnsureScale(s.K);
            FramesDrawn++;
            SetQuality(g);
            if (s.W < 40 || s.H < 40) { g.Clear(_t.Bg); DrawButtons(g, s); return; }

            if (s.Mode == ViewMode.Disc) { DrawDisc(g, s); return; }
            bool ring = s.Mode == ViewMode.Ring;
            if (ring)
            {
                // background, ring band and range circles never rotate: drawn once into an opaque cache
                EnsureStatic(s);
                g.DrawImage(_static, new Rectangle(0, 0, s.W, s.H), new Rectangle(0, 0, s.W, s.H), GraphicsUnit.Pixel);
                EnsureRingClip(s);
                g.SetClip(_ringClip);
            }
            else
            {
                g.Clear(_t.RingFill.IsEmpty ? _t.Bg : _t.RingFill); // Focus: the whole view is the map
                DrawRangeRings(g, s);
            }
            DrawLegs(g, s);
            if (_t.LinesUnder) DrawLines(g, s); // above the legs, under waypoints and the drone
            DrawDots(g, s);
            DrawVehicle(g, s);
            if (ring) { g.ResetClip(); DrawRing(g, s); }
            DrawHints(g, s);
            if (!ring) DrawNorth(g, s);
            DrawHeadingBox(g, s);
            DrawFooter(g, s);
            DrawInfoLine(g, s);
            DrawLink(g, s);
            if (s.ButtonsVisible) DrawButtons(g, s);
        }

        /// <summary>
        /// Solid themes: anti-aliased. Transparent themes: no anti-aliasing at all, because Windows makes only the exact
        /// key colour see-through; half-mixed edge pixels would stay as a dark rim around everything.
        /// </summary>
        void SetQuality(Graphics g)
        {
            if (_t.IsOverlay)
            {
                g.SmoothingMode = SmoothingMode.None;
                g.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
                g.PixelOffsetMode = PixelOffsetMode.None;
            }
            else
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.PixelOffsetMode = PixelOffsetMode.Half;
            }
        }

        /// <summary>Text, with a dark halo when the theme asks for it (over video).</summary>
        void Txt(Graphics g, string text, Font f, Brush b, float x, float y, StringFormat sf)
        {
            if (text == null) return;
            if (_t.TextHalo)
            {
                float o = Math.Max(1f, f.Size * 0.09f);
                g.DrawString(text, f, _kit.BHalo, x - o, y, sf);
                g.DrawString(text, f, _kit.BHalo, x + o, y, sf);
                g.DrawString(text, f, _kit.BHalo, x, y - o, sf);
                g.DrawString(text, f, _kit.BHalo, x, y + o, sf);
            }
            g.DrawString(text, f, b, x, y, sf);
        }

        /// <summary>Text that stands on its own: on a dark plate when the theme asks (transparent modes), else normal.</summary>
        void PlateTxt(Graphics g, string text, Font f, Brush b, float x, float y, StringFormat sf)
        {
            if (text == null) return;
            if (_t.TextPlates && _kit.BChip != null)
            {
                float w = Width(g, text, f), h = f.Size * 1.3f, pad = f.Size * 0.4f;
                float left = sf.Alignment == StringAlignment.Center ? x - w / 2 : sf.Alignment == StringAlignment.Far ? x - w : x;
                float top = sf.LineAlignment == StringAlignment.Center ? y - h / 2 : sf.LineAlignment == StringAlignment.Far ? y - h : y;
                Pill(g, _kit.BChip, left - pad, top - f.Size * 0.05f, w + 2 * pad, h);
            }
            Txt(g, text, f, b, x, y, sf);
        }

        static void Pill(Graphics g, Brush b, float x, float y, float w, float h)
        {
            float r = h / 2;
            g.FillRectangle(b, x + r, y, Math.Max(0, w - h), h);
            g.FillEllipse(b, x, y, h, h);
            g.FillEllipse(b, x + w - h, y, h, h);
        }

        float Width(Graphics g, string text, Font f) { return _kit.Width(g, text, f); }

        void Marker(Graphics g, float x, float y, float r, Brush fill, Pen edge)
        {
            if (_t.Diamond)
            {
                float d = r * 1.3f;
                _quad[0] = new PointF(x, y - d); _quad[1] = new PointF(x + d, y); _quad[2] = new PointF(x, y + d); _quad[3] = new PointF(x - d, y);
                g.FillPolygon(fill, _quad);
                g.DrawPolygon(edge, _quad);
            }
            else
            {
                g.FillEllipse(fill, x - r, y - r, 2 * r, 2 * r);
                g.DrawEllipse(edge, x - r, y - r, 2 * r, 2 * r);
            }
        }

        /// <summary>Text without halo (on solid chips).</summary>
        void Txt0(Graphics g, string text, Font f, Brush b, float x, float y, StringFormat sf)
        {
            if (text != null) g.DrawString(text, f, b, x, y, sf);
        }

        void SetRot(int i, float lx, float ly, float sn, float cs, float ox, float oy)
        {
            _quad[i] = new PointF(ox + lx * cs - ly * sn, oy + lx * sn + ly * cs);
        }

        public void Dispose()
        {
            if (_kit != null) { _kit.Dispose(); _kit = null; }
            _sfCenter.Dispose(); _sfLeft.Dispose(); _sfTopLeft.Dispose(); _sfBottomLeft.Dispose(); _sfBottomRight.Dispose(); _sfRight.Dispose();
            if (_ringClip != null) { _ringClip.Dispose(); _ringClip = null; }
            if (_discClip != null) { _discClip.Dispose(); _discClip = null; }
            if (_static != null) { _static.Dispose(); _static = null; }
            if (_discStatic != null) { _discStatic.Dispose(); _discStatic = null; }
        }
    }
}
