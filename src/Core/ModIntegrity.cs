using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace DeSwitcher.Core
{
    public enum IntegrityStatus
    {
        NotProtected,
        Genuine,
        Tampered
    }

    public static class ModIntegrity
    {
        private const int FewFiles = 4;
        private const string Lookalikes = "\u0430\u0435\u043e\u0440\u0441\u0443\u0445\u043a\u043c\u0442\u0432\u043d\u0456\u0455\u0458";
        private const string Latin = "aeopcyxkmtbhisj";
        private static readonly HashSet<string> Media = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".wav", ".ogg", ".mp3" };

        private static string SlugOf(string folder, string name, string licence, ProtectedMods mods)
        {
            string plain = Plain(name);
            if (plain.Length > 0)
                foreach (var pair in mods.Names)
                    if (Plain(pair.Key) == plain)
                        return pair.Value;
            if (File.Exists(licence))
            {
                string claimed = File.ReadLines(licence).FirstOrDefault()?.Trim();
                if (mods.Names.ContainsValue(claimed))
                    return claimed;
            }
            return mods.Prints.Count == 0 ? null : SlugByFiles(folder, mods);
        }

        private static string SlugByFiles(string folder, ProtectedMods mods)
        {
            var own = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var sizes = new HashSet<string>(mods.Prints.Values.SelectMany(p => p).Select(p => p.Split(':')[0]), StringComparer.Ordinal);
            foreach (string file in SafeDir.EnumerateFiles(folder, "*").Where(f => Media.Contains(Path.GetExtension(f))))
                try
                {
                    string size = new FileInfo(file).Length.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    if (!sizes.Contains(size))
                        continue;
                    using (var sha = SHA256.Create())
                    using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        own.Add(size + ":" + ModHash.ToHex(sha.ComputeHash(stream)));
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                }
            foreach (var pair in mods.Prints)
                if (pair.Value.Count >= FewFiles && pair.Value.Count(own.Contains) * 2 >= pair.Value.Count)
                    return pair.Key;
            return null;
        }

        private static string Plain(string name)
        {
            var text = new StringBuilder();
            foreach (char c in (name ?? "").Normalize(NormalizationForm.FormKC).ToLowerInvariant())
            {
                int at = Lookalikes.IndexOf(c);
                if (char.IsLetterOrDigit(c))
                    text.Append(at < 0 ? c : Latin[at]);
            }
            return text.ToString();
        }

        public static IntegrityStatus Check(string modFolder, string modName, string hash, GuardLists lists)
        {
            try
            {
                if (lists == null || lists.Protected == null || lists.Protected.Names.Count == 0)
                    return IntegrityStatus.NotProtected;

                string licPath = Path.Combine(Path.Combine(modFolder, "deSwitcher"), "mod.lic");
                string slug = SlugOf(modFolder, modName, licPath, lists.Protected);
                if (slug == null)
                    return IntegrityStatus.NotProtected;

                string key = lists.Protected.LicenceModulusB64;
                if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(hash))
                    return IntegrityStatus.NotProtected;

                if (!File.Exists(licPath))
                    return IntegrityStatus.Tampered;

                string[] lines = File.ReadAllLines(licPath);
                if (lines.Length < 3)
                    return IntegrityStatus.Tampered;

                if (!string.Equals(lines[0].Trim(), slug, StringComparison.Ordinal))
                    return IntegrityStatus.Tampered;

                byte[] message = Encoding.UTF8.GetBytes(hash + "|" + slug);
                return Signature.VerifyModulus(message, lines[2].Trim(), key)
                    ? IntegrityStatus.Genuine
                    : IntegrityStatus.Tampered;
            }
            catch
            {
                return IntegrityStatus.Tampered;
            }
        }
    }
}
