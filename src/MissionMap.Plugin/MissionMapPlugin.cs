using System;
using System.Windows.Forms;

namespace MissionMap.Plugin
{
    /// <summary>
    /// Mission Planner entry point. Strictly read-only: one menu entry added in Loaded, everything else
    /// in the plugin's own window. Every entry point catches, counts and logs; nothing is thrown back.
    /// </summary>
    public sealed class MissionMapPlugin : MissionPlanner.Plugin.Plugin
    {
        MpReader _reader;
        MapWindow _window;
        Core.ViewSettings _settings;
        ToolStripMenuItem _menuItem;

        public override string Name { get { return Edition.PluginName; } }
        public override string Version { get { return Edition.Version; } }
        public override string Author { get { return "Mission Map"; } }

        public override bool Init()
        {
            try
            {
                _reader = new MpReader();
                _settings = SettingsStore.Load();
                Log.Info("init");
            }
            catch (Exception ex) { Log.Fault("init", ex); }
            return true;
        }

        public override bool Loaded()
        {
            try
            {
                if (_settings == null) _settings = new Core.ViewSettings();
                if (_reader == null) _reader = new MpReader();
                AddMenuEntry();
                if (_settings.Visible) ToggleWindow(true);
            }
            catch (Exception ex) { Log.Fault("loaded", ex); }
            return true;
        }

        public override bool Loop() { return true; }

        public override bool Exit()
        {
            try
            {
                var w = _window;
                _window = null;
                if (w != null && !w.IsDisposed)
                {
                    if (w.InvokeRequired) w.BeginInvoke((MethodInvoker)(() => w.Shutdown(true)));
                    else w.Shutdown(true);
                }
                Log.Info("exit");
            }
            catch (Exception ex) { Log.Fault("exit", ex); }
            return true;
        }

        /// <summary>The plugin's only hook into Mission Planner: one entry in the Flight Data map right-click menu.</summary>
        void AddMenuEntry()
        {
            _menuItem = new ToolStripMenuItem(Edition.MenuText) { ToolTipText = Edition.Title };
            _menuItem.Click += OnMenuClick;
            try
            {
                var host = Host;
                var cm = host != null ? host.FDMenuMap : null;
                if (cm == null) { Log.Info("map menu not found; the window still reopens on start if it was open"); return; }
                if (cm.InvokeRequired) cm.BeginInvoke((MethodInvoker)(() => SafeAdd(cm.Items)));
                else cm.Items.Add(_menuItem);
            }
            catch (Exception ex) { Log.Fault("menu-map", ex); }
        }

        void SafeAdd(ToolStripItemCollection items)
        {
            try { items.Add(_menuItem); }
            catch (Exception ex) { Log.Fault("menu-add", ex); }
        }

        void OnMenuClick(object sender, EventArgs e)
        {
            try { ToggleWindow(_window == null || _window.IsDisposed || !_window.Visible); }
            catch (Exception ex) { Log.Fault("menu-click", ex); }
        }

        internal MapWindow Window { get { return _window; } }

        internal void ToggleWindow(bool show)
        {
            if (show)
            {
                if (_window == null || _window.IsDisposed) _window = new MapWindow(_settings, _reader);
                _window.ShowWindow();
            }
            else if (_window != null && !_window.IsDisposed) _window.HideWindow();
        }
    }
}
