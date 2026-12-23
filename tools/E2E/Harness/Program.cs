using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace MissionMap.E2E
{
    /// <summary>
    /// End-to-end test and benchmark: loads stub Mission Planner shapes, then the real plugin DLL(s)
    /// exactly as Mission Planner does (Assembly.LoadFile), and drives them through their lifecycle.
    ///   e2e   stubDir pluginDll [pluginDll2]
    ///   bench stubDir pluginDll|none seconds
    /// </summary>
    public static class Program
    {
        static Assembly _mp;
        static int _fail;

        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                if (args.Length < 3) { Console.WriteLine("usage: e2e stubDir pluginDll [pluginDll2] | bench stubDir pluginDll|none seconds"); return 2; }
                _mp = Assembly.LoadFrom(Path.Combine(Path.GetFullPath(args[1]), "MissionPlanner.dll"));
                AppDomain.CurrentDomain.AssemblyResolve += (s, e) => new AssemblyName(e.Name).Name == "MissionPlanner" ? _mp : null;
                if (args[0] == "bench") return Bench(args[2], double.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture), args.Length > 4 ? args[4] : null, args.Length > 5 ? args[5] : null);
                return E2E(args.Skip(2).ToArray());
            }
            catch (Exception ex)
            {
                Console.WriteLine("E2E crashed: " + ex);
                return 1;
            }
        }

        // ------------------------------------------------------------ helpers

        static void Check(bool ok, string what)
        {
            Console.WriteLine((ok ? "  PASS " : "  FAIL ") + what);
            if (!ok) _fail++;
        }

        static object Get(object o, string name)
        {
            var t = o as Type ?? o.GetType();
            var inst = o is Type ? null : o;
            const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.FlattenHierarchy;
            var p = t.GetProperty(name, F);
            if (p != null) return p.GetValue(inst, null);
            var f = t.GetField(name, F);
            if (f != null) return f.GetValue(inst);
            throw new MissingMemberException(t.Name, name);
        }

        static void SetStatic(Type t, string name, object v)
        {
            t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, v);
        }

        static object Call(object o, string name, params object[] a)
        {
            var t = o as Type ?? o.GetType();
            var inst = o is Type ? null : o;
            var m = t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static)
                     .First(x => x.Name == name && x.GetParameters().Length == a.Length);
            return m.Invoke(inst, a);
        }

        static Type Stub(string n) { return _mp.GetType("MissionPlanner." + n, true); }

        const double Lat0 = 48.0, Lon0 = 35.0;
        static void LL(double e, double n, out double lat, out double lon)
        {
            lat = Lat0 + n / 111194.9;
            lon = Lon0 + e / (111194.9 * Math.Cos(Lat0 * Math.PI / 180));
        }

        static void SetDesignMission()
        {
            double[,] p = { { 0, 0 }, { 120, 260 }, { 520, 330 }, { 760, 120 }, { 1080, 210 }, { 1040, 560 }, { 620, 640 }, { 240, 520 } };
            int n = p.GetLength(0) + 2;
            var lat = new double[n]; var lng = new double[n]; var cmd = new int[n];
            for (int i = 0; i < p.GetLength(0); i++) { LL(p[i, 0], p[i, 1], out lat[i], out lng[i]); cmd[i] = 16; }
            // a DO command and a takeoff without position: must be ignored
            lat[8] = 0; lng[8] = 0; cmd[8] = 178;
            lat[9] = 0; lng[9] = 0; cmd[9] = 22;
            Call(Stub("StubControl"), "SetMission", lat, lng, cmd);
        }

        static double _e = 1060, _n = 340, _hdg = 352;

        static void FeedVehicle(bool packet, double dt)
        {
            double a = _hdg * Math.PI / 180;
            _e += Math.Sin(a) * 12.4 * dt; _n += Math.Cos(a) * 12.4 * dt;
            double lat, lon; LL(_e, _n, out lat, out lon);
            Call(Stub("StubControl"), "SetVehicle", lat, lon, _hdg, _hdg + 4, 12.4, 5.0, true);
            if (packet) Call(Stub("StubControl"), "Packet");
        }

        static void Pump(double seconds, bool packets, Action perFrame = null)
        {
            var sw = Stopwatch.StartNew();
            double last = 0;
            while (sw.Elapsed.TotalSeconds < seconds)
            {
                double t = sw.Elapsed.TotalSeconds;
                if (t - last >= 0.1) { FeedVehicle(packets, t - last); last = t; if (perFrame != null) perFrame(); }
                Application.DoEvents();
                Thread.Sleep(5);
            }
        }

        sealed class Loaded
        {
            public Assembly Asm;
            public object Plugin;
            public Type Edition, Log;
            public string MenuText, Title, Folder;
        }

        static Loaded LoadPlugin(string path, object mainForm)
        {
            var asm = Assembly.LoadFile(Path.GetFullPath(path));
            var baseType = Stub("Plugin.Plugin");
            var pt = asm.GetTypes().Single(t => baseType.IsAssignableFrom(t) && !t.IsAbstract);
            var plugin = Activator.CreateInstance(pt);
            var host = Activator.CreateInstance(Stub("Plugin.PluginHost"));
            baseType.GetProperty("Host").GetSetMethod(true).Invoke(plugin, new[] { host });
            var l = new Loaded { Asm = asm, Plugin = plugin };
            l.Edition = asm.GetType("MissionMap.Plugin.Edition", true);
            l.Log = asm.GetType("MissionMap.Plugin.Log", true);
            l.MenuText = (string)Get(l.Edition, "MenuText");
            l.Title = (string)Get(l.Edition, "Title");
            l.Folder = (string)Get(l.Edition, "Folder");
            string folder = Path.Combine(Path.GetTempPath(), "mm-e2e-" + Process.GetCurrentProcess().Id, l.Folder);
            // process ids are reused: settings left by an earlier run (visible=1) would open the window on load and the menu click would close it
            if (Directory.Exists(folder)) { Console.WriteLine("  (removed stale settings folder of an earlier run: " + folder + ")"); Directory.Delete(folder, true); }
            SetStatic(l.Log, "FolderOverride", folder);
            return l;
        }

        // ------------------------------------------------------------ e2e

        static int E2E(string[] plugins)
        {
            string shape = (string)Get(Stub("StubControl"), "Shape");
            Console.WriteLine("E2E against " + shape + " Mission Planner shapes, " + plugins.Length + " plugin DLL(s)");
            var mainV2 = Stub("MainV2");
            var main = (Form)Activator.CreateInstance(mainV2);
            SetStatic(mainV2, "instance", main);
            var strip = (MenuStrip)Get(main, "MainMenu");
            strip.Items.Add(new ToolStripMenuItem("FLIGHT DATA"));
            var mapMenu = (ContextMenuStrip)Get(main, "MapMenu");
            mapMenu.Items.Add(new ToolStripMenuItem("Fly To Here"));

            SetDesignMission();
            FeedVehicle(true, 0);

            var loaded = plugins.Select(p => LoadPlugin(p, main)).ToList();
            foreach (var l in loaded)
            {
                var name = (string)Get(l.Plugin, "Name");
                Console.WriteLine("  plugin " + name + " " + Get(l.Plugin, "Version") + " from " + Path.GetFileName(l.Asm.Location));
                Check((bool)Call(l.Plugin, "Init"), "Init returns true");
                Check((bool)Call(l.Plugin, "Loaded"), "Loaded returns true");
                var item = mapMenu.Items.OfType<ToolStripMenuItem>().FirstOrDefault(i => i.Text == l.MenuText);
                Check(item != null, "entry '" + l.MenuText + "' added to the map right-click menu");
                if (item != null) item.PerformClick();
                Check((bool)Call(l.Plugin, "Loop"), "Loop returns true");
            }
            Check(mapMenu.Items.Count == 1 + loaded.Count, "exactly one map-menu entry per plugin");
            Check(strip.Items.Count == 1, "top menu untouched");
            if (loaded.Count == 2)
            {
                Check(loaded[0].MenuText != loaded[1].MenuText, "side-by-side: different menu texts");
                Check(loaded[0].Title != loaded[1].Title, "side-by-side: different window titles");
                Check(loaded[0].Folder != loaded[1].Folder, "side-by-side: different settings/log folders");
                Check(loaded[0].Asm.GetName().Name != loaded[1].Asm.GetName().Name, "side-by-side: different DLL names");
            }

            Pump(3.0, true);
            foreach (var l in loaded)
            {
                var win = (Form)Get(l.Plugin, "Window");
                Check(win != null && win.Visible, l.Title + ": window open");
                Check(win.Text == l.Title, l.Title + ": window title");
                var scene = Get(win, "CurrentScene");
                var mission = Get(win, "CurrentMission");
                Check((int)Get(mission, "Count") == 7, "mission read: 7 navigation points (DO and takeoff ignored)");
                Check((bool)Get(mission, "HasHome"), "home read from seq 0");
                Check(Get(scene, "Link").ToString() == "Live", "link live");
                Check((bool)Get(scene, "HasVehicle"), "vehicle position read");
                var dotItems = (Array)Get(scene, "Dots");
                int dots = (int)Get(scene, "DotCount");
                bool target5 = false;
                for (int i = 0; i < dots; i++)
                {
                    var dot = dotItems.GetValue(i);
                    if ((string)Get(dot, "Text") == "5" && Get(dot, "Kind").ToString() == "Target") target5 = true;
                }
                Check(target5, "target waypoint 5 from wpno");
                // ground speed must be SI (stub displays km/h): first time tick = 12.4 m/s * step seconds
                float vx = (float)Get(scene, "VX"), vy = (float)Get(scene, "VY");
                var px = (float[])Get(scene, "PredX"); var py = (float[])Get(scene, "PredY");
                int step = (int)Get(scene, "PredStepSec"), ticks = (int)Get(scene, "PredCount");
                float R = (float)Get(scene, "R");
                double mpp = (double)Get(scene, "SpanM") / (2 * R); // auto zoom may be active near the waypoint
                float ry = 0; try { ry = (float)Get(scene, "Ry"); } catch (MissingMemberException) { } // Disc view squashes the vertical axis; Ring and older builds have none
                double ky = ry > 0 ? ry / R : 1.0, dyy = (py[0] - vy) / ky;
                double tickM = ticks > 0 ? Math.Sqrt((px[0] - vx) * (px[0] - vx) + dyy * dyy) * mpp : -1;
                Check(ticks > 0 && Math.Abs(tickM - 12.4 * step) < 3, "ground speed converted to m/s (" + step + " s tick at " + tickM.ToString("0") + " m)");
                Check(Math.Abs((float)Get(scene, "RotDeg") + 352) < 1.5, "track-up rotation from yaw");
            }

            foreach (var l in loaded)
            {
                var win = (Form)Get(l.Plugin, "Window");
                Call(win, "SetOverlay", true);
                Pump(0.3, true);
                Check(win.TransparencyKey.ToArgb() == System.Drawing.Color.FromArgb(1, 0, 1).ToArgb(), l.Title + ": overlay sets the transparency key");
                Call(win, "SetOverlay", false);
                Check(win.TransparencyKey.IsEmpty || win.TransparencyKey.A == 0, l.Title + ": overlay off clears it");
                var before = win.Bounds;
                Call(win, "ToggleFullScreen");
                Pump(0.3, true);
                var scr = Screen.FromControl(win).Bounds;
                Check(win.Bounds == scr, l.Title + ": full screen covers the monitor " + scr.Size);
                Call(win, "ToggleFullScreen");
                Pump(0.3, true);
                Check(win.Bounds == before, l.Title + ": leaving full screen restores the window");
            }

            // every design through the real menu; each DLL then flies the rest of the test in another design
            var designs = new[] { "Blob", "Blob Pro", "Toy", "Zero", "Original (disc, ring, focus)" };
            var kept = new[] { "Blob Pro", "Toy" };
            var saved = new[] { "design=blobpro", "design=toy" };
            for (int n = 0; n < loaded.Count; n++)
            {
                var l = loaded[n];
                var win = (Form)Get(l.Plugin, "Window");
                var items = ((ContextMenuStrip)Get(win, "PopupMenu")).Items.OfType<ToolStripMenuItem>().ToList();
                foreach (var d in designs.Concat(new[] { kept[n % 2] }))
                {
                    int renders = (int)Get(win, "Renders"), paints = (int)Get(win, "Paints");
                    items.Single(i => i.Text == d).PerformClick();
                    Pump(0.4, true);
                    var view = Get(win, "CurrentDesign");
                    Check((view == null) == d.StartsWith("Original") && (view == null || view.GetType().Name == d.Split(' ')[0] + "Design") && (int)Get(win, "Renders") > renders + 1 && (int)Get(win, "Paints") > paints,
                        l.Title + ": design " + d + " chosen in the menu, drawn on the screen");
                }
            }

            // flight mode and home: RTL retargets the pilot screen to home
            Call(Stub("StubControl"), "SetHome", Lat0 + 300 / 111194.9, Lon0 + 1000 / (111194.9 * Math.Cos(Lat0 * Math.PI / 180)));
            Call(Stub("StubControl"), "SetMode", "RTL");
            Pump(1.0, true);
            foreach (var l in loaded)
            {
                var scene = Get(Get(l.Plugin, "Window"), "CurrentScene");
                Check((bool)Get(scene, "ReturningHome"), l.Title + ": RTL read from the flight mode");
                Check((string)Get(scene, "InfoWp") == "HOME", l.Title + ": info line says HOME");
                var dist = (string)Get(scene, "InfoDist");
                Check(dist != null && dist.EndsWith(" m") && int.Parse(dist.Split(' ')[0]) < 200, l.Title + ": distance to the vehicle's home (HomeLocation), " + dist);
            }
            Call(Stub("StubControl"), "SetMode", "Auto");
            Pump(0.5, true);
            foreach (var l in loaded)
                Check(!(bool)Get(Get(Get(l.Plugin, "Window"), "CurrentScene"), "ReturningHome"), l.Title + ": back to the mission in AUTO");

            Console.WriteLine("  ... packets stop for 6 s");
            Pump(6.0, false);
            foreach (var l in loaded)
            {
                var scene = Get(Get(l.Plugin, "Window"), "CurrentScene");
                Check((string)Get(scene, "StatusText") == "LINK LOST", l.Title + ": LINK LOST after 5 s without packets");
                Check((bool)Get(scene, "Greyed") && (bool)Get(scene, "HasVehicle"), l.Title + ": last values kept, greyed");
            }
            Pump(1.0, true);
            foreach (var l in loaded)
                Check(Get(Get(Get(l.Plugin, "Window"), "CurrentScene"), "Link").ToString() == "Live", l.Title + ": link live again");

            if (shape == "release")
            {
                // mission rewritten continuously from another thread while the plugin reads it
                var stop = false;
                var th = new Thread(() => { var r = new Random(3); while (!Volatile.Read(ref stop)) { SetDesignMission(); Thread.Sleep(r.Next(0, 3)); } });
                th.IsBackground = true;
                th.Start();
                Pump(2.5, true);
                Volatile.Write(ref stop, true);
                th.Join();
                Check(true, "mission rewritten concurrently for 2.5 s without a crash");
            }

            foreach (var l in loaded)
            {
                var win = (Form)Get(l.Plugin, "Window");
                Check((bool)Call(l.Plugin, "Exit"), l.Title + ": Exit returns true");
                Application.DoEvents();
                Check(win.IsDisposed, l.Title + ": window disposed on exit");
                int faults = (int)Get(l.Log, "Faults");
                Check(faults == 0, l.Title + ": no faults logged (" + faults + ")");
                var settings = Path.Combine((string)Get(l.Log, "Folder"), "settings.ini");
                Check(File.Exists(settings) && File.ReadAllText(settings).Contains("visible=1"), l.Title + ": settings saved to its own file, reopens next start");
                Check(File.ReadAllText(settings).Contains(saved[loaded.IndexOf(l) % 2]), l.Title + ": " + saved[loaded.IndexOf(l) % 2] + " saved");
                Check((int)Get(win, "TickFaults") + (int)Get(win, "PaintFaults") + (int)Get(win, "InputFaults") == 0, l.Title + ": no tick, paint or input faults");
            }
            var illegal = Stub("WriteGuard").GetField("IllegalWrites").GetValue(null);
            Check((int)illegal == 0, "no writes to Mission Planner state (" + illegal + ")");

            Console.WriteLine(_fail == 0 ? "E2E " + shape + ": ALL PASSED" : "E2E " + shape + ": " + _fail + " FAILED");
            return _fail == 0 ? 0 : 1;
        }

        // ------------------------------------------------------------ bench

        /// <summary>size "WxH" and mode (disc|ring|focus) are written to the plugin's settings file before it starts; null = defaults (420x420).</summary>
        static int Bench(string plugin, double seconds, string size = null, string mode = null)
        {
            var mainV2 = Stub("MainV2");
            var main = (Form)Activator.CreateInstance(mainV2);
            SetStatic(mainV2, "instance", main);
            SetDesignMission();
            FeedVehicle(true, 0);
            Loaded l = null;
            if (plugin != "none")
            {
                l = LoadPlugin(plugin, main);
                if (size != null || mode != null)
                {
                    string ini = "x=10\ny=10\n";
                    if (size != null) ini += "width=" + size.Split('x')[0] + "\nheight=" + size.Split('x')[1] + "\n";
                    if (mode != null) ini += "mode=" + mode + "\n";
                    var dir = (string)Get(l.Log, "Folder");
                    Directory.CreateDirectory(dir);
                    File.WriteAllText(Path.Combine(dir, "settings.ini"), ini);
                }
                Call(l.Plugin, "Init");
                Call(l.Plugin, "Loaded");
                // 1.0.x adds to the top menu, 1.1+ to the map right-click menu
                var all = ((MenuStrip)Get(main, "MainMenu")).Items.OfType<ToolStripMenuItem>()
                          .Concat(((ContextMenuStrip)Get(main, "MapMenu")).Items.OfType<ToolStripMenuItem>());
                all.First(i => i.Text.IndexOf("MISSION MAP", StringComparison.OrdinalIgnoreCase) >= 0).PerformClick();
            }
            int frame = 0;
            Action turn = () => { frame++; _hdg = 352 + 25 * Math.Sin(frame * 0.05); };
            Pump(2.0, true, turn); // warm-up
            var proc = Process.GetCurrentProcess();
            proc.Refresh();
            var cpu0 = proc.TotalProcessorTime;
            int g0 = GC.CollectionCount(0), g1 = GC.CollectionCount(1), g2 = GC.CollectionCount(2);
            var sw = Stopwatch.StartNew();
            Pump(seconds, true, turn);
            proc.Refresh();
            double cpu = (proc.TotalProcessorTime - cpu0).TotalSeconds / sw.Elapsed.TotalSeconds * 100.0;
            int renders = 0, paints = 0;
            if (l != null) { renders = (int)Get(Get(l.Plugin, "Window"), "Renders"); paints = (int)Get(Get(l.Plugin, "Window"), "Paints"); }
            Console.WriteLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "BENCH plugin={0} seconds={1:0.0} cpu_pct_of_core={2:0.00} gc0={3} gc1={4} gc2={5} renders={6} paints={7}",
                plugin == "none" ? "none" : Path.GetFileName(plugin), sw.Elapsed.TotalSeconds, cpu,
                GC.CollectionCount(0) - g0, GC.CollectionCount(1) - g1, GC.CollectionCount(2) - g2, renders, paints));
            if (l != null) Call(l.Plugin, "Exit");
            return 0;
        }
    }
}
