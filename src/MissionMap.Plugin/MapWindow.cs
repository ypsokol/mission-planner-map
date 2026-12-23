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
    internal sealed partial class MapWindow : Form
    {
        const int WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
        const double ButtonsHideSec = 3.0;
        const double SaveDelaySec = 2.0;
        const int MaxConsecutiveFaults = 50;
        const int TickMs = 100, SlowTickMs = 2000;

        readonly ViewSettings _settings;
        readonly FramePipeline _pipe;
        readonly Stopwatch _clock = Stopwatch.StartNew();
        readonly Timer _timer;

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
        internal Func<double, VehicleSample> SampleSource { get { return _pipe.SampleSource; } set { _pipe.SampleSource = value; } }
        internal Func<RawMissionItem[]> MissionSource { get { return _pipe.MissionSource; } set { _pipe.MissionSource = value; } }
        internal Action<ViewSettings> SaveHook;
        /// <summary>Tests: no timer, time only advances through <see cref="Step"/>.</summary>
        internal bool ManualClock;
        double _lastNow;

        public int Renders { get { return _pipe.Renders; } }
        public int DiscStaticBuilds { get { return _pipe.DiscStaticBuilds; } }
        public int Ticks, Paints, TickFaults, PaintFaults, InputFaults;

        public MapWindow(ViewSettings settings, MpReader reader, float scaleOverride = 0f)
        {
            _settings = settings ?? new ViewSettings();
            _pipe = new FramePipeline(reader);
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
            _timer = new Timer { Interval = TickMs };
            _timer.Tick += OnTick;
        }

        public ViewSettings Settings { get { return _settings; } }
        public Scene CurrentScene { get { return _pipe.Scene; } }
        public Mission CurrentMission { get { return _pipe.Mission; } }
        public float UiScale { get { return _k; } }
        public Theme CurrentTheme { get { return _pipe.Theme; } }

        /// <summary>UI scale grows with the window (big screens far away), in 0.1 steps so fonts are not rebuilt constantly.</summary>
        internal static float EffectiveScale(float dpiK, int w, int h)
        {
            float f = Math.Min(w, h) / 700f;
            if (f < 1f) f = 1f;
            if (f > 2.2f) f = 2.2f;
            float k = dpiK * f;
            return (float)Math.Round(k * 10) / 10f;
        }

        /// <summary>Design and background: solid, or over video (colour-key transparency, managed WinForms property).</summary>
        void ApplyOverlay()
        {
            var t = _settings.Background == BackgroundMode.RingOnly ? _ringOnlyTheme
                  : _settings.Background == BackgroundMode.Transparent ? _overlayTheme : _theme;
            _pipe.SetLook(t, DesignView.Create(_settings.Design, _settings.Background));
            BackColor = _pipe.Background;
            try { TransparencyKey = _settings.Overlay ? Theme.OverlayKey : Color.Empty; }
            catch (Exception ex) { Log.Fault("overlay", ex); }
        }

        internal void SetOverlay(bool on) { SetBackground(on ? BackgroundMode.Transparent : BackgroundMode.Solid); }

        internal void SetBackground(BackgroundMode b) { _settings.Background = b; ApplyOverlay(); Changed(); }

        internal void SetDesign(MapDesign d) { _settings.Design = d; ApplyOverlay(); Changed(); }

        /// <summary>What draws now; null = Original.</summary>
        internal DesignView CurrentDesign { get { return _pipe.Design; } }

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
                    _pipe.Dispose();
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
                if (_timer.Interval != TickMs) _timer.Interval = TickMs; // recover after a fault burst slowed the timer
            }
            catch (Exception ex)
            {
                TickFaults++;
                Log.Fault("tick", ex);
                if (++_consecutiveFaults >= MaxConsecutiveFaults)
                {
                    // something is persistently wrong: slow down instead of spinning
                    _timer.Interval = SlowTickMs;
                    _consecutiveFaults = 0;
                }
            }
        }

        /// <summary>One update step (also used by tests with a synthetic clock).</summary>
        internal void Step(double now)
        {
            _lastNow = now;
            var cs = ClientSize;
            _k = EffectiveScale(_dpiK, cs.Width, cs.Height);
            if (_pipe.Update(now, _settings, cs.Width, cs.Height, _k, !_settings.FullScreen || now - _lastMouse < ButtonsHideSec))
                Invalidate();
            if (!double.IsNaN(_saveAt) && now >= _saveAt) SaveNow();
        }

        /// <summary>Test hook: draw the current buffer as a fresh bitmap.</summary>
        internal Bitmap SnapshotBuffer() { return _pipe.Snapshot(); }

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
        internal void PaintRegion(Graphics g, Rectangle clip) { _pipe.Paint(g, clip); }

        protected override void OnPaintBackground(PaintEventArgs e) { /* everything is painted in OnPaint */ }

        protected override void OnResize(EventArgs e)
        {
            try
            {
                base.OnResize(e);
                _pipe.ForceRender();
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

        internal AutoZoom Auto { get { return _pipe.Auto; } }

        void Changed()
        {
            MarkDirty();
            _pipe.ForceRender();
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
    }
}
