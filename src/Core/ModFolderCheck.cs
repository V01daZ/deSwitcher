using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace DeSwitcher.Core
{
    public enum FolderProblem
    {
        Archive,
        BrokenJson,
        NoJson
    }

    public sealed class FolderIssue
    {
        public string Path;
        public string Name;
        public FolderProblem Problem;
    }

    public static class ModFolderCheck
    {
        private static readonly string[] Archives = { ".zip", ".rar", ".7z" };

        public static List<FolderIssue> Find(string modsDir)
        {
            var issues = new List<FolderIssue>();
            if (!Directory.Exists(modsDir))
                return issues;
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var loose = new List<string>(Directory.GetFiles(modsDir));
            foreach (string folder in Directory.GetDirectories(modsDir))
            {
                names.Add(System.IO.Path.GetFileName(folder));
                var metas = SafeDir.EnumerateFiles(folder, "mod.json").ToList();
                foreach (string meta in metas)
                {
                    try
                    {
                        string title = (string)JObject.Parse(File.ReadAllText(meta))["Name"];
                        if (title != null)
                            names.Add(title.Trim());
                    }
                    catch (Newtonsoft.Json.JsonException)
                    {
                        issues.Add(Issue(System.IO.Path.GetDirectoryName(meta), FolderProblem.BrokenJson));
                    }
                    catch
                    {
                    }
                }
                if (metas.Count > 0)
                    continue;
                var files = Files(folder);
                loose.AddRange(files);
                if (files.Any(f => f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)))
                    issues.Add(Issue(folder, FolderProblem.NoJson));
            }
            foreach (string file in loose.Where(f => Archives.Contains(System.IO.Path.GetExtension(f).ToLowerInvariant())))
                if (!names.Contains(System.IO.Path.GetFileNameWithoutExtension(file)) && HoldsNewMod(file, names))
                    issues.Add(Issue(file, FolderProblem.Archive));
            return issues;
        }

        private static string[] Files(string folder)
        {
            try
            {
                return Directory.GetFiles(folder);
            }
            catch
            {
                return new string[0];
            }
        }

        private static FolderIssue Issue(string path, FolderProblem problem) =>
            new FolderIssue { Path = path, Name = System.IO.Path.GetFileName(path), Problem = problem };

        private static bool HoldsNewMod(string file, HashSet<string> known)
        {
            if (!file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                return true;
            try
            {
                using (var zip = ZipFile.OpenRead(file))
                {
                    var meta = zip.Entries.FirstOrDefault(e => string.Equals(e.Name, "mod.json", StringComparison.OrdinalIgnoreCase));
                    if (meta == null || meta.Length > 1024 * 1024)
                        return false;
                    using (var reader = new StreamReader(meta.Open()))
                    {
                        string title = (string)JObject.Parse(reader.ReadToEnd())["Name"];
                        return title == null || !known.Contains(title.Trim());
                    }
                }
            }
            catch
            {
                return true;
            }
        }
    }
}
