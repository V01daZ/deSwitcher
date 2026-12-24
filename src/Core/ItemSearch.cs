using System;
using System.Collections.Generic;
using System.Linq;

namespace DeSwitcher.Core
{
    public sealed class SearchEntry
    {
        public string Name;
        public string Category;
        public string Mod;
        public string Author;
        public string[] Tags;
        public bool Vanilla;
    }

    public sealed class ItemSearch
    {
        private static readonly string[] VanillaWords = { "vanilla", "ваниль", "ванильные" };
        private static readonly string[] FavoriteWords = { "favorites", "favourites", "избранное" };

        private readonly string[] texts, sources, mods;
        private readonly bool[] vanilla;

        public ItemSearch(IReadOnlyList<SearchEntry> entries)
        {
            texts = new string[entries.Count];
            sources = new string[entries.Count];
            mods = new string[entries.Count];
            vanilla = new bool[entries.Count];
            var known = new Dictionary<string, string>();
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                texts[i] = Plain(entry.Name + "\n" + entry.Category);
                vanilla[i] = entry.Vanilla;
                string source = entry.Vanilla ? "" : string.Join("\n", new[] { entry.Mod, entry.Author }.Concat(entry.Tags ?? new string[0]));
                if (!known.TryGetValue(source, out string plain))
                    known[source] = plain = Plain(source).Replace("\"", "");
                sources[i] = plain;
                mods[i] = entry.Vanilla ? "" : plain.Split('\n')[0].Trim();
            }
        }

        public static string Quote(string source) => "@\"" + (source ?? "").Replace("\"", "") + "\" ";

        private static string Plain(string text) => (text ?? "").Replace("\u200B", "").ToLowerInvariant().Replace('ё', 'е');

        private static bool Has(string text, string part) => text.IndexOf(part, StringComparison.Ordinal) >= 0;

        public bool[] Find(string query, Func<int, bool> favorite)
        {
            var found = new bool[texts.Length];
            string q = Plain(query).Trim();
            if (q.StartsWith("@", StringComparison.Ordinal))
            {
                Sourced(q.Substring(1).TrimStart(), favorite, found);
                return found;
            }
            bool any = false;
            for (int i = 0; i < found.Length; i++)
                any |= found[i] = Has(texts[i], q);
            if (any)
                return found;
            var words = Split(q);
            for (int i = 0; i < found.Length; i++)
                found[i] = words.All(w => Has(texts[i], w) || Has(sources[i], w));
            return found;
        }

        private static string[] Split(string text) => text.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);

        private void Sourced(string q, Func<int, bool> favorite, bool[] found)
        {
            Func<int, bool> from = i => true;
            string[] rest;
            if (q.StartsWith("\"", StringComparison.Ordinal))
            {
                int end = q.IndexOf('"', 1);
                string name = (end < 0 ? q.Substring(1) : q.Substring(1, end - 1)).Trim();
                rest = Split(end < 0 ? "" : q.Substring(end + 1));
                if (name.Length > 0 && mods.Contains(name))
                    from = i => mods[i] == name;
                else
                    from = i => !vanilla[i] && Has(sources[i], name);
            }
            else
            {
                var words = Split(q);
                rest = words.Skip(1).ToArray();
                if (words.Length == 0)
                    rest = words;
                else if (VanillaWords.Contains(words[0]))
                    from = i => vanilla[i];
                else if (FavoriteWords.Contains(words[0]))
                    from = favorite;
                else
                {
                    int taken = 0;
                    string name = null;
                    for (int n = words.Length; n > 0 && taken == 0; n--)
                    {
                        name = string.Join(" ", words.Take(n));
                        if (sources.Any(s => Has(s, name)))
                            taken = n;
                    }
                    rest = words.Skip(Math.Max(1, taken)).ToArray();
                    if (taken > 0)
                        from = i => Has(sources[i], name);
                    else if (VanillaWords.Any(w => w.StartsWith(words[0], StringComparison.Ordinal)))
                        from = i => vanilla[i];
                    else if (FavoriteWords.Any(w => w.StartsWith(words[0], StringComparison.Ordinal)))
                        from = favorite;
                    else
                        from = i => Has(texts[i], words[0]);
                }
            }
            for (int i = 0; i < found.Length; i++)
                found[i] = from(i) && rest.All(w => Has(texts[i], w));
        }
    }
}
