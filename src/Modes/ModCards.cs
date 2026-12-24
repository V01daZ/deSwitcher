using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using DeSwitcher.Core;
using DeSwitcher.Runtime;

namespace DeSwitcher.Modes
{
    internal sealed class ModCard
    {
        public Mod Mod;
        public CSharpModInfo Info;
        public LoadedMod Loaded;
        public ModReportEntry Report;
        public ModRef Ref;
        public string Key;
        public string Name;
        public string Author = "";
        public string Folder;
        public bool On;
        public bool Held;
        public bool Twin;
        public bool BothOn;

        public bool Blocked => Mod == null || Mod.HasErrors;
        public bool Waiting => Report != null && !Report.Loaded && !Report.Failed;
        public bool Broken => !Held && !Waiting && (Report != null && Report.Failed || Mod != null && Mod.HasErrors);
        public bool Stumbled => Loaded != null && (Loaded.StartError != null || Loaded.NoEntry);
        public bool Workshop => Info != null ? Info.WorkshopItem != null : Mod != null && Mod.IsFromWorkshop();
        public string WorkshopId => Info != null ? ItemSource.WorkshopId(Info) : Mod?.GetWorkshopId();
        public string Page => Info != null ? ItemSource.Page(Info) : Ref?.Page;
        public int LoadMs => Loaded == null ? 0 : Loaded.PrepareMs + Loaded.LoadMs + Loaded.MainMs;
    }

    internal sealed class ModFact
    {
        public long Size;
        public DateTime Installed;
        public DateTime Updated;
    }

    internal static class ModFacts
    {
        private static readonly ConcurrentDictionary<string, ModFact> known = new ConcurrentDictionary<string, ModFact>(StringComparer.OrdinalIgnoreCase);
        private static readonly ConcurrentQueue<KeyValuePair<string, string>> queue = new ConcurrentQueue<KeyValuePair<string, string>>();
        private static int running;
        public static volatile int Version;

        public static ModFact Of(string folder) => folder != null && known.TryGetValue(folder, out var fact) ? fact : null;

        public static void Forget(string folder)
        {
            if (folder != null)
                known.TryRemove(folder, out _);
        }

        public static void Learn(IEnumerable<ModCard> cards)
        {
            foreach (var card in cards)
            {
                if (card.Folder == null || known.ContainsKey(card.Folder))
                    continue;
                queue.Enqueue(new KeyValuePair<string, string>(card.Folder, card.Info?.WorkshopItem));
            }
            Wake();
        }

        private static void Wake()
        {
            if (!queue.IsEmpty && Interlocked.CompareExchange(ref running, 1, 0) == 0)
                new Thread(Work) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();
        }

        private static void Work()
        {
            try
            {
                Dictionary<string, long> times = null;
                while (queue.TryDequeue(out var job))
                {
                    if (known.ContainsKey(job.Key))
                        continue;
                    if (job.Value != null && times == null)
                        times = Times();
                    var fact = Measure(job.Key);
                    if (job.Value != null && times.TryGetValue(job.Value, out long at))
                        fact.Updated = DateTimeOffset.FromUnixTimeSeconds(at).LocalDateTime;
                    known[job.Key] = fact;
                }
            }
            catch (Exception e)
            {
                Log.Warn("Mod sizes not read: " + e.Message);
            }
            finally
            {
                Interlocked.Exchange(ref running, 0);
                Version++;
                Wake();
            }
        }

        private static Dictionary<string, long> Times() => WorkshopFolders.Times(Path.GetFullPath(".")) ?? new Dictionary<string, long>();

        private static ModFact Measure(string folder)
        {
            var fact = new ModFact();
            try
            {
                if (File.Exists(folder))
                {
                    var one = new FileInfo(folder);
                    return new ModFact { Size = one.Length, Installed = one.CreationTime, Updated = one.LastWriteTime };
                }
                fact.Installed = Directory.GetCreationTime(folder);
                foreach (string file in SafeDir.EnumerateFiles(folder, "*"))
                {
                    var info = new FileInfo(file);
                    fact.Size += info.Length;
                    if (info.LastWriteTime > fact.Updated && !string.Equals(info.Name, "mod.json", StringComparison.OrdinalIgnoreCase))
                        fact.Updated = info.LastWriteTime;
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
            }
            return fact;
        }

        private static string Number(double value, string format) =>
            value.ToString(format, System.Globalization.CultureInfo.InvariantCulture).Replace(".", Kit.T(",", "."));

        public static string SizeText(long bytes) => bytes < 1024 * 1024
            ? Math.Max(1, bytes / 1024) + Kit.T(" КБ", " KB")
            : Number(bytes / 1048576.0, bytes < 10 * 1048576 ? "0.0" : "0") + Kit.T(" МБ", " MB");

        public static string DateText(DateTime date) => date.Year < 2000 ? "" : date.ToString(Kit.T("dd.MM.yyyy", "yyyy-MM-dd"), System.Globalization.CultureInfo.InvariantCulture);

        public static string TimeText(int ms) => ms < 1000 ? ms + Kit.T(" мс", " ms") : Number(ms / 1000.0, "0.0") + Kit.T(" с", " s");
    }

    internal static class Profiles
    {
        private static ModsBook book;

        private static string FileName => Path.Combine(Bootstrap.HomeDir, "mods.json");
        public static string Folder => Path.Combine(Bootstrap.HomeDir, "Profiles");

        public static ModsBook Book
        {
            get
            {
                if (book != null)
                    return book;
                book = Store.Read<ModsBook>(FileName, out string problem).Clean();
                if (problem != null)
                    Log.Warn("Profiles not read: " + problem);
                return book;
            }
        }

        public static void Save()
        {
            try
            {
                Store.Write(FileName, Book);
            }
            catch (Exception e)
            {
                Log.Warn("Profiles not saved: " + e.Message);
                ModReport.Say("не получилось сохранить профили", "profiles were not saved");
            }
        }

        public static void Forget() => book = null;

        public static string Export(ModProfile profile)
        {
            Directory.CreateDirectory(Folder);
            string name = new string(profile.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray()).Trim(' ', '.');
            string file = Path.Combine(Folder, (name == "" ? "mods" : name) + ".json");
            SafeFile.Write(file, ModPack.ToJson(profile));
            return file;
        }

        public static List<string> Files()
        {
            try
            {
                return Directory.Exists(Folder) ? Directory.GetFiles(Folder, "*.json").OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase).ToList() : new List<string>();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return new List<string>();
            }
        }
    }

    internal static class Held
    {
        private static string Game => Path.GetDirectoryName(Bootstrap.HomeDir);

        public static List<CSharpModInfo> List()
        {
            try
            {
                return HeldMods.List(Game).Select(m => CSharpModInfo.Read(m.Folder)).Where(i => i != null).ToList();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return new List<CSharpModInfo>();
            }
        }

        public static void Back(string folder)
        {
            string target = HeldMods.Back(Game, folder);
            Log.Info("Returned from quarantine: " + target);
            Protection.Note(SecurityBook.Back, Path.GetFileName(target));
        }
    }
}
