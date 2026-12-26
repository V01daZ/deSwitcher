using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeSwitcher.Core
{
    public sealed class LinkedFile
    {
        public string Path;
        public long Size;
        public string Sha256;
    }

    public sealed class CodeLink
    {
        public const string FileName = "git_link.text";
        public const string NotDownloaded = "Code not downloaded: ";
        public const string Broken = "Code link does not work: ";

        private const int MaxFiles = 256;
        private const long MaxLink = 1024 * 1024;
        private const long MaxFile = 150L * 1024 * 1024;
        private const long MaxTotal = 512L * 1024 * 1024;
        private const int Attempts = 2;
        private const string Host = "https://raw.githubusercontent.com/";

        private static readonly char[] Forbidden = { '\\', ':', '*', '?', '"', '<', '>', '|', '%', '#' };
        private static readonly Regex RepoName = new Regex(@"\A[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+\z", RegexOptions.CultureInvariant);
        private static readonly Regex Sum = new Regex(@"\A[0-9a-f]{64}\z", RegexOptions.CultureInvariant);
        private static readonly Regex Device = new Regex(@"\A(con|prn|aux|nul|com\d|lpt\d)(\..*)?\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        private static readonly object Gate = new object();
        private static DateTime offlineUntil;
        private static string offlineReason;
        private static int loading;

        public static bool Loading => System.Threading.Volatile.Read(ref loading) > 0;

        public string Version;
        public string Repo;
        public string Ref;
        public string Folder;
        public readonly List<LinkedFile> Files = new List<LinkedFile>();

        public delegate void Fetcher(string url, long size, string file);

        public static CodeLink Read(string modFolder)
        {
            var file = new FileInfo(Path.Combine(modFolder, FileName));
            if (!file.Exists)
                return null;
            if (file.Length > MaxLink)
                throw new InvalidDataException("it is too large");
            return Parse(File.ReadAllText(file.FullName));
        }

        public static CodeLink Parse(string text)
        {
            JObject json;
            try
            {
                json = JObject.Parse((text ?? "").TrimStart('\uFEFF'));
            }
            catch (JsonException e)
            {
                throw new InvalidDataException(e.Message);
            }
            if (Text(json, "format") != "1")
                throw new InvalidDataException("unknown format " + Text(json, "format"));
            var link = new CodeLink { Version = Text(json, "version"), Repo = Text(json, "repo"), Ref = Text(json, "ref"), Folder = Text(json, "path") };
            if (!RepoName.IsMatch(link.Repo) || !Clean(link.Repo))
                throw new InvalidDataException("bad repo");
            if (!Clean(link.Ref))
                throw new InvalidDataException("bad ref");
            if (link.Folder != "" && !Clean(link.Folder))
                throw new InvalidDataException("bad path");
            if (!(json["files"] is JArray files) || files.Count == 0 || files.Count > MaxFiles)
                throw new InvalidDataException("bad list of files");
            foreach (var item in files)
            {
                var entry = item as JObject ?? throw new InvalidDataException("bad list of files");
                string path = Text(entry, "path");
                if (!Clean(path) || !path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) && !path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("bad file " + path);
                string sum = Text(entry, "sha256").ToLowerInvariant();
                if (!Sum.IsMatch(sum) || !long.TryParse(Text(entry, "size"), out long size) || size < 0 || size > MaxFile)
                    throw new InvalidDataException("bad size or sha256 of " + path);
                if (link.Files.Any(f => string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException(path + " is listed twice");
                link.Files.Add(new LinkedFile { Path = path, Size = size, Sha256 = sum });
            }
            if (link.Files.Sum(f => f.Size) > MaxTotal)
                throw new InvalidDataException("the files are too large");
            return link;
        }

        public static bool Waits(string modFolder)
        {
            try
            {
                return Read(modFolder)?.Files.Any(f => !(new FileInfo(Target(modFolder, f)) is FileInfo file && file.Exists && file.Length == f.Size)) ?? false;
            }
            catch (Exception e) when (e is IOException || e is InvalidDataException || e is UnauthorizedAccessException)
            {
                return false;
            }
        }

        public static void TryAgain()
        {
            lock (Gate)
                offlineUntil = default;
        }

        public static string Restore(string modFolder, bool keepOld, Action<string> log, Fetcher fetch = null)
        {
            var parts = new List<KeyValuePair<LinkedFile, string>>();
            bool counted = false;
            try
            {
                var link = Read(modFolder);
                if (link == null)
                    return null;
                var needed = link.Files.Where(f => !Valid(Target(modFolder, f), f)).ToList();
                if (needed.Count == 0)
                    return null;
                foreach (var file in needed)
                    CheckPlace(modFolder, Target(modFolder, file));
                System.Threading.Interlocked.Increment(ref loading);
                counted = true;
                foreach (var file in needed)
                {
                    string part = Path.Combine(Path.GetTempPath(), "deSwitcher-" + Guid.NewGuid().ToString("N") + ".part");
                    parts.Add(new KeyValuePair<LinkedFile, string>(file, part));
                    try
                    {
                        link.Load(file, part, fetch ?? Fetch);
                    }
                    catch (WebException e) when (link.Files.All(f => File.Exists(Target(modFolder, f))))
                    {
                        log?.Invoke("new code not downloaded, the code from the last time is used: " + e.Message);
                        return null;
                    }
                }
                foreach (var pair in parts)
                    Place(pair.Value, Target(modFolder, pair.Key), keepOld);
                log?.Invoke("downloaded " + needed.Count + " file(s) of version " + link.Version + " from github.com/" + link.Repo);
                return null;
            }
            catch (InvalidDataException e)
            {
                return Broken + e.Message;
            }
            catch (Exception e) when (e is WebException || e is IOException || e is UnauthorizedAccessException)
            {
                return NotDownloaded + e.Message;
            }
            finally
            {
                if (counted)
                    System.Threading.Interlocked.Decrement(ref loading);
                foreach (var pair in parts)
                    Forget(pair.Value);
            }
        }

        private string Url(LinkedFile file) =>
            Host + string.Join("/", (Repo + "/" + Ref + "/" + (Folder == "" ? "" : Folder + "/") + file.Path).Split('/').Select(Uri.EscapeDataString));

        private void Load(LinkedFile file, string part, Fetcher fetch)
        {
            lock (Gate)
                if (DateTime.UtcNow < offlineUntil)
                    throw new WebException(offlineReason);
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    fetch(Url(file), file.Size, part);
                    if (Valid(part, file))
                        return;
                    if (attempt == Attempts)
                        throw new InvalidDataException("GitHub has a different " + file.Path);
                }
                catch (WebException e) when (e.Status == WebExceptionStatus.ProtocolError && e.Response is HttpWebResponse answer && (int)answer.StatusCode < 500 && (int)answer.StatusCode != 429)
                {
                    throw new InvalidDataException("GitHub does not give " + file.Path + " (" + (int)answer.StatusCode + ")");
                }
                catch (Exception e) when (e is WebException || e is IOException)
                {
                    if (attempt < Attempts)
                        continue;
                    if (!(e is WebException web) || web.Status != WebExceptionStatus.ProtocolError)
                        lock (Gate)
                        {
                            offlineUntil = DateTime.UtcNow.AddSeconds(30);
                            offlineReason = e.Message;
                        }
                    throw new WebException(file.Path + ": " + e.Message, e);
                }
            }
        }

        private static void Fetch(string url, long size, string file)
        {
            var known = ServicePointManager.SecurityProtocol;
            if (known != 0 && (known & SecurityProtocolType.Tls12) == 0)
                ServicePointManager.SecurityProtocol = known | SecurityProtocolType.Tls12;
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = "deSwitcher";
            request.Timeout = 15000;
            request.ReadWriteTimeout = 20000;
            request.AllowAutoRedirect = false;
            using (var response = request.GetResponse())
            using (var stream = response.GetResponseStream())
            using (var output = File.Create(file))
            {
                var buffer = new byte[64 * 1024];
                long total = 0;
                int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    total += read;
                    if (total > size)
                        return;
                    output.Write(buffer, 0, read);
                }
            }
        }

        private static bool Clean(string path) =>
            path.Length > 0 && path.Length < 200 && path.Split('/').All(part => part.Length > 0 && part.IndexOfAny(Forbidden) < 0 && !part.Any(char.IsControl)
                && !part.EndsWith(".", StringComparison.Ordinal) && part.Trim() == part && !Device.IsMatch(part));

        private static string Text(JObject json, string name) =>
            json[name] is JValue value && value.Value != null ? Convert.ToString(value.Value, System.Globalization.CultureInfo.InvariantCulture) : "";

        private static string Target(string modFolder, LinkedFile file) =>
            Path.GetFullPath(Path.Combine(modFolder, file.Path.Replace('/', Path.DirectorySeparatorChar)));

        private static void CheckPlace(string modFolder, string target)
        {
            if (!SafeDir.Confines(modFolder, target) || Directory.Exists(target))
                throw new InvalidDataException("a file points outside the mod folder");
            string root = Path.GetFullPath(modFolder).TrimEnd(Path.DirectorySeparatorChar);
            for (string at = target; at != null && at.Length > root.Length; at = Path.GetDirectoryName(at))
                if ((File.Exists(at) || Directory.Exists(at)) && (File.GetAttributes(at) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("a file points outside the mod folder");
        }

        private static bool Valid(string path, LinkedFile file)
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length != file.Size)
                return false;
            using (var sha = new Sha256Stream())
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan))
            {
                sha.AppendFile(stream);
                return ModHash.ToHex(sha.Finish()) == file.Sha256;
            }
        }

        private static void Place(string part, string target, bool keepOld)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            if (File.Exists(target))
            {
                SafeFile.Unlock(target);
                if (keepOld)
                {
                    string aside = target + ".replaced";
                    for (int n = 2; File.Exists(aside); n++)
                        aside = target + ".replaced" + n;
                    File.Move(target, aside);
                }
                else
                    File.Delete(target);
            }
            File.Move(part, target);
        }

        private static void Forget(string file)
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
            }
        }
    }
}
