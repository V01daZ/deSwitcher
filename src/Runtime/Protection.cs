using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeSwitcher.Core;

namespace DeSwitcher.Runtime
{
    public static class Protection
    {
        private static readonly object Gate = new object();
        private static SecurityBook book;
        private static bool changed;
        private static DateTime later;

        private static string FileName => Path.Combine(Bootstrap.HomeDir, "security.json");

        private static SecurityBook Book
        {
            get
            {
                if (book != null)
                    return book;
                book = Store.Read<SecurityBook>(FileName, out string problem).Clean();
                if (problem != null)
                    Log.Warn("Security history not read: " + problem);
                return book;
            }
        }

        public static void Flush()
        {
            lock (Gate)
            {
                if (!changed || DateTime.UtcNow < later)
                    return;
                changed = false;
                try
                {
                    var mine = Book;
                    if (Store.WasBusy(FileName))
                    {
                        var kept = Store.Read<SecurityBook>(FileName, out _).Clean();
                        if (!Store.WasBusy(FileName))
                            book = kept.Join(mine);
                    }
                    Store.Write(FileName, Book);
                }
                catch (Exception e)
                {
                    changed = true;
                    later = DateTime.UtcNow.AddSeconds(10);
                    Log.Warn("Security history not saved: " + e.Message);
                }
            }
        }

        public static ModVerdict Judge(string folder, string hash, string[] sources, byte[] assembly, string workshopId, string name, string version)
        {
            Guard.Settle();
            var verdict = ModJudge.Judge(folder, hash, sources, assembly, workshopId, name, Guard.Lists, Guard.Working);
            if (TakeRevoked(folder) && verdict.Status == ModStatus.Trusted)
            {
                Guard.Distrust(verdict.Hash, verdict.Code);
                verdict = ModJudge.Judge(folder, hash, sources, assembly, workshopId, name, Guard.Lists, Guard.Working);
            }
            Look(folder, name, version, verdict);
            return verdict;
        }

        private static void Look(string folder, string name, string version, ModVerdict verdict)
        {
            lock (Gate)
            {
                string id = SecurityBook.IdOf(folder);
                string before = Book.Find(id)?.Hash;
                changed |= Book.Look(id, version, verdict, Bootstrap.Version);
                var seen = Book.Find(id);
                if (seen?.Added != null && seen.Hash != before)
                    Add(SecurityBook.Gained, name, string.Join(",", seen.Added), seen.Hash);
                if (verdict.Status == ModStatus.Dangerous)
                    Add(SecurityBook.Held, name, string.Join(",", SecurityBook.RulesOf(verdict.Findings)), verdict.Hash);
                else if (verdict.Status == ModStatus.Blocked)
                    Add(SecurityBook.Threat, name, verdict.Reason, verdict.Hash);
                else if (verdict.Status == ModStatus.Tampered)
                    Add(SecurityBook.Tampered, name, null, verdict.Hash);
            }
        }

        public static SeenMod Seen(string folder)
        {
            lock (Gate)
                return Book.Find(SecurityBook.IdOf(folder));
        }

        private static void Add(string kind, string mod, string detail, string hash) => changed |= Book.Note(DateTime.Now, kind, mod, detail, hash);

        public static void Note(string kind, string mod, string detail = null, string hash = null)
        {
            lock (Gate)
                Add(kind, mod, detail, hash);
            Flush();
        }

        public static List<SecurityNote> Notes()
        {
            lock (Gate)
                return Book.Notes.AsEnumerable().Reverse().ToList();
        }

        public static void Allowed(ICollection<string> trusted)
        {
            lock (Gate)
                changed |= Book.Allowed(DateTime.Now, trusted);
        }

        public static bool KeptOff(string hash)
        {
            lock (Gate)
                return hash != null && Book.KeptOff.Contains(hash);
        }

        public static int Choices { get; private set; }

        public static void KeepOff(string hash, bool off)
        {
            if (hash == null)
                return;
            Choices++;
            lock (Gate)
            {
                changed |= Book.KeptOff.RemoveAll(h => h == hash) > 0 || off;
                if (off)
                    Book.KeptOff.Add(hash);
            }
        }

        public static void Revoke(string folder)
        {
            lock (Gate)
            {
                Book.Revoked.Add(SecurityBook.IdOf(folder));
                changed = true;
            }
        }

        public static bool TakeRevoked(string folder)
        {
            lock (Gate)
            {
                if (Book.Revoked.Count == 0)
                    return false;
                bool found = Book.Revoked.RemoveAll(i => i == SecurityBook.IdOf(folder)) > 0;
                changed |= found;
                return found;
            }
        }
    }
}
