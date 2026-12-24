using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeSwitcher.Core;
using DeSwitcher.Runtime;
using UnityEngine.EventSystems;

namespace DeSwitcher.Modes
{
    public sealed class SaveNotes
    {
        public Dictionary<string, List<ModRef>> Saves = new Dictionary<string, List<ModRef>>();
    }

    internal static class SaveMods
    {
        private const int Most = 500;
        private static SaveNotes notes;
        private static bool letThrough;

        private static string FileName => Path.Combine(Bootstrap.HomeDir, "saves.json");

        private static SaveNotes Notes
        {
            get
            {
                if (notes != null)
                    return notes;
                notes = Store.Read<SaveNotes>(FileName, out string problem);
                notes.Saves = notes.Saves ?? new Dictionary<string, List<ModRef>>();
                if (problem != null)
                    Log.Warn("Notes about saves not read: " + problem);
                return notes;
            }
        }

        public static void Forget() => notes = null;

        public static void Saved(ContraptionMetaData save)
        {
            if (save == null || save.Name == null || !save.RequiresMods && !File.Exists(FileName))
                return;
            var mods = save.RequiredMods.Select(r => Find(r)?.Info as CSharpModInfo).Where(i => i != null).Select(ItemSource.Ref).ToList();
            var all = Notes.Saves;
            if (mods.Count == 0)
            {
                if (!all.Remove(save.Name))
                    return;
            }
            else
                all[save.Name] = mods;
            if (all.Count > Most)
                foreach (string gone in all.Keys.Where(n => !ContraptionSerialiser.SaveDirectory.GetSubDir(n).Exists).ToList())
                    all.Remove(gone);
            try
            {
                Store.Write(FileName, notes);
            }
            catch (Exception e)
            {
                Log.Warn("Notes about saves not written: " + e.Message);
            }
        }

        private static ModRef Note(ContraptionMetaData save, RequiredMod need) =>
            !save.IsWorkshopItem && save.Name != null && Notes.Saves.TryGetValue(save.Name, out var list) ? list?.FirstOrDefault(m => m != null && m.Name == need.Name) : null;

        private static Mod Find(RequiredMod need)
        {
            var mods = ModLoaderRegistry.Mods.ToList();
            return Best(mods.Where(m => !string.IsNullOrWhiteSpace(need.Identifier) && m.Info.Identifier == need.Identifier))
                ?? Best(mods.Where(m => !string.IsNullOrWhiteSpace(need.WorkshopId) && (m.Info is CSharpModInfo info ? ItemSource.WorkshopId(info) : m.GetWorkshopId()) == need.WorkshopId))
                ?? Best(mods.Where(m => !string.IsNullOrWhiteSpace(need.Name) && string.Equals(m.Info.Name?.Trim(), need.Name.Trim(), StringComparison.OrdinalIgnoreCase)));
        }

        private static Mod Best(IEnumerable<Mod> found)
        {
            var list = found.ToList();
            return list.FirstOrDefault(m => m.IsEnabled && !m.HasErrors) ?? list.FirstOrDefault(m => !m.HasErrors) ?? list.FirstOrDefault();
        }

        public static void Heal(ContraptionMetaData save)
        {
            if (save == null || !save.RequiresMods)
                return;
            for (int i = 0; i < save.RequiredMods.Count; i++)
            {
                var need = save.RequiredMods[i];
                var mod = Find(need);
                if (mod == null || !mod.IsEnabled || mod.HasErrors || mod.Info.Identifier == need.Identifier)
                    continue;
                need.Identifier = mod.Info.Identifier;
                save.RequiredMods[i] = need;
            }
        }

