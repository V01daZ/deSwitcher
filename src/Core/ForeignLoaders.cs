using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Mono.Cecil;

namespace DeSwitcher.Core
{
    public static class ForeignLoaders
    {
        private static readonly string[] Proxies = { "winhttp.dll", "version.dll", "winmm.dll", "dinput8.dll" };

        public static List<string> Find(string gameDir, string ownProxy)
        {
            var found = new List<string>();
            string own = File.Exists(ownProxy) ? Hash(ownProxy) : null;
            foreach (string name in Proxies)
            {
                string path = Path.Combine(gameDir, name);
                if (File.Exists(path) && Hash(path) != own && !GameBits.Unfit(gameDir, path))
                    found.Add(path);
            }

            string managed = Path.Combine(gameDir, "People Playground_Data", "Managed");
            if (Directory.Exists(managed))
                found.AddRange(Directory.GetFiles(managed, "*.dll").Where(HasDoorstopEntry));
            return found;
        }

        public static string ActiveRePpg(string gameDir, string ownProxy)
        {
            string dir = Path.Combine(gameDir, "RE_PPG"), door = Path.Combine(gameDir, SecondDoor.Name);
            return Directory.Exists(dir) && File.Exists(door) && !GameBits.Unfit(gameDir, door) && !SecondDoor.IsOurs(gameDir, ownProxy) && !File.Exists(Path.Combine(dir, RePpgOffFile)) ? dir : null;
        }

        public const string RePpgOffFile = "disable-runtime.flag";

        public static string Hash(string file)
        {
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(file))
                return ModHash.ToHex(sha.ComputeHash(stream));
        }

        private static bool HasDoorstopEntry(string dll)
        {
            try
            {
                using (var module = ModuleDefinition.ReadModule(dll))
                    return module.GetType("Doorstop.Entrypoint") != null;
            }
            catch
            {
                return false;
            }
        }
    }
}
