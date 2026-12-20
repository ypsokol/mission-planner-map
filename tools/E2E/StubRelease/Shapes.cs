using System;
using System.Collections.Concurrent;

// Shapes as in current Mission Planner (ExtLibs/ArduPilot): properties, ConcurrentDictionary of mission_item_int.
namespace MissionPlanner
{
    public partial class MAVLink
    {
        public struct mavlink_mission_item_int_t
        {
            public float param1, param2, param3, param4;
            public int x;
            public int y;
            public float z;
            public ushort seq;
            public ushort command;
            public byte target_system, target_component, frame, current, autocontinue, mission_type;
        }
    }

    public class CurrentState
    {
        public static float multiplierspeed = 3.6f; // km/h display units, like a user setting
        float _gs, _yaw;
        double _lat, _lng;
        float _course, _wpno;
        bool _armed;
        public double lat { get { return _lat; } set { WriteGuard.Check(); _lat = value; } }
        public double lng { get { return _lng; } set { WriteGuard.Check(); _lng = value; } }
        public float yaw { get { return _yaw; } set { WriteGuard.Check(); _yaw = value < 0 ? value + 360 : value; } }
        public float groundcourse { get { return _course; } set { WriteGuard.Check(); _course = value; } }
        public float groundspeed { get { return _gs * multiplierspeed; } set { WriteGuard.Check(); _gs = value; } }
        public float wpno { get { return _wpno; } set { WriteGuard.Check(); _wpno = value; } }
        public bool armed { get { return _armed; } set { WriteGuard.Check(); _armed = value; } }
        string _mode = "Auto";
        public string mode { get { return _mode; } set { WriteGuard.Check(); _mode = value; } }
        MissionPlanner.Utilities.PointLatLngAlt _home = new MissionPlanner.Utilities.PointLatLngAlt();
        public MissionPlanner.Utilities.PointLatLngAlt HomeLocation { get { return _home; } set { WriteGuard.Check(); _home = value; } }
    }

    public class MAVState : MAVLink
    {
        public CurrentState cs = new CurrentState();
        DateTime _lvp = DateTime.MinValue;
        public DateTime lastvalidpacket { get { return _lvp; } set { WriteGuard.Check(); _lvp = value; } }
        public ConcurrentDictionary<int, mavlink_mission_item_int_t> wps = new ConcurrentDictionary<int, mavlink_mission_item_int_t>();
    }

    public class MAVLinkInterface
    {
        readonly MAVState _mav = new MAVState();
        public MAVState MAV { get { return _mav; } set { WriteGuard.Check(); } }
    }

    public static class StubControl
    {
        public static MAVLinkInterface Port = new MAVLinkInterface();

        public static void SetVehicle(double lat, double lng, double yaw, double course, double gsMs, double wpno, bool armed)
        {
            WriteGuard.HarnessWriting = true;
            var cs = Port.MAV.cs;
            cs.lat = lat; cs.lng = lng; cs.yaw = (float)yaw; cs.groundcourse = (float)course; cs.groundspeed = (float)gsMs;
            cs.wpno = (float)wpno; cs.armed = armed;
            WriteGuard.HarnessWriting = false;
        }

        public static void Packet()
        {
            WriteGuard.HarnessWriting = true;
            Port.MAV.lastvalidpacket = DateTime.UtcNow;
            WriteGuard.HarnessWriting = false;
        }

        public static void SetMission(double[] lat, double[] lng, int[] cmd)
        {
            Port.MAV.wps.Clear();
            for (int i = 0; i < lat.Length; i++)
                Port.MAV.wps[i] = new MAVLink.mavlink_mission_item_int_t { seq = (ushort)i, command = (ushort)cmd[i], x = (int)Math.Round(lat[i] * 1e7), y = (int)Math.Round(lng[i] * 1e7) };
        }

        public static void SetMode(string m) { WriteGuard.HarnessWriting = true; Port.MAV.cs.mode = m; WriteGuard.HarnessWriting = false; }

        public static void SetHome(double lat, double lng)
        {
            WriteGuard.HarnessWriting = true;
            Port.MAV.cs.HomeLocation = new MissionPlanner.Utilities.PointLatLngAlt(lat, lng);
            WriteGuard.HarnessWriting = false;
        }

        public static string Shape { get { return "release"; } }
    }
}

namespace MissionPlanner
{
    public partial class MainV2
    {
        public static MAVLinkInterface comPort { get { return StubControl.Port; } set { WriteGuard.Check(); } }
    }
}

namespace MissionPlanner.Utilities
{
    public class PointLatLngAlt
    {
        double _lat, _lng;
        public PointLatLngAlt() { }
        public PointLatLngAlt(double lat, double lng) { _lat = lat; _lng = lng; }
        public double Lat { get { return _lat; } set { WriteGuard.Check(); _lat = value; } }
        public double Lng { get { return _lng; } set { WriteGuard.Check(); _lng = value; } }
        public double Alt { get; set; }
    }
}
