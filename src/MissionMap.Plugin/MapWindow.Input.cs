using System;
using System.Drawing;
using System.Windows.Forms;
using MissionMap.Core;

namespace MissionMap.Plugin
{
    /// <summary>Window messages, mouse and wheel: every entry point guarded, faults counted in <see cref="InputFaults"/>.</summary>
    internal sealed partial class MapWindow
    {
        const int WM_NCHITTEST = 0x84, WM_MOUSEACTIVATE = 0x21, MA_NOACTIVATE = 3;
        const int WM_NCLBUTTONDBLCLK = 0xA3, WM_NCRBUTTONDOWN = 0xA4, WM_NCRBUTTONUP = 0xA5, WM_CONTEXTMENU = 0x7B;

        protected override void WndProc(ref Message m)
        {
            try
            {
                switch (m.Msg)
                {
                    case WM_MOUSEACTIVATE:
                        m.Result = (IntPtr)MA_NOACTIVATE;
                        return;
                    case WM_NCHITTEST:
                        {
                            long lp = m.LParam.ToInt64();
                            int sx = (short)(lp & 0xFFFF), sy = (short)((lp >> 16) & 0xFFFF);
                            NoteMouse();
                            m.Result = (IntPtr)NcHitTest(PointToClient(new Point(sx, sy)));
                            return;
                        }
                    case WM_NCLBUTTONDBLCLK:
                        ToggleFullScreen();
                        return;
                    case WM_NCRBUTTONDOWN:
                    case WM_CONTEXTMENU:
                        return; // no maximise on double click, no system menu
                    case WM_NCRBUTTONUP:
                        ShowMenu(Cursor.Position, true);
                        return;
                }
            }
            catch (Exception ex)
            {
                InputFaults++;
                Log.Fault("wndproc", ex);
            }
            base.WndProc(ref m);
        }

        internal int NcHitTest(Point client)
        {
            bool overBtn = _pipe.Scene.ButtonsVisible && _pipe.Scene.HitTest(client.X, client.Y) != Hit.None;
            return WindowHit.Classify(client.X, client.Y, ClientSize.Width, ClientSize.Height, _k, _settings.Locked || _settings.FullScreen, overBtn);
        }

        internal void Wheel(int delta)
        {
            if (delta != 0) Zoom(delta > 0);
        }

        internal void ClickAt(Point client)
        {
            if (!_pipe.Scene.ButtonsVisible) { NoteMouse(); Changed(); return; } // first touch only reveals the buttons
            if (_pipe.Scene.HitTest(client.X, client.Y) == Hit.Menu)
                ShowMenu(PointToScreen(new Point((int)(_pipe.Scene.MenuBtn.X - _pipe.Scene.MenuBtn.R), (int)(_pipe.Scene.MenuBtn.Y + _pipe.Scene.MenuBtn.R))), false);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            try
            {
                base.OnMouseDown(e);
                if (e.Button == MouseButtons.Right) { ShowMenu(PointToScreen(e.Location), true); return; }
                if (e.Button == MouseButtons.Left) ClickAt(e.Location);
            }
            catch (Exception ex) { InputFaults++; Log.Fault("mouse", ex); }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            try
            {
                base.OnMouseMove(e);
                bool wasHidden = !_pipe.Scene.ButtonsVisible;
                NoteMouse();
                if (wasHidden && _settings.FullScreen) Changed();
            }
            catch (Exception ex) { InputFaults++; Log.Fault("mouse-move", ex); }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            try
            {
                base.OnMouseDoubleClick(e);
                if (e.Button == MouseButtons.Left && _pipe.Scene.HitTest(e.X, e.Y) == Hit.None) ToggleFullScreen();
            }
            catch (Exception ex) { InputFaults++; Log.Fault("double-click", ex); }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            try
            {
                base.OnMouseWheel(e);
                Wheel(e.Delta);
            }
            catch (Exception ex) { InputFaults++; Log.Fault("wheel", ex); }
        }

        internal void Zoom(bool zoomIn)
        {
            // during auto zoom a manual step holds and steps the auto view; the saved zoom is not touched
            if (_pipe.Auto.Nudge(zoomIn)) { _pipe.ForceRender(); Step(Now()); return; }
            bool ch = zoomIn ? _settings.ZoomIn() : _settings.ZoomOut();
            if (ch) Changed();
        }
    }
}
