using System;
using System.IO;
using System.Linq;
using System.Text;

namespace DeSwitcher.Core
{
    public static class ModHash
    {
        private static readonly string[] ExcludedDirs = { "bin", "obj", "logs" };
        private static readonly string[] ExcludedExtensions = { ".pdb", ".cache", ".log", ".cfg" };
        private static readonly string[] ExcludedNames = { "thumbs.db", "desktop.ini", ".ds_store" };
        private static readonly string[] ExcludedRelPaths = { "deswitcher/mod.lic" };

        public static string Compute(string modFolder) => Compute(modFolder, rel => true);

        public static string Code(string modFolder) => Compute(modFolder, ModSnapshot.Watched);

        private static string Compute(string modFolder, Func<string, bool> wanted)
        {
            string root = Path.GetFullPath(modFolder);
            var files = SafeDir.EnumerateFiles(root, "*")
                .Select(f => new { Full = f, Rel = Normalize(f.Substring(root.Length)) })
                .Where(f => !IsExcluded(f.Rel) && wanted(f.Rel))
                .OrderBy(f => f.Rel, StringComparer.Ordinal)
                .ToList();

            using (var sha = new Sha256Stream())
            {
                foreach (var f in files)
                {
                    sha.Append(Encoding.UTF8.GetBytes(f.Rel));
                    sha.Append(new byte[] { 0 });
                    if (f.Rel == "mod.json")
                    {
                        byte[] meta = CanonicalMeta(File.ReadAllBytes(f.Full));
                        sha.Append(Length(meta.Length));
                        sha.Append(meta);
                        continue;
                    }
                    using (var stream = new FileStream(f.Full, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan))
                    {
                        long length = stream.Length;
                        sha.Append(Length(length));
                        if (sha.AppendFile(stream) != length)
                            throw new IOException("file changed while reading: " + f.Rel);
                    }
                }
                return ToHex(sha.Finish());
            }
        }

        private static byte[] Length(long value)
        {
            byte[] bytes = BitConverter.GetBytes(value);
            if (!BitConverter.IsLittleEndian)
                Array.Reverse(bytes);
            return bytes;
        }

        public static bool IsExcluded(string relativePath)
        {
            string rel = Normalize(relativePath);
            if (ExcludedRelPaths.Contains(rel))
                return true;
            string[] parts = rel.Split('/');
            for (int i = 0; i < parts.Length - 1; i++)
                if (ExcludedDirs.Contains(parts[i]))
                    return true;
            string name = parts[parts.Length - 1];
            return ExcludedNames.Contains(name) || ExcludedExtensions.Any(e => name.EndsWith(e, StringComparison.Ordinal));
        }

        private static byte[] CanonicalMeta(byte[] raw)
        {
            try
            {
                var j = Newtonsoft.Json.Linq.JObject.Parse(Encoding.UTF8.GetString(raw).TrimStart('\uFEFF'));
                j.Remove("Active");
                foreach (var empty in j.Properties().Where(p => p.Value.Type == Newtonsoft.Json.Linq.JTokenType.Null).ToList())
                    empty.Remove();
                return Encoding.UTF8.GetBytes(j.ToString(Newtonsoft.Json.Formatting.None));
            }
            catch
            {
                return raw;
            }
        }

        internal static string ToHex(byte[] bytes)
        {
            var sb = new StringBuilder(bytes.Length * 2);
            foreach (byte b in bytes)
                sb.Append(b.ToString("x2"));
            return sb.ToString();
        }

        private static string Normalize(string path) =>
            path.Replace('\\', '/').TrimStart('/').ToLowerInvariant();
    }
}
