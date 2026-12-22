using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace DeSwitcher.Boot
{
    internal sealed class FileCheck
    {
        public Version Lowest;
        public Version Highest;
        public readonly List<string> Mixed = new List<string>();
        public readonly List<string> Missing = new List<string>();

        public bool Broken => Mixed.Count > 0 || Missing.Count > 0;
    }

    internal static class MixedFiles
    {
        public const string ContentList = "content.txt";
        private const string Boot = "deSwitcher.Boot.dll";

        private static readonly string[] Ours =
        {
            Boot, "deSwitcher.Core.dll", "deSwitcher.Runtime.dll", "deSwitcher.Modes.dll", "deSwitcher.Legacy.dll", "deSwitcher.Shim.dll",
            "deSwitcher.exe", "deSwitcher.Patcher.Logic.dll", "Compiler/deSwitcher.Compiler.exe"
        };

        private static readonly string[] NeededToStart = { Boot, "deSwitcher.Core.dll", "deSwitcher.Runtime.dll", "deSwitcher.Shim.dll", "0Harmony.dll", "Mono.Cecil.dll" };
        private static readonly string[] ForCompiler = { "Compiler/deSwitcher.Compiler.exe", "Compiler/Microsoft.CodeAnalysis.dll", "Compiler/Microsoft.CodeAnalysis.CSharp.dll" };

        public static FileCheck InGame(string homeDir)
        {
            var check = Versions(homeDir, Ours.Take(6));
            check.Missing.AddRange(Absent(homeDir, NeededToStart));
            return check;
        }

        public static string MissingFor(string homeDir, string loader, bool compiler) =>
            Absent(homeDir, new[] { loader }.Concat(compiler ? ForCompiler : new string[0])).FirstOrDefault();

        public static FileCheck All(string homeDir)
        {
            var check = Versions(homeDir, Ours);
            if (!File.Exists(Path.Combine(homeDir, Boot)))
                return check;
            var names = new List<string>(Ours.Concat(NeededToStart).Concat(ForCompiler));
            string list = Path.Combine(homeDir, ContentList);
            if (File.Exists(list))
                names.AddRange(File.ReadAllLines(list).Select(l => l.Trim()).Where(l => l.Length > 0));
            else
                names.Add(ContentList);
            check.Missing.AddRange(Absent(homeDir, names));
            return check;
        }

        private static IEnumerable<string> Absent(string homeDir, IEnumerable<string> names) =>
            names.Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(n => n.IndexOfAny(Path.GetInvalidPathChars()) < 0 && !File.Exists(Path.Combine(homeDir, n)));

        private static FileCheck Versions(string homeDir, IEnumerable<string> names)
        {
            var check = new FileCheck();
            var found = new List<KeyValuePair<string, Version>>();
            foreach (string name in names)
            {
                string file = Path.Combine(homeDir, name);
                if (!File.Exists(file))
                    continue;
                try
                {
                    var v = AssemblyName.GetAssemblyName(file).Version;
                    found.Add(new KeyValuePair<string, Version>(name, new Version(v.Major, v.Minor, Math.Max(0, v.Build))));
                }
                catch
                {
                    check.Mixed.Add(name + " unreadable");
                }
            }
            if (found.Count == 0)
                return check;
            check.Lowest = found.Min(f => f.Value);
            check.Highest = found.Max(f => f.Value);
            if (check.Lowest != check.Highest)
                check.Mixed.AddRange(found.Where(f => f.Value != check.Highest).Select(f => f.Key + " " + f.Value));
            return check;
        }
    }
}
