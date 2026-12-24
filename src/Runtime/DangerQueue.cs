using System.Collections.Generic;
using System.IO;
using DeSwitcher.Core;

namespace DeSwitcher.Runtime
{
    public sealed class DangerEntry
    {
        public string Folder;
        public string Name;
        public ModVerdict Verdict;
        public string LoaderHash;
        public bool Rival;
    }

    public static class DangerQueue
    {
        private static readonly object Gate = new object();
        private static readonly List<DangerEntry> Pending = new List<DangerEntry>();

        public static void Add(string folder, string name, ModVerdict verdict)
        {
            lock (Gate)
            {
                Pending.RemoveAll(e => e.Folder == folder);
                Pending.Add(new DangerEntry { Folder = folder, Name = name, Verdict = verdict });
            }
        }

        public static void AddLoader(string path, string hash)
        {
            lock (Gate)
                Pending.Add(new DangerEntry { Folder = path, Name = Path.GetFileName(path), LoaderHash = hash });
        }

        public static void AddRival(string folder)
        {
            lock (Gate)
                Pending.Insert(0, new DangerEntry { Folder = folder, Name = Path.GetFileName(folder), Rival = true });
        }

        public static DangerEntry TakeLoader()
        {
            lock (Gate)
            {
                var first = Pending.Find(e => e.Verdict == null);
                Pending.Remove(first);
                return first;
            }
        }

        public static List<DangerEntry> TakeMods()
        {
            lock (Gate)
            {
                var mods = Pending.FindAll(e => e.Verdict != null);
                Pending.RemoveAll(mods.Contains);
                return mods;
            }
        }

        public static int Count
        {
            get { lock (Gate) return Pending.Count; }
        }
    }
}
