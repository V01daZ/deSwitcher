using System;
using System.Text.RegularExpressions;

namespace DeSwitcher.Core
{
    public static class ModTargetVersion
    {
        public const string Unknown = "1.27";

        private static readonly Version LastOldLayout = new Version(1, 28, 66);

        private static readonly Regex Valid = new Regex(@"^\s*\d{1,4}(\.\d{1,4}){1,3}\s*$", RegexOptions.CultureInvariant);
        private static readonly Regex LegacyPreview = new Regex(@"^\s*1\.(?!28)\d{1,2}(\.\d{1,4}){0,2}\s*(preview|beta)\s*\d{0,4}\s*$",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        private static readonly Regex Embedded = new Regex(@"(?<![\d.])1\.\d{1,4}(\.\d{1,4})?", RegexOptions.CultureInvariant);

        public static string Normalize(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return Unknown;
            if (Valid.IsMatch(text) || LegacyPreview.IsMatch(text))
                return text.Trim();
            var match = Embedded.Match(text);
            return match.Success ? match.Value : Unknown;
        }

        public static bool UsesOldLayout(string text)
        {
            return !Version.TryParse(Normalize(text), out var version) || version <= LastOldLayout;
        }
    }
}
