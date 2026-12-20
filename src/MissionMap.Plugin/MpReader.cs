using System;
using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using MissionMap.Core;

namespace MissionMap.Plugin
{
    /// <summary>
    /// Read-only access to Mission Planner state through compiled getters.
    /// Only members named in <see cref="Allowed"/> can be touched, only fields and property getters are
    /// read, nothing is ever written, called or subscribed. Missing members (other Mission Planner
    /// builds) simply read as unknown.
    /// </summary>
    internal sealed class MpReader
    {
        /// <summary>Every Mission Planner member this plugin reads. Nothing else is reachable.</summary>
        internal static readonly string[] Allowed =
        {
            "comPort", "MAV", "cs", "wps", "lastvalidpacket",
            "lat", "lng", "yaw", "groundcourse", "groundspeed", "multiplierspeed", "wpno", "armed",
            "x", "y", "seq", "command", "Value",
            "mode", "HomeLocation", "Lat", "Lng",
        };

        const string MainTypeName = "MissionPlanner.MainV2";
        const double RetrySec = 5.0;

        Func<object> _comPort;
        Func<object, object> _mav, _cs, _wps;
        Func<object, long> _lastPacket;
        Func<object, double> _lat, _lng, _yaw, _course, _gs, _wpno;
        Func<object, bool> _armed;
        Func<object, string> _mode;
        Func<object, object> _home;
        Func<object, double> _homeLat, _homeLng;
        Func<double> _multSpeed;

        Type _kvpType;
        Func<object, RawMissionItem> _itemReader;

        bool _resolved;
        double _nextTry;

        public bool Resolved { get { return _resolved; } }
        public int ResolveAttempts { get; private set; }
        public int MissingMembers { get; private set; }
        /// <summary>Test hook: assembly to search instead of all loaded assemblies.</summary>
        internal Assembly SearchAssembly;

        /// <summary>Read vehicle state. Returns false when Mission Planner state is not reachable.</summary>
        public bool Read(ref VehicleSample s, double nowSec)
        {
            s = VehicleSample.Unknown();
            if (!EnsureResolved(nowSec)) return false;
            object cs = CurrentState();
            if (cs == null) return false;
            s.Lat = Get(_lat, cs);
            s.Lon = Get(_lng, cs);
            s.HeadingDeg = Get(_yaw, cs);
            s.CourseDeg = Get(_course, cs);
            double gs = Get(_gs, cs);
            double mult = _multSpeed != null ? _multSpeed() : 1.0;
            if (!(mult > 1e-6) || double.IsInfinity(mult)) mult = 1.0;
            s.GroundSpeed = gs / mult;
            s.WpNo = Get(_wpno, cs);
            s.Armed = _armed != null && _armed(cs);
            s.Mode = _mode != null ? _mode(cs) : null;
            object home = _home != null ? _home(cs) : null;
            if (home != null && _homeLat != null && _homeLng != null) { s.HomeLat = _homeLat(home); s.HomeLon = _homeLng(home); }
            object mav = Mav();
            s.PacketStamp = mav != null && _lastPacket != null ? _lastPacket(mav) : 0;
            if (s.PacketStamp == DateTime.MinValue.Ticks) s.PacketStamp = 0;
            return true;
        }

        /// <summary>Copy the mission into <paramref name="buf"/>. Returns item count, or -1 when not readable now.</summary>
        public int ReadMission(ref RawMissionItem[] buf, double nowSec)
        {
            if (!EnsureResolved(nowSec)) return -1;
            object mav = Mav();
            if (mav == null || _wps == null) return -1;
            var col = _wps(mav) as IEnumerable;
            if (col == null) return 0;
            int n = 0;
            foreach (object kv in col)
            {
                if (kv == null) continue;
                var t = kv.GetType();
                if (t != _kvpType)
                {
                    _itemReader = BuildItemReader(t);
                    _kvpType = t;
                }
                if (_itemReader == null) return -1;
                if (n >= Mission.MaxItems) break;
                if (buf == null || n >= buf.Length)
                {
                    var nb = new RawMissionItem[buf == null ? 64 : buf.Length * 2];
                    if (buf != null) Array.Copy(buf, nb, n);
                    buf = nb;
                }
                buf[n++] = _itemReader(kv);
            }
            return n;
        }

