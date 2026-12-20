using System.Reflection;
using System.Windows.Forms;

namespace MissionPlanner
{
    /// <summary>Stub of MissionPlanner.MainV2 (real: MissionPlanner/MainV2.Designer.cs, public field MainMenu).</summary>
    public partial class MainV2 : Form
    {
        public MenuStrip MainMenu = new MenuStrip();
        /// <summary>Stand-in for FlightData.contextMenuStripMap (real: MainV2.instance.FlightData.contextMenuStripMap).</summary>
        public ContextMenuStrip MapMenu = new ContextMenuStrip();
        public static MainV2 instance;
    }
}

namespace MissionPlanner.Plugin
{
    /// <summary>Stub of MissionPlanner.Plugin.Plugin (real: Plugin/Plugin.cs).</summary>
    public abstract class Plugin
    {
        public Assembly Assembly = null;
        public PluginHost Host { get; internal set; }
        public string FileName { get; set; }
        public abstract string Name { get; }
        public abstract string Version { get; }
        public abstract string Author { get; }
        public virtual System.DateTime NextRun { get; set; }
        public abstract bool Init();
        public abstract bool Loaded();
        public virtual bool SetupUI(int gui = 0, object data = null) { return true; }
        public virtual bool Loop() { return true; }
        public virtual float loopratehz { get; set; }
        public abstract bool Exit();
    }

    /// <summary>Stub of MissionPlanner.Plugin.PluginHost.</summary>
    public class PluginHost
    {
        public MainV2 MainForm { get { return MainV2.instance; } }
        public ContextMenuStrip FDMenuMap { get { return MainV2.instance != null ? MainV2.instance.MapMenu : null; } }
    }
}
