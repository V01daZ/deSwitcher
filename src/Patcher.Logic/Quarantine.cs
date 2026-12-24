using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeSwitcher.Core;

namespace DeSwitcher.Patcher.Logic
{
    public sealed class QuarantinedMod
    {
        public string Name;
        public string FolderName;
        public string Path;
        public string WorkshopId;
    }

    public static class Quarantine
    {
        public static string Move(string game, string modFolder) => HeldMods.Put(game, modFolder);

        public static string Restore(string game, string quarantinedPath) => HeldMods.Back(game, quarantinedPath);

        public static void Delete(string quarantinedPath)
        {
            if (Directory.Exists(quarantinedPath))
            {
                SafeFile.Unlock(quarantinedPath);
                Directory.Delete(quarantinedPath, true);
            }
        }

        public static List<QuarantinedMod> List(string game) => HeldMods.List(game)
            .Select(m => new QuarantinedMod { FolderName = new DirectoryInfo(m.Folder).Name, Path = m.Folder, Name = ModMeta.Name(m.Folder), WorkshopId = m.WorkshopId })
            .OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }
}
