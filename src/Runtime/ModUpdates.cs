using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using DeSwitcher.Core;
using Newtonsoft.Json.Linq;

namespace DeSwitcher.Runtime
{
    public enum UpdateState
    {
        Available,
        Downloading,
        Ready,
        Failed
    }

    public sealed class ModUpdate
    {
        public string Folder;
        public string Name;
        public string Slug;
        public string Version;
        public string Sha256;
        public bool Direct;
        public volatile UpdateState State;
    }

    public static class ModUpdates
    {
        private static string Site = "https://deswitchstudio.com";
        private static string Feed => Site + "/api/mod-updates";
        private const string SelfSlug = "restore-mods";

        private static volatile Dictionary<string, ModUpdate> found = new Dictionary<string, ModUpdate>(StringComparer.OrdinalIgnoreCase);

        public static string NewSelfVersion { get; private set; }

        public static int Count => found.Count;

        private static volatile Dictionary<string, string> pages = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static string PageOf(string folder) => folder != null && pages.TryGetValue(folder, out string slug) ? Site + "/mod/" + slug : null;

        public static ModUpdate For(string folder) => folder != null && found.TryGetValue(folder, out var update) ? update : null;

        public static void Forget(string folder)
        {
            if (For(folder) != null)
                found = found.Where(p => !string.Equals(p.Key, folder, StringComparison.OrdinalIgnoreCase)).ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);
        }

        private static string StagingDir => Path.Combine(Bootstrap.HomeDir, "Mod updates");
        private static string BackupDir => Path.Combine(Bootstrap.HomeDir, "Old mod versions");

        public static void CheckInBackground(IReadOnlyList<KeyValuePair<string, string>> mods)
        {
            new Thread(() => Check(mods)) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();
        }

        private static void Check(IReadOnlyList<KeyValuePair<string, string>> mods)
        {
            try
            {
                LoadZlib();
                byte[] body = Download(Feed);
                var feed = JObject.Parse(Encoding.UTF8.GetString(body))["mods"] as JObject;
                if (feed == null)
                    return;
                if (feed[SelfSlug] is JObject self && IsNewer((string)self["v"], Bootstrap.Version))
                    NewSelfVersion = (string)self["v"];

                var known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var result = Match(feed, mods, ModPrint.Compute, known);
                pages = known;
                found = result.ToDictionary(u => u.Folder, StringComparer.OrdinalIgnoreCase);
                Log.Info("Mod updates: " + result.Count + (result.Count == 0 ? "" : " - " + string.Join(", ", result.Select(u => u.Name + " " + u.Version))));
            }
            catch (Exception e)
            {
                Log.Info("Mod update check skipped: " + e.Message);
            }
        }

        internal static List<ModUpdate> Match(JObject feed, IEnumerable<KeyValuePair<string, string>> mods, Func<string, string> print, IDictionary<string, string> onSite = null)
        {
            var known = new Dictionary<string, KeyValuePair<string, long>>(StringComparer.Ordinal);
            foreach (var mod in feed.Properties())
                if (mod.Value["fp"] is JObject prints)
                    foreach (var p in prints.Properties())
                        if (!known.TryGetValue(p.Name, out var other) || other.Value < (long)p.Value)
                            known[p.Name] = new KeyValuePair<string, long>(mod.Name, (long)p.Value);

            var result = new List<ModUpdate>();
            foreach (var mod in mods)
            {
                string value;
                try
                {
                    value = print(mod.Key);
                }
                catch (IOException)
                {
                    continue;
                }
                if (!known.TryGetValue(value, out var hit))
                    continue;
                if (onSite != null)
                    onSite[mod.Key] = hit.Key;
                var entry = (JObject)feed[hit.Key];
                if ((long?)entry["id"] is long latest && latest > hit.Value)
                    result.Add(new ModUpdate
                    {
                        Folder = mod.Key,
                        Name = mod.Value,
                        Slug = hit.Key,
                        Version = (string)entry["v"] ?? "",
                        Sha256 = (string)entry["sha"] ?? "",
                        Direct = (bool?)entry["get"] == true && !string.IsNullOrEmpty((string)entry["sha"])
                    });
            }
            return result;
        }

        public static void Start(ModUpdate update)
        {
            if (!update.Direct)
            {
                UnityEngine.Application.OpenURL(Site + "/mod/" + update.Slug);
                return;
            }
            if (update.State == UpdateState.Downloading || update.State == UpdateState.Ready)
                return;
            update.State = UpdateState.Downloading;
            new Thread(() => Stage(update)) { IsBackground = true }.Start();
        }