        public static bool Pressed(ItemButtonBehaviour tile, PointerEventData data)
        {
            var save = tile.Local;
            if (letThrough || tile.Item || save == null || DialogBox.IsAnyDialogboxOpen || !save.RequiresMods)
                return false;
            Heal(save);
            var off = new List<Mod>();
            var gone = new List<RequiredMod>();
            var broken = new List<Mod>();
            foreach (var need in save.RequiredMods)
            {
                var mod = Find(need);
                if (mod == null)
                    gone.Add(need);
                else if (mod.HasErrors)
                    broken.Add(mod);
                else if (!mod.IsEnabled)
                    off.Add(mod);
            }
            if (off.Count + gone.Count + broken.Count == 0)
                return false;
            Kit.Warn();
            var lines = new List<KeyValuePair<string, Action>>();
            void Add(string text, Action act) => lines.Add(new KeyValuePair<string, Action>(text, () =>
            {
                ItemKeys.Close();
                act();
            }));
            if (off.Count > 0)
                Add(off.Count == 1 ? Kit.T("Включить ", "Turn on ") + Kit.Safe(off[0].Info.Name) : Kit.T("Включить выключенные моды: ", "Turn on the disabled mods: ") + off.Count, () => TurnOn(off));
            foreach (var need in gone)
            {
                string page = !string.IsNullOrEmpty(need.WorkshopId) && need.WorkshopId.All(char.IsDigit) ? "https://steamcommunity.com/sharedfiles/filedetails/?id=" + need.WorkshopId : Note(save, need)?.Page;
                if (page != null)
                    Add(Kit.T("Страница ", "Page of ") + Kit.Safe(need.Name), () => Utils.OpenURL(page));
            }
            Add(Kit.T("Загрузить без них", "Load without them"), () =>
            {
                if (tile != null)
                    Load(tile, save, data);
            });
            const int most = 8;
            var about = gone.Select(n => "<color=#FF9423>" + Kit.T("не установлен", "not installed") + "</color>  " + Kit.Safe(n.Name))
                .Concat(off.Select(m => Kit.DimTag + Kit.T("выключен", "turned off") + Kit.FullTag + "  " + Kit.Safe(m.Info.Name)))
                .Concat(broken.Select(m => "<color=#FF2323>" + Kit.T("не загружается", "does not load") + "</color>  " + Kit.Safe(m.Info.Name))).ToList();
            string text = string.Join("\n", about.Take(most)) + (about.Count > most ? "\n+" + (about.Count - most) : "");
            ItemKeys.Show(Kit.T("Этой постройке нужны моды", "This contraption needs mods"), 560f, lines, text);
            return true;
        }

        private static void Load(ItemButtonBehaviour tile, ContraptionMetaData save, PointerEventData data)
        {
            var needs = save.RequiredMods;
            letThrough = true;
            save.RequiredMods = new List<RequiredMod>();
            try
            {
                tile.OnPointerDown(data);
            }
            finally
            {
                save.RequiredMods = needs;
                letThrough = false;
            }
        }

        private static void TurnOn(List<Mod> mods)
        {
            var here = new HashSet<IModInfo>(((Dictionary<SpawnableAsset, IModInfo>)HarmonyLib.Traverse.Create(CatalogBehaviour.Main).Field("spawnableByMod").GetValue()).Values);
            foreach (var mod in mods)
                try
                {
                    var loaded = mod.Info is CSharpModInfo info ? CSharpModLoader.Instance.Of(info) : null;
                    if (loaded != null && !here.Contains(mod.Info))
                        loaded.MainDone = false;
                    mod.Loader.Enable(mod);
                }
                catch (Exception e)
                {
                    Log.Error("Could not turn on " + mod.Info.Name + ": " + e);
                }
            NotificationControllerBehaviour.Show(Kit.T("Моды включены. Нажмите на постройку ещё раз", "The mods are on. Press the contraption again"));
        }

        public static void Describe(ContraptionMetaData save)
        {
            if (save == null || !save.RequiresMods || DialogBoxManager.Main == null || DialogBoxManager.Main.transform.childCount == 0)
                return;
            var lines = new List<string>();
            foreach (var need in save.RequiredMods)
            {
                string was = Note(save, need)?.Version, now = Find(need)?.Info.Version;
                if (!string.IsNullOrWhiteSpace(was) && !string.IsNullOrWhiteSpace(now) && was.Trim() != now.Trim())
                    lines.Add(" - " + Kit.Safe(need.Name) + ": " + Kit.T("при сохранении ", "saved with ") + Kit.Safe(was) + Kit.T(", сейчас ", ", now ") + Kit.Safe(now));
            }
            if (lines.Count == 0)
                return;
            var dialog = DialogBoxManager.Main.transform.GetChild(DialogBoxManager.Main.transform.childCount - 1).GetComponent<DialogBox>();
            if (dialog == null)
                return;
            dialog.SetTitle(dialog.Title.TrimEnd() + "\n<b>" + Kit.T("Версии модов изменились:", "Mod versions changed:") + "</b>\n" + string.Join("\n", lines));
            dialog.SetHeight(((UnityEngine.RectTransform)dialog.transform).sizeDelta.y + 30f * (lines.Count + 1));
        }
    }
}
