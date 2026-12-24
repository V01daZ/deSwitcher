using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace DeSwitcher.Core
{
    public static class ReportText
    {
        private const RegexOptions Plain = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase;

        private static readonly KeyValuePair<Regex, string>[] Rules =
        {
            Rule(@"-----BEGIN [^-]+-----[\s\S]*?(-----END [^-]+-----|$)", "<key>"),
            Rule(@"https?://(?:\w+\.)?discord(?:app)?\.com/api/webhooks/\S+", "<webhook>"),
            Rule(@"\b(bearer|basic)\s+[A-Za-z0-9._~+/=-]{8,}", "$1 <hidden>"),
            Rule(@"(://)[^/\s:@]+:[^/\s@]+@", "$1<hidden>@"),
            Rule(@"\b([\w.-]*(?:token|secret|password|passwd|pwd|api[_-]?key|apikey|auth(?!or)|session(?:id)?|cookie|licen[cs]e|signature|credential)[\w.-]*[""']?\s*[:=]\s*[""']?)[^\s""'&;,<]+", "$1<hidden>"),
            Rule(@"\beyJ[\w-]{8,}\.[\w-]{8,}(?:\.[\w-]*)?", "<token>"),
            Rule(@"\b(?:gh[pousr]_|github_pat_|sk-|xox[abprs]-|AKIA|AIza)[\w-]{10,}", "<token>"),
            Rule(@"[\w.+-]+@[\w-]+(?:\.[\w-]+)+", "<email>"),
            Rule(@"\b7656119\d{10}\b", "<steam id>"),
            Rule(@"(?:\b[a-z]:[\\/]+(?:users|documents and settings)|(?<![\w.])/(?:home|users))[\\/]+[^\\/\r\n""'<>|:*?]+", "<user folder>"),
            Rule(@"(?<![\w.])(?:(?:25[0-5]|2[0-4]\d|1?\d?\d)\.){3}(?:25[0-5]|2[0-4]\d|1?\d?\d)(?![\w.])", "<ip>"),
            Rule(@"\b(?=[A-Za-z0-9_-]*\d)(?=[A-Za-z0-9_-]*[A-Za-z])[A-Za-z0-9_-]{40,}\b", "<long code>")
        };

        public static string Clean(string text, string user = null, string machine = null, IEnumerable<string> folders = null)
        {
            if (string.IsNullOrEmpty(text))
                return "";
            foreach (string folder in (folders ?? new string[0]).Where(f => f != null && f.Trim('\\', '/').Length > 3).OrderByDescending(f => f.Length))
            {
                string bare = folder.TrimEnd('\\', '/');
                foreach (string form in new[] { bare, bare.Replace('\\', '/'), bare.Replace("\\", "\\\\") }.Distinct())
                    text = Regex.Replace(text, Regex.Escape(form), "<user folder>", Plain);
            }
            foreach (var rule in Rules)
                text = rule.Key.Replace(text, rule.Value);
            foreach (string name in new[] { user, machine })
                if (name != null && name.Trim().Length > 1)
                    text = Regex.Replace(text, @"(?<![\p{L}\p{N}])" + Regex.Escape(name.Trim()) + @"(?![\p{L}\p{N}])", "<name>", Plain);
            return text;
        }

        private static KeyValuePair<Regex, string> Rule(string pattern, string with) => new KeyValuePair<Regex, string>(new Regex(pattern, Plain), with);
    }
}
