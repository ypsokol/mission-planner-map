using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace MissionMap.Audit
{
    /// <summary>
    /// Read-only audit of the compiled plugin DLL. Fails on: any Mission Planner member outside the
    /// allowlist, any write/setter/event on Mission Planner types, P/Invoke, hooks, message filters,
    /// reflection writes or invokes, unexpected event subscriptions, file writes outside the plugin's
    /// own log/settings code, network/registry/process use, and any string literal not reviewed.
    /// usage: audit plugin.dll approved-strings.txt [--write-strings]
    /// </summary>
    public static class Program
    {
        // Mission Planner members the plugin may link against directly (compile-time).
        static readonly HashSet<string> AllowedMpRefs = new HashSet<string>
        {
            "System.Void MissionPlanner.Plugin.Plugin::.ctor()",
            "MissionPlanner.Plugin.PluginHost MissionPlanner.Plugin.Plugin::get_Host()",
            "System.Windows.Forms.ContextMenuStrip MissionPlanner.Plugin.PluginHost::get_FDMenuMap()",
        };

        // Only these event subscriptions exist, all on objects the plugin creates itself.
        static readonly HashSet<string> AllowedEvents = new HashSet<string>
        {
            "System.Windows.Forms.Timer::add_Tick", "System.Windows.Forms.Timer::remove_Tick",
            "System.Windows.Forms.ToolStripItem::add_Click",
            "System.Windows.Forms.ToolStripDropDown::add_Opening",
        };

        static readonly string[] ForbiddenCalls =
        {
            "System.Reflection.FieldInfo::SetValue", "System.Reflection.PropertyInfo::SetValue", "System.Reflection.PropertyInfo::GetSetMethod",
            "System.Reflection.MethodBase::Invoke", "System.Reflection.MethodInfo::Invoke", "System.Type::InvokeMember", "System.Delegate::DynamicInvoke",
            "System.Activator::", "System.Linq.Expressions.Expression::Assign", "System.Linq.Expressions.Expression::Call",
            "System.Linq.Expressions.Expression::Invoke", "System.Linq.Expressions.Expression::Block",
            "System.Windows.Forms.Application::AddMessageFilter", "System.Windows.Forms.NativeWindow::AssignHandle",
            "System.Windows.Forms.Control::set_Parent", "System.Windows.Forms.Form::set_Owner", "System.Windows.Forms.Form::AddOwnedForm",
            "System.Diagnostics.Process::Start", "Microsoft.Win32.Registry", "System.Net.", "System.Runtime.InteropServices.Marshal::",
            "System.AppDomain::add_", "System.Threading.Thread::.ctor",
        };

        static readonly string[] FileWrites = { "System.IO.File::WriteAllText", "System.IO.File::AppendAllText", "System.IO.File::Move", "System.IO.File::Delete", "System.IO.Directory::CreateDirectory", "System.IO.File::Replace", "System.IO.File::Open", "System.IO.FileStream::.ctor", "System.IO.StreamWriter::.ctor" };
        static readonly string[] FileWriterTypes = { "MissionMap.Plugin.Log", "MissionMap.Plugin.SettingsStore" };

        static int _fail;
        static void Fail(string m) { _fail++; Console.WriteLine("  FAIL " + m); }

        public static int Main(string[] args)
        {
            if (args.Length < 2) { Console.WriteLine("usage: audit plugin.dll approved-strings.txt [--write-strings]"); return 2; }
            var asm = AssemblyDefinition.ReadAssembly(args[0]);
            var mod = asm.MainModule;
            Console.WriteLine("Audit of " + Path.GetFileName(args[0]) + " (" + asm.Name.Version + ")");

            // 1. P/Invoke and native code
            foreach (var t in mod.GetTypes())
                foreach (var m in t.Methods)
                    if (m.IsPInvokeImpl || m.HasPInvokeInfo || m.IsInternalCall) Fail("P/Invoke or native method: " + m.FullName);
            if (mod.ModuleReferences.Count > 0) Fail("native module references: " + string.Join(", ", mod.ModuleReferences.Select(r => r.Name)));

            // 2. Mission Planner member references (compile-time links)
            foreach (var mr in mod.GetMemberReferences())
            {
                var scope = mr.DeclaringType.Scope.Name;
                if (scope != "MissionPlanner") continue;
                if (!AllowedMpRefs.Contains(mr.FullName)) Fail("Mission Planner member not on allowlist: " + mr.FullName);
            }
            foreach (var tr in mod.GetTypeReferences().Where(t => t.Scope.Name == "MissionPlanner"))
            {
                var ok = new[] { "MissionPlanner.Plugin.Plugin", "MissionPlanner.Plugin.PluginHost" };
                if (!ok.Contains(tr.FullName)) Fail("Mission Planner type referenced: " + tr.FullName);
            }

            // 3. IL scan
            var strings = new SortedSet<string>(StringComparer.Ordinal);
            int calls = 0;
            foreach (var t in mod.GetTypes())
                foreach (var m in t.Methods.Where(x => x.HasBody))
                    foreach (var ins in m.Body.Instructions)
                    {
                        if (ins.OpCode == OpCodes.Ldstr) strings.Add((string)ins.Operand);
                        var mref = ins.Operand as MemberReference;
                        if (mref == null) continue;
                        bool mp = mref.DeclaringType != null && mref.DeclaringType.Scope.Name == "MissionPlanner";
                        var fr = ins.Operand as FieldReference;
                        if (fr != null && mp && (ins.OpCode == OpCodes.Stfld || ins.OpCode == OpCodes.Stsfld || ins.OpCode == OpCodes.Ldflda || ins.OpCode == OpCodes.Ldsflda))
                            Fail("write/address of Mission Planner field " + fr.FullName + " in " + m.FullName);
                        var meth = ins.Operand as MethodReference;
                        if (meth == null) continue;
                        calls++;
                        string key = meth.DeclaringType.FullName + "::" + meth.Name;
                        if (mp && (meth.Name.StartsWith("set_") || meth.Name.StartsWith("add_") || meth.Name.StartsWith("remove_")))
                            Fail("Mission Planner setter/event: " + key + " in " + m.FullName);
                        if ((meth.Name.StartsWith("add_") || meth.Name.StartsWith("remove_")) && !AllowedEvents.Contains(key) && !meth.DeclaringType.FullName.StartsWith("MissionMap."))
                            Fail("event subscription not allowed: " + key + " in " + m.FullName);
                        foreach (var f in ForbiddenCalls)
                            if (key.StartsWith(f, StringComparison.Ordinal) || (f.EndsWith("::") && key.StartsWith(f))) Fail("forbidden call " + key + " in " + m.FullName);
                        foreach (var f in FileWrites)
                            if (key.StartsWith(f, StringComparison.Ordinal) && !FileWriterTypes.Contains(t.FullName))
                                Fail("file write " + key + " outside log/settings code, in " + m.FullName);
                    }

            // 4. Strings: every literal must be reviewed; identifier-like ones are listed separately
            var approvedPath = args[1];
            if (args.Contains("--write-strings"))
            {
                File.WriteAllLines(approvedPath, strings.Select(Escape));
                Console.WriteLine("  wrote " + strings.Count + " strings to " + approvedPath + " — review before committing");
            }
            var approved = new HashSet<string>(File.Exists(approvedPath) ? File.ReadAllLines(approvedPath).Where(l => l.Length > 0 && !l.StartsWith("## ")) : new string[0], StringComparer.Ordinal);
            var ident = new Regex("^[A-Za-z_][A-Za-z0-9_]*$");
            int idCount = 0;
            foreach (var s in strings)
            {
                if (!approved.Contains(Escape(s))) Fail("string literal not reviewed: \"" + Escape(s) + "\"");
                if (ident.IsMatch(s)) idCount++;
            }
            Console.WriteLine("  " + calls + " call sites, " + strings.Count + " string literals (" + idCount + " identifier-like), all reviewed: " + (_fail == 0));
            Console.WriteLine("  identifier-like: " + string.Join(", ", strings.Where(s => ident.IsMatch(s))));
            Console.WriteLine(_fail == 0 ? "AUDIT PASSED: read-only, no P/Invoke, no hooks, no subscriptions on Mission Planner objects" : "AUDIT FAILED: " + _fail);
            return _fail == 0 ? 0 : 1;
        }

        static string Escape(string s) { if (s.Length == 0) return "<empty>"; return s.Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\r", "\\r").Replace("\0", "\\0"); }
    }
}
