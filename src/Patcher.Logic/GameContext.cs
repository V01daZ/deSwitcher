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
            Version = GameLocator.Version(Game);
            RefreshInstalled();
            return true;
        }

        private bool guardLoaded;

        public void LoadGuard()
        {
            if (guardLoaded)
                return;
            string stateDir = Paths.State(Game);
            Directory.CreateDirectory(stateDir);
            State = GuardState.Load(stateDir);
            Lists = GuardLists.Load(stateDir, Download);
            guardLoaded = true;
        }

        public List<ModScan> ScanMods(Action<int, int> onProgress = null)
        {
            using (var scanner = new ScanService(CompilerExe, References(), ScanCacheDir))
                return scanner.ScanAll(Mods(), Lists, State, new[] { ShimDll }, onProgress);
        }

        private List<ModInfo> Mods()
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

        public void RefreshInstalled() =>
            Installed = File.Exists(Paths.Proxy(Game)) && File.Exists(Paths.DoorstopConfig(Game))
                && File.ReadAllText(Paths.DoorstopConfig(Game)).Contains(@"deSwitcher\deSwitcher.Boot.dll");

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

        private static byte[] Download(string url)
        {
            using (var client = new System.Net.WebClient())
            {
                client.Headers[System.Net.HttpRequestHeader.UserAgent] = "deSwitcher";
                return client.DownloadData(url);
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
                throw new InvalidOperationException("foreign-patch");
            if (!RunsFromGame)
                Payload.LayDown(payloadDir, Game);
            Loc.Save(Paths.Home(Game));
            foreach (string mark in new[] { "trial.txt", "rejected.txt" })
                File.Delete(Path.Combine(Paths.Home(Game), mark));
            if (Hook.IsApplied(GameLocator.ManagedDir(Game)))
                File.WriteAllText(Path.Combine(Paths.Home(Game), "migrated.txt"), "");
            Hook.Remove(GameLocator.ManagedDir(Game));
            File.Copy(Path.Combine(Paths.DoorstopSource(Game), "version.dll"), Paths.Proxy(Game), true);
            File.Copy(Path.Combine(Paths.DoorstopSource(Game), "doorstop_config.ini"), Paths.DoorstopConfig(Game), true);
            Installed = true;
        }

        public void Remove()
        {
            if (Installed)
            {
                File.Delete(Paths.Proxy(Game));
                File.Delete(Paths.DoorstopConfig(Game));
            }
            Hook.Remove(GameLocator.ManagedDir(Game));
            Payload.Clear(Game, RunsFromGame);
            Installed = false;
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
            || Hook.IsApplied(GameLocator.ManagedDir(Game)));

        public static bool GameRunning()
        {
            var running = System.Diagnostics.Process.GetProcessesByName("People Playground");
            foreach (var p in running)
                p.Dispose();
            return running.Length > 0;
        }

        public void SaveState() => State.Save(Paths.State(Game));

        public void Dispose()
        {
        }
    }
}
