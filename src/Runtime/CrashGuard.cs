using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DeSwitcher.Runtime
{
    public static class CrashGuard
    {
        private static readonly HashSet<string> Skipped = new HashSet<string>();
        private static readonly HashSet<string> Unstable = new HashSet<string>();
        public static readonly List<string> SkippedNow = new List<string>();

        public static bool Blamed { get; private set; }

        private static string Pending => Path.Combine(Bootstrap.HomeDir, "crash-guard.txt");
        private static string History => Path.Combine(Bootstrap.HomeDir, "crash-history.txt");

        public static void Init()
        {
            try
            {
                if (File.Exists(Pending))
                {
                    string mod = File.ReadAllText(Pending).Trim();
                    File.Delete(Pending);
                    if (mod.Length > 0)
                    {
                        Blamed = true;
                        File.AppendAllText(History, mod + Environment.NewLine);
                        Log.Warn("Last game session ended inside mod code: " + mod);
                    }
                }
                if (File.Exists(History))
                    foreach (var g in File.ReadAllLines(History).Where(l => l.Length > 0).GroupBy(l => l))
                        (g.Count() >= 2 ? Skipped : Unstable).Add(g.Key);
            }
            catch (Exception e)
            {
                Log.Warn("Crash guard: " + e.Message);
            }
        }

        public static bool ShouldSkip(string mod)
        {
            if (!Skipped.Contains(mod))
                return false;
            lock (SkippedNow)
                if (!SkippedNow.Contains(mod))
                    SkippedNow.Add(mod);
            return true;
        }

        public static void Run(string mod, Action action)
        {
            try
            {
                File.WriteAllText(Pending, mod);
            }
            catch
            {
            }
            try
            {
                action();
            }
            finally
            {
                try
                {
                    File.Delete(Pending);
                }
                catch
                {
                }
            }
        }

        public static void Passed(string mod)
        {
            lock (Unstable)
                if (!Unstable.Remove(mod))
                    return;
            try
            {
                File.WriteAllLines(History, File.ReadAllLines(History).Where(l => l.Length > 0 && l != mod));
            }
            catch (Exception e)
            {
                Log.Warn("Crash guard history: " + e.Message);
            }
        }

        public static void Forgive()
        {
            try
            {
                File.Delete(History);
            }
            catch (Exception e)
            {
                Log.Warn("Crash guard reset: " + e.Message);
            }
        }
    }
}
