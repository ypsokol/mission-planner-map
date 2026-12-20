using System;
using System.Drawing;
using System.Windows.Forms;
using MissionMap.Core;

namespace MissionMap.Plugin
{
    /// <summary>Where the window lives: monitors, full screen, DPI scale and keeping the window on a visible screen.</summary>
    internal sealed partial class MapWindow
    {
        static Screen FindScreen(string device)
        {
            if (string.IsNullOrEmpty(device)) return null;
            try
            {
                foreach (var s in Screen.AllScreens) if (string.Equals(s.DeviceName, device, StringComparison.OrdinalIgnoreCase)) return s;
            }
            catch (Exception) { }
            return null;
        }

        static Screen SafeScreenFor(Rectangle r)
        {
            try { return Screen.FromRectangle(r); }
            catch (Exception) { return null; }
        }

        internal void ToggleFullScreen()
        {
            if (!_settings.FullScreen)
            {
                var scr = SafeScreenFor(Bounds);
                if (scr == null) return;
                _settings.FullScreen = true;          // set first: OnLocationChanged keeps the windowed bounds
                _settings.Monitor = ViewSettings.CleanName(scr.DeviceName);
                Bounds = scr.Bounds;
            }
            else
            {
                _settings.FullScreen = false;
                var r = new Rectangle(_settings.X, _settings.Y, _settings.Width, _settings.Height);
                if (!OnAnyScreen(r)) r.Location = DefaultLocation(r.Size);
                Bounds = r;
            }
            Changed();
        }

        internal void MoveToNextMonitor()
        {
            Screen[] all;
            try { all = Screen.AllScreens; }
            catch (Exception) { return; }
            if (all == null || all.Length < 2) return;
            var cur = SafeScreenFor(Bounds);
            int idx = 0;
            for (int i = 0; i < all.Length; i++) if (cur != null && all[i].DeviceName == cur.DeviceName) idx = i;
            var next = all[(idx + 1) % all.Length];
            if (_settings.FullScreen)
            {
                _settings.Monitor = ViewSettings.CleanName(next.DeviceName);
                Bounds = next.Bounds;
            }
            else
            {
                var from = cur != null ? cur.WorkingArea : Rectangle.Empty;
                var to = next.WorkingArea;
                int x = to.Left + (Left - from.Left), y = to.Top + (Top - from.Top);
                x = Math.Max(to.Left, Math.Min(x, to.Right - Width));
                y = Math.Max(to.Top, Math.Min(y, to.Bottom - Height));
                Location = new Point(x, y);
            }
            Changed();
        }

        static float DetectScale()
        {
            try
            {
                using (var g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    float k = g.DpiX / 96f;
                    return k > 0.5f && k < 4f ? k : 1f;
                }
            }
            catch (Exception) { return 1f; }
        }

        static bool OnAnyScreen(Rectangle r)
        {
            try
            {
                foreach (var s in Screen.AllScreens)
                {
                    var i = Rectangle.Intersect(s.WorkingArea, r);
                    if (i.Width >= 80 && i.Height >= 80) return true;
                }
            }
            catch (Exception) { return true; }
            return false;
        }

        static Point DefaultLocation(Size size)
        {
            try
            {
                var wa = Screen.PrimaryScreen.WorkingArea;
                return new Point(Math.Max(wa.Left, wa.Right - size.Width - 40), Math.Max(wa.Top, wa.Top + 120));
            }
            catch (Exception) { return new Point(100, 100); }
        }
    }
}
