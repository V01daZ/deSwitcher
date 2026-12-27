using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeSwitcher.Core;

namespace DeSwitcher.Patcher.Logic
{
    public sealed class GameContext : IDisposable
    {
        public string Game { get; private set; }
        public string Version { get; private set; } = "?";
        public bool Installed { get; private set; }
        public GuardLists Lists { get; private set; } = GuardLists.Empty;
        public GuardState State { get; private set; } = new GuardState();

        private readonly string payloadDir;

        public GameContext(string payloadDir)
        {
            this.payloadDir = Path.GetFullPath(payloadDir).TrimEnd(Path.DirectorySeparatorChar);
        }

        public string InGameDir
        {
            get
            {
                string parent = Path.GetDirectoryName(payloadDir);
                return Path.GetFileName(payloadDir) == "deSwitcher" && GameLocator.IsGame(parent) ? parent : null;
            }
        }

        public bool RunsFromGame => InGameDir != null && Game != null
            && string.Equals(Path.GetFullPath(Game).TrimEnd(Path.DirectorySeparatorChar), InGameDir, StringComparison.OrdinalIgnoreCase);

        public bool Locate(string dir = null)
        {
            string found = dir ?? InGameDir ?? (GameLocator.IsGame(payloadDir) ? payloadDir : GameLocator.Find());
            if (found == null || !GameLocator.IsGame(found))
                return false;
            Game = found;
            modern = null;
            Version = GameLocator.Version(Game);
            RefreshInstalled();
            return true;
        }

        private bool? modern;

        public bool Modern
        {
            get
            {
                if (modern == null)
                    try
                    {
                        modern = GameShape.Detect(Hook.OriginalGameDll(GameLocator.ManagedDir(Game))) == Shape.Registry;
                    }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                    {
                        return true;
                    }
                return modern.Value;
            }
        }

        private bool guardLoaded;
        private volatile bool stopped, offline;

        public bool CanCheck => File.Exists(CompilerExe);

        public void StopScan(bool stop) => stopped = stop;

        public void LoadGuard()
        {
            if (guardLoaded)
                return;
            string stateDir = Paths.State(Game);
            offline = false;
            Directory.CreateDirectory(stateDir);
            stateTime = StateTime();
            State = GuardState.Load(stateDir);
            Lists = GuardLists.Load(stateDir, Download);
            guardLoaded = true;
        }

        public List<ModScan> ScanMods(List<ModInfo> mods, Action<int, int> onProgress = null)
        {
            using (var scanner = new ScanService(CompilerExe, References(), ScanCacheDir))
                return scanner.ScanAll(mods, Lists, State, new[] { GameFile.Shim(Hook.OriginalGameDll(GameLocator.ManagedDir(Game)), ShimDll, Path.Combine(ScanCacheDir, "Shim")) }, onProgress, () => stopped);
        }

        public List<ModInfo> ListMods()
        {
            var mods = ModMeta.All(Paths.Mods(Game));
            if (GameShape.Detect(Hook.OriginalGameDll(GameLocator.ManagedDir(Game))) == Shape.Registry)
                mods.AddRange(ModMeta.Workshop(Game, mods));
            return mods;
        }

        private string ScanCacheDir =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "deSwitcher", "scan-cache");

