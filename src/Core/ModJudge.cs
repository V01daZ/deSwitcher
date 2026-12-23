using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace DeSwitcher.Core
{
    public static class ModJudge
    {
        private const int SettingsSize = 65536;

        private static readonly HashSet<string> Loaders = new HashSet<string>(StringComparer.Ordinal)
        {
            "asm-load", "pinvoke", "reflection-dangerous", "process", "codegen", "unreadable"
        };

        public static string Key(string folder, string hash, IEnumerable<string> sources) =>
            Join(hash, Digest(folder, HiddenScripts(folder, sources)));

        public static ModVerdict Judge(string folder, string hash, IEnumerable<string> sources, byte[] assembly, string workshopId, string name, GuardLists lists, GuardState state)
        {
            var findings = new List<Finding>(assembly != null ? CodeScanner.Scan(assembly) : new Finding[0]);
            bool risky = findings.Any(f => f.Severity == Severity.Dangerous && Loaders.Contains(f.RuleId));
            var programs = new List<string>();
            string key = null;
            try
            {
                if (risky)
                    programs = Unwatched(folder).Where(IsProgram).ToList();
                key = Join(hash, Digest(folder, HiddenScripts(folder, sources).Concat(programs.Where(f => ModHash.IsExcluded(Relative(folder, f))))));
            }
            catch (Exception e)
            {
                findings.Add(new Finding("unreadable", Severity.Dangerous, "hidden files not read: " + e.Message));
            }

            if (key == null || !lists.Catalog.Mods.ContainsKey(key) && !state.TrustedHashes.Contains(key))
            {
                try
                {
                    findings.AddRange(CodeScanner.ScanBundled(folder));
                    foreach (string file in programs)
                        findings.AddRange(CodeScanner.Scan(File.ReadAllBytes(file)).Select(f => new Finding(f.RuleId, f.Severity, Relative(folder, file) + ": " + f.Detail)));
                }
                catch (Exception e)
                {
                    findings.Add(new Finding("unreadable", Severity.Dangerous, "bundled dll scan failed: " + e.Message));
                }
            }
            var verdict = Verdict.Evaluate(key, workshopId, name, findings, lists, state, hash, () => CodeKey(folder, sources, risky));
            verdict.Plain = hash;
            return verdict;
        }

        private static string CodeKey(string folder, IEnumerable<string> sources, bool risky)
        {
            try
            {
                return "code-" + Join(ModHash.Code(folder), Digest(folder, OutsideCode(folder, sources, risky)));
            }
            catch
            {
                return null;
            }
        }

        private static List<string> HiddenScripts(string folder, IEnumerable<string> sources) =>
            (sources ?? new string[0]).Where(s => s != null && File.Exists(s) && SafeDir.Confines(folder, s) && ModHash.IsExcluded(Relative(folder, s))).ToList();

        private static IEnumerable<string> Unwatched(string folder) =>
            SafeDir.EnumerateFiles(Path.GetFullPath(folder), "*").Where(f => !ModSnapshot.Watched(Relative(folder, f)));

        private static IEnumerable<string> OutsideCode(string folder, IEnumerable<string> sources, bool risky)
        {
            var scripts = (sources ?? new string[0]).Where(s => s != null && File.Exists(s) && SafeDir.Confines(folder, s) && !ModSnapshot.Watched(Relative(folder, s)));
            return risky ? scripts.Concat(Unwatched(folder).Where(IsOpaque)) : scripts;
        }

        private static bool IsOpaque(string file)
        {
            try
            {
                if (new FileInfo(file).Length > SettingsSize)
                    return true;
                byte[] data = File.ReadAllBytes(file);
                return data.Contains((byte)0) || data.Length > 1 && data[0] == 'M' && data[1] == 'Z';
            }
            catch
            {
                return true;
            }
        }

        private static bool IsProgram(string file)
        {
            try
            {
                using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    return stream.ReadByte() == 'M' && stream.ReadByte() == 'Z';
            }
            catch
            {
                return false;
            }
        }

        private static string Relative(string folder, string file)
        {
            string root = Path.GetFullPath(folder).TrimEnd('\\', '/');
            return Path.GetFullPath(file).Substring(root.Length).TrimStart('\\', '/').Replace('\\', '/');
        }

        private static string Digest(string folder, IEnumerable<string> files)
        {
            var list = files.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(f => Relative(folder, f).ToLowerInvariant(), StringComparer.Ordinal).ToList();
            if (list.Count == 0)
                return "";
            using (var sha = new Sha256Stream())
            {
                foreach (string file in list)
                {
                    sha.Append(Encoding.UTF8.GetBytes(Relative(folder, file).ToLowerInvariant() + "\n"));
                    using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        sha.Append(Encoding.UTF8.GetBytes("\n" + sha.AppendFile(stream) + "\n"));
                }
                return ModHash.ToHex(sha.Finish());
            }
        }

        private static string Join(string hash, string digest)
        {
            if (hash == null || digest.Length == 0)
                return hash;
            using (var sha = new Sha256Stream())
            {
                sha.Append(Encoding.UTF8.GetBytes(hash + "|" + digest));
                return ModHash.ToHex(sha.Finish());
            }
        }
    }
}
