using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using MissionMap.Core;

namespace MissionMap.Plugin
{
    /// <summary>
    /// The plugin's own borderless tool window: never takes focus, moved and resized by its edges,
    /// ~10 Hz timer, redraws only when the picture changed. Every entry point is guarded.
    /// </summary>
    internal sealed class MapWindow : Form
    {
        const int WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
        const int WM_NCHITTEST = 0x84, WM_MOUSEACTIVATE = 0x21, MA_NOACTIVATE = 3;
        const double ButtonsHideSec = 3.0;
        const int WM_NCLBUTTONDBLCLK = 0xA3, WM_NCRBUTTONDOWN = 0xA4, WM_NCRBUTTONUP = 0xA5, WM_CONTEXTMENU = 0x7B;
        const double MissionPeriodSec = 1.0;
        const double SaveDelaySec = 2.0;
        const int MaxConsecutiveFaults = 50;

        readonly ViewSettings _settings;
        readonly MpReader _reader;
        readonly Mission _mission = new Mission();
        readonly TelemetryFilter _filter = new TelemetryFilter();
        readonly SceneBuilder _builder = new SceneBuilder();
        readonly Scene _scene = new Scene();
        readonly Renderer _renderer = new Renderer();
        readonly Stopwatch _clock = Stopwatch.StartNew();
        readonly Timer _timer;
        readonly ContextMenuStrip _menu;
        ToolStripMenuItem _miRing, _miFocus, _miTrack, _miNorth, _miLock, _miTop, _miInfo, _miFull, _miAuto, _miBgSolid, _miBgTransparent, _miBgRing;
        readonly ToolStripMenuItem[] _miHints = new ToolStripMenuItem[4];

        RawMissionItem[] _missionBuf = new RawMissionItem[64];
        Bitmap _buffer;
        long _lastHash = long.MinValue;
        bool _forceRender = true;
        double _nextMission;
        double _saveAt = double.NaN;
        int _consecutiveFaults;
        float _k = 1f;      // effective UI scale (DPI x window size)
        float _dpiK = 1f;   // monitor DPI scale
        double _lastMouse = double.NegativeInfinity;
        readonly Theme _theme = Theme.DaylightDarkNav();
        readonly Theme _overlayTheme;
        readonly Theme _ringOnlyTheme;
        bool _shuttingDown;

        /// <summary>Optional source of samples instead of Mission Planner (tests, benchmark).</summary>
        internal Func<double, VehicleSample> SampleSource;
        internal Func<RawMissionItem[]> MissionSource;
        internal Action<ViewSettings> SaveHook;
        /// <summary>Tests: no timer, time only advances through <see cref="Step"/>.</summary>
        internal bool ManualClock;
        double _lastNow;

        public int Ticks, Renders, Paints, TickFaults, PaintFaults, InputFaults;

        public MapWindow(ViewSettings settings, MpReader reader, float scaleOverride = 0f)
        {
            _settings = settings ?? new ViewSettings();
            _reader = reader;
            Text = Edition.Title;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            ControlBox = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = _theme.Bg;
            TopMost = _settings.TopMost;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.OptimizedDoubleBuffer, false);

            _dpiK = scaleOverride > 0 ? scaleOverride : DetectScale();
            _k = _dpiK;
            _overlayTheme = Theme.OverlayOf(_theme);
            _ringOnlyTheme = Theme.RingOnlyOf(_theme);
            MinimumSize = new Size((int)(ViewSettings.MinWidth * Math.Min(_dpiK, 1.5f)), (int)(ViewSettings.MinHeight * Math.Min(_dpiK, 1.5f)));
            var size = new Size(_settings.Width, _settings.Height);
            var loc = new Point(_settings.X, _settings.Y);
            if (!_settings.HasPosition || !OnAnyScreen(new Rectangle(loc, size))) loc = DefaultLocation(size);
            Bounds = new Rectangle(loc, size);
            if (_settings.FullScreen)
            {
                var scr = FindScreen(_settings.Monitor) ?? SafeScreenFor(Bounds);
                if (scr != null) Bounds = scr.Bounds;
                else _settings.FullScreen = false;
            }
            ApplyOverlay();

            _menu = BuildMenu();
            _timer = new Timer { Interval = 100 };
            _timer.Tick += OnTick;
        }

        public ViewSettings Settings { get { return _settings; } }
        public Scene CurrentScene { get { return _scene; } }
        public Mission CurrentMission { get { return _mission; } }
        public float UiScale { get { return _k; } }
        public Theme CurrentTheme { get { return _renderer.Theme; } }

        /// <summary>UI scale grows with the window (big screens far away), in 0.1 steps so fonts are not rebuilt constantly.</summary>
        internal static float EffectiveScale(float dpiK, int w, int h)
        {
            float f = Math.Min(w, h) / 700f;
            if (f < 1f) f = 1f;
            if (f > 2.2f) f = 2.2f;
            float k = dpiK * f;
            return (float)Math.Round(k * 10) / 10f;
        }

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

