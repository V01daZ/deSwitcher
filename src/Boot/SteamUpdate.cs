using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using DeSwitcher.Core;

namespace DeSwitcher.Boot
{
    internal static class SteamUpdate
    {
        public const string WorkshopItem = "3860961146";
        public const string VersionFile = "version.txt";
        public const string TrialFile = "trial.txt";
        public const string RejectedFile = "rejected.txt";
        public const string PreviousDir = "Previous version";
        public const int TrialStarts = 3;
        public const string Header = "deSwitcher update ";

        public static string PackageDir(string gameDir)
        {
            string steamapps = Path.GetDirectoryName(Path.GetDirectoryName(gameDir));
            return steamapps == null ? null : Path.Combine(steamapps, "workshop", "content", "1118200", WorkshopItem, "deSwitcher");
        }

        public static void Run(string gameDir, string homeDir, Action<string> log)
        {
            try
            {
                CleanLeftovers(homeDir);
                SyncVersion(homeDir, log);
                if (RolledBack(homeDir, log))
                    return;
                string package = PackageDir(gameDir);
                if (package != null && Directory.Exists(package))
                    Apply(package, homeDir, UpdateKey.PublicXml, log);
            }
            catch (Exception e)
            {
                log("Steam update failed: " + e.Message);
            }
        }

        internal static bool Apply(string package, string homeDir, string publicKeyXml, Action<string> log)
        {
            string listFile = Path.Combine(package, "files.txt");
            string sigFile = listFile + ".sig";
            if (!File.Exists(listFile) || !File.Exists(sigFile))
                return false;

            byte[] list = File.ReadAllBytes(listFile);
            string[] lines = Encoding.UTF8.GetString(list).Replace("\r", "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length < 2 || !lines[0].StartsWith(Header, StringComparison.Ordinal))
                return false;
            var offered = ParseVersion(lines[0].Substring(Header.Length));
            if (offered == null)
                return false;
            var check = MixedFiles.All(homeDir);
            var installed = check.Lowest ?? Recorded(homeDir);
            if (offered < installed)
            {
                log("Installed version " + installed + " is newer than " + offered + " from Steam, keeping it");
                return false;
            }
            bool repair = check.Broken;
            if (!repair && offered == installed)
                return false;
            string rejected = Path.Combine(homeDir, RejectedFile);
            if (offered != installed && File.Exists(rejected) && ParseVersion(File.ReadAllText(rejected)) == offered)
                return false;
            if (repair)
                log("Broken installation found, repairing with " + offered + " from Steam: " + string.Join(", ", check.Mixed.Concat(check.Missing.Select(n => n + " is missing"))));
            if (!Signature.Verify(list, File.ReadAllText(sigFile), publicKeyXml))
            {
                log("Steam update " + offered + " ignored: wrong signature");
                return false;
            }

            var changed = new List<string>();
            for (int i = 1; i < lines.Length; i++)
            {
                int space = lines[i].IndexOf(' ');
                string name = space == 64 ? lines[i].Substring(65) : null;
                if (!IsSafe(name))
                {
                    log("Steam update " + offered + " ignored: bad file name");
                    return false;
                }
                string hash = lines[i].Substring(0, 64);
                string source = Path.Combine(package, name);
                if (!File.Exists(source) || HashOf(source) != hash)
                {
                    log("Steam update " + offered + " is not fully downloaded yet: " + name);
                    return false;
                }
                string target = Path.Combine(homeDir, name);
                if (!File.Exists(target) || HashOf(target) != hash)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.Copy(source, target + ".new", true);
                    if (HashOf(target + ".new") != hash)
                    {
                        log("Steam update " + offered + " stopped: " + name + " changed while copying");
                        return false;
                    }
                    changed.Add(target);
                }
            }

            string previous = Path.Combine(homeDir, PreviousDir);
            if (Directory.Exists(previous))
                Directory.Delete(previous, true);
            foreach (string target in repair ? new List<string>() : changed)
            {
                if (!File.Exists(target))
                    continue;
                string copy = Path.Combine(previous, target.Substring(homeDir.Length).TrimStart('\\', '/'));
                Directory.CreateDirectory(Path.GetDirectoryName(copy));
                File.Copy(target, copy, true);
            }
            if (!repair && File.Exists(Path.Combine(homeDir, VersionFile)))
            {
                Directory.CreateDirectory(previous);
                File.Copy(Path.Combine(homeDir, VersionFile), Path.Combine(previous, VersionFile), true);
            }

            var swapped = new List<string>();
            try
            {
                foreach (string target in changed)
                {
                    MoveAside(target);
                    swapped.Add(target);
                    File.Move(target + ".new", target);
                }
            }
            catch (Exception e)
            {
                foreach (string target in swapped)
                {
                    if (!File.Exists(target + ".old"))
                        continue;
                    if (File.Exists(target))
                        File.Delete(target);
                    File.Move(target + ".old", target);
                }
                log("Steam update " + offered + " rolled back: " + e.Message);
                return false;
            }

            File.WriteAllText(Path.Combine(homeDir, VersionFile), offered.ToString());
            File.WriteAllText(Path.Combine(homeDir, "updated.txt"), offered.ToString());
            if (repair)
                DropTrial(homeDir);
            else
                File.WriteAllText(Path.Combine(homeDir, TrialFile), "0 " + offered);
            log("Updated to " + offered + " from Steam, files replaced: " + changed.Count);
            return true;
        }

