using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;

namespace NUnit.Framework
{
    [AttributeUsage(AttributeTargets.Class)] public sealed class TestFixtureAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Method)] public sealed class TestAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = true)]
    public sealed class CategoryAttribute : Attribute
    {
        public CategoryAttribute(string name) { Name = name; }
        public string Name { get; private set; }
    }

    public sealed class AssertionException : Exception
    {
        public AssertionException(string message) : base(message) { }
    }

    public static class Assert
    {
        public static void IsTrue(bool c, string msg = null) { if (!c) throw new AssertionException("expected true" + Tail(msg)); }
        public static void IsFalse(bool c, string msg = null) { if (c) throw new AssertionException("expected false" + Tail(msg)); }

        public static void AreEqual(object expected, object actual, string msg = null)
        {
            if (!Equals(expected, actual))
                throw new AssertionException("expected <" + expected + "> but was <" + actual + ">" + Tail(msg));
        }

        public static void AreEqual(double expected, double actual, double delta, string msg = null)
        {
            if (double.IsNaN(expected) && double.IsNaN(actual)) return;
            if (!(Math.Abs(expected - actual) <= delta))
                throw new AssertionException("expected " + expected + " ±" + delta + " but was " + actual + Tail(msg));
        }

        public static T Throws<T>(Action a, string msg = null) where T : Exception
        {
            try { a(); }
            catch (T ex) { return ex; }
            catch (Exception ex) { throw new AssertionException("expected " + typeof(T).Name + " but got " + ex.GetType().Name + Tail(msg)); }
            throw new AssertionException("expected " + typeof(T).Name + " but nothing was thrown" + Tail(msg));
        }

        static string Tail(string m) { return string.IsNullOrEmpty(m) ? "" : " — " + m; }
    }

    /// <summary>Console runner. Args: --quick (skip [Category("Long")]), --filter text.</summary>
    public static class ShimRunner
    {
        public static int Run(Assembly asm, string[] args)
        {
            bool quick = args.Contains("--quick");
            string filter = null;
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "--filter") filter = args[i + 1];
            int pass = 0, fail = 0, skip = 0;
            var total = Stopwatch.StartNew();
            var failures = new List<string>();
            foreach (var t in asm.GetTypes().Where(x => x.GetCustomAttributes(typeof(TestFixtureAttribute), false).Length > 0).OrderBy(x => x.FullName))
            {
                bool fixtureLong = t.GetCustomAttributes(typeof(CategoryAttribute), false).Cast<CategoryAttribute>().Any(c => c.Name == "Long");
                foreach (var m in t.GetMethods().Where(x => x.GetCustomAttributes(typeof(TestAttribute), false).Length > 0).OrderBy(x => x.MetadataToken))
                {
                    string name = t.Name + "." + m.Name;
                    if (filter != null && name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    bool isLong = fixtureLong || m.GetCustomAttributes(typeof(CategoryAttribute), false).Cast<CategoryAttribute>().Any(c => c.Name == "Long");
                    if (quick && isLong) { skip++; continue; }
                    var sw = Stopwatch.StartNew();
                    object inst = null;
                    try
                    {
                        inst = m.IsStatic ? null : Activator.CreateInstance(t);
                        m.Invoke(inst, null);
                        pass++;
                        Console.WriteLine("  PASS " + name + " (" + sw.ElapsedMilliseconds + " ms)");
                    }
                    catch (TargetInvocationException tie)
                    {
                        fail++;
                        var ex = tie.InnerException ?? tie;
                        string line = "  FAIL " + name + ": " + ex.GetType().Name + ": " + ex.Message;
                        Console.WriteLine(line);
                        if (!(ex is AssertionException)) Console.WriteLine(ex.StackTrace);
                        failures.Add(line);
                    }
                    finally
                    {
                        var d = inst as IDisposable;
                        if (d != null) { try { d.Dispose(); } catch (Exception) { } }
                    }
                }
            }
            Console.WriteLine();
            foreach (var f in failures) Console.WriteLine(f);
            Console.WriteLine(asm.GetName().Name + ": " + pass + " passed, " + fail + " failed, " + skip + " skipped (" + total.Elapsed.TotalSeconds.ToString("0.0") + " s)");
            return fail == 0 && pass > 0 ? 0 : 1;
        }
    }
}
