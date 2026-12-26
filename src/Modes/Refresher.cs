using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using DeSwitcher.Core;
using DeSwitcher.Runtime;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeSwitcher.Modes
{
    internal sealed class ModJob
    {
        public IModSource Source;
        public DirectoryInfo Folder;
        public string WorkshopItem;
    }

    internal static class Refresher
    {
        private const int IdleMs = 4000;
        private const int QuietMs = 15000;
        private const int SettleMs = 1500;

        private sealed class Change
        {
            public string Folder;
            public LoadedMod Old;
            public CSharpModLoader.PreparedMod New;
        }

        private static readonly AutoResetEvent wake = new AutoResetEvent(false);
        private static readonly object gate = new object();
        private static CSharpModLoader loader;
        private static Func<List<ModJob>> findJobs;
        private static string modsDir;
        private static string workshopDir;
        private static Dictionary<string, string> known;
        private static Dictionary<string, string> atStart;
        private static List<Change> ready;
        private static volatile bool watching;
        private static volatile bool forget;
        private static volatile bool retry;
        private static volatile bool once;
        private static volatile bool starting;
        private static readonly List<KeyValuePair<string, KeyValuePair<DateTime, DateTime>>> runs = new List<KeyValuePair<string, KeyValuePair<DateTime, DateTime>>>();
        private static readonly HashSet<string> left = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, long> steam = new Dictionary<string, long>();

        public static void During(string folder, Action start)
        {
            var began = DateTime.UtcNow;
            starting = true;
            try
            {
                start();
            }
            finally
            {
                lock (runs)
                    runs.Add(new KeyValuePair<string, KeyValuePair<DateTime, DateTime>>(folder, new KeyValuePair<DateTime, DateTime>(began, DateTime.UtcNow)));
                starting = false;
            }
        }

        private static bool WroteItself(string folder)
        {
            List<KeyValuePair<DateTime, DateTime>> own;
            lock (runs)
                own = runs.Where(r => string.Equals(r.Key, folder, StringComparison.OrdinalIgnoreCase)).Select(r => r.Value).ToList();
            return own.Any(r => ModSnapshot.ChangedWithin(folder, r.Key.AddSeconds(-1), r.Value.AddSeconds(2)));
        }

        private static Dictionary<string, long> SteamTimes() => WorkshopFolders.Times(Path.GetFullPath(".")) ?? steam;

        private static void LeaveOwn(Dictionary<string, string> now, Dictionary<string, long> times)
        {
            foreach (string folder in left.ToList())
            {
                string item = Loaded(folder)?.Info.WorkshopItem;
                if (item != null && steam.TryGetValue(item, out long was) && times.TryGetValue(item, out long time) && was != time && known.ContainsKey(folder))
                {
                    known[folder] = "";
                    left.Remove(folder);
                }
            }
            foreach (string folder in now.Keys.Where(f => known.TryGetValue(f, out string old) && old != now[f]).ToList())
            {
                var mod = Loaded(folder);
                if (mod?.Assembly == null)
                    continue;
                if (SameContent(folder))
                {
                    known[folder] = now[folder];
                    continue;
                }
                string item = mod.Info.WorkshopItem;
                bool own = item != null
                    ? steam.TryGetValue(item, out long before) && times.TryGetValue(item, out long after) && before == after
                    : WroteItself(folder);
                if (!own)
                    continue;
                Log.Info(mod.Info.Name + " changed its own files, they are used from the next start");
                known[folder] = now[folder];
                left.Add(folder);
            }
        }

        public static void CheckNow()
        {
            CodeLink.TryAgain();
            retry = true;
            once = true;
            wake.Set();
        }

        public static void Start(CSharpModLoader mods, Func<List<ModJob>> find, string local, string workshop, Dictionary<string, string> loaded)
        {
            loader = mods;
            findJobs = find;
            modsDir = local;
            workshopDir = workshop;
            atStart = loaded;
            AutoRefresh.Supported = true;
            Guard.Decided += CheckNow;
            DangerWindow.Changed += CheckNow;
            UnityEngine.Application.focusChanged += here =>
            {
                if (here)
                    wake.Set();
            };
            new Thread(Loop) { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal }.Start();
        }

        public static Dictionary<string, string> Remember(List<ModJob> jobs)
        {
            steam = SteamTimes();
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var job in jobs)
                result[job.Folder.FullName] = ModSnapshot.Code(job.Folder.FullName);
            return result;
        }

        private static bool Retry(string folder)
        {
            var mod = Loaded(folder);
            return mod == null || mod.Assembly == null && !(mod.Mod.Errors ?? new string[0]).Any(e => e != null && (e.StartsWith("Blocked by", StringComparison.Ordinal) || e.StartsWith("Skipped by", StringComparison.Ordinal)));
        }

        private static int checkedLists;

        private static bool Stopped(LoadedMod mod) => (mod.Mod.Errors ?? new string[0]).Any(e => e != null && e.StartsWith("Blocked by", StringComparison.Ordinal));

        private static void StopBlocked()
        {
            foreach (var mod in loader.Loaded.Where(m => m.Assembly != null && !Stopped(m)).ToList())
            {
                if (!Verdict.IsBlocked(mod.Hash, mod.Info.WorkshopItem ?? mod.Info.Identifier, mod.Info.Name, Guard.Lists.Blocklist, out string reason)
                    && !Verdict.IsBlocked(mod.Plain, null, null, Guard.Lists.Blocklist, out reason))
                    continue;
                bool ran = mod.Info.Active || mod.Initialised;
                Log.Warn("Stopped " + mod.Info.Name + ": it is on the fresh blocklist");
                loader.Stop(mod);
                ModReport.Add(mod.Info.Folder, mod.Info.Name, ModStatus.Blocked, false, false, verdict: new ModVerdict { Status = ModStatus.Blocked, Hash = mod.Hash, Reason = reason, Findings = new Finding[0] });
                CleanUp(mod.Assembly);
                if (ran)
                    DangerQueue.Add(mod.Info.Folder, mod.Info.Name, new ModVerdict { Status = ModStatus.Blocked, Hash = mod.Hash, Reason = reason, Findings = new Finding[0] });
            }
        }

        public static void Tick()
        {
            if (loader == null)
                return;
            if (checkedLists != Guard.Version)
            {
                checkedLists = Guard.Version;
                StopBlocked();
            }
            bool menu = SceneManager.GetActiveScene().name == "Menu";
            bool watch = menu && AutoRefresh.On;
            if (watch && !watching)
                wake.Set();
            watching = watch;
            List<Change> now;
            lock (gate)
            {
                if (ready == null)
                    return;
                now = ready.Where(c => menu || c.Old == null).ToList();
                ready.RemoveAll(now.Contains);
                if (ready.Count == 0)
                    ready = null;
            }
            if (now.Count > 0)
                Apply(now);
        }

        private static void Loop()
        {
            string done = null;
            string seen = null;
            string workshop = null;
            while (true)
            {
                try
                {
                    bool waiting;
                    lock (gate)
                        waiting = ready != null;
                    if ((!watching && !once) || waiting || starting)
                    {
                        wake.WaitOne(IdleMs);
                        continue;
                    }
                    if (known != null && (forget || retry))
                    {
                        bool all = retry;
                        forget = retry = false;
                        done = null;
                        foreach (string folder in known.Keys.Where(f => all ? Retry(f) : Loaded(f) == null).ToList())
                            known.Remove(folder);
                    }
                    string shop = ModSnapshot.Stamp(workshopDir);
                    string stamp = ModSnapshot.Stamp(modsDir) + " " + shop + " " + SubscriptionStamp() + " " + Guard.Working.TrustedHashes.Count + " " + HeldMods.Stamp(Path.GetFullPath("."));
                    if (stamp == done)
                    {
                        wake.WaitOne(QuietMs);
                        continue;
                    }
                    if (known != null && stamp != seen)
                    {
                        seen = stamp;
                        Thread.Sleep(SettleMs);
                        continue;
                    }
                    bool first = known == null;
                    bool wanted = once, finished = false;
                    once = false;
                    try
                    {
                        finished = Check() && !first;
                    }
                    finally
                    {
                        once |= wanted && !finished;
                    }
                    if (!finished)
                        continue;
                    if (workshop != null && workshop != shop)
                        RefreshContraptions();
                    workshop = shop;
                    done = stamp;
                }
                catch (ThreadAbortException)
                {
                    return;
                }
                catch (Exception e)
                {
                    Log.Warn("Refresh failed: " + e);
                    wake.WaitOne(IdleMs * 4);
                }
            }
        }

        private static string SubscriptionStamp()
        {
            if (workshopDir == null)
                return "";
            var file = new FileInfo(Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(workshopDir)), "appworkshop_" + WorkshopFolders.AppId + ".acf"));
            return file.Exists ? file.LastWriteTimeUtc.Ticks.ToString() : "";
        }

        private static LoadedMod Loaded(string folder) =>
            loader.Loaded.FirstOrDefault(m => string.Equals(m.Info.Folder, folder, StringComparison.OrdinalIgnoreCase));

        private static bool Check()
        {
            var jobs = new Dictionary<string, ModJob>(StringComparer.OrdinalIgnoreCase);
            foreach (var job in findJobs())
                jobs[job.Folder.FullName] = job;
            if (RegistryMode.WorkshopUnread)
                throw new IOException("the Workshop folder cannot be read now");
            var now = jobs.Keys.ToDictionary(f => f, ModSnapshot.Of, StringComparer.OrdinalIgnoreCase);
            if (starting)
                return false;
            if (known == null)
            {
                known = atStart.ToDictionary(p => p.Key, p => now.TryGetValue(p.Key, out string whole) && ModSnapshot.Code(p.Key) == p.Value ? whole : "", StringComparer.OrdinalIgnoreCase);
                return true;
            }
            foreach (var mod in loader.Loaded)
                if (mod.Assembly == null && mod.Hash != null && Guard.Working.TrustedHashes.Contains(mod.Hash))
                    known.Remove(mod.Info.Folder);

            var times = SteamTimes();
            LeaveOwn(now, times);
            var diff = ModSnapshot.Compare(known, now);
            if (diff.Empty)
            {
                steam = times;
                return true;
            }
            var changes = diff.Removed.Select(f => new Change { Folder = f, Old = Loaded(f) }).Where(c => c.Old != null).ToList();
            var load = diff.Added.Concat(diff.Changed.Where(f => !SameContent(f))).ToArray();
            changes.AddRange(Prepare(load.Select(f => jobs[f]).ToArray()));

            known = now;
            steam = times;
            CheckProblems();
            if (changes.Count == 0)
                return true;
            lock (gate)
                ready = changes;
            return true;
        }

        private static bool SameContent(string folder)
        {
            var mod = Loaded(folder);
            return mod?.Assembly != null && mod.Plain != null && mod.Plain == ModHash.Compute(folder);
        }

        private static IEnumerable<Change> Prepare(ModJob[] jobs)
        {
            if (jobs.Length == 0)
                return new Change[0];
            var result = new Change[jobs.Length];
            ModReport.Done = 0;
            ModReport.Total = jobs.Length;
            ModReport.Busy = true;
            try
            {
                Parallel.For(0, jobs.Length, new ParallelOptions { MaxDegreeOfParallelism = CompilerHost.Workers }, i =>
                {
                    try
                    {
                        var prepared = loader.Prepare(jobs[i].Source, jobs[i].Folder, jobs[i].WorkshopItem, true);
                        if (prepared != null)
                            result[i] = new Change { Folder = jobs[i].Folder.FullName, Old = Loaded(jobs[i].Folder.FullName), New = prepared };
                    }
                    catch (Exception e)
                    {
                        Log.Error("Refresh of " + jobs[i].Folder.Name + " failed: " + e);
                    }
                    Interlocked.Increment(ref ModReport.Done);
                });
            }
            finally
            {
                CompilerHost.Stop();
                ModReport.Busy = false;
            }
            return result.Where(c => c != null);
        }

        private static void CheckProblems()
        {
            ModReport.ClearProblems();
            foreach (var issue in ModFolderCheck.Find(modsDir))
                if (Loaded(issue.Path) == null)
                    ModReport.Complain(issue.Path, issue.Name, issue.Problem.ToString());
        }

        private static void RefreshContraptions()
        {
            foreach (var source in ContraptionSerialiser.Sources.OfType<SteamContraptionLoadStep.SteamContraptionSource>().ToList())
            {
                Log.Info("Workshop folder changed, contraption list refreshed");
                source.UpdateCache().ContinueWith(t => Log.Warn("Contraptions not refreshed: " + t.Exception.GetBaseException().Message), TaskContinuationOptions.OnlyOnFaulted);
            }
        }

        private static void Apply(List<Change> changes)
        {
            var added = new List<string>();
            var updated = new List<string>();
            var removed = new List<string>();
            var failed = new List<string>();
            foreach (var change in changes)
            {
                try
                {
                    if (change.Old != null)
                        Drop(change.Old);
                    ModReport.Remove(change.Folder);
                    ModUpdates.Forget(change.Folder);
                    ModFacts.Forget(change.Folder);
                    if (change.New == null)
                    {
                        removed.Add(change.Old.Info.Name);
                        continue;
                    }
                    var mod = change.New.Mod;
                    if (mod.Assembly != null)
                        mod.Info.Active = CSharpModInfo.Read(change.Folder)?.Active ?? mod.Info.Active;
                    if (!loader.Commit(change.New))
                        continue;
                    (mod.Assembly == null ? failed : change.Old == null ? added : updated).Add(mod.Info.Name);
                }
                catch (Exception e)
                {
                    Log.Error("Refresh of " + change.Folder + " failed: " + e);
                }
            }
            forget |= removed.Count > 0;
            Log.Info("Refreshed without a restart: added " + added.Count + ", updated " + updated.Count + ", removed " + removed.Count + ", not loaded " + failed.Count);
            Say(added, updated, removed, failed);
            if (added.Count > 0)
                RegistryMode.WarnTwins();
            RegistryMode.ListChanged();
        }

        private static void Say(List<string> added, List<string> updated, List<string> removed, List<string> failed)
        {
            var ru = new List<string>();
            var en = new List<string>();
            void Part(List<string> names, string oneRu, string manyRu, string oneEn, string manyEn)
            {
                if (names.Count == 0)
                    return;
                ru.Add(names.Count == 1 ? oneRu + " " + names[0] : manyRu + ": " + names.Count);
                en.Add(names.Count == 1 ? oneEn + " " + names[0] : manyEn + ": " + names.Count);
            }
            Part(added, "добавлен", "добавлено модов", "added", "mods added");
            Part(updated, "обновлён", "обновлено модов", "updated", "mods updated");
            Part(removed, "убран", "убрано модов", "removed", "mods removed");
            Part(failed, "не загружен", "не загружено модов", "not loaded:", "mods not loaded");
            if (ru.Count > 0)
                ModReport.Say(string.Join(", ", ru), string.Join(", ", en));
        }

        private static void Drop(LoadedMod mod)
        {
            loader.Unload(mod.Mod);
            loader.Remove(mod);
            if (mod.GameMeta is ModMetaData meta && RegistryMode.OldLoader)
                ModLoader.LoadedMods.Remove(meta);
            if (mod.Assembly == null)
                return;
            try
            {
                CleanUp(mod.Assembly);
            }
            catch (Exception e)
            {
                Log.Warn("Leftovers of " + mod.Info.Name + " not removed: " + e.Message);
            }
        }

        private static void CleanUp(Assembly assembly)
        {
            Unpatch(assembly);
            foreach (var type in new[] { typeof(SceneManager), typeof(Application), typeof(Camera), typeof(ModLoader), GameTypes.Find("ModAPI"), GameTypes.Find("ModEvents"), GameTypes.Find("DeSwitcherCompat") }.Where(t => t != typeof(ModLoader) || RegistryMode.OldLoader))
                Unsubscribe(type, assembly);
            DestroyObjects(assembly);
        }

        private static void Unpatch(Assembly assembly)
        {
            var harmony = new Harmony("deswitcher.refresh");
            foreach (var target in Harmony.GetAllPatchedMethods().ToList())
            {
                var info = Harmony.GetPatchInfo(target);
                if (info == null)
                    continue;
                foreach (var patch in info.Prefixes.Concat(info.Postfixes).Concat(info.Transpilers).Concat(info.Finalizers).ToList())
                    if (patch.PatchMethod?.Module.Assembly == assembly)
                        harmony.Unpatch(target, patch.PatchMethod);
            }
        }

        private static void Unsubscribe(Type type, Assembly assembly)
        {
            if (type == null)
                return;
            foreach (var field in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (field.IsInitOnly || field.IsLiteral || !typeof(MulticastDelegate).IsAssignableFrom(field.FieldType))
                    continue;
                if (!(field.GetValue(null) is Delegate current))
                    continue;
                var keep = current.GetInvocationList().Where(d => d.Method.Module.Assembly != assembly).ToArray();
                if (keep.Length != current.GetInvocationList().Length)
                    field.SetValue(null, Delegate.Combine(keep));
            }
        }

        private static void DestroyObjects(Assembly assembly)
        {
            foreach (var script in HeldPrefabs.All.SelectMany(p => p.GetComponents<MonoBehaviour>()).Where(s => s != null && s.GetType().Assembly == assembly).ToList())
                UnityEngine.Object.DestroyImmediate(script, true);
            foreach (var script in Resources.FindObjectsOfTypeAll<GameObject>().Where(o => o.scene.IsValid() || (o.hideFlags & HideFlags.DontSave) != 0).SelectMany(o => o.GetComponents<MonoBehaviour>()).ToList())
            {
                if (script == null || script.GetType().Assembly != assembly)
                    continue;
                bool alone = script.GetComponents<Component>().All(c => c == null || c is Transform || c.GetType().Assembly == assembly);
                UnityEngine.Object.Destroy(alone && script.transform.childCount == 0 ? (UnityEngine.Object)script.gameObject : script);
            }
        }
    }
}
