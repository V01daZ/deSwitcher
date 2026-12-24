using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeSwitcher.Core;
using DeSwitcher.Runtime;

namespace DeSwitcher.Modes
{
    internal static class Troubles
    {
        public static ModTrouble Of(ModCard card)
        {
            var report = card.Report;
            var loaded = card.Loaded;
            if (card.Held || card.Waiting || report != null && (report.Crashed || report.Problem != null))
                return null;
            if (report?.Error != null)
                return ModTroubles.Compile(report.Error, card.Info?.GameVersion, GameTypes.Has);
            if (loaded?.StartError != null)
                return ModTroubles.Start(loaded.StartError, card.Info?.GameVersion);
            if (loaded?.NoEntry == true)
                return new ModTrouble { Kind = TroubleKind.NoEntry, What = card.Info.EntryPoint };
            return card.Broken ? new ModTrouble { Kind = TroubleKind.Unknown } : null;
        }

        public static string Technical(ModCard card)
        {
            if (card.Report?.Error != null)
                return card.Report.Error.Trim();
            if (card.Loaded?.StartError != null)
                return card.Loaded.StartedIn + "\n" + card.Loaded.StartError;
            if (card.Loaded?.NoEntry == true)
                return "No Main in " + card.Info.EntryPoint;
            return card.Mod != null && card.Mod.HasErrors ? string.Join("\n", card.Mod.Errors) : "";
        }

        public static string ForAuthor(ModCard card)
        {
            var trouble = Of(card);
            string text = ModListText.Plain(card.Name) + (card.Info == null ? "" : " " + card.Info.Version + ", for " + card.Info.GameVersion) + "\n"
                + "deSwitcher " + Bootstrap.Version + ", People Playground " + Bootstrap.GameVersion + "\n"
                + (trouble == null ? "" : ModTroubles.Short(trouble.Kind, trouble.What, Bootstrap.Ru) + "\n") + "\n" + Technical(card);
            return ReportText.Clean(text, Environment.UserName, Environment.MachineName, new[] { Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) }).Replace("\r\n", "\n").Replace("\n", "\r\n");
        }

        public static List<ModCard> Cards()
        {
            var reports = ModReport.Snapshot().ToDictionary(r => r.Folder, StringComparer.OrdinalIgnoreCase);
            var cards = new List<ModCard>();
            foreach (var mod in ModLoaderRegistry.Mods.ToArray())
            {
                var info = mod.Info as CSharpModInfo;
                var loaded = info == null ? null : CSharpModLoader.Instance.Of(info);
                var card = new ModCard { Mod = mod, Info = info, Loaded = loaded, Name = mod.Info.Name ?? "", Author = string.Join(", ", mod.Info.Authors ?? new string[0]), Folder = info?.Folder ?? mod.File?.DirectoryName, On = mod.IsEnabled && loaded?.OffNext != true };
                if (card.Folder != null && reports.TryGetValue(card.Folder, out card.Report))
                    reports.Remove(card.Folder);
                cards.Add(card);
            }
            cards.AddRange(reports.Values.Select(r => new ModCard { Report = r, Name = r.Name ?? "", Folder = r.Folder }));
            return cards;
        }

        public static IEnumerable<string> Report()
        {
            var cards = Cards();
            var twins = ModTwins.All();
            yield return "Mods: " + cards.Count + ", on: " + cards.Count(c => c.On) + ", with errors: " + cards.Count(c => c.Broken || c.Stumbled) + ", waiting for a decision: " + cards.Count(c => c.Waiting)
                + ", load time: " + cards.Sum(c => c.On ? c.LoadMs : 0) + " ms";
            foreach (var card in cards.OrderByDescending(c => c.On).ThenBy(c => ModListText.Plain(c.Name), StringComparer.OrdinalIgnoreCase))
            {
                string state = card.Report == null ? "not checked" : card.Report.Problem ?? (card.Report.Crashed ? "skipped after crashes" : card.Report.Failed ? "failed" : card.Waiting ? "held, " + card.Report.Status : card.Report.Status.ToString());
                yield return (card.On ? "[on]  " : "[off] ") + ModListText.Plain(card.Name) + (card.Info == null ? "" : " " + card.Info.Version + ", for " + card.Info.GameVersion)
                    + ", " + (card.Workshop ? "Workshop " + card.WorkshopId : "Mods folder") + ", " + state + (card.LoadMs > 0 ? ", " + card.LoadMs + " ms" : "");
                var trouble = Of(card);
                if (trouble != null)
                {
                    yield return "      ! " + ModTroubles.Short(trouble.Kind, trouble.What, false);
                    foreach (string line in Technical(card).Split('\n').Select(l => l.TrimEnd()).Where(l => l != "").Take(8))
                        yield return "        " + (line.Length > 300 ? line.Substring(0, 300) + "..." : line);
                }
                foreach (string clash in ModClashes.Of(card, twins))
                    yield return "      conflict: " + System.Text.RegularExpressions.Regex.Replace(clash, "</?(b|noparse)>", "");
            }
            foreach (var twin in twins.Where(t => !t.SameId))
                yield return "Two copies of " + ModListText.Plain(twin.Kept.Name) + ": " + Path.GetFileName(twin.Kept.Folder) + " and " + Path.GetFileName(twin.Other.Folder) + (twin.BothOn ? ", both on" : "");
        }
    }
}
