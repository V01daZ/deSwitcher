using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace DeSwitcher.Patcher.Logic
{
    public sealed class ModInfo
    {
        public string Folder;
        public string Name;
        public string WorkshopId;
        public string Author;
        public string WorkshopItem;
        public string EntryPoint;
        public string AssemblyName;
        public string[] Scripts;
        public string Description;
        public string GameVersion;
        public string Thumbnail;
        public bool Active;
    }

    public static class ModMeta
    {
        public static string Name(string modFolder)
        {
            var info = Read(modFolder);
            return info != null && !string.IsNullOrWhiteSpace(info.Name) ? info.Name : new DirectoryInfo(modFolder).Name;
        }

        public static ModInfo Read(string modFolder)
        {
            string file = Path.Combine(modFolder, "mod.json");
            if (!File.Exists(file))
                return null;
            try
            {
                var j = JObject.Parse(File.ReadAllText(file));
                return new ModInfo
                {
                    Folder = modFolder,
                    Name = DeSwitcher.Core.ModText.Of(j["Name"]),
                    WorkshopId = DeSwitcher.Core.ModText.Of(j["UGCIdentity"]),
                    Author = DeSwitcher.Core.ModText.Of(j["Author"]) ?? "",
                    EntryPoint = DeSwitcher.Core.ModText.Filled(j["EntryPoint"], "Mod.Mod"),
                    AssemblyName = DeSwitcher.Core.ModText.Of(j["AssemblyName"]),
                    Scripts = DeSwitcher.Core.ModText.List(j["Scripts"]),
                    Description = DeSwitcher.Core.ModText.Of(j["Description"]) ?? "",
                    GameVersion = DeSwitcher.Core.ModText.Of(j["GameVersion"]) ?? "",
                    Thumbnail = Inside(modFolder, DeSwitcher.Core.ModText.Of(j["ThumbnailPath"])),
                    Active = DeSwitcher.Core.ModText.On(j["Active"])
                };
            }
            catch
            {
                return null;
            }
        }

        private static string Inside(string folder, string path)
        {
            if (string.IsNullOrWhiteSpace(path) || path.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || path.IndexOf(':') >= 0 || Path.IsPathRooted(path))
                return null;
            string root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string file = Path.GetFullPath(Path.Combine(root, path));
            return file.StartsWith(root, System.StringComparison.OrdinalIgnoreCase) ? file : null;
        }

        public static void SetActive(ModInfo info, bool active)
        {
            string file = Path.Combine(info.Folder, "mod.json");
            var j = JObject.Parse(File.ReadAllText(file));
            j["Active"] = active;
            DeSwitcher.Core.SafeFile.Write(file, j.ToString());
            info.Active = active;
        }

        public static List<ModInfo> Workshop(string game, IEnumerable<ModInfo> local)
        {
            var known = new HashSet<string>(local.Select(Title), System.StringComparer.OrdinalIgnoreCase);
            var result = new List<ModInfo>();
            foreach (var item in DeSwitcher.Core.WorkshopFolders.Installed(game))
            {
                var info = Read(item.Value.FullName);
                if (info == null || info.Scripts.Length == 0 || known.Contains(Title(info)))
                    continue;
                info.WorkshopId = item.Key;
                info.WorkshopItem = item.Key;
                result.Add(info);
            }
            return result;
        }

        private static string Title(ModInfo info) => (info.Name ?? new DirectoryInfo(info.Folder).Name).Trim() + "\n" + info.Author.Trim();

        public static List<ModInfo> All(string modsDir)
        {
            var result = new List<ModInfo>();
            if (!Directory.Exists(modsDir))
                return result;
            foreach (string meta in DeSwitcher.Core.SafeDir.EnumerateFiles(modsDir, "mod.json"))
            {
                string dir = Path.GetDirectoryName(meta);
                if (dir.IndexOf(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, System.StringComparison.Ordinal) >= 0)
                    continue;
                var info = Read(dir);
                if (info != null)
                    result.Add(info);
            }
            return result;
        }
    }
}
