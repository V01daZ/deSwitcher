using System;
using System.Collections.Generic;
using System.Linq;
using DeSwitcher.Core;
using DeSwitcher.Runtime;

namespace DeSwitcher.Modes
{
    internal sealed class ModTwin
    {
        public CSharpModInfo Kept;
        public CSharpModInfo Other;
        public bool Identical;
        public bool BothOn;
        public bool SameId;
    }

    internal static class ModTwins
    {
        public static volatile List<ModTwin> Workshop = new List<ModTwin>();
        private static readonly object gate = new object();
        private static readonly List<ModTwin> same = new List<ModTwin>();

        public static void Same(CSharpModInfo kept, CSharpModInfo other)
        {
            lock (gate)
            {
                same.RemoveAll(t => Is(t.Other, other.Folder));
                same.Add(new ModTwin { Kept = kept, Other = other, Identical = true });
            }
        }

        private static bool Is(CSharpModInfo info, string folder) => string.Equals(info.Folder, folder, StringComparison.OrdinalIgnoreCase);

        public static List<ModTwin> All()
        {
            var loaded = CSharpModLoader.Instance.Loaded.ToList();
            var result = new List<ModTwin>();
            lock (gate)
            {
                same.RemoveAll(t => !System.IO.Directory.Exists(t.Other.Folder) || loaded.All(m => !Is(m.Info, t.Kept.Folder)) || loaded.Any(m => Is(m.Info, t.Other.Folder)));
                result.AddRange(same);
            }
            result.AddRange(Workshop.Where(t => loaded.Any(m => Is(m.Info, t.Kept.Folder)) && loaded.All(m => !Is(m.Info, t.Other.Folder))));
            foreach (var group in loaded.GroupBy(m => RegistryMode.Title(m.Info), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
                Pair(group.ToList(), result, false);
            foreach (var group in loaded.Where(m => ItemSource.WorkshopId(m.Info) != null).GroupBy(m => ItemSource.WorkshopId(m.Info)).Where(g => g.Count() > 1))
                Pair(group.ToList(), result, true);
            return result;
        }

        private static void Pair(List<LoadedMod> group, List<ModTwin> result, bool id)
        {
            var first = group.FirstOrDefault(m => m.Info.Active && m.Assembly != null) ?? group[0];
            foreach (var other in group.Where(m => m != first))
                if (!result.Any(t => Is(t.Kept, first.Info.Folder) && Is(t.Other, other.Info.Folder) || Is(t.Other, first.Info.Folder) && Is(t.Kept, other.Info.Folder)))
                    result.Add(new ModTwin
                    {
                        Kept = first.Info,
                        Other = other.Info,
                        Identical = first.Plain != null && first.Plain == other.Plain,
                        SameId = id,
                        BothOn = first.Info.Active && other.Info.Active && first.Assembly != null && other.Assembly != null
                    });
        }

        public static CSharpModInfo Better(ModTwin twin)
        {
            if (twin.SameId && !string.Equals(RegistryMode.Title(twin.Kept), RegistryMode.Title(twin.Other), StringComparison.OrdinalIgnoreCase))
                return null;
            int? newer = VersionText.Compare(twin.Kept.Version, twin.Other.Version);
            if (newer > 0)
                return twin.Kept;
            if (newer < 0)
                return twin.Other;
            if (newer == null && !twin.Identical)
                return null;
            return twin.Kept.WorkshopItem != null ? twin.Kept : twin.Other.WorkshopItem != null ? twin.Other : twin.Kept;
        }
    }
}
