using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using DeSwitcher.Boot;
using DeSwitcher.Core;

namespace DeSwitcher.Setup
{
    internal sealed class Package
    {
        private const string Header = "deSwitcher update ";
        public const string Proxy = "version.dll";
        public const string SecondProxy = "winhttp.dll";
        public const string Config = "doorstop_config.ini";

        public Version Version { get; private set; }
        public Dictionary<string, string> Hashes { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public List<string> Names { get; } = new List<string>();

        public static Package Open()
        {
            try
            {
                using (var zip = Zip())
                {
                    if (zip == null)
                        return null;
                    byte[] list = Read(zip, "files.txt");
                    byte[] signature = Read(zip, "files.txt.sig");
                    if (list == null || signature == null || !Signature.Verify(list, Encoding.UTF8.GetString(signature), UpdateKey.PublicXml))
                        return null;
                    string[] lines = Encoding.UTF8.GetString(list).Replace("\r", "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    if (lines.Length < 2 || !lines[0].StartsWith(Header, StringComparison.Ordinal) || !Version.TryParse(lines[0].Substring(Header.Length).Trim(), out var version))
                        return null;
                    var package = new Package { Version = version };
                    for (int i = 1; i < lines.Length; i++)
                    {
                        string name = lines[i].IndexOf(' ') == 64 ? lines[i].Substring(65) : null;
                        if (!IsSafe(name))
                            return null;
                        name = name.Replace('/', Path.DirectorySeparatorChar);
                        package.Hashes[name] = lines[i].Substring(0, 64);
                        package.Names.Add(name);
                    }
                    package.Names.Add(Proxy);
                    package.Names.Add(Config);
                    return package;
                }
            }
            catch (InvalidDataException)
            {
                return null;
            }
        }

        public string Extract(string dir)
        {
            using (var zip = Zip())
                foreach (var file in Hashes)
                {
                    string target = Path.Combine(dir, file.Key);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    byte[] data = Read(zip, file.Key.Replace(Path.DirectorySeparatorChar, '/'));
                    if (data == null || !Same(data, file.Value))
                        throw new InvalidDataException(file.Key);
                    File.WriteAllBytes(target, data);
                }
            File.WriteAllText(Path.Combine(dir, "version.txt"), Version.ToString());
            return FirstBad(dir);
        }

        public string FirstBad(string dir)
        {
            foreach (var file in Hashes)
                if (!Matches(Path.Combine(dir, file.Key), file.Value))
                    return file.Key;
            return null;
        }

        public static bool Matches(string file, string hash)
        {
            if (!File.Exists(file))
                return false;
            return Same(File.ReadAllBytes(file), hash);
        }

        private static bool Same(byte[] data, string hash)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").Equals(hash, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsSafe(string name) =>
            !string.IsNullOrWhiteSpace(name) && name.IndexOf(':') < 0 && !Path.IsPathRooted(name)
            && Array.IndexOf(name.Split('/', '\\'), "..") < 0;

        private static ZipArchive Zip()
        {
            var stream = typeof(Package).Assembly.GetManifestResourceStream("payload.zip");
            return stream == null ? null : new ZipArchive(stream, ZipArchiveMode.Read);
        }

        private static byte[] Read(ZipArchive zip, string name)
        {
            var entry = zip.GetEntry(name);
            if (entry == null)
                return null;
            using (var source = entry.Open())
            using (var memory = new MemoryStream())
            {
                source.CopyTo(memory);
                return memory.ToArray();
            }
        }
    }
}