        object Mav()
        {
            object cp = _comPort != null ? _comPort() : null;
            return cp != null && _mav != null ? _mav(cp) : null;
        }

        object CurrentState()
        {
            object mav = Mav();
            return mav != null && _cs != null ? _cs(mav) : null;
        }

        static double Get(Func<object, double> f, object o) { return f != null ? f(o) : double.NaN; }

        bool EnsureResolved(double nowSec)
        {
            if (_resolved) return true;
            if (nowSec < _nextTry) return false;
            _nextTry = nowSec + RetrySec;
            ResolveAttempts++;
            try { Resolve(); }
            catch (Exception ex) { Log.Fault("resolve", ex); _resolved = false; }
            return _resolved;
        }

        void Resolve()
        {
            Type main = FindMainType();
            if (main == null) return;
            MissingMembers = 0;
            MemberInfo comPortM = Find(main, "comPort", true);
            if (comPortM == null) return;
            _comPort = StaticGetter<object>(comPortM);
            Type comType = MemberType(comPortM);

            MemberInfo mavM = Find(comType, "MAV", false);
            if (mavM == null) return;
            _mav = Getter<object>(comType, mavM);
            Type mavType = MemberType(mavM);

            MemberInfo csM = Find(mavType, "cs", false);
            if (csM == null) return;
            _cs = Getter<object>(mavType, csM);
            Type csType = MemberType(csM);

            var wpsM = Find(mavType, "wps", false);
            _wps = wpsM != null ? Getter<object>(mavType, wpsM) : null;
            var lpM = Find(mavType, "lastvalidpacket", false);
            _lastPacket = lpM != null && MemberType(lpM) == typeof(DateTime) ? TicksGetter(mavType, lpM) : null;

            _lat = Num(csType, "lat");
            _lng = Num(csType, "lng");
            _yaw = Num(csType, "yaw");
            _course = Num(csType, "groundcourse");
            _gs = Num(csType, "groundspeed");
            _wpno = Num(csType, "wpno");
            var armedM = Find(csType, "armed", false);
            _armed = armedM != null && MemberType(armedM) == typeof(bool) ? Getter<bool>(csType, armedM) : null;
            var modeM = Find(csType, "mode", false);
            _mode = modeM != null && MemberType(modeM) == typeof(string) ? Getter<string>(csType, modeM) : null;
            var homeM = Find(csType, "HomeLocation", false);
            if (homeM != null && !MemberType(homeM).IsValueType)
            {
                Type ht = MemberType(homeM);
                _home = Getter<object>(csType, homeM);
                _homeLat = Num(ht, "Lat");
                _homeLng = Num(ht, "Lng");
            }
            var multM = Find(csType, "multiplierspeed", true);
            _multSpeed = multM != null && IsNumeric(MemberType(multM)) ? StaticGetter<double>(multM) : null;

            _resolved = true;
            Log.Info("connected to Mission Planner state; missing members: " + MissingMembers);
        }

        Type FindMainType()
        {
            if (SearchAssembly != null) return SearchAssembly.GetType(MainTypeName, false);
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t;
                try { t = a.GetType(MainTypeName, false); }
                catch (Exception) { continue; }
                if (t != null) return t;
            }
            return null;
        }

        Func<object, double> Num(Type t, string name)
        {
            var m = Find(t, name, false);
            if (m == null || !IsNumeric(MemberType(m))) { if (m != null) MissingMembers++; return null; }
            return Getter<double>(t, m);
        }

        /// <summary>Public readable field or property with a public getter. Only allow-listed names.</summary>
        MemberInfo Find(Type t, string name, bool isStatic)
        {
            if (Array.IndexOf(Allowed, name) < 0) throw new InvalidOperationException("member not on the read allowlist");
            if (t == null) return null;
            var flags = BindingFlags.Public | (isStatic ? BindingFlags.Static : BindingFlags.Instance) | BindingFlags.FlattenHierarchy;
            PropertyInfo p = null;
            try { p = t.GetProperty(name, flags); }
            catch (AmbiguousMatchException) { p = null; }
            if (p != null && p.GetIndexParameters().Length == 0 && p.GetGetMethod(false) != null) return p;
            var f = t.GetField(name, flags);
            if (f != null) return f;
            MissingMembers++;
            return null;
        }

