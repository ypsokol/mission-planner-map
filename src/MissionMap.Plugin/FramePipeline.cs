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
        const int MaxDesignFaults = 3;

        readonly MpReader _reader;
        readonly Mission _mission = new Mission();
        readonly TelemetryFilter _filter = new TelemetryFilter();
        readonly SceneBuilder _builder = new SceneBuilder();
        readonly Scene _scene = new Scene();
        readonly Renderer _renderer = new Renderer();
        DesignView _design; // null = Original, drawn by _renderer
        int _designFaults;  // in a row

        RawMissionItem[] _missionBuf = new RawMissionItem[64];
        Bitmap _buffer;
        long _lastHash = long.MinValue;
        bool _forceRender = true;
        double _nextMission;

        /// <summary>Optional source of samples instead of Mission Planner (tests, benchmark).</summary>
        public Func<double, VehicleSample> SampleSource;
        public Func<RawMissionItem[]> MissionSource;
        public int Renders;
        public int DiscStaticBuilds { get { return _renderer.DiscStaticBuilds; } }

        public FramePipeline(MpReader reader) { _reader = reader; }

        public Scene Scene { get { return _scene; } }
        public Mission Mission { get { return _mission; } }
        public AutoZoom Auto { get { return _builder.Auto; } }
        public Color Background { get { return _design != null ? _design.BackColor : _renderer.Background; } }
        /// <summary>The design that draws now; null = Original (chosen, or after repeated faults of a design).</summary>
        public DesignView Design { get { return _design; } }
        public Theme Theme { get { return _renderer.Theme; } }

        /// <summary>Sets what draws the frames. The theme is always set: it is the fallback when the design fails. Takes over the design (disposes it).</summary>
        public void SetLook(Theme theme, DesignView design)
        {
            _renderer.Theme = theme;
            DropDesign();
            _design = design;
            _designFaults = 0;
            _forceRender = true;
        }

        void DropDesign()
        {
            var old = _design;
            _design = null;
            if (old != null) old.Dispose();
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
                // PArgb copies to the window about 4x faster than Rgb at full screen; every pixel stays opaque (see test PixelsStayOpaque)
                _buffer = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            }
            if (!DrawDesign()) using (var g = Graphics.FromImage(_buffer)) _renderer.Draw(g, _scene);
            _lastHash = _scene.Hash;
            _forceRender = false;
            Renders++;
        }

        /// <summary>False: the frame still has to be drawn by the Original renderer (no design chosen, or it failed). A pilot must never look at a frozen map.</summary>
        bool DrawDesign()
        {
            if (_design == null) return false;
            try
            {
                using (var g = Graphics.FromImage(_buffer)) _design.Draw(g, _scene);
                _designFaults = 0;
                return true;
            }
            catch (Exception ex)
            {
                Log.Fault("design", ex);
                if (++_designFaults >= MaxDesignFaults) { DropDesign(); Log.Info("design switched off after repeated faults"); }
                return false;
            }
        }

        /// <summary>Test hook: the current buffer as a fresh bitmap.</summary>
        public Bitmap Snapshot() { return _buffer == null ? null : (Bitmap)_buffer.Clone(); }

        /// <summary>Copies the changed region of the back buffer to the screen.</summary>
        public void Paint(Graphics g, Rectangle clip)
        {
            if (_buffer == null)
            {
                g.Clear(Background);
                return;
            }
            clip.Intersect(new Rectangle(0, 0, _buffer.Width, _buffer.Height));
            if (clip.Width <= 0 || clip.Height <= 0) return;
            // opaque 1:1 copy: no blending, no resampling (about 30 % faster than the defaults)
            g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
            g.DrawImage(_buffer, clip, clip, GraphicsUnit.Pixel);
        }

        public void Dispose()
        {
            DropDesign();
            _renderer.Dispose();
            if (_buffer != null) { _buffer.Dispose(); _buffer = null; }
        }
    }
}
