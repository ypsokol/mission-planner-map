using System;
using System.Drawing;
using System.Drawing.Imaging;
using MissionMap.Core;

namespace MissionMap.Plugin
{
    /// <summary>
    /// One frame, window-free: read telemetry (or the test source) → filter → build the scene → draw it into a back buffer,
    /// only when the picture changed. <see cref="MapWindow"/> owns the timer and the screen; this class owns the data path.
    /// </summary>
    internal sealed class FramePipeline : IDisposable
    {
        const double MissionPeriodSec = 1.0;

        readonly MpReader _reader;
        readonly Mission _mission = new Mission();
        readonly TelemetryFilter _filter = new TelemetryFilter();
        readonly SceneBuilder _builder = new SceneBuilder();
        readonly Scene _scene = new Scene();
        readonly Renderer _renderer = new Renderer();

        RawMissionItem[] _missionBuf = new RawMissionItem[64];
        Bitmap _buffer;
        long _lastHash = long.MinValue;
        bool _forceRender = true;
        double _nextMission;

        /// <summary>Optional source of samples instead of Mission Planner (tests, benchmark).</summary>
        public Func<double, VehicleSample> SampleSource;
        public Func<RawMissionItem[]> MissionSource;
        public int Renders;

        public FramePipeline(MpReader reader) { _reader = reader; }

        public Scene Scene { get { return _scene; } }
        public Mission Mission { get { return _mission; } }
        public AutoZoom Auto { get { return _builder.Auto; } }
        public Color Background { get { return _renderer.Background; } }
        public Theme Theme
        {
            get { return _renderer.Theme; }
            set { _renderer.Theme = value; _forceRender = true; }
        }

        /// <summary>The next <see cref="Update"/> redraws even if the scene did not change.</summary>
        public void ForceRender() { _forceRender = true; }

        /// <summary>Runs one frame. True when the back buffer changed (or should be repainted): the window must invalidate.</summary>
        public bool Update(double now, ViewSettings settings, int w, int h, float k, bool buttonsVisible)
        {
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
            _scene.ButtonsVisible = buttonsVisible;
            _builder.Build(_scene, _mission, ref input, settings, w, h, k);
            if (_scene.Hash == _lastHash && !_forceRender) return false;
            Render(w, h);
            return true;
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

        void Render(int w, int h)
        {
            if (w <= 0 || h <= 0) return;
            if (_buffer == null || _buffer.Width != w || _buffer.Height != h)
            {
                if (_buffer != null) _buffer.Dispose();
                _buffer = new Bitmap(w, h, PixelFormat.Format32bppRgb);
            }
            using (var g = Graphics.FromImage(_buffer)) _renderer.Draw(g, _scene);
            _lastHash = _scene.Hash;
            _forceRender = false;
            Renders++;
        }

        /// <summary>Test hook: the current buffer as a fresh bitmap.</summary>
        public Bitmap Snapshot() { return _buffer == null ? null : (Bitmap)_buffer.Clone(); }

        /// <summary>Copies the changed region of the back buffer to the screen.</summary>
        public void Paint(Graphics g, Rectangle clip)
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

        public void Dispose()
        {
            _renderer.Dispose();
            if (_buffer != null) { _buffer.Dispose(); _buffer = null; }
        }
    }
}
