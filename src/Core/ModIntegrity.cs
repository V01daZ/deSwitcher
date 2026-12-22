using System;
using System.IO;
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
        public static IntegrityStatus Check(string modFolder, string modName, string hash, GuardLists lists)
        {
            try
            {
                if (lists == null || lists.Protected == null || lists.Protected.Names.Count == 0)
                    return IntegrityStatus.NotProtected;

                string name = (modName ?? "").Trim();
                if (name.Length == 0 || !lists.Protected.Names.TryGetValue(name, out string slug))
                    return IntegrityStatus.NotProtected;

                string key = lists.Protected.LicenceModulusB64;
                if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(hash))
                    return IntegrityStatus.NotProtected;

                string licPath = Path.Combine(Path.Combine(modFolder, "deSwitcher"), "mod.lic");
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
