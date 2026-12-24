using System;
using System.Collections.Generic;
using System.Linq;

namespace DeSwitcher.Core
{
    public sealed class OwnCategory
    {
        public string Id;
        public string Name;
        public string Icon;
        public List<string> Items = new List<string>();
    }

    public sealed class CatalogBook
    {
        public const int MostRecent = 20;

        public List<string> Favorites = new List<string>();
        public List<string> Recent = new List<string>();
        public bool ShowRecent;
        public bool VanillaOnly;
        public List<string> Hidden = new List<string>();
        public List<OwnCategory> Own = new List<OwnCategory>();
        public string Category;
        public int Top;

        public CatalogBook Clean()
        {
            Favorites = Tidy(Favorites);
            Recent = Tidy(Recent).Take(MostRecent).ToList();
            Hidden = Tidy(Hidden);
            Own = (Own ?? new List<OwnCategory>()).Where(o => o != null && !string.IsNullOrWhiteSpace(o.Id)).GroupBy(o => o.Id).Select(g => g.First()).ToList();
            foreach (var own in Own)
            {
                own.Items = Tidy(own.Items);
                if (string.IsNullOrWhiteSpace(own.Name))
                    own.Name = "?";
            }
            return this;
        }

        private static List<string> Tidy(List<string> list) =>
            (list ?? new List<string>()).Where(x => !string.IsNullOrEmpty(x)).Distinct(StringComparer.Ordinal).ToList();

        public void Used(string item)
        {
            if (string.IsNullOrEmpty(item))
                return;
            Recent.Remove(item);
            Recent.Insert(0, item);
            if (Recent.Count > MostRecent)
                Recent.RemoveRange(MostRecent, Recent.Count - MostRecent);
        }

        public static bool Toggle(List<string> list, string item)
        {
            if (list.Remove(item))
                return false;
            list.Add(item);
            return true;
        }

        public static bool MoveTo(List<string> list, string item, string target)
        {
            int from = list.IndexOf(item), to = list.IndexOf(target);
            if (from < 0 || to < 0 || from == to)
                return false;
            list.RemoveAt(from);
            list.Insert(to, item);
            return true;
        }

        public OwnCategory Add(string name)
        {
            var own = new OwnCategory { Id = Guid.NewGuid().ToString("N").Substring(0, 12), Name = name.Trim() };
            Own.Add(own);
            return own;
        }

        public bool Shift(OwnCategory own, int by)
        {
            int from = Own.IndexOf(own), to = from + by;
            if (from < 0 || to < 0 || to >= Own.Count)
                return false;
            Own.RemoveAt(from);
            Own.Insert(to, own);
            return true;
        }

        public bool NameTaken(string name, OwnCategory except) =>
            Own.Any(o => o != except && string.Equals(o.Name, name.Trim(), StringComparison.CurrentCultureIgnoreCase));
    }
}
