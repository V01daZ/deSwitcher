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
        public static Trouble Trouble => failure != Trouble.None ? failure : Broken.Count > 0 ? Trouble.Features : Trouble.None;
        private static Trouble failure;
        public static readonly System.Collections.Generic.List<string> Broken = new System.Collections.Generic.List<string>();

        public static void SwitchLanguage()
        {
            Health.SaveLanguage(HomeDir, !Ru);
            Speak(!Ru);
        }

        public static event Action LanguageChanged;

        public static void RereadLanguage() => Speak(Health.IsRussian(HomeDir));

        private static void Speak(bool ru)
        {
            if (ru == Ru)
                return;
            Ru = ru;
            LanguageChanged?.Invoke();
        }

        public static void MarkBroken(string feature, Exception e)
        {
            Broken.Add(feature);
            Log.Error("Hook point broken, feature off: " + feature + " - " + (e.InnerException ?? e).Message);
        }
        public static string GameVersion
        {
            get
            {
                try
                {
                    var info = GameTypes.Find("GameInfo");
                    object version = AccessTools.Field(info, "Version")?.GetValue(null) ?? AccessTools.Property(info, "Version")?.GetValue(null, null);
                    if (version != null)
                        return version.ToString();
                }
                catch (Exception e)
                {
                    Log.Warn("Game version not read: " + e.Message);
                }
                return UnityEngine.Application.version == "" ? "unknown" : UnityEngine.Application.version;
            }
        }

        public static string GameDll => Path.Combine(Path.GetDirectoryName(HomeDir), "People Playground_Data", "Managed", "Assembly-CSharp.dll");

        public static void Start(Assembly game, string homeDir)
        {
            HomeDir = homeDir;
            Ru = Health.IsRussian(homeDir);
            Log.Init(homeDir);
            Log.Info("deSwitcher runtime starting");
            UnityEngine.Debug.Log("deSwitcher is running, version " + Version);
            if (InGameCompiler.Wine != null)
                Log.Info("Linux: Wine " + InGameCompiler.Wine);

            string guardError = null;
            CrashGuard.Init();
            SafeMode.Watch();

            try
            {
                Guard.Load(homeDir);
                GuardReady = true;
            }
            catch (Exception e)
            {
                GuardReady = false;
                guardError = e.Message;
                Log.Error("Guard failed to load: " + e);
            }

            if (game == null)
            {
                Fail(Trouble.Game, "Assembly-CSharp not found");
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
                if (GuardReady)
                    Fail(Trouble.Game, "unknown game version");
                else
                    Fail(Trouble.Protection, guardError);
                return;
            }

            try
            {
                var harmony = new Harmony("com.deswitchstudio.deswitcher");
                ModSupport.Apply(harmony, game, GameDll);
                string dll = Shape == Shape.Registry ? "deSwitcher.Modes.dll" : "deSwitcher.Legacy.dll";
                string missing = DeSwitcher.Boot.MixedFiles.MissingFor(homeDir, dll, Shape == Shape.Registry);
                if (missing != null)
                    Fail(Trouble.Files, missing + " is missing");
                if (missing == dll)
                    return;
                string entryType = Shape == Shape.Registry ? "DeSwitcher.Modes.Entry" : "DeSwitcher.Legacy.Entry";
                var modes = Assembly.LoadFrom(Path.Combine(homeDir, dll));
                OwnPatches.Own(modes);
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
                Fail(Trouble.Loader, (e.InnerException ?? e).Message);
                Log.Error("Patch failed: " + (e.InnerException ?? e));
            }
        }

        private static void Fail(Trouble trouble, string reason)
        {
            failure = trouble;
            UnsupportedReason = reason;
            Log.Error("Trouble, " + trouble + ": " + reason);
        }

        private static void CheckLoaders()
        {
            try
            {
                string own = SecondDoor.Source(HomeDir, Path.GetDirectoryName(HomeDir));
                string rival = ForeignLoaders.ActiveRePpg(Path.GetDirectoryName(HomeDir), own);
                if (rival != null)
                {
                    Log.Warn("RE_PPG is active too, mods would load twice");
                    DangerQueue.AddRival(rival);
                }
                foreach (string path in ForeignLoaders.Find(Path.GetDirectoryName(HomeDir), own))
                {
                    string hash = ForeignLoaders.Hash(path);
                    if (Guard.State.TrustedHashes.Contains(hash))
                        continue;
                    Log.Warn("Foreign code loader: " + path);
                    Protection.Note(SecurityBook.LoaderFound, Path.GetFileName(path), null, hash);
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
                + "-" + typeof(Bootstrap).Assembly.ManifestModule.ModuleVersionId.ToString("N").Substring(0, 8) + ShimMark();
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

        private static string ShimMark()
        {
            try
            {
                using (var sha = System.Security.Cryptography.SHA256.Create())
                    return "-" + BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(Path.Combine(HomeDir, "deSwitcher.Shim.dll"))), 0, 4).Replace("-", "").ToLowerInvariant();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return "";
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
                .Select(f => Path.GetFileName(f) == "Assembly-CSharp.dll" ? GameFile.Clean(f) : f)
                .Concat(new[] { GameFile.Shim(GameFile.Clean(GameDll), Path.Combine(HomeDir, "deSwitcher.Shim.dll"), Path.Combine(CacheDir, "Shim")) })
                .ToArray();
        }
    }
}
