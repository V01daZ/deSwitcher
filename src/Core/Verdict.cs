using System.Collections.Generic;
using System.Linq;

namespace DeSwitcher.Core
{
    public enum ModStatus
    {
        FromSite,
        Clean,
        Trusted,
        Suspicious,
        Dangerous,
        Blocked,
        Tampered
    }

    public sealed class ModVerdict
    {
        public ModStatus Status;
        public string Hash;
        public string Plain;
        public string Code;
        public string CatalogSlug;
        public string Reason;
        public IReadOnlyList<Finding> Findings;

        public bool CanTrust => Status == ModStatus.Dangerous;
        public bool NeedsDecision => Status == ModStatus.Dangerous || Status == ModStatus.Blocked || Status == ModStatus.Tampered;
        public bool MayLoad => !NeedsDecision;
    }

    public static class Verdict
    {
        public static bool IsBlocked(string hash, string workshopId, string name, Blocklist block, out string reason)
        {
            reason = null;
            return hash != null && block.Hashes.TryGetValue(hash, out reason)
                || !string.IsNullOrEmpty(workshopId) && block.WorkshopIds.TryGetValue(workshopId, out reason)
                || !string.IsNullOrEmpty(name) && block.Names.TryGetValue(name.Trim(), out reason);
        }

        public static ModVerdict Evaluate(string hash, string workshopId, string name, IReadOnlyList<Finding> findings, GuardLists lists, GuardState state, string plainHash = null, System.Func<string> code = null)
        {
            var v = new ModVerdict { Hash = hash, Findings = findings ?? new Finding[0] };
            var block = lists.Blocklist;

            if (IsBlocked(hash, workshopId, name, block, out string reason) || IsBlocked(plainHash, null, null, block, out reason))
            {
                v.Status = ModStatus.Blocked;
                v.Reason = reason;
                return v;
            }

            if (hash != null && lists.Catalog.Mods.TryGetValue(hash, out string slug))
            {
                v.Status = ModStatus.FromSite;
                v.CatalogSlug = slug;
                return v;
            }

            if (hash != null && state.TrustedHashes.Contains(hash))
            {
                v.Status = ModStatus.Trusted;
                return v;
            }

            if (v.Findings.Any(f => f.Severity == Severity.Dangerous))
            {
                v.Code = code?.Invoke();
                v.Status = v.Code != null && state.TrustedHashes.Contains(v.Code) ? ModStatus.Trusted : ModStatus.Dangerous;
            }
            else if (v.Findings.Any(f => f.Severity == Severity.Suspicious))
                v.Status = ModStatus.Suspicious;
            else
                v.Status = ModStatus.Clean;
            return v;
        }
    }
}
