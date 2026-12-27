using System.IO;
using System.Linq;

namespace DeSwitcher.Core
{
    public static class SecondDoor
    {
        public const string Name = "winhttp.dll";

        public static string Source(string homeDir, string gameDir) =>
            GameBits.Is32(gameDir) ? Path.Combine(homeDir, "Doorstop", "x86", "version.dll") : Path.Combine(homeDir, "Doorstop", "version.dll");

        public static bool IsOurs(string gameDir, string source)
        {
            string file = Path.Combine(gameDir, Name);
            return File.Exists(file) && File.Exists(source) && Same(file, source);
        }

        public static bool Missing(string gameDir, string source) =>
            File.Exists(source) && (!File.Exists(Path.Combine(gameDir, Name)) || IsStuck(gameDir, source));

        public static bool Put(string gameDir, string source)
        {
            if (!Missing(gameDir, source))
                return false;
            string file = Path.Combine(gameDir, Name);
            SafeFile.Unlock(file);
            File.Copy(source, file, true);
            return true;
        }

        public static void Take(string gameDir, string source)
        {
            if (!IsOurs(gameDir, source) && !IsStuck(gameDir, source))
                return;
            string file = Path.Combine(gameDir, Name);
            SafeFile.Unlock(file);
            File.Delete(file);
        }

        private static bool IsStuck(string gameDir, string source)
        {
            string dir = Path.GetDirectoryName(source), file = Path.Combine(gameDir, Name);
            string other = Path.GetFileName(dir) == "x86" ? Path.Combine(Path.GetDirectoryName(dir), "version.dll") : Path.Combine(dir, "x86", "version.dll");
            return File.Exists(file) && File.Exists(other) && GameBits.Unfit(gameDir, file) && Same(file, other);
        }

        private static bool Same(string a, string b) =>
            new FileInfo(a).Length == new FileInfo(b).Length && File.ReadAllBytes(a).SequenceEqual(File.ReadAllBytes(b));
    }
}
