using System;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace DeSwitcher.Core
{
    public static class ModPackage
    {
        private const long MaxSize = 2L * 1024 * 1024 * 1024;
        private const int MaxFiles = 30000;

        public static string Extract(string zipFile, string target)
        {
            using (var zip = ZipFile.OpenRead(zipFile))
            {
                var metas = zip.Entries.Where(e => string.Equals(e.Name, "mod.json", StringComparison.OrdinalIgnoreCase)).ToList();
                if (metas.Count != 1)
                    throw new InvalidDataException("the archive must contain exactly one mod.json, found " + metas.Count);
                if (zip.Entries.Count > MaxFiles)
                    throw new InvalidDataException("too many files");
                long total = 0;
                foreach (var entry in zip.Entries)
                {
                    string path = Path.Combine(target, entry.FullName.Replace('\\', '/'));
                    if (!SafeDir.Confines(target, path))
                        throw new InvalidDataException("unsafe path: " + entry.FullName);
                    if (entry.Name.Length == 0)
                    {
                        Directory.CreateDirectory(path);
                        continue;
                    }
                    total += entry.Length;
                    if (total > MaxSize)
                        throw new InvalidDataException("the archive is too big");
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    entry.ExtractToFile(path, true);
                }
                return Path.GetDirectoryName(Path.GetFullPath(Path.Combine(target, metas[0].FullName)));
            }
        }

        public static void Replace(string modFolder, string newFolder, string backupFolder)
        {
            if (!File.Exists(Path.Combine(newFolder, "mod.json")))
                throw new FileNotFoundException("mod.json");
            bool active = ReadActive(modFolder);
            if (Directory.Exists(backupFolder))
                Directory.Delete(backupFolder, true);
            Directory.CreateDirectory(Path.GetDirectoryName(backupFolder));
            Directory.Move(modFolder, backupFolder);
            try
            {
                Directory.Move(newFolder, modFolder);
            }
            catch
            {
                if (!Directory.Exists(modFolder))
                    Directory.Move(backupFolder, modFolder);
                throw;
            }
            foreach (string config in SafeDir.EnumerateFiles(backupFolder, "*.cfg"))
            {
                string to = Path.Combine(modFolder, config.Substring(backupFolder.Length).TrimStart('\\', '/'));
                if (File.Exists(to))
                    continue;
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                File.Copy(config, to);
            }
            if (!active)
                WriteInactive(modFolder);
        }

        private static bool ReadActive(string folder)
        {
            try
            {
                return (bool?)Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(folder, "mod.json")))["Active"] ?? true;
            }
            catch
            {
                return true;
            }
        }

        private static void WriteInactive(string folder)
        {
            try
            {
                string file = Path.Combine(folder, "mod.json");
                var json = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(file));
                json["Active"] = false;
                File.WriteAllText(file, json.ToString());
            }
            catch
            {
            }
        }
    }
}
