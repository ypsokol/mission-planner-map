using System;
using System.Collections.Generic;

// Older / development shapes: public fields instead of properties, Dictionary of float mission_item,
// ushort wpno, no speed multiplier, lastvalidpacket as a field.
namespace MissionPlanner
{
    public class MAVLink
    {
        public struct mavlink_mission_item_t
        {
            public float param1, param2, param3, param4;
            public float x;
            public float y;
            public float z;
            public ushort seq;
            public ushort command;
            public byte frame;
        }
    }

    public class CurrentState
    {
        public double lat;
        public double lng;
        public float yaw;
        public float groundcourse;
        public float groundspeed;
        public ushort wpno;
        public bool armed;
        public string mode = "AUTO";
        public MissionPlanner.Utilities.PointLatLngAlt HomeLocation;
    }

    public class MAVState : MAVLink
    {
        public CurrentState cs = new CurrentState();
        public DateTime lastvalidpacket = DateTime.MinValue;
        public Dictionary<int, mavlink_mission_item_t> wps = new Dictionary<int, mavlink_mission_item_t>();
    }

    public class MAVLinkInterface
    {
        public MAVState MAV = new MAVState();
    }

    public partial class MainV2
    {
        public static MAVLinkInterface comPort = StubControl.Port;
    }

    public static class StubControl
    {
        public static MAVLinkInterface Port = new MAVLinkInterface();

        public static void SetVehicle(double lat, double lng, double yaw, double course, double gsMs, double wpno, bool armed)
        {
            var cs = Port.MAV.cs;
            cs.lat = lat; cs.lng = lng; cs.yaw = (float)yaw; cs.groundcourse = (float)course; cs.groundspeed = (float)gsMs;
            cs.wpno = (ushort)wpno; cs.armed = armed;
        }

        public static void Packet() { Port.MAV.lastvalidpacket = DateTime.UtcNow; }

        public static void SetMission(double[] lat, double[] lng, int[] cmd)
        {
            var d = new Dictionary<int, MAVLink.mavlink_mission_item_t>();
            for (int i = 0; i < lat.Length; i++)
                d[i] = new MAVLink.mavlink_mission_item_t { seq = (ushort)i, command = (ushort)cmd[i], x = (float)lat[i], y = (float)lng[i] };
            Port.MAV.wps = d;
        }

        public static void SetMode(string m) { Port.MAV.cs.mode = m; }
        public static void SetHome(double lat, double lng) { Port.MAV.cs.HomeLocation = new MissionPlanner.Utilities.PointLatLngAlt { Lat = lat, Lng = lng }; }

        public static string Shape { get { return "development"; } }
    }
}

namespace MissionPlanner.Utilities
{
    public class PointLatLngAlt
    {
        public double Lat;
        public double Lng;
    }
}
