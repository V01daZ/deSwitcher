using System;
using System.IO;
using System.Linq;
using System.Text;

namespace DeSwitcher.Core
{
    public static class ModPrint
    {
        public static string Compute(string modFolder)
        {
            string root = Path.GetFullPath(modFolder);
            var files = SafeDir.EnumerateFiles(root, "*")
                .Select(f => new { Full = f, Rel = f.Substring(root.Length).Replace('\\', '/').TrimStart('/').ToLowerInvariant() })
                .Where(f => f.Rel != "mod.json" && !ModHash.IsExcluded(f.Rel))
                .OrderBy(f => f.Rel, StringComparer.Ordinal);
            using (var total = new Sha256Stream())
            {
                foreach (var f in files)
                {
                    string value;
                    if (f.Rel.EndsWith(".cs", StringComparison.Ordinal) || f.Rel.EndsWith(".dll", StringComparison.Ordinal))
                    {
                        using (var one = new Sha256Stream())
                        using (var stream = File.OpenRead(f.Full))
                        {
                            one.AppendFile(stream);
                            value = ModHash.ToHex(one.Finish());
                        }
                    }
                    else
                    {
                        value = new FileInfo(f.Full).Length.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    }
                    total.Append(Encoding.UTF8.GetBytes(f.Rel + "\n" + value + "\n"));
                }
                return ModHash.ToHex(total.Finish());
            }
        }
    }
}
