using System.IO;
using System.Linq;

namespace DeSwitcher.Core
{
    public static class SecondDoor
    {
        public const string Name = "winhttp.dll";

        public static string Source(string homeDir) => Path.Combine(homeDir, "Doorstop", "version.dll");

        public static bool IsOurs(string gameDir, string source)
        {
            string file = Path.Combine(gameDir, Name);
            return File.Exists(file) && File.Exists(source) && Same(file, source);
        }

        public static bool Missing(string gameDir, string source) =>
            File.Exists(source) && !File.Exists(Path.Combine(gameDir, Name));

        public static bool Put(string gameDir, string source)
        {
            if (!Missing(gameDir, source))
                return false;
            File.Copy(source, Path.Combine(gameDir, Name), false);
            return true;
        }

        public static void Take(string gameDir, string source)
        {
            if (!IsOurs(gameDir, source))
                return;
            string file = Path.Combine(gameDir, Name);
            SafeFile.Unlock(file);
            File.Delete(file);
        }

        private static bool Same(string a, string b) =>
            new FileInfo(a).Length == new FileInfo(b).Length && File.ReadAllBytes(a).SequenceEqual(File.ReadAllBytes(b));
    }
}
