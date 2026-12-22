using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace DeSwitcher.Boot
{
    internal static class OwnLibraries
    {
        public static readonly string[] BeforeGame = { "deSwitcher.Core", "Mono.Cecil", "0Harmony" };
        public static readonly string[] WithGame = { "deSwitcher.Shim" };

        public static void Load(string homeDir, string[] names, Action<string> log)
        {
            foreach (string name in names)
            {
                string file = Path.Combine(homeDir, name + ".dll");
                if (!File.Exists(file))
                    continue;
                try
                {
                    var loaded = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == name) ?? Assembly.LoadFrom(file);
                    if (!SamePath(loaded.Location, file))
                        log("Another copy of " + name + " is in use: " + loaded.Location);
                }
                catch (Exception e)
                {
                    log("Library " + name + " not loaded: " + e.Message);
                }
            }
        }

        private static bool SamePath(string a, string b) =>
            !string.IsNullOrEmpty(a) && string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
    }
}
