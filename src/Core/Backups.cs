using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace DeSwitcher.Core
{
    public sealed class ModMark
    {
        public string Id;
        public bool On;
    }

    public sealed class Backup
    {
        public DateTime Time;
        public string Why;
        public string Version;
        public Dictionary<string, string> Files = new Dictionary<string, string>();
        public List<ModMark> Mods = new List<ModMark>();

        [JsonIgnore]
        public string Path;

        public bool Same(Backup other) =>
            other != null && Files.Count == other.Files.Count && Files.All(f => other.Files.TryGetValue(f.Key, out string text) && text == f.Value)
            && Mods.Count == other.Mods.Count && Mods.All(m => other.Mods.Any(o => o.Id == m.Id && o.On == m.On));
    }

    public static class Backups
    {
        public const int Keep = 10;
        public const string Update = "update", Profile = "profile", Many = "many", Delete = "delete", Restore = "restore", Hand = "hand";

        private const long Most = 8 * 1024 * 1024;
        private static readonly string[] Names = { "layout.json", "catalog.json", "mods.json", "saves.json", "refresh-off.txt", "menu-standard.txt", "about-off.txt", "links-off.txt" };

        private static string Folder(string home) => System.IO.Path.Combine(home, "Backups");

        public static Backup Take(string home, string why, string version, IEnumerable<ModMark> mods, DateTime now)
        {
            var fresh = new Backup { Time = now, Why = why, Version = version, Mods = mods.Where(m => m.Id != null).GroupBy(m => m.Id).Select(g => g.First()).OrderBy(m => m.Id, StringComparer.Ordinal).ToList() };
            foreach (string name in Names)
            {
                var file = new FileInfo(System.IO.Path.Combine(home, name));
                if (file.Exists && file.Length < Most)
                    fresh.Files[name] = File.ReadAllText(file.FullName);
            }
            return fresh;
        }

        public static bool Save(string home, Backup fresh)
        {
            var all = List(home);
            if (all.Count > 0 && fresh.Same(all[0]) && (fresh.Why != Update || fresh.Version == all[0].Version))
                return false;
            Directory.CreateDirectory(Folder(home));
            string name = fresh.Time.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture), file = System.IO.Path.Combine(Folder(home), name + ".json");
            for (int n = 2; File.Exists(file); n++)
                file = System.IO.Path.Combine(Folder(home), name + " " + n + ".json");
            Store.Write(file, fresh);
            fresh.Path = file;
            foreach (var old in all.Skip(Keep - 1))
                File.Delete(old.Path);
            return true;
        }

        public static List<Backup> List(string home)
        {
            var found = new List<Backup>();
            if (!Directory.Exists(Folder(home)))
                return found;
            foreach (string file in Directory.GetFiles(Folder(home), "*.json"))
            {
                try
                {
                    var one = JsonConvert.DeserializeObject<Backup>(File.ReadAllText(file));
                    if (one?.Files == null || one.Mods == null)
                        continue;
                    one.Mods.RemoveAll(m => m?.Id == null);
                    one.Path = file;
                    found.Add(one);
                }
                catch (Exception e) when (e is JsonException || e is IOException || e is UnauthorizedAccessException)
                {
                }
            }
            return found.OrderByDescending(b => b.Time).ThenByDescending(b => b.Path, StringComparer.Ordinal).ToList();
        }

        public static void PutBack(string home, Backup backup)
        {
            foreach (string name in Names)
            {
                string file = System.IO.Path.Combine(home, name);
                if (backup.Files.TryGetValue(name, out string text) && text != null)
                    SafeFile.Write(file, text);
                else if (File.Exists(file))
                    File.Delete(file);
            }
        }
    }
}
