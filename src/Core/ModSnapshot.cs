using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeSwitcher.Core
{
    public sealed class SnapshotDiff
    {
        public readonly List<string> Added = new List<string>();
        public readonly List<string> Changed = new List<string>();
        public readonly List<string> Removed = new List<string>();

        public bool Empty => Added.Count + Changed.Count + Removed.Count == 0;
    }

    public static class ModSnapshot
    {
        private static readonly HashSet<string> OwnData = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".json", ".txt", ".xml", ".ini", ".dat", ".sav", ".save", ".bak", ".tmp", ".md"
        };

        public static string Of(string folder) => Of(folder, _ => true);

        public static string Code(string folder) => Of(folder, f => f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
            || f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || f.EndsWith("mod.json", StringComparison.OrdinalIgnoreCase));

        private static string Of(string folder, Func<string, bool> wanted)
        {
            var text = new StringBuilder();
            foreach (var file in Files(folder).Where(f => wanted(f.Key)).OrderBy(f => f.Key, StringComparer.Ordinal))
            {
                text.Append(file.Key).Append('|');
                if (string.Equals(file.Value.Name, "mod.json", StringComparison.OrdinalIgnoreCase))
                    text.Append(Meta(file.Value.FullName));
                else
                    text.Append(file.Value.Length).Append('|').Append(file.Value.LastWriteTimeUtc.Ticks);
                text.Append('\n');
            }
            return text.ToString();
        }

        public static bool ChangedWithin(string folder, DateTime from, DateTime to) =>
            Files(folder).Select(f => f.Value.LastWriteTimeUtc).DefaultIfEmpty(DateTime.MinValue).Max() is DateTime last && last >= from && last <= to;

        public static string Stamp(string folder)
        {
            if (folder == null || !Directory.Exists(folder))
                return "";
            ulong sum = 0;
            int count = 0;
            foreach (var file in Files(folder))
            {
                ulong hash = 14695981039346656037;
                foreach (char c in file.Key)
                    hash = (hash ^ c) * 1099511628211;
                hash = (hash ^ (ulong)file.Value.Length) * 1099511628211;
                hash = (hash ^ (ulong)file.Value.LastWriteTimeUtc.Ticks) * 1099511628211;
                sum += hash ^ (hash >> 32);
                count++;
            }
            return count + ":" + sum.ToString("x");
        }

        public static SnapshotDiff Compare(IDictionary<string, string> before, IDictionary<string, string> now)
        {
            var diff = new SnapshotDiff();
            foreach (var pair in now)
            {
                if (!before.TryGetValue(pair.Key, out string old))
                    diff.Added.Add(pair.Key);
                else if (old != pair.Value)
                    diff.Changed.Add(pair.Key);
            }
            diff.Removed.AddRange(before.Keys.Where(k => !now.ContainsKey(k)));
            return diff;
        }

        private static IEnumerable<KeyValuePair<string, FileInfo>> Files(string folder)
        {
            string root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var stack = new Stack<DirectoryInfo>();
            stack.Push(new DirectoryInfo(root));
            while (stack.Count > 0)
            {
                FileSystemInfo[] entries;
                try
                {
                    entries = stack.Pop().GetFileSystemInfos();
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    continue;
                }
                foreach (var entry in entries)
                {
                    if (entry is DirectoryInfo dir)
                    {
                        if ((dir.Attributes & FileAttributes.ReparsePoint) == 0)
                            stack.Push(dir);
                        continue;
                    }
                    string rel = entry.FullName.Substring(root.Length + 1).Replace('\\', '/');
                    if (Watched(rel))
                        yield return new KeyValuePair<string, FileInfo>(rel, (FileInfo)entry);
                }
            }
        }

        public static bool Watched(string relativePath)
        {
            if (ModHash.IsExcluded(relativePath))
                return false;
            return string.Equals(Path.GetFileName(relativePath), "mod.json", StringComparison.OrdinalIgnoreCase)
                || !OwnData.Contains(Path.GetExtension(relativePath));
        }

        private static string Meta(string file)
        {
            string text;
            try
            {
                text = File.ReadAllText(file);
            }
            catch (IOException)
            {
                return "";
            }
            try
            {
                var j = JObject.Parse(text);
                j.Remove("Active");
                return j.ToString(Formatting.None);
            }
            catch (JsonException)
            {
                return text;
            }
        }
    }
}
