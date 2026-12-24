using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeSwitcher.Core
{
    public sealed class ModRef
    {
        public string Name;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string Author;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string Version;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string Workshop;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string Slug;

        [JsonIgnore]
        public string Page => !string.IsNullOrEmpty(Workshop) ? "https://steamcommunity.com/sharedfiles/filedetails/?id=" + Workshop
            : !string.IsNullOrEmpty(Slug) ? "https://deswitchstudio.com/mod/" + Slug : null;

        internal bool SameName(ModRef other) => string.Equals((Name ?? "").Trim(), (other.Name ?? "").Trim(), StringComparison.OrdinalIgnoreCase);

        internal bool SameAuthor(ModRef other) => string.IsNullOrWhiteSpace(Author) || string.IsNullOrWhiteSpace(other.Author)
            || string.Equals(Author.Trim(), other.Author.Trim(), StringComparison.OrdinalIgnoreCase);

        internal bool SameId(ModRef other) => !string.IsNullOrEmpty(Workshop) && Workshop == other.Workshop
            || !string.IsNullOrEmpty(Slug) && string.Equals(Slug, other.Slug, StringComparison.OrdinalIgnoreCase);
    }

    public sealed class PackLine
    {
        public ModRef Wanted;
        public int Index;
        public bool OtherVersion;
        public bool Missing => Index < 0;
    }

    public sealed class ModProfile
    {
        public string Id;
        public string Name;
        public List<ModRef> Mods = new List<ModRef>();
    }

    public sealed class ModsBook
    {
        public List<ModProfile> Profiles = new List<ModProfile>();
        public List<ModRef> Before;
        public string Sort;
        public bool Reverse;
        public bool HideAds;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public List<ModRef> AdsFrom;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public List<string> AdsSeen;

        private const int MostSeen = 1000;

        public bool FirstAd(string stamp)
        {
            if (AdsSeen == null)
                AdsSeen = new List<string>();
            if (AdsSeen.Contains(stamp))
                return false;
            AdsSeen.Add(stamp);
            if (AdsSeen.Count > MostSeen)
                AdsSeen.RemoveRange(0, AdsSeen.Count - MostSeen);
            return true;
        }

        public ModsBook Clean()
        {
            Profiles = (Profiles ?? new List<ModProfile>()).Where(p => p != null && !string.IsNullOrWhiteSpace(p.Id)).GroupBy(p => p.Id).Select(g => g.First()).ToList();
            foreach (var profile in Profiles)
            {
                profile.Mods = ModPack.Tidy(profile.Mods);
                if (string.IsNullOrWhiteSpace(profile.Name))
                    profile.Name = "?";
            }
            if (Before != null)
                Before = ModPack.Tidy(Before);
            if (AdsFrom != null)
                AdsFrom = ModPack.Tidy(AdsFrom);
            if (AdsSeen != null)
                AdsSeen = AdsSeen.Where(s => !string.IsNullOrEmpty(s) && s.Length <= 40).Distinct().ToList();
            return this;
        }

        public ModProfile Add(string name, IEnumerable<ModRef> mods)
        {
            var profile = new ModProfile { Id = Guid.NewGuid().ToString("N").Substring(0, 12), Name = Free(name), Mods = ModPack.Tidy(mods) };
            Profiles.Add(profile);
            return profile;
        }

        public bool NameTaken(string name, ModProfile except) =>
            Profiles.Any(p => p != except && string.Equals(p.Name, (name ?? "").Trim(), StringComparison.CurrentCultureIgnoreCase));

        public string Free(string name)
        {
            name = (name ?? "").Trim();
            if (name.Length > 40)
                name = name.Substring(0, 40).Trim();
            if (name == "")
                name = "Mods";
            string free = name;
            for (int n = 2; NameTaken(free, null); n++)
                free = name + " " + n;
            return free;
        }
    }

    public static class ModPack
    {
        private const string Mark = "DSW1-", Plain = "DSW0-";
        private const int MostMods = 2000, MostText = 200, MostBytes = 4 * 1024 * 1024;

        public static List<ModRef> Tidy(IEnumerable<ModRef> mods) =>
            (mods ?? new ModRef[0]).Where(m => m != null && !string.IsNullOrWhiteSpace(m.Name)).Take(MostMods).Select(m => new ModRef
            {
                Name = Short(m.Name),
                Author = Short(m.Author),
                Version = Short(m.Version),
                Workshop = m.Workshop != null && m.Workshop.Length <= 20 && m.Workshop.Length > 0 && m.Workshop.All(c => c >= '0' && c <= '9') ? m.Workshop : null,
                Slug = m.Slug != null && m.Slug.Length <= 80 && m.Slug.Length > 0 && m.Slug.All(c => c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '-') ? m.Slug : null
            }).ToList();

        public static bool Same(ModRef a, ModRef b) => a.SameId(b) || a.SameName(b) && a.SameAuthor(b);

        private static string Short(string text)
        {
            text = text == null ? "" : new string(text.Where(c => !char.IsControl(c)).ToArray()).Trim();
            return text == "" ? null : text.Length > MostText ? text.Substring(0, MostText) : text;
        }

        public static int Find(ModRef wanted, IReadOnlyList<ModRef> installed) => Find(wanted, installed, null);

        private static int Find(ModRef wanted, IReadOnlyList<ModRef> installed, HashSet<int> taken)
        {
            int best = -1, rank = 0;
            for (int i = 0; i < installed.Count; i++)
            {
                if (taken != null && taken.Contains(i))
                    continue;
                var mod = installed[i];
                bool name = wanted.SameName(mod);
                int own = wanted.SameId(mod) ? name ? 6 : 4 : name && wanted.SameAuthor(mod) ? 2 : 0;
                if (own > 0 && !string.IsNullOrWhiteSpace(wanted.Version) && string.Equals(wanted.Version.Trim(), mod.Version?.Trim(), StringComparison.OrdinalIgnoreCase))
                    own++;
                if (own <= rank)
                    continue;
                best = i;
                rank = own;
            }
            return best;
        }

        public static List<PackLine> Compare(IEnumerable<ModRef> wanted, IReadOnlyList<ModRef> installed)
        {
            var taken = new HashSet<int>();
            return wanted.Select(w =>
            {
                int at = Find(w, installed, taken);
                if (at < 0)
                    at = Find(w, installed);
                taken.Add(at);
                return Line(w, installed, at);
            }).ToList();
        }

        private static PackLine Line(ModRef w, IReadOnlyList<ModRef> installed, int at)
        {
            return new PackLine
            {
                Wanted = w,
                Index = at,
                OtherVersion = at >= 0 && !string.IsNullOrWhiteSpace(w.Version) && !string.IsNullOrWhiteSpace(installed[at].Version)
                    && !string.Equals(w.Version.Trim(), installed[at].Version.Trim(), StringComparison.OrdinalIgnoreCase)
            };
        }

        public static string ToJson(ModProfile profile) => JsonConvert.SerializeObject(Body(profile), Formatting.Indented);

        private static object Body(ModProfile profile) => new { format = "deswitcher-mods", name = profile.Name, mods = Tidy(profile.Mods) };

        public static string ToCode(ModProfile profile)
        {
            byte[] raw = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(Body(profile)));
            try
            {
                using (var ms = new MemoryStream())
                {
                    using (var deflate = new DeflateStream(ms, CompressionMode.Compress, true))
                        deflate.Write(raw, 0, raw.Length);
                    return Mark + Convert.ToBase64String(ms.ToArray());
                }
            }
            catch (Exception e) when (e is DllNotFoundException || e is TypeInitializationException || e is EntryPointNotFoundException)
            {
                return Plain + Convert.ToBase64String(raw);
            }
        }

        public static ModProfile Read(string text)
        {
            text = (text ?? "").Trim().Trim('`').Trim();
            if (text.Length == 0 || text.Length > MostBytes)
                return null;
            try
            {
                if (text.StartsWith(Mark, StringComparison.OrdinalIgnoreCase))
                    text = Unpack(Convert.FromBase64String(Solid(text.Substring(Mark.Length))));
                else if (text.StartsWith(Plain, StringComparison.OrdinalIgnoreCase))
                    text = Encoding.UTF8.GetString(Convert.FromBase64String(Solid(text.Substring(Plain.Length))));
                var body = JObject.Parse(text.TrimStart('\uFEFF'));
                if ((string)body["format"] != "deswitcher-mods" || !(body["mods"] is JArray mods))
                    return null;
                return new ModProfile { Name = Short(ModText.Of(body["name"])) ?? "Mods", Mods = Tidy(mods.OfType<JObject>().Select(m => new ModRef
                {
                    Name = ModText.Of(m["Name"]),
                    Author = ModText.Of(m["Author"]),
                    Version = ModText.Of(m["Version"]),
                    Workshop = ModText.Of(m["Workshop"]),
                    Slug = ModText.Of(m["Slug"])
                })) };
            }
            catch (Exception e) when (e is JsonException || e is FormatException || e is InvalidDataException || e is ArgumentException || e is IOException)
            {
                return null;
            }
        }

        private static string Solid(string text) => new string(text.Where(c => !char.IsWhiteSpace(c)).ToArray());

        private static string Unpack(byte[] data)
        {
            using (var source = new DeflateStream(new MemoryStream(data), CompressionMode.Decompress))
            using (var result = new MemoryStream())
            {
                var buffer = new byte[8192];
                int read;
                while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
                {
                    result.Write(buffer, 0, read);
                    if (result.Length > MostBytes)
                        throw new InvalidDataException("the mod list is too large");
                }
                return Encoding.UTF8.GetString(result.ToArray());
            }
        }
    }

    public enum ListStyle
    {
        Names,
        Authors,
        Versions,
        Links,
        Video
    }

    public static class ModListText
    {
        public static string Build(IEnumerable<ModRef> mods, ListStyle style)
        {
            var lines = mods.Where(m => m != null).Select(m => Line(m, style)).ToList();
            if (style == ListStyle.Video)
                lines.Insert(0, "Mods used in this video:");
            return string.Join("\r\n", lines);
        }

        private static string Line(ModRef mod, ListStyle style)
        {
            string name = Plain(mod.Name), author = Plain(mod.Author), by = author == "" ? name : name + " - " + author;
            switch (style)
            {
                case ListStyle.Names: return name;
                case ListStyle.Versions: return string.IsNullOrWhiteSpace(mod.Version) ? by : by + " (" + Plain(mod.Version) + ")";
                case ListStyle.Links: return mod.Page == null ? by : by + ": " + mod.Page;
                case ListStyle.Video: return (mod.Page == null ? by : by + "\r\n" + mod.Page).Replace("<", "").Replace(">", "");
                default: return by;
            }
        }

        public static string Plain(string text)
        {
            if (string.IsNullOrEmpty(text))
                return "";
            text = System.Text.RegularExpressions.Regex.Replace(text, @"</?(color|b|i|u|s|size|alpha|material|sprite|mark|sub|sup|align|font|gradient|rotate|style|noparse|#[0-9a-fA-F]{3,8})\b?[^<>]{0,60}>", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ").Trim();
        }
    }

    public static class VersionText
    {
        public static int? Compare(string a, string b)
        {
            var x = Parse(a);
            var y = Parse(b);
            return x == null || y == null ? (int?)null : Math.Sign(x.CompareTo(y));
        }

        private static Version Parse(string text)
        {
            text = (text ?? "").Trim().TrimStart('v', 'V').Trim();
            if (text.Length > 0 && text.All(char.IsDigit))
                text += ".0";
            return Version.TryParse(text, out var v) ? new Version(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision)) : null;
        }
    }
}
