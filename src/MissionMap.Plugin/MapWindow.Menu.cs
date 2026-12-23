using System;
using System.Drawing;
using System.Windows.Forms;
using MissionMap.Core;

namespace MissionMap.Plugin
{
    /// <summary>The ≡ / right-click menu: building it, keeping the check marks in step with the settings, and its handlers.</summary>
    internal sealed partial class MapWindow
    {
        readonly ContextMenuStrip _menu;
        ToolStripMenuItem _miDisc, _miMotion, _miRing, _miFocus, _miTrack, _miNorth, _miLock, _miTop, _miInfo, _miFull, _miAuto, _miBgSolid, _miBgTransparent, _miBgRing;
        readonly ToolStripMenuItem[] _miDesign = new ToolStripMenuItem[5]; // index = MapDesign
        readonly ToolStripMenuItem[] _miHints = new ToolStripMenuItem[4];

        // ---------------------------------------------------------------- menu

        ContextMenuStrip BuildMenu()
        {
            var m = new ContextMenuStrip { ShowImageMargin = false, ShowCheckMargin = true };
            m.Items.Add(Header("DESIGN"));
            AddDesign(m, MapDesign.Original, "Original (disc, ring, focus)");
            AddDesign(m, MapDesign.Blob, "Blob");
            AddDesign(m, MapDesign.BlobPro, "Blob Pro");
            AddDesign(m, MapDesign.Toy, "Toy");
            AddDesign(m, MapDesign.Zero, "Zero");
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Header("VIEW"));
            _miDisc = Item(m, "Tilted disc (tape, corridor)", OnMenuDisc);
            _miRing = Item(m, "Compass ring", OnMenuRing);
            _miFocus = Item(m, "Focus (next legs)", OnMenuFocus);
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Header("ORIENTATION"));
            _miTrack = Item(m, "Track-up", OnMenuTrack);
            _miNorth = Item(m, "North-up", OnMenuNorth);
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Header("EDGE HINTS"));
            _miHints[0] = Item(m, "Next 1 waypoint", OnMenuHints1);
            _miHints[1] = Item(m, "Next 2 waypoints", OnMenuHints2);
            _miHints[2] = Item(m, "Next 3 waypoints", OnMenuHints3);
            _miHints[3] = Item(m, "All waypoints", OnMenuHintsAll);
            m.Items.Add(new ToolStripSeparator());
            Item(m, "Zoom in (wheel up)", OnMenuZoomIn);
            Item(m, "Zoom out (wheel down)", OnMenuZoomOut);
            Item(m, "Reset zoom", OnMenuZoomReset);
            m.Items.Add(new ToolStripSeparator());
            _miInfo = Item(m, "Info line (WP, bearing, distance, ETA)", OnMenuInfo);
            _miAuto = Item(m, "Auto zoom near waypoint", OnMenuAuto);
            _miMotion = Item(m, "Motion (flowing corridor, pulse)", OnMenuMotion);
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Header("BACKGROUND"));
            _miBgSolid = Item(m, "Solid", OnMenuBgSolid);
            _miBgTransparent = Item(m, "Transparent (over video)", OnMenuBgTransparent);
            _miBgRing = Item(m, "Transparent outside the ring", OnMenuBgRing);
            m.Items.Add(new ToolStripSeparator());
            _miFull = Item(m, "Full screen (double-click)", OnMenuFull);
            Item(m, "Move to next monitor", OnMenuNextMonitor);
            _miLock = Item(m, "Lock window position", OnMenuLock);
            _miTop = Item(m, "Always on top", OnMenuTop);
            m.Items.Add(new ToolStripSeparator());
            Item(m, "Close", OnMenuClose);
            m.Opening += OnMenuOpening;
            return m;
        }

        void AddDesign(ContextMenuStrip m, MapDesign d, string text)
        {
            _miDesign[(int)d] = Item(m, text, (s, e) => Guarded(() => SetDesign(d), "menu-design"));
        }

        static ToolStripLabel Header(string text)
        {
            return new ToolStripLabel(text) { ForeColor = SystemColors.GrayText, Font = new Font(SystemFonts.MenuFont.FontFamily, 7.5f, FontStyle.Bold) };
        }

        static ToolStripMenuItem Item(ContextMenuStrip m, string text, EventHandler h)
        {
            var it = new ToolStripMenuItem(text);
            it.Click += h;
            m.Items.Add(it);
            return it;
        }

        void ShowMenu(Point screen, bool atCursor)
        {
            try
            {
                SyncMenu();
                _menu.Show(screen, atCursor ? ToolStripDropDownDirection.Default : ToolStripDropDownDirection.BelowLeft);
            }
            catch (Exception ex) { InputFaults++; Log.Fault("menu", ex); }
        }

        void OnMenuOpening(object sender, System.ComponentModel.CancelEventArgs e)
        {
            try { SyncMenu(); }
            catch (Exception ex) { Log.Fault("menu-open", ex); }
        }

        internal void SyncMenu()
        {
            for (int i = 0; i < _miDesign.Length; i++) _miDesign[i].Checked = i == (int)_settings.Design;
            // these belong to the Original views only
            _miDisc.Enabled = _miRing.Enabled = _miFocus.Enabled = _miMotion.Enabled = _settings.Design == MapDesign.Original;
            _miDisc.Checked = _settings.Mode == ViewMode.Disc;
            _miMotion.Checked = _settings.Motion;
            _miRing.Checked = _settings.Mode == ViewMode.Ring;
            _miFocus.Checked = _settings.Mode == ViewMode.Focus;
            _miTrack.Checked = _settings.Orient == MapOrientation.TrackUp;
            _miNorth.Checked = _settings.Orient == MapOrientation.NorthUp;
            int h = ViewSettings.NormHints(_settings.Hints);
            _miHints[0].Checked = h == 1; _miHints[1].Checked = h == 2; _miHints[2].Checked = h == 3; _miHints[3].Checked = h == ViewSettings.HintsAll;
            _miLock.Checked = _settings.Locked;
            _miTop.Checked = _settings.TopMost;
            _miInfo.Checked = _settings.InfoLine;
            _miAuto.Checked = _settings.AutoZoom;
            _miBgSolid.Checked = _settings.Background == BackgroundMode.Solid;
            _miBgTransparent.Checked = _settings.Background == BackgroundMode.Transparent;
            _miBgRing.Checked = _settings.Background == BackgroundMode.RingOnly;
            _miFull.Checked = _settings.FullScreen;
        }

        void Guarded(Action a, string where)
        {
            try { a(); }
            catch (Exception ex) { InputFaults++; Log.Fault(where, ex); }
        }

        void OnMenuDisc(object s, EventArgs e) { Guarded(() => { _settings.Mode = ViewMode.Disc; Changed(); }, "menu-disc"); }
        void OnMenuMotion(object s, EventArgs e) { Guarded(() => { _settings.Motion = !_settings.Motion; Changed(); }, "menu-motion"); }
        void OnMenuRing(object s, EventArgs e) { Guarded(() => { _settings.Mode = ViewMode.Ring; Changed(); }, "menu-ring"); }
        void OnMenuFocus(object s, EventArgs e) { Guarded(() => { _settings.Mode = ViewMode.Focus; Changed(); }, "menu-focus"); }
        void OnMenuTrack(object s, EventArgs e) { Guarded(() => { _settings.Orient = MapOrientation.TrackUp; Changed(); }, "menu-track"); }
        void OnMenuNorth(object s, EventArgs e) { Guarded(() => { _settings.Orient = MapOrientation.NorthUp; Changed(); }, "menu-north"); }
        void OnMenuHints1(object s, EventArgs e) { SetHints(1); }
        void OnMenuHints2(object s, EventArgs e) { SetHints(2); }
        void OnMenuHints3(object s, EventArgs e) { SetHints(3); }
        void OnMenuHintsAll(object s, EventArgs e) { SetHints(ViewSettings.HintsAll); }
        void SetHints(int h) { Guarded(() => { _settings.Hints = h; Changed(); }, "menu-hints"); }
        void OnMenuZoomIn(object s, EventArgs e) { Guarded(() => Zoom(true), "menu-zoom"); }
        void OnMenuZoomOut(object s, EventArgs e) { Guarded(() => Zoom(false), "menu-zoom"); }
        void OnMenuZoomReset(object s, EventArgs e) { Guarded(() => { _settings.ZoomIndex = ViewSettings.DefaultZoom; Changed(); }, "menu-zoom"); }
        void OnMenuLock(object s, EventArgs e) { Guarded(() => { _settings.Locked = !_settings.Locked; Changed(); }, "menu-lock"); }
        void OnMenuTop(object s, EventArgs e) { Guarded(() => { _settings.TopMost = !_settings.TopMost; TopMost = _settings.TopMost; Changed(); }, "menu-top"); }
        void OnMenuInfo(object s, EventArgs e) { Guarded(() => { _settings.InfoLine = !_settings.InfoLine; Changed(); }, "menu-info"); }
        void OnMenuAuto(object s, EventArgs e) { Guarded(() => { _settings.AutoZoom = !_settings.AutoZoom; Changed(); }, "menu-auto"); }
        void OnMenuBgSolid(object s, EventArgs e) { Guarded(() => SetBackground(BackgroundMode.Solid), "menu-bg"); }
        void OnMenuBgTransparent(object s, EventArgs e) { Guarded(() => SetBackground(BackgroundMode.Transparent), "menu-bg"); }
        void OnMenuBgRing(object s, EventArgs e) { Guarded(() => SetBackground(BackgroundMode.RingOnly), "menu-bg"); }
        void OnMenuFull(object s, EventArgs e) { Guarded(ToggleFullScreen, "menu-full"); }
        void OnMenuNextMonitor(object s, EventArgs e) { Guarded(MoveToNextMonitor, "menu-monitor"); }
        void OnMenuClose(object s, EventArgs e) { Guarded(HideWindow, "menu-close"); }
    }
}
