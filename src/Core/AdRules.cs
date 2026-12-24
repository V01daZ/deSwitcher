using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace DeSwitcher.Core
{
    public sealed class AdButton
    {
        public readonly List<string> Links = new List<string>();
        public bool Opens;
        public bool Unknown;
        public bool State;
        public bool Windows;
    }

    public static class AdRules
    {
        private static readonly string[] Communities =
        {
            "discord.gg", "dsc.gg", "patreon.com", "boosty.to", "ko-fi.com", "buymeacoffee.com", "paypal.me", "donationalerts.com", "donate.stream", "donatepay.ru",
            "t.me", "telegram.me", "vk.com", "vk.me", "twitch.tv", "tiktok.com", "instagram.com", "twitter.com", "x.com", "gofundme.com", "subscribestar.com"
        };

        private static readonly Regex Matters = new Regex(
            @"\berror|\bcrash|\bwarning|\bcorrupt|\bincompatib|\boutdated|out of date|\bplease (update|install|restart|reinstall)|update (is )?(available|required|needed)|\brequire|\bmissing\b|\bdependenc|\bnot installed|\b(activation|licen[cs]e|access) ?(key|code)?\b|\benter (your|the|a) |\bunlock|\bkey\b|\bagree|\bterms\b|\bdelete|\bepileps|\bflashing"
            + "|ошибк|предупрежд|несовместим|устарел|обновите|установите|переустанов|требует|не установлен|не хватает|зависимост|ключ|активац|лиценз|введите|разблокир|соглас|услови|удал|эпилепс",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static bool IsLink(string text) =>
            text != null && (text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || text.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) && Uri.TryCreate(text, UriKind.Absolute, out _);

        public static bool IsVideo(string link)
        {
            if (!IsLink(link))
                return false;
            var uri = new Uri(link);
            string host = uri.Host.ToLowerInvariant(), path = uri.AbsolutePath.ToLowerInvariant();
            bool On(string site) => host == site || host.EndsWith("." + site, StringComparison.Ordinal);
            bool In(params string[] parts) => parts.Any(p => path.StartsWith("/" + p, StringComparison.Ordinal));
            if (On("youtu.be") || On("vkvideo.ru") || host == "clips.twitch.tv")
                return path.Length > 1;
            if (On("youtube.com"))
                return In("watch", "shorts/", "live/", "playlist", "embed/", "clip/");
            if (On("vk.com"))
                return In("video", "clip");
            if (On("twitch.tv"))
                return In("videos/") || path.Contains("/clip/");
            if (On("tiktok.com"))
                return path.Contains("/video/");
            if (On("instagram.com"))
                return In("reel/", "p/");
            return (On("rutube.ru") || On("vimeo.com") || On("dailymotion.com") || On("bilibili.com")) && path.Length > 1;
        }

        public static bool IsPromo(string link)
        {
            if (!IsLink(link) || IsVideo(link))
                return false;
            var uri = new Uri(link);
            string host = uri.Host.ToLowerInvariant(), path = uri.AbsolutePath.ToLowerInvariant();
            bool On(string site) => host == site || host.EndsWith("." + site, StringComparison.Ordinal);
            if (Communities.Any(On))
                return true;
            if (On("discord.com") || On("discordapp.com"))
                return path.StartsWith("/invite", StringComparison.Ordinal);
            if (On("youtube.com"))
                return path.StartsWith("/@", StringComparison.Ordinal) || path.StartsWith("/channel/", StringComparison.Ordinal) || path.StartsWith("/c/", StringComparison.Ordinal) || path.StartsWith("/user/", StringComparison.Ordinal);
            if (On("paypal.com"))
                return path.Contains("donate") || path.StartsWith("/paypalme", StringComparison.Ordinal);
            return path.Split('/').Any(p => p == "donate" || p == "donation" || p == "donations");
        }

        public static bool IsImportant(string text) => text != null && Matters.IsMatch(Regex.Replace(text, "<[^>]*>", " "));

        public static bool IsAd(string text, ICollection<AdButton> buttons, bool asked)
        {
            if (asked || buttons.Any(b => b.Unknown))
                return false;
            var links = buttons.Where(b => b.Opens).SelectMany(b => b.Links).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (links.Count == 0 || !links.All(IsPromo))
                return false;
            var rest = buttons.Where(b => !b.Opens).ToList();
            if (rest.Count > 1 && rest.Any(b => b.State))
                return false;
            return !IsImportant(text);
        }

        public static string Stamp(string mod, IEnumerable<string> links)
        {
            var places = links.Where(IsLink).Select(l => new Uri(l)).Select(u => u.Host.ToLowerInvariant() + u.AbsolutePath.TrimEnd('/')).Distinct(StringComparer.Ordinal).OrderBy(p => p, StringComparer.Ordinal);
            using (var sha = SHA256.Create())
                return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes((mod ?? "").Trim().ToLowerInvariant() + "\n" + string.Join("\n", places))).Take(8).Select(b => b.ToString("x2")));
        }
    }
}
