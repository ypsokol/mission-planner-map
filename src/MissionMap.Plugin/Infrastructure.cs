using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using MissionMap.Core;

namespace MissionMap.Plugin
{
    /// <summary>Names that differ between the released edition and the side-by-side test edition.</summary>
    internal static class Edition
    {
#if SIDE_BY_SIDE
        public const string PluginName = "Mission Map (side-by-side)";
        public const string MenuText = "Mission Map 2 — show / hide";
        public const string Title = "Mission Map 2";
        public const string Folder = "MissionMapPlugin-SideBySide";
        public const string LogTag = "MissionMap2";
#else
        public const string PluginName = "Mission Map";
        public const string MenuText = "Mission Map — show / hide";
        public const string Title = "Mission Map";
        public const string Folder = "MissionMapPlugin";
        public const string LogTag = "MissionMap";
#endif
        public static readonly string Version = ReadVersion();

        static string ReadVersion()
        {
            try { return typeof(Edition).Assembly.GetName().Version.ToString(3); }
            catch (Exception) { return "0.0.0"; }
        }
    }

    /// <summary>
    /// Own log file (never Mission Planner's). Never throws. Same message key is written at most once
    /// per 30 s; the file is capped and rotated.
    /// </summary>
    internal static class Log
    {
        const long MaxBytes = 512 * 1024;
        const double RepeatSec = 30;
        static readonly object Gate = new object();
        static readonly Dictionary<string, DateTime> LastByKey = new Dictionary<string, DateTime>();
        static string _path;

        public static int Faults;
        public static int Written;
        /// <summary>Test hook: when set, the folder used instead of %LOCALAPPDATA%.</summary>
        public static string FolderOverride;

        public static string Folder
        {
            get
            {
                if (!string.IsNullOrEmpty(FolderOverride)) return FolderOverride;
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Edition.Folder);
            }
        }

        public static void Info(string msg) { Write("info", msg, null); }

        /// <summary>Counts and logs a caught fault in an entry point.</summary>
        public static void Fault(string where, Exception ex)
        {
            System.Threading.Interlocked.Increment(ref Faults);
            Write(where, "fault in " + where, ex);
        }

        static void Write(string key, string msg, Exception ex)
        {
            try
            {
                lock (Gate)
                {
                    var now = DateTime.UtcNow;
                    string k = key + "|" + (ex == null ? msg : ex.GetType().Name);
                    DateTime last;
                    if (LastByKey.TryGetValue(k, out last) && (now - last).TotalSeconds < RepeatSec && now >= last) return;
                    if (LastByKey.Count > 256) LastByKey.Clear();
                    LastByKey[k] = now;

                    if (_path == null)
                    {
                        Directory.CreateDirectory(Folder);
                        _path = Path.Combine(Folder, "mission-map.log");
                    }
                    var fi = new FileInfo(_path);
                    if (fi.Exists && fi.Length > MaxBytes)
                    {
                        string old = _path + ".1";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(_path, old);
                    }
                    var sb = new StringBuilder(256);
                    sb.Append(now.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture))
                      .Append(" [").Append(Edition.LogTag).Append(' ').Append(Edition.Version).Append("] ").Append(msg);
                    if (ex != null) sb.Append(": ").Append(ex.GetType().FullName).Append(": ").Append(ex.Message).Append('\n').Append(ex.StackTrace);
                    sb.Append('\n');
                    File.AppendAllText(_path, sb.ToString(), Encoding.UTF8);
                    Written++;
                }
            }
            catch (Exception)
            {
                // logging must never take the plugin or Mission Planner down
            }
        }

        internal static void ResetForTests() { lock (Gate) { LastByKey.Clear(); _path = null; Faults = 0; Written = 0; } }
    }

    /// <summary>Loads and saves the plugin's own settings file. Never throws.</summary>
    internal static class SettingsStore
    {
        public static string FilePath { get { return Path.Combine(Log.Folder, "settings.ini"); } }

        public static ViewSettings Load()
        {
            try
            {
                var p = FilePath;
                if (!File.Exists(p)) return ViewSettings.Parse(null);
                var fi = new FileInfo(p);
                if (fi.Length > 65536) return ViewSettings.Parse(null);
                return ViewSettings.Parse(File.ReadAllText(p, Encoding.UTF8));
            }
            catch (Exception ex)
            {
                Log.Fault("settings-load", ex);
                return ViewSettings.Parse(null);
            }
        }

        public static bool Save(ViewSettings s)
        {
            try
            {
                Directory.CreateDirectory(Log.Folder);
                var p = FilePath;
                var tmp = p + ".tmp";
                File.WriteAllText(tmp, s.Serialize(), Encoding.UTF8);
                if (File.Exists(p)) File.Replace(tmp, p, null); // atomic: never leaves a moment without a settings file
                else File.Move(tmp, p);
                return true;
            }
            catch (Exception ex)
            {
                Log.Fault("settings-save", ex);
                return false;
            }
        }
    }
}
