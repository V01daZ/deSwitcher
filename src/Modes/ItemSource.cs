using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeSwitcher.Core;
using DeSwitcher.Runtime;
using UnityEngine;

namespace DeSwitcher.Modes
{
    internal static class ItemSource
    {
        public static string Place(CSharpModInfo info)
        {
            if (info.WorkshopItem != null)
                return "Steam Workshop";
            var report = ModReport.For(info.Folder);
            return report != null && report.Status == ModStatus.FromSite ? Kit.T("с сайта deswitchstudio.com", "from deswitchstudio.com") : Kit.T("папка Mods", "Mods folder");
        }

        public static string Page(CSharpModInfo info) => Ref(info).Page ?? ModUpdates.PageOf(info.Folder) ?? TwinPage(info);

        private static string TwinPage(CSharpModInfo info)
        {
            var twin = ModTwins.Workshop.FirstOrDefault(t => string.Equals(t.Kept.Folder, info.Folder, StringComparison.OrdinalIgnoreCase));
            return twin == null ? null : Ref(twin.Other).Page;
        }

        public static ModRef Ref(CSharpModInfo info)
        {
            var report = ModReport.For(info.Folder);
            return new ModRef
            {
                Name = info.Name,
                Author = string.Join(", ", info.Authors ?? new string[0]),
                Version = info.Version,
                Workshop = WorkshopId(info),
                Slug = report != null && report.Status == ModStatus.FromSite ? report.Slug : null
            };
        }

        public static string WorkshopId(CSharpModInfo info) =>
            info.WorkshopItem ?? (info.Identifier != null && info.Identifier.Length >= 8 && info.Identifier.Length <= 20 && info.Identifier.All(char.IsDigit) ? info.Identifier : null);

        public static string About(SpawnableAsset asset)
        {
            if (Shelves.IsVanilla(asset))
                return Kit.T("Предмет самой игры", "An item of the game itself");
            var mod = Shelves.ModOf(asset);
            if (mod == null)
                return Kit.T("Источник неизвестен", "Unknown source");
            string by = string.Join(", ", (mod.Authors ?? new string[0]).Where(a => !string.IsNullOrWhiteSpace(a)));
            string text = Kit.Safe(mod.Name) + (by == "" ? "" : "\n" + Kit.T("автор ", "by ") + Kit.Safe(by));
            var info = mod as CSharpModInfo;
            string version = string.IsNullOrWhiteSpace(mod.Version) ? "" : Kit.T("версия ", "version ") + Kit.Safe(mod.Version);
            string place = info != null ? Place(info) : "";
            string last = version == "" || place == "" ? version + place : version + ", " + place;
            return last == "" ? text : text + "\n" + last;
        }

        public static List<KeyValuePair<string, Action>> ModLines(SpawnableAsset asset)
        {
            var lines = new List<KeyValuePair<string, Action>>();
            var mod = Shelves.ModOf(asset);
            if (mod == null)
                return lines;
            void Add(string text, Action act) => lines.Add(new KeyValuePair<string, Action>(text, () =>
            {
                ItemKeys.Close();
                act();
            }));
            Add(Kit.T("Все предметы мода", "All items of the mod"), () => Shelves.ShowModItems(mod.Name));
            var info = mod as CSharpModInfo;
            if (info == null)
                return lines;
            string page = Page(info);
            if (page != null)
                Add(Kit.T("Страница мода", "Mod page"), () => Utils.OpenURL(page));
            Add(Kit.T("Показать в списке модов", "Show in the mod list"), () =>
            {
                ModsPage.Wanted = info.Folder;
                NotificationControllerBehaviour.Show(Kit.T("Мод будет выбран, когда вы откроете список модов в главном меню", "The mod will be selected when you open the mod list in the main menu"));
            });
            var loaded = CSharpModLoader.Instance.Of(info);
            if (loaded != null)
                Add(loaded.OffNext ? Kit.T("Не выключать мод", "Keep the mod on") : Kit.T("Выключить мод после перезапуска", "Turn the mod off after a restart"), () =>
                {
                    CSharpModLoader.Instance.OffAfterRestart(loaded, !loaded.OffNext);
                    NotificationControllerBehaviour.Show(Kit.Safe(info.Name) + (loaded.OffNext ? Kit.T(" выключится после перезапуска игры", " will be off after the game restarts") : Kit.T(" останется включённым", " stays on")));
                });
            return lines;
        }

        public static void AddToMenu(List<ContextMenuButton> buttons)
        {
            var selected = SelectionController.Main != null ? SelectionController.Main.SelectedObjects : null;
            if (buttons == null || selected == null || selected.Count == 0)
                return;
            SpawnableAsset asset = null;
            foreach (var part in selected)
            {
                var root = part != null ? part.GetComponentInParent<SerialiseInstructions>() : null;
                var now = root != null ? root.OriginalSpawnableAsset : null;
                if (now == null || asset != null && asset != now)
                    return;
                asset = now;
            }
            if (Shelves.IsVanilla(asset) || Shelves.ModOf(asset) == null)
                return;
            string name = asset.name;
            buttons.Add(new ContextMenuButton("deSwitcherSource", Kit.T("О предмете", "About this item"), Kit.T("Из какого мода этот предмет", "Which mod this item comes from"), () => ItemKeys.Open(name)));
        }
    }
}
