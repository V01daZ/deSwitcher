using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DeSwitcher.Runtime;
using HarmonyLib;

namespace DeSwitcher.Modes
{
    internal static class ModClashes
    {
        private sealed class Taken
        {
            public string Item, Owner, Folder;
        }

        private static readonly Dictionary<string, List<Taken>> items = new Dictionary<string, List<Taken>>(StringComparer.OrdinalIgnoreCase);

        public static void Clear() => items.Clear();

        public static bool Note(SpawnableModification item, CSharpModInfo mod, CatalogBehaviour catalog)
        {
            if (item?.NameOverride == null || mod == null || catalog == null)
                return false;
            var first = catalog.GetSpawnable(item.NameOverride);
            if (first == null || first.name != item.NameOverride)
                return false;
            var from = Shelves.ModOf(first);
            string owner = Shelves.IsVanilla(first) ? "People Playground" : from?.Name;
            if (owner == null)
                return false;
            Log.Warn("Item \"" + item.NameOverride + "\" of " + mod.Name + " is not added: " + owner + " already has an item with this name");
            if (from != null && from.Name == mod.Name)
                return true;
            if (!items.TryGetValue(mod.Folder, out var list))
                items[mod.Folder] = list = new List<Taken>();
            list.Add(new Taken { Item = item.NameOverride, Owner = owner, Folder = (from as CSharpModInfo)?.Folder });
            return true;
        }

        public static List<string> Of(ModCard card, List<ModTwin> twins)
        {
            var lines = new List<string>();
            foreach (string need in card.Mod?.Info.Dependencies ?? new string[0])
            {
                if (string.IsNullOrWhiteSpace(need))
                    continue;
                if (!ModLoaderRegistry.TryGetModById(need, out var found))
                    lines.Add(Kit.T("Моду нужен другой мод: ", "This mod needs another mod: ") + "<b>" + Kit.Safe(need) + "</b>. " + Kit.T("Установите его.", "Install it."));
                else if (!found.IsEnabled && card.On)
                    lines.Add(Kit.T("Моду нужен ", "This mod needs ") + "<b>" + Kit.Safe(found.Info.Name) + "</b>" + Kit.T(", но он выключен. Включите его.", ", but it is off. Turn it on."));
            }
            if (card.Folder == null)
                return lines;
            foreach (var twin in twins.Where(t => t.SameId))
            {
                bool kept = Same(twin.Kept.Folder, card.Folder);
                if (!kept && !Same(twin.Other.Folder, card.Folder))
                    continue;
                lines.Add(Kit.T("У этого мода тот же номер Workshop, что у мода ", "This mod has the same Workshop number as ") + "<b>" + Kit.Safe((kept ? twin.Other : twin.Kept).Name) + "</b>. "
                    + Kit.T("Игра путает их в сохранениях. Выключите один из них, если он не нужен.", "The game mixes them up in saves. Turn one off if you do not need it."));
            }
            if (card.On && items.TryGetValue(card.Folder, out var list))
                foreach (var group in list.Where(t => t.Folder == null || CSharpModLoader.Instance.Loaded.Any(m => m.Info.Active && Same(m.Info.Folder, t.Folder))).GroupBy(t => t.Owner))
                    lines.Add(Kit.T("Не добавлены предметы: ", "Items not added: ") + Kit.Safe(string.Join(", ", group.Take(5).Select(t => t.Item))) + (group.Count() > 5 ? " +" + (group.Count() - 5) : "") + ". "
                        + Kit.T("Предметы с такими же названиями уже есть в ", "Items with the same names are already in ") + "<b>" + Kit.Safe(group.Key) + "</b>. "
                        + Kit.T("Чтобы они появились, выключите один из модов.", "To see them, turn one of the mods off."));
            return lines;
        }

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        public static HashSet<Assembly> Patched()
        {
            var result = new HashSet<Assembly>();
            foreach (var target in Harmony.GetAllPatchedMethods().ToList())
            {
                var info = Harmony.GetPatchInfo(target);
                if (info == null)
                    continue;
                foreach (var patch in info.Prefixes.Concat(info.Postfixes).Concat(info.Transpilers).Concat(info.Finalizers))
                    if (patch.PatchMethod != null)
                        result.Add(patch.PatchMethod.Module.Assembly);
            }
            return result;
        }
    }
}
