using System;
using System.IO;
using System.Linq;
using System.Reflection;
using DeSwitcher.Core;
using HarmonyLib;

namespace DeSwitcher.Runtime
{
    public static class Bootstrap
    {
        public static readonly string Version = typeof(Bootstrap).Assembly.GetName().Version.ToString(3);
        public static string HomeDir { get; private set; }
        public static string CacheDir { get; private set; }
        public static Shape Shape { get; private set; }
        public static bool GuardReady { get; private set; }
        public static string UnsupportedReason { get; private set; }
        public static bool Ru { get; private set; }
        public static bool Mixed { get; private set; }
        public static readonly System.Collections.Generic.List<string> Broken = new System.Collections.Generic.List<string>();

        public static void MarkBroken(string feature, Exception e)
        {
            Broken.Add(feature);
            Log.Error("Hook point broken, feature off: " + feature + " - " + (e.InnerException ?? e).Message);
        }
        public static string GameDll => Path.Combine(Path.GetDirectoryName(HomeDir), "People Playground_Data", "Managed", "Assembly-CSharp.dll");

        public static void Start(Assembly game, string homeDir)
        {
            HomeDir = homeDir;
            try
            {
                string lang = Path.Combine(homeDir, "lang.txt");
                Ru = File.Exists(lang) && File.ReadAllText(lang).Trim() == "ru";
            }
            catch
            {
            }
            Log.Init(homeDir);
            Log.Info("deSwitcher runtime starting");

            var mixed = DeSwitcher.Boot.MixedFiles.InGame(homeDir, typeof(Bootstrap).Assembly.GetName().Version);
            if (mixed.Count > 0)
            {
                Mixed = true;
                UnsupportedReason = "files of different versions are mixed: " + string.Join(", ", mixed);
                Log.Error(UnsupportedReason + ". Close the game and the launcher, then install deSwitcher again");
                if (game != null)
                    ShowMixed(game);
                return;
            }
            Launch(game, homeDir);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void ShowMixed(Assembly game)
        {
            GameTypes.Init(game);
            var badge = new UnityEngine.GameObject("deSwitcher");
            UnityEngine.Object.DontDestroyOnLoad(badge);
            badge.AddComponent<Overlay>();
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void Launch(Assembly game, string homeDir)
        {
            CrashGuard.Init();

            try
            {
                Guard.Load(homeDir);
                GuardReady = true;
            }
            catch (Exception e)
            {
                GuardReady = false;
                Log.Error("Guard failed to load: " + e);
            }

            if (game == null)
            {
                UnsupportedReason = "Assembly-CSharp not found";
                Log.Error(UnsupportedReason);
                return;
            }

            GameTypes.Init(game);
            PrepareCache(game);

            Shape = GameShape.Detect(GameDll);
            Log.Info("Game shape: " + Shape);

            var ui = new UnityEngine.GameObject("deSwitcher");
            UnityEngine.Object.DontDestroyOnLoad(ui);
            ui.AddComponent<DangerWindow>();
            ui.AddComponent<Overlay>();

            if (Shape == Shape.Unsupported || !GuardReady)
            {
                UnsupportedReason = !GuardReady ? "protection could not start" : "this game version is not supported yet";
                return;
            }

            try
            {
                var harmony = new Harmony("com.deswitchstudio.deswitcher");
                string dll = Shape == Shape.Registry ? "deSwitcher.Modes.dll" : "deSwitcher.Legacy.dll";
                string entryType = Shape == Shape.Registry ? "DeSwitcher.Modes.Entry" : "DeSwitcher.Legacy.Entry";
                var modes = Assembly.LoadFrom(Path.Combine(homeDir, dll));
                modes.GetType(entryType, true)
                    .GetMethod("Apply")
                    .Invoke(null, new object[] { harmony, game });
                new System.Threading.Thread(CheckLoaders) { IsBackground = true }.Start();
                try
                {
                    var menuAwake = HarmonyLib.AccessTools.Method(GameTypes.Find("MenuController"), "Awake");
                    harmony.Patch(menuAwake, postfix: new HarmonyLib.HarmonyMethod(typeof(Bootstrap), nameof(AfterMenuAwake)));
                }
                catch (Exception e)
                {
                    MarkBroken("MenuController.Awake", e);
                }
                Log.Info("Patches applied for " + Shape + " mode");
            }
            catch (Exception e)
            {
                UnsupportedReason = "could not install the mod loader";
                Log.Error("Patch failed: " + (e.InnerException ?? e));
            }
        }

        private static void CheckLoaders()
        {
            try
            {
                string rival = ForeignLoaders.ActiveRePpg(Path.GetDirectoryName(HomeDir));
                if (rival != null)
                {
                    Log.Warn("RE_PPG is active too, mods would load twice");
                    DangerQueue.AddRival(rival);
                }
                foreach (string path in ForeignLoaders.Find(Path.GetDirectoryName(HomeDir), Path.Combine(HomeDir, "Doorstop", "version.dll")))
                {
                    string hash = ForeignLoaders.Hash(path);
                    if (Guard.State.TrustedHashes.Contains(hash))
                        continue;
                    Log.Warn("Foreign code loader: " + path);
                    DangerQueue.AddLoader(path, hash);
                }
            }
            catch (Exception e)
            {
                Log.Warn("Loader check failed: " + e.Message);
            }
        }

        private static void PrepareCache(Assembly game)
        {
            string root = Path.Combine(HomeDir, "Cache");
            string key = game.ManifestModule.ModuleVersionId.ToString("N").Substring(0, 12)
                + "-" + typeof(Bootstrap).Assembly.ManifestModule.ModuleVersionId.ToString("N").Substring(0, 8);
            CacheDir = Path.Combine(root, key);
            try
            {
                Directory.CreateDirectory(CacheDir);
                foreach (string dir in Directory.GetDirectories(root))
                    if (!string.Equals(Path.GetFileName(dir), key, StringComparison.OrdinalIgnoreCase))
                        Directory.Delete(dir, true);
                foreach (string file in Directory.GetFiles(root))
                    File.Delete(file);
            }
            catch (Exception e)
            {
                Log.Warn("Cache prune failed: " + e.Message);
            }
        }

        private static void AfterMenuAwake(object __instance)
        {
            MenuSwitch.Attach(__instance);
            ConfirmUpdate();
        }

        internal static void ConfirmUpdate()
        {
            try
            {
                string trial = Path.Combine(HomeDir, "trial.txt");
                if (!File.Exists(trial))
                    return;
                File.Delete(trial);
                Log.Info("Menu reached, update " + Version + " confirmed");
            }
            catch (Exception e)
            {
                Log.Warn("Update trial mark not removed: " + e.Message);
            }
        }

        public static string[] ReferenceLocations(Assembly game)
        {
            string managed = Path.GetDirectoryName(GameDll);
            return Directory.GetFiles(managed, "*.dll")
                .Where(f =>
                {
                    string name = Path.GetFileName(f);
                    return name.StartsWith("UnityEngine", StringComparison.Ordinal)
                        || name.StartsWith("Unity.", StringComparison.Ordinal)
                        || name == "Assembly-CSharp.dll"
                        || name == "Assembly-CSharp-firstpass.dll"
                        || name == "netstandard.dll"
                        || name == "mscorlib.dll"
                        || name == "System.dll"
                        || name == "System.Core.dll"
                        || name == "Newtonsoft.Json.dll"
                        || name == "Ceras.dll"
                        || name == "Caching.dll"
                        || name == "ModModels.dll";
                })
                .Select(f => Path.GetFileName(f) == "Assembly-CSharp.dll" && File.Exists(f + ".deswitcher.bak") ? f + ".deswitcher.bak" : f)
                .Concat(new[] { Path.Combine(HomeDir, "deSwitcher.Shim.dll") })
                .ToArray();
        }
    }
}
