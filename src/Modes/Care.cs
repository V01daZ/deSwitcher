using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeSwitcher.Core;
using DeSwitcher.Runtime;

namespace DeSwitcher.Modes
{
    internal static class Care
    {
        private static string Id(CSharpModInfo info)
        {
            if (info.WorkshopItem != null)
                return "w" + info.WorkshopItem;
            string mods = Path.GetFullPath("Mods") + Path.DirectorySeparatorChar, folder = Path.GetFullPath(info.Folder);
            return folder.StartsWith(mods, StringComparison.OrdinalIgnoreCase) ? "m" + folder.Substring(mods.Length).ToLowerInvariant() : null;
        }

        private static IEnumerable<ModMark> Marks() =>
            CSharpModLoader.Instance.Loaded.Where(m => !m.Mod.HasErrors).Select(m => new ModMark { Id = Id(m.Info), On = m.Info.Active && !m.OffNext });

        public static bool Make(string why)
        {
            try
            {
                bool made = Backups.Save(Bootstrap.HomeDir, Backups.Take(Bootstrap.HomeDir, why, Bootstrap.Version, Marks(), DateTime.Now));
                if (made)
                    Log.Info("Settings copy made: " + why);
                return made;
            }
            catch (Exception e)
            {
                Log.Warn("Settings copy not made: " + e.Message);
                return false;
            }
        }

        public static void AfterUpdate()
        {
            try
            {
                if (Backups.List(Bootstrap.HomeDir).FirstOrDefault()?.Version != Bootstrap.Version)
                    Make(Backups.Update);
            }
            catch (Exception e)
            {
                Log.Warn("Settings copies not read: " + e.Message);
            }
        }

        public static void PutBack(Backup backup)
        {
            Make(Backups.Restore);
            Backups.PutBack(Bootstrap.HomeDir, backup);
            Layout.Forget();
            Profiles.Forget();
            Shelves.Forget();
            SaveMods.Forget();
            AutoRefresh.Forget();
            var marks = backup.Mods.GroupBy(m => m.Id).ToDictionary(g => g.Key, g => g.First().On);
            foreach (var loaded in CSharpModLoader.Instance.Loaded.ToList())
                if (Id(loaded.Info) is string id && marks.TryGetValue(id, out bool on) && !loaded.Mod.HasErrors && on != (loaded.Info.Active && !loaded.OffNext))
                    try
                    {
                        if (on)
                            CSharpModLoader.Instance.Enable(loaded.Mod);
                        else
                            CSharpModLoader.Instance.Disable(loaded.Mod);
                    }
                    catch (Exception e)
                    {
                        Log.Error("Could not switch " + loaded.Info.Name + ": " + e);
                    }
            Log.Info("Settings put back from " + Path.GetFileName(backup.Path));
        }

        public static string Name(Backup backup)
        {
            string date = backup.Time.ToString(Kit.T("dd.MM.yyyy HH:mm", "yyyy-MM-dd HH:mm"), System.Globalization.CultureInfo.InvariantCulture);
            switch (backup.Why)
            {
                case Backups.Update: return date + Kit.DimTag + Kit.T("  новая версия ", "  new version ") + Kit.Safe(backup.Version) + Kit.FullTag;
                case Backups.Profile: return date + Kit.DimTag + Kit.T("  перед сменой профиля", "  before a profile switch") + Kit.FullTag;
                case Backups.Many: return date + Kit.DimTag + Kit.T("  перед включением или выключением всех", "  before switching all mods") + Kit.FullTag;
                case Backups.Delete: return date + Kit.DimTag + Kit.T("  перед удалением", "  before a deletion") + Kit.FullTag;
                case Backups.Restore: return date + Kit.DimTag + Kit.T("  перед возвратом другой копии", "  before another copy was put back") + Kit.FullTag;
                default: return date + Kit.DimTag + Kit.T("  вручную", "  by hand") + Kit.FullTag;
            }
        }
    }
}