        public static bool CanWrite(string dir)
        {
            try
            {
                string probe = Path.Combine(dir, ".dsw_write_test");
                File.WriteAllText(probe, "");
                File.Delete(probe);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public void RefreshInstalled() => Installed = (File.Exists(Paths.Proxy(Game)) || SecondDoor.IsOurs(Game, OwnProxy)) && OwnConfig();

        private string OwnProxy => SecondDoor.Source(Paths.Home(Game));

        public bool Leftover => Game != null && !Installed && (OwnConfig() || File.Exists(Path.Combine(Paths.Home(Game), "deSwitcher.Core.dll")));

        private bool OwnConfig() =>
            File.Exists(Paths.DoorstopConfig(Game)) && File.ReadAllText(Paths.DoorstopConfig(Game)).Contains(@"deSwitcher\deSwitcher.Boot.dll");

        private void KeepOther()
        {
            if (OwnConfig())
                return;
            string source = Path.Combine(Paths.DoorstopSource(Game), "version.dll");
            if (File.Exists(Paths.Proxy(Game)) && Payload.Differ(source, Paths.Proxy(Game)))
                File.Copy(Paths.Proxy(Game), Paths.Proxy(Game) + Before, true);
            if (File.Exists(Paths.DoorstopConfig(Game)))
                File.Copy(Paths.DoorstopConfig(Game), Paths.DoorstopConfig(Game) + Before, true);
        }

        private static void PutBack(string file)
        {
            if (!File.Exists(file + Before))
                return;
            if (File.Exists(file))
                File.Delete(file + Before);
            else
                File.Move(file + Before, file);
        }

        public const string Before = ".before-deswitcher";

        public string CompilerExe => Path.Combine(payloadDir, "Compiler", "deSwitcher.Compiler.exe");
        public string ShimDll => Path.Combine(payloadDir, "deSwitcher.Shim.dll");

        private string[] References()
        {
            string managed = GameLocator.ManagedDir(Game);
            return Directory.GetFiles(managed, "*.dll")
                .Where(f =>
                {
                    string n = Path.GetFileName(f);
                    return n.StartsWith("UnityEngine", StringComparison.Ordinal)
                        || n.StartsWith("Unity.", StringComparison.Ordinal)
                        || n == "Assembly-CSharp.dll" || n == "Assembly-CSharp-firstpass.dll"
                        || n == "netstandard.dll" || n == "mscorlib.dll" || n == "System.dll"
                        || n == "System.Core.dll" || n == "Newtonsoft.Json.dll" || n == "Ceras.dll"
                        || n == "ModModels.dll" || n == "Caching.dll";
                })
                .Select(f => Path.GetFileName(f) == "Assembly-CSharp.dll" ? Hook.OriginalGameDll(managed) : f)
                .ToArray();
        }

        private byte[] Download(string url)
        {
            if (stopped || offline)
                throw new System.Net.WebException("offline");
            try
            {
                using (var client = new QuickClient())
                {
                    client.Headers[System.Net.HttpRequestHeader.UserAgent] = "deSwitcher";
                    return client.DownloadData(url);
                }
            }
            catch (System.Net.WebException e) when (e.Status == System.Net.WebExceptionStatus.Timeout)
            {
                offline = true;
                throw;
            }
        }

        private sealed class QuickClient : System.Net.WebClient
        {
            protected override System.Net.WebRequest GetWebRequest(Uri address)
            {
                var request = base.GetWebRequest(address);
                request.Timeout = 10000;
                if (request is System.Net.HttpWebRequest http)
                    http.ReadWriteTimeout = 10000;
                return request;
            }
        }

        public List<ForeignPatch> DetectForeign() => ForeignPatches.Detect(Game);

        public void CleanForeign()
        {
            foreach (var patch in ForeignPatches.Detect(Game))
                ForeignPatches.Clean(Game, patch);
        }

        public void Install()
        {
            if (ForeignPatches.Detect(Game).Count > 0)
                throw new GameFilesException();
            Unlock();
            string managed = GameLocator.ManagedDir(Game);
            bool applied = Hook.IsApplied(managed);
            if (applied && !File.Exists(Paths.Backup(Game)))
                throw new GameFilesException();
            if (!RunsFromGame)
                Payload.LayDown(payloadDir, Game);
            Loc.Save(Paths.Home(Game));
            foreach (string mark in new[] { "trial.txt", "rejected.txt" })
                File.Delete(Path.Combine(Paths.Home(Game), mark));
            if (applied)
                File.WriteAllText(Path.Combine(Paths.Home(Game), "migrated.txt"), "");
            Hook.Remove(managed);
            KeepOther();
            File.Copy(Path.Combine(Paths.DoorstopSource(Game), "version.dll"), Paths.Proxy(Game), true);
            File.Copy(Path.Combine(Paths.DoorstopSource(Game), "doorstop_config.ini"), Paths.DoorstopConfig(Game), true);
            SecondDoor.Put(Game, OwnProxy);
            RefreshInstalled();
            if (!Installed)
                throw new IOException(Loc.T("file.gone"));
        }

        private void Unlock()
        {
            foreach (string path in new[] { Paths.Home(Game), Paths.Proxy(Game), Paths.DoorstopConfig(Game), Paths.Proxy(Game) + Before, Paths.DoorstopConfig(Game) + Before, Path.Combine(GameLocator.ManagedDir(Game), "Assembly-CSharp.dll") })
                DeSwitcher.Core.SafeFile.Unlock(path);
        }

        public void Remove()
        {
            Unlock();
            if (OwnConfig())
            {
                File.Delete(Paths.Proxy(Game));
                SecondDoor.Take(Game, OwnProxy);
                File.Delete(Paths.DoorstopConfig(Game));
                PutBack(Paths.Proxy(Game));
                PutBack(Paths.DoorstopConfig(Game));
            }
            Hook.Remove(GameLocator.ManagedDir(Game));
            Payload.Clear(Game, RunsFromGame);
            Installed = false;
            guardLoaded = false;
            if (Hook.IsApplied(GameLocator.ManagedDir(Game)))
                throw new GameFilesException();
        }

        public bool PayloadOlder()
        {
            var installed = VersionIn(Paths.Home(Game));
            var offered = VersionIn(payloadDir);
            return !RunsFromGame && installed != null && offered != null && offered < installed;
        }

        private static Version VersionIn(string dir)
        {
            string core = Path.Combine(dir, "deSwitcher.Core.dll");
            if (File.Exists(core))
            {
                try
                {
                    var real = System.Reflection.AssemblyName.GetAssemblyName(core).Version;
                    return new Version(real.Major, real.Minor, Math.Max(0, real.Build));
                }
                catch (BadImageFormatException)
                {
                }
            }
            string file = Path.Combine(dir, "version.txt");
            return File.Exists(file) && System.Version.TryParse(File.ReadAllText(file).Trim(), out var v) ? v : null;
        }

        public bool PayloadOutdated() => !PayloadOlder() && (
            (!RunsFromGame && Payload.Differs(payloadDir, Game))
            || Payload.Differ(Path.Combine(payloadDir, "Doorstop", "version.dll"), Paths.Proxy(Game))
            || SecondDoor.Missing(Game, SecondDoor.Source(payloadDir))
            || Hook.IsApplied(GameLocator.ManagedDir(Game)));

        public static bool GameRunning()
        {
            var running = System.Diagnostics.Process.GetProcessesByName("People Playground");
            foreach (var p in running)
                p.Dispose();
            return running.Length > 0;
        }

        private DateTime stateTime;

        private DateTime StateTime() => File.GetLastWriteTimeUtc(GuardState.FileOf(Paths.State(Game)));

        public void Trust(params string[] hashes)
        {
            State = GuardState.Change(Paths.State(Game), State, hashes, null);
            stateTime = StateTime();
        }

        public bool Reread()
        {
            if (!guardLoaded || Game == null || StateTime() == stateTime)
                return false;
            var fresh = GuardState.Load(Paths.State(Game));
            if (fresh.Unread)
                return false;
            stateTime = StateTime();
            State = fresh;
            return true;
        }

        public HashSet<string> KeptOff() => new HashSet<string>(Store.Read<SecurityBook>(Path.Combine(Paths.Home(Game), "security.json"), out _).Clean().KeptOff);

        public void Dispose()
        {
        }
    }
}
