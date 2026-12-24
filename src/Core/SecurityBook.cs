using System;
using System.Collections.Generic;
using System.Linq;

namespace DeSwitcher.Core
{
    public enum Risk
    {
        None,
        Attention,
        Elevated,
        Known
    }

    public sealed class SeenMod
    {
        public string Id;
        public string Version;
        public string Hash;
        public string Scanner;
        public bool Partial;
        public List<string> Rules = new List<string>();
        public List<string> Added;
        public string From;
    }

    public sealed class SecurityNote
    {
        public DateTime Time;
        public string Kind;
        public string Mod;
        public string Detail;
        public string Hash;
    }

    public sealed class SecurityBook
    {
        public const string Held = "held", Threat = "threat", Off = "off", Once = "once", Trust = "trust", Untrust = "untrust",
            Quarantine = "quarantine", Back = "back", Gained = "gained", Tampered = "tampered", LoaderFound = "loader", LoaderKept = "loader-kept", LoaderRemoved = "loader-removed", RivalOff = "rival-off";

        private const int MostNotes = 300, MostSeen = 2000;

        public List<SeenMod> Seen = new List<SeenMod>();
        public List<SecurityNote> Notes = new List<SecurityNote>();
        public List<string> KeptOff = new List<string>();
        public List<string> Revoked = new List<string>();

        public SecurityBook Clean()
        {
            Seen = (Seen ?? new List<SeenMod>()).Where(s => !string.IsNullOrEmpty(s?.Id)).ToList();
            foreach (var seen in Seen)
                seen.Rules = (seen.Rules ?? new List<string>()).Where(r => !string.IsNullOrEmpty(r)).ToList();
            Notes = (Notes ?? new List<SecurityNote>()).Where(n => !string.IsNullOrEmpty(n?.Kind)).ToList();
            KeptOff = (KeptOff ?? new List<string>()).Where(h => !string.IsNullOrEmpty(h)).ToList();
            Revoked = (Revoked ?? new List<string>()).Where(h => !string.IsNullOrEmpty(h)).ToList();
            return this;
        }

        public SecurityBook Join(SecurityBook later)
        {
            var newer = new HashSet<string>(later.Seen.Select(s => s.Id), StringComparer.OrdinalIgnoreCase);
            Seen = Seen.Where(s => !newer.Contains(s.Id)).Concat(later.Seen).ToList();
            foreach (var note in later.Notes)
                Note(note.Time, note.Kind, note.Mod, note.Detail, note.Hash);
            KeptOff = KeptOff.Union(later.KeptOff).ToList();
            Revoked = Revoked.Union(later.Revoked).ToList();
            return this;
        }

        public static string IdOf(string folder)
        {
            string path = (folder ?? "").Replace('\\', '/').TrimEnd('/').ToLowerInvariant();
            return (path.Contains("/workshop/content/") ? "w" : "m") + path.Substring(path.LastIndexOf('/') + 1);
        }

        public static Risk RiskOf(ModVerdict verdict)
        {
            if (verdict == null)
                return Risk.None;
            switch (verdict.Status)
            {
                case ModStatus.Blocked:
                case ModStatus.Tampered: return Risk.Known;
                case ModStatus.Dangerous: return Risk.Elevated;
                case ModStatus.Suspicious: return Risk.Attention;
                default: return Risk.None;
            }
        }

        public static List<string> RulesOf(IEnumerable<Finding> findings)
        {
            var serious = (findings ?? new Finding[0]).Where(f => f != null && f.Severity != Severity.Info).ToList();
            var rules = serious.OrderByDescending(f => f.Severity).Select(f => f.RuleId).Distinct().ToList();
            if (Downloads.Expected(serious))
                rules.Insert(rules.IndexOf("net") + 1, "download");
            return rules;
        }

        public SeenMod Find(string id) => Seen.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));

        public bool Look(string id, string version, ModVerdict verdict, string scanner)
        {
            if (verdict?.Hash == null)
                return false;
            var rules = RulesOf(verdict.Findings);
            bool partial = verdict.Status == ModStatus.FromSite || verdict.Status == ModStatus.Trusted || verdict.Status == ModStatus.Blocked;
            var seen = Find(id);
            if (seen == null)
            {
                if (Seen.Count >= MostSeen)
                    Seen.RemoveRange(0, Seen.Count - MostSeen + 1);
                Seen.Add(new SeenMod { Id = id, Version = version, Hash = verdict.Hash, Scanner = scanner, Partial = partial, Rules = rules });
                return true;
            }
            if (seen.Hash == verdict.Hash)
            {
                bool fresh = seen.Scanner != scanner;
                if (!fresh && rules.All(seen.Rules.Contains) && (partial || !seen.Partial))
                    return false;
                seen.Partial = partial && (fresh || seen.Partial);
                seen.Rules = partial && !fresh ? seen.Rules.Union(rules).ToList() : rules;
                seen.Scanner = scanner;
                return true;
            }
            var added = seen.Partial || seen.Scanner != scanner ? new List<string>() : rules.Except(seen.Rules).ToList();
            seen.Added = added.Count > 0 ? added : null;
            seen.From = added.Count > 0 ? seen.Version : null;
            seen.Version = version;
            seen.Hash = verdict.Hash;
            seen.Scanner = scanner;
            seen.Partial = partial;
            seen.Rules = rules;
            return true;
        }

        public bool Allowed(DateTime time, ICollection<string> trusted)
        {
            var now = KeptOff.Where(trusted.Contains).Distinct().ToList();
            foreach (string hash in now)
                Note(time, Trust, Notes.LastOrDefault(n => n.Hash == hash)?.Mod, null, hash);
            return KeptOff.RemoveAll(now.Contains) > 0;
        }

        public bool Note(DateTime time, string kind, string mod, string detail, string hash)
        {
            if ((kind == Held || kind == Threat || kind == Tampered || kind == LoaderFound) && Notes.Any(n => n.Kind == kind && n.Hash == hash && n.Mod == mod))
                return false;
            Notes.Add(new SecurityNote { Time = time, Kind = kind, Mod = mod, Detail = detail, Hash = hash });
            if (Notes.Count > MostNotes)
                Notes.RemoveRange(0, Notes.Count - MostNotes);
            return true;
        }
    }
}
