using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DeSwitcher.Core
{
    public sealed class HeldMod
    {
        public string Folder;
        public string WorkshopId;
    }

    public static class HeldMods
    {
        private const string Mark = ".held", Local = "local ";
        private const int ShortestId = 8;

        public static string Root(string game) => Path.Combine(game, "deSwitcher", "Quarantine");

        private static string Marker(string game, string id) => Path.Combine(Root(game), id + Mark);

        private static string FromSteam(string game, string id)
        {
            string content = id.Length == 0 ? null : WorkshopFolders.ContentDir(game);
            string folder = content == null ? null : Path.Combine(content, id);
            return folder != null && File.Exists(Path.Combine(folder, "mod.json")) ? folder : null;
        }

        private static string Digits(string name) => new string(name.TakeWhile(char.IsDigit).ToArray());

        public static string IdOf(string game, string folder)
        {
            string name = Path.GetFileName(folder.TrimEnd('/', '\\')), content = WorkshopFolders.ContentDir(game);
            return content != null && name.Length > 0 && name.All(char.IsDigit)
                && string.Equals(Path.GetFullPath(Path.GetDirectoryName(folder.TrimEnd('/', '\\'))), Path.GetFullPath(content), StringComparison.OrdinalIgnoreCase) ? name : null;
        }

        public static bool Holds(string game, string id) => File.Exists(Marker(game, id));

        public static string Stamp(string game) => !Directory.Exists(Root(game)) ? "" : string.Join(",", Directory.GetFiles(Root(game), "*" + Mark).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal));

        public static string Put(string game, string folder)
        {
            string root = Root(game), id = IdOf(game, folder);
            Directory.CreateDirectory(root);
            if (id != null)
            {
                File.WriteAllText(Marker(game, id), "");
                return folder;
            }
            string name = Path.GetFileName(folder), target = Free(root, Digits(name).Length >= ShortestId ? Local + name : name);
            Directory.Move(folder, target);
            return target;
        }

        public static string Back(string game, string folder)
        {
            string id = IdOf(game, folder);
            if (id != null)
            {
                File.Delete(Marker(game, id));
                return folder;
            }
            string mods = Path.Combine(game, "Mods");
            Directory.CreateDirectory(mods);
            string name = Path.GetFileName(folder), target = Free(mods, name.StartsWith(Local, StringComparison.Ordinal) && Digits(name.Substring(Local.Length)).Length >= ShortestId ? name.Substring(Local.Length) : name);
            Directory.Move(folder, target);
            return target;
        }

        public static List<HeldMod> List(string game)
        {
            string root = Root(game);
            var result = new List<HeldMod>();
            if (!Directory.Exists(root))
                return result;
            foreach (string folder in Directory.GetDirectories(root))
                if (File.Exists(Path.Combine(folder, "mod.json")) && FromSteam(game, Digits(Path.GetFileName(folder))) == null)
                    result.Add(new HeldMod { Folder = folder });
            foreach (string marker in Directory.GetFiles(root, "*" + Mark))
            {
                string id = Path.GetFileNameWithoutExtension(marker), folder = id.All(char.IsDigit) ? FromSteam(game, id) : null;
                if (folder != null)
                    result.Add(new HeldMod { Folder = folder, WorkshopId = id });
            }
            return result;
        }

        private static string Free(string parent, string name)
        {
            string target = Path.Combine(parent, name);
            for (int n = 2; Directory.Exists(target); n++)
                target = Path.Combine(parent, name + " (" + n + ")");
            return target;
        }
    }
}
