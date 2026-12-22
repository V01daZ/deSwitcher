using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DeSwitcher.Patcher.Logic
{
    public static class Payload
    {
        public const string ListFile = "content.txt";

        public static void LayDown(string payloadDir, string game)
        {
            string home = Paths.Home(game);
            foreach (string name in Files(payloadDir, home))
            {
                string target = Path.Combine(home, name);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                Replace(Path.Combine(payloadDir, name), target);
            }
        }

        private static void Replace(string source, string target)
        {
            try
            {
                File.Copy(source, target, true);
            }
            catch (Exception e) when ((e is IOException || e is UnauthorizedAccessException) && File.Exists(target))
            {
                string old = target + ".old";
                File.Delete(old);
                File.Move(target, old);
                File.Copy(source, target);
            }
        }

        public static bool Differs(string payloadDir, string game)
        {
            string home = Paths.Home(game);
            return Files(payloadDir, home).Any(f => Differ(Path.Combine(payloadDir, f), Path.Combine(home, f)));
        }

        public static bool Differ(string src, string dst)
        {
            if (!File.Exists(src))
                return false;
            if (!File.Exists(dst))
                return true;
            return new FileInfo(src).Length != new FileInfo(dst).Length || !File.ReadAllBytes(src).SequenceEqual(File.ReadAllBytes(dst));
        }

        public static List<string> Files(string payloadDir, string home)
        {
            string src = Full(payloadDir);
            if (!Full(home).StartsWith(src, StringComparison.OrdinalIgnoreCase))
                return Walk(src).Where(f => !Skipped(f)).ToList();

            string list = Path.Combine(src, ListFile);
            string[] names = File.Exists(list) ? File.ReadAllLines(list).Where(l => l.Trim().Length > 0).Select(l => l.Trim().Replace('/', Path.DirectorySeparatorChar)).ToArray() : new string[0];
            if (names.Length == 0 || names.Any(n => !Full(Path.GetDirectoryName(Path.Combine(src, n))).StartsWith(src, StringComparison.OrdinalIgnoreCase) || !File.Exists(Path.Combine(src, n))))
                throw new IOException(Loc.T("payload.misplaced"));
            return names.ToList();
        }

        private static string Full(string dir) =>
            Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;

        private static IEnumerable<string> Walk(string src) =>
            Directory.Exists(src) ? Directory.GetFiles(src, "*", SearchOption.AllDirectories).Select(f => f.Substring(src.Length)) : new string[0];

        private static bool Skipped(string name) =>
            name.StartsWith("Quarantine" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || name.StartsWith(Path.Combine("Compiler", "profile") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

        public static void Clear(string game, bool runningFromHome)
        {
            string home = Paths.Home(game);
            string quarantine = Paths.Quarantine(game);
            if (Directory.Exists(quarantine) && Directory.GetDirectories(quarantine).Length > 0)
            {
                string kept = Path.Combine(game, "deSwitcher Quarantine");
                for (int n = 2; Directory.Exists(kept) || File.Exists(kept); n++)
                    kept = Path.Combine(game, "deSwitcher Quarantine (" + n + ")");
                Directory.Move(quarantine, kept);
            }
            if (runningFromHome)
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c ping -n 4 127.0.0.1 >nul & rmdir /s /q \"" + home + "\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WorkingDirectory = game
                });
            else if (Directory.Exists(home))
                Directory.Delete(home, true);
        }
    }
}