        /// <summary>Solid E2 or the same over video (colour-key transparency, managed WinForms property).</summary>
        void ApplyOverlay()
        {
            var t = _settings.Background == BackgroundMode.RingOnly ? _ringOnlyTheme
                  : _settings.Background == BackgroundMode.Transparent ? _overlayTheme : _theme;
            _renderer.Theme = t;
            BackColor = t.Bg;
            try { TransparencyKey = _settings.Overlay ? Theme.OverlayKey : Color.Empty; }
            catch (Exception ex) { Log.Fault("overlay", ex); }
            _forceRender = true;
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

        internal void SetOverlay(bool on) { SetBackground(on ? BackgroundMode.Transparent : BackgroundMode.Solid); }

        internal void SetBackground(BackgroundMode b) { _settings.Background = b; ApplyOverlay(); Changed(); }

        internal void NoteMouse() { _lastMouse = Now(); }
        public ContextMenuStrip PopupMenu { get { return _menu; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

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

        // ---------------------------------------------------------------- lifecycle

        protected override void OnShown(EventArgs e)
        {
            try
            {
                base.OnShown(e);
                _settings.Visible = true;
                MarkDirty();
                if (!ManualClock) { _timer.Start(); OnTick(this, EventArgs.Empty); }
            }
            catch (Exception ex) { Log.Fault("shown", ex); }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            try
            {
                if (!_shuttingDown && e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    HideWindow();
                    return;
                }
                base.OnFormClosing(e);
            }
            catch (Exception ex) { Log.Fault("closing", ex); }
        }

        public void HideWindow()
        {
            try
            {
                _timer.Stop();
                _settings.Visible = false;
                SaveNow();
                Hide();
            }
            catch (Exception ex) { Log.Fault("hide", ex); }
        }

        public void ShowWindow()
        {
            try
            {
                if (!Visible) Show();
                _settings.Visible = true;
                MarkDirty();
                if (!_timer.Enabled && !ManualClock) _timer.Start();
            }
            catch (Exception ex) { Log.Fault("show", ex); }
        }

        /// <summary>Final shutdown from plugin Exit: stop, save, dispose.</summary>
        public void Shutdown(bool keepVisibleFlag)
        {
            try
            {
                _shuttingDown = true;
                _timer.Stop();
                if (keepVisibleFlag) _settings.Visible = Visible;
                SaveNow();
                Close();
                Dispose();
            }
            catch (Exception ex) { Log.Fault("shutdown", ex); }
        }

        protected override void Dispose(bool disposing)
        {
            try
            {
                if (disposing)
                {
                    _timer.Stop();
                    _timer.Tick -= OnTick;
                    _timer.Dispose();
                    _menu.Dispose();
                    _renderer.Dispose();
                    if (_buffer != null) { _buffer.Dispose(); _buffer = null; }
                }
                base.Dispose(disposing);
            }
            catch (Exception ex) { Log.Fault("dispose", ex); }
        }

        // ---------------------------------------------------------------- timer

        void OnTick(object sender, EventArgs e)
        {
            try
            {
                if (IsDisposed) return;
                Ticks++;
                Step(Now());
                _consecutiveFaults = 0;
            }
            catch (Exception ex)
            {
                TickFaults++;
                Log.Fault("tick", ex);
                if (++_consecutiveFaults >= MaxConsecutiveFaults)
                {
                    // something is persistently wrong: slow down instead of spinning
                    _timer.Interval = 2000;
                    _consecutiveFaults = 0;
                }
            }
        }

        /// <summary>One update step (also used by tests with a synthetic clock).</summary>
        internal void Step(double now)
        {
            _lastNow = now;
            if (now >= _nextMission)
            {
                _nextMission = now + MissionPeriodSec;
                ReadMission(now);
            }
            VehicleSample raw = VehicleSample.Unknown();
            if (SampleSource != null) raw = SampleSource(now);
            else if (_reader != null) _reader.Read(ref raw, now);
            var input = _filter.Process(raw, now);
            input.NowSec = now;
            var cs = ClientSize;
            _k = EffectiveScale(_dpiK, cs.Width, cs.Height);
            _scene.ButtonsVisible = !_settings.FullScreen || now - _lastMouse < ButtonsHideSec;
            _builder.Build(_scene, _mission, ref input, _settings, cs.Width, cs.Height, _k);
            if (_scene.Hash != _lastHash || _forceRender)
            {
                RenderBuffer();
                Invalidate();
            }
            if (!double.IsNaN(_saveAt) && now >= _saveAt) SaveNow();
        }

        void ReadMission(double now)
        {
            try
            {
                if (MissionSource != null)
                {
                    var items = MissionSource();
                    _mission.Update(items, items == null ? 0 : items.Length);
                    return;
                }
                if (_reader == null) return;
                int n = _reader.ReadMission(ref _missionBuf, now);
                if (n >= 0) _mission.Update(_missionBuf, n);
            }
            catch (Exception ex)
            {
                // e.g. collection modified while Mission Planner was writing it: keep the old mission, retry next second
                Log.Fault("mission", ex);
            }
        }

        void RenderBuffer()
        {
            var cs = ClientSize;
            if (cs.Width <= 0 || cs.Height <= 0) return;
            if (_buffer == null || _buffer.Width != cs.Width || _buffer.Height != cs.Height)
            {
                if (_buffer != null) _buffer.Dispose();
                _buffer = new Bitmap(cs.Width, cs.Height, PixelFormat.Format32bppRgb);
            }
            using (var g = Graphics.FromImage(_buffer)) _renderer.Draw(g, _scene);
            _lastHash = _scene.Hash;
            _forceRender = false;
            Renders++;
        }

        /// <summary>Test hook: draw the current buffer as a fresh bitmap.</summary>
        internal Bitmap SnapshotBuffer()
        {
            return _buffer == null ? null : (Bitmap)_buffer.Clone();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            try
            {
                Paints++;
                PaintRegion(e.Graphics, e.ClipRectangle);
            }
            catch (Exception ex)
            {
                PaintFaults++;
                Log.Fault("paint", ex);
            }
        }

        /// <summary>Copies the changed region of the back buffer to the screen.</summary>
        internal void PaintRegion(Graphics g, Rectangle clip)
        {
            if (_buffer == null)
            {
                g.Clear(_renderer.Background);
                return;
            }
            clip.Intersect(new Rectangle(0, 0, _buffer.Width, _buffer.Height));
            if (clip.Width <= 0 || clip.Height <= 0) return;
            g.DrawImage(_buffer, clip, clip, GraphicsUnit.Pixel);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { /* everything is painted in OnPaint */ }

        protected override void OnResize(EventArgs e)
        {
            try
            {
                base.OnResize(e);
                _forceRender = true;
                if (IsHandleCreated && Visible) Step(Now());
            }
            catch (Exception ex) { Log.Fault("resize", ex); }
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            try
            {
                base.OnSizeChanged(e);
                if (!_settings.FullScreen) { _settings.Width = Width; _settings.Height = Height; }
                MarkDirty();
            }
            catch (Exception ex) { Log.Fault("size", ex); }
        }

        protected override void OnLocationChanged(EventArgs e)
        {
            try
            {
                base.OnLocationChanged(e);
                if (!_settings.FullScreen) { _settings.X = Left; _settings.Y = Top; _settings.HasPosition = true; }
                MarkDirty();
            }
            catch (Exception ex) { Log.Fault("move", ex); }
        }

        // ---------------------------------------------------------------- input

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
            bool overBtn = _scene.ButtonsVisible && _scene.HitTest(client.X, client.Y) != Hit.None;
            return WindowHit.Classify(client.X, client.Y, ClientSize.Width, ClientSize.Height, _k, _settings.Locked || _settings.FullScreen, overBtn);
        }

        internal void Wheel(int delta)
        {
            if (delta != 0) Zoom(delta > 0);
        }

        internal void ClickAt(Point client)
        {
            if (!_scene.ButtonsVisible) { NoteMouse(); Changed(); return; } // first touch only reveals the buttons
            switch (_scene.HitTest(client.X, client.Y))
            {
                case Hit.Menu:
                    ShowMenu(PointToScreen(new Point((int)(_scene.MenuBtn.X - _scene.MenuBtn.R), (int)(_scene.MenuBtn.Y + _scene.MenuBtn.R))), false);
                    break;
                case Hit.ZoomIn: Zoom(true); break;
                case Hit.ZoomOut: Zoom(false); break;
            }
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
                bool wasHidden = !_scene.ButtonsVisible;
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
                if (e.Button == MouseButtons.Left && _scene.HitTest(e.X, e.Y) == Hit.None) ToggleFullScreen();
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
            if (_builder.Auto.Nudge(zoomIn)) { _forceRender = true; Step(Now()); return; }
            bool ch = zoomIn ? _settings.ZoomIn() : _settings.ZoomOut();
            if (ch) Changed();
        }

        internal AutoZoom Auto { get { return _builder.Auto; } }

        void Changed()
        {
            MarkDirty();
            _forceRender = true;
            Step(Now());
        }

        double Now() { return ManualClock ? _lastNow : _clock.Elapsed.TotalSeconds; }

        void MarkDirty() { _saveAt = Now() + SaveDelaySec; }

        void SaveNow()
        {
            _saveAt = double.NaN;
            var copy = _settings.Clone();
            if (SaveHook != null) SaveHook(copy);
            else SettingsStore.Save(copy);
        }

        // ---------------------------------------------------------------- menu

        ContextMenuStrip BuildMenu()
        {
            var m = new ContextMenuStrip { ShowImageMargin = false, ShowCheckMargin = true };
            m.Items.Add(Header("VIEW"));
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
