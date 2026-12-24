using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace DeSwitcher.Core
{
    public static class WorkshopFolders
    {
        public const string AppId = "1118200";

        public static string ContentDir(string gameDir)
        {
            string steamapps = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(gameDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));
            return steamapps == null ? null : Path.Combine(steamapps, "workshop", "content", AppId);
        }

        public static string Manifest(string gameDir)
        {
            string content = ContentDir(gameDir);
            return content == null ? null : Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(content)), "appworkshop_" + AppId + ".acf");
        }

        public static List<KeyValuePair<string, DirectoryInfo>> Installed(string gameDir)
        {
            var result = new List<KeyValuePair<string, DirectoryInfo>>();
            string content = ContentDir(gameDir);
            if (content == null || !Directory.Exists(content))
                return result;
            string acf = Manifest(gameDir);
            HashSet<string> subscribed = null;
            try
            {
                if (File.Exists(acf))
                    subscribed = InstalledIds(File.ReadAllText(acf));
            }
            catch
            {
                subscribed = null;
            }
            foreach (var dir in new DirectoryInfo(content).GetDirectories().OrderBy(d => d.Name, StringComparer.Ordinal))
            {
                if (!dir.Name.All(char.IsDigit))
                    continue;
                if (subscribed != null && !subscribed.Contains(dir.Name))
                    continue;
                if (!File.Exists(Path.Combine(dir.FullName, "mod.json")) || HeldMods.Holds(gameDir, dir.Name))
                    continue;
                result.Add(new KeyValuePair<string, DirectoryInfo>(dir.Name, dir));
            }
            return result;
        }

        public static HashSet<string> InstalledIds(string acf)
        {
            var tokens = Tokens(acf).ToList();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i + 1 < tokens.Count; i++)
            {
                if (tokens[i] != "WorkshopItemsInstalled" || tokens[i + 1] != "{")
                    continue;
                int depth = 0;
                for (int j = i + 1; j < tokens.Count; j++)
                {
                    if (tokens[j] == "{")
                    {
                        depth++;
                        continue;
                    }
                    if (tokens[j] == "}")
                    {
                        if (--depth == 0)
                            return ids;
                        continue;
                    }
                    if (depth == 1 && j + 1 < tokens.Count && tokens[j + 1] == "{")
                        ids.Add(tokens[j]);
                }
            }
            return ids;
        }

        public static Dictionary<string, long> Times(string gameDir)
        {
            try
            {
                string acf = Manifest(gameDir);
                return acf != null && File.Exists(acf) ? UpdateTimes(File.ReadAllText(acf)) : new Dictionary<string, long>();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return null;
            }
        }

        public static Dictionary<string, long> UpdateTimes(string acf)
        {
            var times = new Dictionary<string, long>(StringComparer.Ordinal);
            var tokens = Tokens(acf).ToList();
            int depth = 0, start = -1;
            string item = null;
            for (int i = 0; i < tokens.Count; i++)
            {
                if (tokens[i] == "{")
                {
                    depth++;
                    if (start < 0 && i > 0 && tokens[i - 1] == "WorkshopItemsInstalled")
                        start = depth;
                    else if (start > 0 && depth == start + 1)
                        item = tokens[i - 1];
                }
                else if (tokens[i] == "}")
                {
                    if (depth == start)
                        return times;
                    depth--;
                }
                else if (start > 0 && depth == start + 1 && tokens[i] == "timeupdated" && i + 1 < tokens.Count && long.TryParse(tokens[i + 1], out long time))
                    times[item] = time;
            }
            return times;
        }

        private static IEnumerable<string> Tokens(string text)
        {
            int i = 0;
            while (i < text.Length)
            {
                char c = text[i];
                if (c == '{' || c == '}')
                {
                    yield return c.ToString();
                    i++;
                }
                else if (c == '"')
                {
                    var sb = new StringBuilder();
                    i++;
                    while (i < text.Length && text[i] != '"')
                    {
                        if (text[i] == '\\' && i + 1 < text.Length)
                            i++;
                        sb.Append(text[i]);
                        i++;
                    }
                    i++;
                    yield return sb.ToString();
                }
                else
                {
                    i++;
                }
            }
        }
    }
}