        public static void OpenSelfPage() => UnityEngine.Application.OpenURL(Site + "/mod/" + SelfSlug);

        private static void Stage(ModUpdate update)
        {
            string dir = Path.Combine(StagingDir, SafeName(update.Slug));
            try
            {
                if (Directory.Exists(dir))
                    Directory.Delete(dir, true);
                Directory.CreateDirectory(dir);
                string zip = Path.Combine(dir, "mod.zip");
                DownloadFile(Site + "/api/mods/" + Uri.EscapeDataString(update.Slug) + "/download", zip);
                if (!string.Equals(HashOf(zip), update.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("the downloaded file is damaged");
                string root = ModPackage.Extract(zip, Path.Combine(dir, "files"));
                File.Delete(zip);
                var plan = new JObject
                {
                    ["target"] = Path.GetFullPath(update.Folder),
                    ["source"] = root,
                    ["name"] = update.Name,
                    ["version"] = update.Version
                };
                File.WriteAllText(Path.Combine(dir, "ready.json"), plan.ToString());
                update.State = UpdateState.Ready;
                Log.Info("Update of " + update.Name + " to " + update.Version + " is ready, it is installed on the next start");
            }
            catch (Exception e)
            {
                update.State = UpdateState.Failed;
                Log.Warn("Update of " + update.Name + " failed: " + e.Message);
                TryDelete(dir);
            }
        }

        public static void InstallReady(string modsDir)
        {
            if (!Directory.Exists(StagingDir))
                return;
            foreach (string dir in Directory.GetDirectories(StagingDir))
            {
                string file = Path.Combine(dir, "ready.json");
                try
                {
                    if (File.Exists(file))
                    {
                        var plan = JObject.Parse(File.ReadAllText(file));
                        string target = (string)plan["target"], source = (string)plan["source"];
                        if (SafeDir.Confines(modsDir, target) && SafeDir.Confines(dir, source) && Directory.Exists(target))
                        {
                            ModPackage.Replace(target, source, Path.Combine(BackupDir, Path.GetFileName(target)));
                            Log.Info("Updated " + plan["name"] + " to " + plan["version"] + ", the previous version is in " + BackupDir);
                        }
                    }
                }
                catch (Exception e)
                {
                    Log.Warn("Mod update not installed: " + e.Message);
                }
                TryDelete(dir);
            }
        }

        private static void TryDelete(string dir)
        {
            try
            {
                if (Directory.Exists(dir))
                    Directory.Delete(dir, true);
            }
            catch
            {
            }
        }

        private static string SafeName(string slug) => new string(slug.Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '_').ToArray());

        internal static bool IsNewer(string candidate, string current) =>
            Normal(candidate) is Version a && Normal(current) is Version b && a > b;

        private static Version Normal(string text) =>
            Version.TryParse((text ?? "").Trim(), out var v) ? new Version(v.Major, v.Minor, Math.Max(0, v.Build)) : null;

        private static string HashOf(string file)
        {
            using (var sha = new Sha256Stream())
            using (var stream = File.OpenRead(file))
            {
                sha.AppendFile(stream);
                return string.Concat(sha.Finish().Select(b => b.ToString("x2")));
            }
        }

        [DllImport("kernel32", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandleW(string name);

        [DllImport("kernel32", CharSet = CharSet.Unicode)]
        private static extern int GetModuleFileNameW(IntPtr module, StringBuilder name, int size);

        [DllImport("kernel32", CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadLibraryW(string path);

        public static void LoadZlib()
        {
            var path = new StringBuilder(1024);
            var mono = GetModuleHandleW("mono-2.0-bdwgc.dll");
            if (mono == IntPtr.Zero || GetModuleFileNameW(mono, path, path.Capacity) == 0)
                return;
            string helper = Path.Combine(Path.GetDirectoryName(path.ToString()), "MonoPosixHelper.dll");
            if (File.Exists(helper))
                LoadLibraryW(helper);
        }

        private static HttpWebRequest Request(string url)
        {
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = "deSwitcher";
            request.Timeout = 15000;
            request.ReadWriteTimeout = 30000;
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            return request;
        }

        private static byte[] Download(string url)
        {
            using (var response = Request(url).GetResponse())
            using (var stream = response.GetResponseStream())
            using (var ms = new MemoryStream())
            {
                stream.CopyTo(ms);
                return ms.ToArray();
            }
        }

        private static void DownloadFile(string url, string file)
        {
            using (var response = Request(url).GetResponse())
            using (var stream = response.GetResponseStream())
            using (var output = File.Create(file))
                stream.CopyTo(output);
        }
    }
}