        internal static bool RolledBack(string homeDir, Action<string> log)
        {
            string trial = Path.Combine(homeDir, TrialFile);
            if (!File.Exists(trial))
                return false;
            string[] mark = File.ReadAllText(trial).Trim().Split(' ');
            int.TryParse(mark[0], out int starts);
            var installed = Installed(homeDir);
            if (mark.Length > 1 && ParseVersion(mark[1]) != installed)
            {
                File.Delete(trial);
                return false;
            }
            string previous = Path.Combine(homeDir, PreviousDir);
            if (starts < TrialStarts || !File.Exists(Path.Combine(previous, VersionFile)))
            {
                File.WriteAllText(trial, (starts + 1) + " " + installed);
                return false;
            }

            string bad = installed.ToString();
            foreach (string file in Directory.GetFiles(previous, "*", SearchOption.AllDirectories))
            {
                string target = Path.Combine(homeDir, file.Substring(previous.Length).TrimStart('\\', '/'));
                MoveAside(target);
                File.Copy(file, target, true);
            }
            File.WriteAllText(Path.Combine(homeDir, RejectedFile), bad);
            File.Delete(trial);
            File.Delete(Path.Combine(homeDir, "updated.txt"));
            log("Version " + bad + " did not reach the menu " + TrialStarts + " times, returned to " + Installed(homeDir));
            return true;
        }

        internal static void DropTrial(string homeDir)
        {
            try
            {
                File.Delete(Path.Combine(homeDir, TrialFile));
            }
            catch
            {
            }
        }

        private static void MoveAside(string target)
        {
            if (!File.Exists(target))
                return;
            File.Delete(target + ".old");
            File.Move(target, target + ".old");
        }

        internal static void SyncVersion(string homeDir, Action<string> log)
        {
            var check = MixedFiles.All(homeDir);
            if (check.Lowest == null || check.Mixed.Count > 0 || Recorded(homeDir) == check.Lowest)
                return;
            log("Files are version " + check.Lowest + ", version mark corrected from " + Recorded(homeDir));
            File.WriteAllText(Path.Combine(homeDir, VersionFile), check.Lowest.ToString());
        }

        private static Version Installed(string homeDir) => MixedFiles.All(homeDir).Lowest ?? Recorded(homeDir);

        private static Version Recorded(string homeDir)
        {
            string file = Path.Combine(homeDir, VersionFile);
            return (File.Exists(file) ? ParseVersion(File.ReadAllText(file)) : null) ?? new Version(0, 0, 0);
        }

        private static Version ParseVersion(string text) =>
            Version.TryParse(text.Trim(), out var v) ? new Version(v.Major, v.Minor, Math.Max(0, v.Build)) : null;

        private static bool IsSafe(string name)
        {
            if (string.IsNullOrEmpty(name) || name.IndexOfAny(new[] { ':', '\\', '*', '?' }) >= 0 || name[0] == '/')
                return false;
            foreach (string part in name.Split('/'))
                if (part.Length == 0 || part.Trim('.', ' ').Length == 0)
                    return false;
            return true;
        }

        private static void CleanLeftovers(string homeDir)
        {
            foreach (string pattern in new[] { "*.old", "*.new" })
                foreach (string file in Directory.GetFiles(homeDir, pattern, SearchOption.AllDirectories))
                {
                    if (file.IndexOf(Path.DirectorySeparatorChar + "Quarantine" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) >= 0)
                        continue;
                    try
                    {
                        File.Delete(file);
                    }
                    catch
                    {
                    }
                }
        }

        private static string HashOf(string file)
        {
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(file))
            {
                var sb = new StringBuilder(64);
                foreach (byte b in sha.ComputeHash(stream))
                    sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }
    }
}
