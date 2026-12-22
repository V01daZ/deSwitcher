using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace DeSwitcher.Boot
{
    internal static class MixedFiles
    {
        private static readonly string[] GameSide = { "deSwitcher.Boot.dll", "deSwitcher.Core.dll", "deSwitcher.Runtime.dll", "deSwitcher.Modes.dll", "deSwitcher.Legacy.dll", "deSwitcher.Shim.dll" };
        private static readonly string[] Rest = { "deSwitcher.exe", "deSwitcher.Patcher.Logic.dll", Path.Combine("Compiler", "deSwitcher.Compiler.exe") };

        public static List<string> InGame(string homeDir, Version expected) => Find(homeDir, expected, GameSide);

        public static List<string> All(string homeDir, Version expected) => Find(homeDir, expected, GameSide.Concat(Rest));

        private static List<string> Find(string homeDir, Version expected, IEnumerable<string> names)
        {
            var found = new List<string>();
            foreach (string name in names)
            {
                string file = Path.Combine(homeDir, name);
                if (!File.Exists(file))
                    continue;
                Version v;
                try
                {
                    v = AssemblyName.GetAssemblyName(file).Version;
                }
                catch
                {
                    found.Add(name + " unreadable");
                    continue;
                }
                if (v.Major != expected.Major || v.Minor != expected.Minor || v.Build != expected.Build)
                    found.Add(name + " " + v.ToString(3));
            }
            return found;
        }
    }
}
