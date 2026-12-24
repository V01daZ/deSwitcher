using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace DeSwitcher.Core
{
    public sealed class Phrases
    {
        private const int MostCached = 4000, LongestText = 6000, MostLines = 80, LongestBlock = 12;
        private static readonly Regex Hole = new Regex(@"\{([a-z]+|\d)([#!]?)\}|%(MB\d|M0|[ADEFQR])(?![A-Za-z])", RegexOptions.CultureInvariant);

        private sealed class Pattern
        {
            public string[] Parts;
            public string[] Names;
            public char[] Kinds;
            public string Result;
            public int Weight;
        }

        private readonly Dictionary<string, string> exact = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly List<Pattern> patterns = new List<Pattern>();
        private readonly Dictionary<string, string> cache = new Dictionary<string, string>(StringComparer.Ordinal);

        public int Count => exact.Count;

        public Phrases(TextReader source)
        {
            string line;
            while ((line = source.ReadLine()) != null)
            {
                int tab = line.IndexOf('\t');
                if (tab <= 0)
                    continue;
                string from = Plain(line.Substring(0, tab)), to = Plain(line.Substring(tab + 1));
                exact[from] = to;
                var pattern = Read(from, to);
                if (pattern != null)
                    patterns.Add(pattern);
            }
            patterns.Sort((a, b) => b.Weight.CompareTo(a.Weight));
        }

        private static string Plain(string text)
        {
            if (text.IndexOf('\\') < 0)
                return text;
            var plain = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] != '\\' || i + 1 == text.Length)
                {
                    plain.Append(text[i]);
                    continue;
                }
                char next = text[++i];
                plain.Append(next == 'n' ? '\n' : next == 't' ? '\t' : next);
            }
            return plain.ToString();
        }

        private static string Name(Match hole) => hole.Groups[1].Success ? hole.Groups[1].Value : hole.Value;

        private static Pattern Read(string from, string to)
        {
            var holes = Hole.Matches(from).Cast<Match>().ToList();
            if (holes.Count == 0)
                return null;
            var parts = new List<string>();
            int at = 0;
            foreach (var hole in holes)
            {
                parts.Add(from.Substring(at, hole.Index - at));
                at = hole.Index + hole.Length;
            }
            parts.Add(from.Substring(at));
            int weight = parts.Sum(p => p.Count(char.IsLetterOrDigit));
            return weight == 0 && parts.All(p => p.Trim().Length == 0) ? null : new Pattern
            {
                Parts = parts.ToArray(),
                Names = holes.Select(Name).ToArray(),
                Kinds = holes.Select(h => h.Groups[2].Length > 0 ? h.Groups[2].Value[0] : ' ').ToArray(),
                Result = to,
                Weight = weight
            };
        }

        public string Find(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Length > LongestText)
                return null;
            if (cache.TryGetValue(text, out string known))
                return known;
            if (cache.Count >= MostCached)
                cache.Clear();
            string found = HasLetter(text) ? Search(text) : null;
            cache[text] = found == text ? null : found;
            return cache[text];
        }

        private static bool HasLetter(string text)
        {
            foreach (char c in text)
                if (c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z')
                    return true;
            return false;
        }

        private string Search(string text)
        {
            string even = text.Replace("\r\n", "\n");
            return Whole(even, 0) ?? Blocks(even);
        }

        private string Blocks(string text)
        {
            if (text.IndexOf('\n') < 0)
                return null;
            var lines = text.Split('\n');
            if (lines.Length > MostLines)
                return null;
            var result = new List<string>();
            bool any = false;
            for (int i = 0; i < lines.Length;)
            {
                string found = null;
                int end = Math.Min(lines.Length, i + LongestBlock);
                if (lines[i].Trim().Length > 0)
                    for (; end > i; end--)
                        if (lines[end - 1].Trim().Length > 0 && (found = Whole(string.Join("\n", lines, i, end - i), 0)) != null)
                            break;
                any |= found != null;
                result.Add(found ?? lines[i]);
                i = found != null ? end : i + 1;
            }
            return any ? string.Join("\n", result) : null;
        }

        private string Whole(string text, int depth)
        {
            int start = 0, end = text.Length;
            while (start < end && Blank(text[start]))
                start++;
            while (end > start && Blank(text[end - 1]))
                end--;
            if (start == end)
                return null;
            string core = text.Substring(start, end - start);
            string found = Core(core, depth);
            return found == null ? null : text.Substring(0, start) + found + text.Substring(end);
        }

        private static bool Blank(char c) => char.IsWhiteSpace(c) || c == '\u200B';

        private string Core(string text, int depth)
        {
            if (exact.TryGetValue(text, out string found))
                return found;
            if (text[text.Length - 1] == '.' && exact.TryGetValue(text.Substring(0, text.Length - 1), out found))
                return Ended(found) ? found : found + ".";
            if (depth > 3)
                return null;
            return Stripped(text, depth) ?? (text.Length <= 400 ? Matched(text, depth) : null);
        }

        private string Stripped(string text, int depth)
        {
            int start = 0, end = text.Length;
            while (start < end && text[start] == '<')
            {
                int close = text.IndexOf('>', start);
                if (close < 0)
                    break;
                start = close + 1;
            }
            while (end > start && text[end - 1] == '>')
            {
                int open = text.LastIndexOf('<', end - 1);
                if (open < start)
                    break;
                end = open;
            }
            if (start >= end || start == 0 && end == text.Length)
                return null;
            string inside = Whole(text.Substring(start, end - start), depth + 1);
            return inside == null ? null : text.Substring(0, start) + inside + text.Substring(end);
        }

        private static bool Ended(string text) => text.Length > 0 && ".!?:>".IndexOf(text[text.Length - 1]) >= 0;

        private string Matched(string text, int depth)
        {
            foreach (var pattern in patterns)
            {
                var parts = pattern.Parts;
                string last = parts[parts.Length - 1];
                if (!text.StartsWith(parts[0], StringComparison.Ordinal) || !text.EndsWith(last, StringComparison.Ordinal))
                    continue;
                var values = Take(text, parts);
                if (values != null && Fill(pattern, values, depth) is string found)
                    return found;
            }
            return null;
        }

        private static string[] Take(string text, string[] parts)
        {
            var values = new string[parts.Length - 1];
            int at = parts[0].Length, stop = text.Length - parts[parts.Length - 1].Length;
            for (int i = 0; i < values.Length; i++)
            {
                int next = stop;
                if (i < values.Length - 1)
                {
                    if (at + 1 > stop)
                        return null;
                    next = text.IndexOf(parts[i + 1], at + 1, StringComparison.Ordinal);
                    if (next < 0 || next + parts[i + 1].Length > stop)
                        return null;
                }
                if (next <= at)
                    return null;
                values[i] = text.Substring(at, next - at);
                if (values[i].IndexOf('\n') >= 0)
                    return null;
                at = next + parts[i + 1].Length;
            }
            return values;
        }

        private string Fill(Pattern pattern, string[] values, int depth)
        {
            for (int i = 0; i < values.Length; i++)
            {
                if (pattern.Kinds[i] == '#')
                {
                    foreach (char c in values[i])
                        if (!char.IsDigit(c) && ".,-+\u221E \u00A0".IndexOf(c) < 0)
                            return null;
                    continue;
                }
                string own = Whole(values[i], depth + 2);
                if (own == null && pattern.Kinds[i] == '!')
                    return null;
                values[i] = own ?? values[i];
            }
            return Hole.Replace(pattern.Result, hole =>
            {
                int index = Array.IndexOf(pattern.Names, Name(hole));
                return index < 0 ? hole.Value : values[index];
            });
        }
    }
}