        static Type MemberType(MemberInfo m)
        {
            var p = m as PropertyInfo;
            return p != null ? p.PropertyType : ((FieldInfo)m).FieldType;
        }

        static bool IsNumeric(Type t)
        {
            return t == typeof(double) || t == typeof(float) || t == typeof(int) || t == typeof(uint) || t == typeof(short)
                || t == typeof(ushort) || t == typeof(byte) || t == typeof(sbyte) || t == typeof(long);
        }

        static Expression Read(Expression inst, MemberInfo m)
        {
            var p = m as PropertyInfo;
            return p != null ? (Expression)Expression.Property(inst, p) : Expression.Field(inst, (FieldInfo)m);
        }

        static Func<object, T> Getter<T>(Type owner, MemberInfo m)
        {
            var o = Expression.Parameter(typeof(object), "o");
            Expression body = Read(Expression.Convert(o, owner), m);
            if (body.Type != typeof(T)) body = Expression.Convert(body, typeof(T));
            return Expression.Lambda<Func<object, T>>(body, o).Compile();
        }

        static Func<T> StaticGetter<T>(MemberInfo m)
        {
            Expression body = Read(null, m);
            if (body.Type != typeof(T)) body = Expression.Convert(body, typeof(T));
            return Expression.Lambda<Func<T>>(body).Compile();
        }

        static Func<object, long> TicksGetter(Type owner, MemberInfo m)
        {
            var o = Expression.Parameter(typeof(object), "o");
            Expression body = Expression.Property(Read(Expression.Convert(o, owner), m), typeof(DateTime).GetProperty("Ticks"));
            return Expression.Lambda<Func<object, long>>(body, o).Compile();
        }

        /// <summary>Reader for one boxed KeyValuePair&lt;int, mission item&gt;: reads Value.x/y/seq/command.</summary>
        Func<object, RawMissionItem> BuildItemReader(Type kvpType)
        {
            var valueM = Find(kvpType, "Value", false);
            if (valueM == null) return null;
            Type itemType = MemberType(valueM);
            var xm = Find(itemType, "x", false);
            var ym = Find(itemType, "y", false);
            var seqM = Find(itemType, "seq", false);
            var cmdM = Find(itemType, "command", false);
            if (xm == null || ym == null || seqM == null || cmdM == null) return null;
            Type xt = MemberType(xm), yt = MemberType(ym);
            if (!IsNumeric(xt) || !IsNumeric(yt) || !IsNumeric(MemberType(seqM)) || !IsNumeric(MemberType(cmdM))) return null;

            // pure reads: o -> (KeyValuePair)o.Value.member (no assignments anywhere)
            var o = Expression.Parameter(typeof(object), "o");
            Expression item = Read(Expression.Convert(o, kvpType), valueM);
            // mission_item_int: x/y are int degrees*1e7; mission_item: float degrees
            Expression lat = Expression.Convert(Read(item, xm), typeof(double));
            Expression lon = Expression.Convert(Read(item, ym), typeof(double));
            if (xt == typeof(int) || xt == typeof(long)) lat = Expression.Divide(lat, Expression.Constant(1e7));
            if (yt == typeof(int) || yt == typeof(long)) lon = Expression.Divide(lon, Expression.Constant(1e7));
            var rt = typeof(RawMissionItem);
            Expression init = Expression.MemberInit(Expression.New(rt),
                Expression.Bind(rt.GetField("Seq"), Expression.Convert(Read(item, seqM), typeof(int))),
                Expression.Bind(rt.GetField("Command"), Expression.Convert(Read(item, cmdM), typeof(int))),
                Expression.Bind(rt.GetField("Lat"), lat),
                Expression.Bind(rt.GetField("Lon"), lon));
            return Expression.Lambda<Func<object, RawMissionItem>>(init, o).Compile();
        }
    }
}
