using System;
using System.Collections.Generic;
using System.Linq;
using DeSwitcher.Core;

namespace DeSwitcher.Runtime
{
    public sealed class ModReportEntry
    {
        public string Name;
        public string Folder;
        public ModStatus Status;
        public bool Loaded;
        public bool Failed;
        public bool Crashed;
        public string Problem;
        public string Slug;
        public ModVerdict Verdict;
        public string Error;
    }

    public static class ModReport
    {
        private static readonly object Gate = new object();
        private static readonly List<ModReportEntry> Entries = new List<ModReportEntry>();

        public static int Done;
        public static int Total;
        public static volatile bool Busy;

        public static void Add(string folder, string name, ModStatus status, bool loaded, bool failed, bool crashed = false, string slug = null, ModVerdict verdict = null, string error = null)
        {
            lock (Gate)
            {
                Entries.RemoveAll(e => Same(e.Folder, folder));
                Entries.Add(new ModReportEntry { Folder = folder, Name = name, Status = status, Loaded = loaded, Failed = failed, Crashed = crashed, Slug = slug, Verdict = verdict, Error = error });
            }
        }

        public static void Complain(string folder, string name, string problem)
        {
            lock (Gate)
            {
                Entries.RemoveAll(e => Same(e.Folder, folder));
                Entries.Add(new ModReportEntry { Folder = folder, Name = name, Status = ModStatus.Clean, Failed = true, Problem = problem });
            }
        }

        public static ModReportEntry For(string folder)
        {
            lock (Gate)
                return Entries.FirstOrDefault(e => Same(e.Folder, folder));
        }

        public static void Remove(string folder)
        {
            lock (Gate)
                Entries.RemoveAll(e => Same(e.Folder, folder));
        }

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        public static void ClearProblems()
        {
            lock (Gate)
                Entries.RemoveAll(e => e.Problem != null);
        }

        private static string noticeRu;
        private static string noticeEn;
        private static DateTime noticeUntil;

        public static void Say(string ru, string en)
        {
            noticeRu = ru;
            noticeEn = en;
            noticeUntil = DateTime.UtcNow.AddSeconds(12);
        }

        public static string Notice(bool ru) => DateTime.UtcNow < noticeUntil ? (ru ? noticeRu : noticeEn) : null;

        public static List<ModReportEntry> Snapshot()
        {
            lock (Gate)
                return Entries.OrderBy(e => e.Name).ToList();
        }
    }
}
