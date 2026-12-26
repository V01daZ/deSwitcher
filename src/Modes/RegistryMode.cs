using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using DeSwitcher.Runtime;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;

namespace DeSwitcher.Modes
{
    internal static class RegistryMode
    {
        private static CSharpModLoader loader;

        public static void Apply(Harmony harmony, Assembly game)
        {
            loader = new CSharpModLoader(game);

            try
            {
                WireCompat();
            }
            catch (Exception e)
            {
                Bootstrap.MarkBroken("spawn events", e);
            }

            TryPatch(harmony, "ModLoadStep", "Load", prefix: nameof(BeforeLoadStep));
            TryPatch(harmony, "CatalogBehaviour", "Populate", postfix: nameof(AfterPopulate));
            TryPatch(harmony, "CatalogBehaviour", "PerformInstantiation", postfix: nameof(AfterInstantiate));
            TryPatch(harmony, "ObjectState", "CreateNew", postfix: nameof(AfterCreateNew));
            TryPatchTiles(harmony, "CreateItemButtons", nameof(AfterItemButtons));
            TryPatchTiles(harmony, "set_SelectedCategory", nameof(AfterCategory));
            TryPatchTiles(harmony, "SetFilter", nameof(AfterFilter));

            TryPatchLook(harmony, typeof(CatalogBehaviour), "set_SelectedCategory", nameof(BeforeCategory), true);
            TryPatchLook(harmony, typeof(ModListUiBehaviour), "UpdateUi", nameof(BeforeModList), true);
            TryPatchLook(harmony, typeof(CatalogBehaviour), "SetCategory", nameof(BeforeSetCategory), true);
            TryPatchLook(harmony, typeof(CatalogBehaviour), "SetFilter", nameof(BeforeFilter), true);
            TryPatchLook(harmony, typeof(CatalogBehaviour), "CreateCategoryButtons", nameof(AfterCategoryButtons), false);
            TryPatchLook(harmony, typeof(CatalogDropdownBehaviour), "Drop", nameof(BeforeDrop), true);
            TryPatchLook(harmony, typeof(ContextMenuBehaviour), "MergeButtons", nameof(AfterMenuButtons), false);
            TryPatchLook(harmony, typeof(ItemButtonBehaviour), "OnPointerDown", nameof(BeforeTilePressed), true);
            TryPatchLook(harmony, typeof(ItemButtonBehaviour), "ShowInfoDialog", nameof(BeforeSaveInfo), true);
            TryPatchLook(harmony, typeof(ItemButtonBehaviour), "ShowInfoDialog", nameof(AfterSaveInfo), false);
            TryPatchLook(harmony, typeof(ContraptionSerialiser), "SaveContraption", nameof(AfterSaved), false);
            TryPatchSpawn(harmony);
            TryPatchCatalogStart(harmony);
            TryPatchLook(harmony, typeof(HasTooltipBehaviour), "OnPointerEnter", nameof(BeforeTipShown), true);
            TryPatchLook(harmony, typeof(HasTooltipBehaviour), "OnPointerExit", nameof(BeforeTipHidden), true);
            TryPatchLook(harmony, typeof(CatalogToggleBehaviour), "Update", nameof(AfterCatalogToggle), false);
            TryPatchLook(harmony, typeof(CatalogBehaviour), "SaveToyboxElementSize", nameof(BeforeSaveWidth), true);
            TryPatchLook(harmony, typeof(ContextMenuBehaviour), "Show", nameof(BeforeContextMenu), true);

            GameText.Apply(harmony);
            GameFixes.Apply(harmony, loader.GameMetaForAssembly);
            HeldPrefabs.Watch();
            AdGuard.Apply(harmony);

            ModLoaderRegistry.AddLoader(loader);
            Log.Info("CSharpModLoader registered" + (OldLoader ? "" : " without the old mod list"));

            new GameObject("deSwitcherInit").AddComponent<ModInitDriver>();
            Diagnostics.Mods = Troubles.Report;
            SafeMode.Left += () =>
            {
                loader.Clear();
                Preload();
            };
            SafeMode.Decide(CrashGuard.Blamed);
            Preload();
        }

        private static bool preloadStarted;

        private static void TryPatchTiles(Harmony harmony, string method, string postfix)
        {
            try
            {
                harmony.Patch(AccessTools.Method(typeof(CatalogBehaviour), method), postfix: new HarmonyMethod(typeof(RegistryMode), postfix));
            }
            catch (Exception e)
            {
                Log.Warn("Link tiles are off: " + e.Message);
            }
        }

        private static void TryPatchLook(Harmony harmony, Type type, string method, string patch, bool before)
        {
            try
            {
                var own = new HarmonyMethod(typeof(RegistryMode), patch);
                harmony.Patch(AccessTools.Method(type, method), prefix: before ? own : null, postfix: before ? null : own);
            }
            catch (Exception e)
            {
                Log.Warn(type.Name + "." + method + " kept as it is: " + e.Message);
            }
        }

        private static void TryPatchSpawn(Harmony harmony)
        {
            try
            {
                harmony.Patch(AccessTools.Method(typeof(CatalogBehaviour), "Spawn", new[] { typeof(SpawnableAsset), typeof(bool) }), postfix: new HarmonyMethod(typeof(RegistryMode), nameof(AfterUserSpawn)));
            }
            catch (Exception e)
            {
                Log.Warn("Recently used items are off: " + e.Message);
            }
        }

        private static bool BeforeTilePressed(ItemButtonBehaviour __instance, PointerEventData eventData)
        {
            bool asked = false;
            Tiles(() => asked = SaveMods.Pressed(__instance, eventData));
            return !asked;
        }

        private static void BeforeSaveInfo(ItemButtonBehaviour __instance) => Tiles(() => SaveMods.Heal(__instance.Local));

        private static void AfterSaveInfo(ItemButtonBehaviour __instance) => Tiles(() => SaveMods.Describe(__instance.Local));

        private static void AfterSaved(ContraptionMetaData __result) => Tiles(() => SaveMods.Saved(__result));

        private static void AfterUserSpawn(SpawnableAsset e) => Tiles(() => Shelves.Spawned(e));

        private static bool BeforeSetCategory(CatalogBehaviour __instance, Category category)
        {
            bool own = false;
            Tiles(() => own = Shelves.Select(__instance, category));
            return !own;
        }

        private static bool BeforeFilter(CatalogBehaviour __instance, string filter)
        {
            bool done = false;
            Tiles(() => done = Shelves.Filter(__instance, filter));
            return !done;
        }

        private static void AfterCategoryButtons(CatalogBehaviour __instance) => Tiles(() =>
        {
            Kit.Learn(__instance.TooltipText, null);
            Shelves.Buttons(__instance);
        });

        private static bool BeforeDrop(CatalogDropdownBehaviour __instance, ref bool ___clicked, float ___itemY, float ___moveAmount)
        {
            try
            {
                return Shelves.Drop(__instance, ref ___clicked, ___itemY, ___moveAmount);
            }
            catch (Exception e)
            {
                Log.Warn("Category rows failed: " + e);
                return true;
            }
        }

        private static void AfterMenuButtons(List<ContextMenuButton> __result) => Tiles(() => ItemSource.AddToMenu(__result));

        private static void TryPatchCatalogStart(Harmony harmony)
        {
            try
            {
                harmony.Patch(AccessTools.Method(typeof(CatalogBehaviour), "Start"), finalizer: new HarmonyMethod(typeof(RegistryMode), nameof(AfterCatalogStart)));
            }
            catch (Exception e)
            {
                Log.Warn("Catalog stays where it is: " + e.Message);
            }
        }

        private static readonly FieldInfo[] buttonLists = { AccessTools.Field(typeof(CatalogBehaviour), "items"), AccessTools.Field(typeof(CatalogBehaviour), "contraptions") };

        private static void BeforeCategory(CatalogBehaviour __instance)
        {
            int lost = 0;
            foreach (var field in buttonLists)
                if (field?.GetValue(__instance) is List<ItemButtonBehaviour> buttons)
                    lost += buttons.RemoveAll(b => b == null);
            if (lost > 0)
                Log.Warn("Catalog had " + lost + " removed buttons, tabs cleaned");
        }

        private static bool BeforeSaveWidth() => !CatalogDock.Moved;

        private static bool BeforeContextMenu() => !CatalogDock.Owns();

        private static bool BeforeTipShown(HasTooltipBehaviour __instance) => !Details.Enter(__instance);

        private static bool BeforeTipHidden(HasTooltipBehaviour __instance) => !Details.Exit(__instance);

        private static bool ownPage = true;

        private static bool BeforeModList(ModListUiBehaviour __instance, ref bool ___needsUpdate)
        {
            if (!ownPage)
                return true;
            try
            {
                if (PageChoice.Standard(__instance))
                {
                    ModsPage.Give(__instance);
                    return true;
                }
                if (!ModsPage.Take(__instance))
                    return true;
                ___needsUpdate = false;
                return false;
            }
            catch (Exception e)
            {
                ownPage = false;
                Log.Warn("Own mods page not built, the game's page stays: " + e);
                return true;
            }
        }

        private static void AfterCatalogStart(CatalogBehaviour __instance)
        {
            Tiles(() => CatalogDock.Attach(__instance));
            Tiles(() => Shelves.Opened(__instance));
        }

        private static void AfterCatalogToggle(CatalogToggleBehaviour __instance) => CatalogDock.AfterToggle(__instance);

        private static void Tiles(Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                Log.Warn("Catalog additions failed: " + e);
            }
        }

        public static void AfterItemButtons(CatalogBehaviour __instance) => Tiles(() =>
        {
            Shelves.NewTiles();
            LinkTiles.Create(__instance);
            ModsPage.Remember(__instance);
            ModItems.Learn(__instance);
            ItemKeys.Mark(__instance);
        });

        public static void AfterCategory(CatalogBehaviour __instance) => Tiles(() =>
        {
            LinkTiles.ShowFor(__instance);
            Shelves.Shown(__instance);
        });

        public static void AfterFilter(string filter) => Tiles(() => LinkTiles.Filter(filter));

        private static void TryPatch(Harmony harmony, string type, string method, string prefix = null, string postfix = null)
        {
            try
            {
                var target = AccessTools.Method(GameTypes.Find(type), method);
                if (target == null)
                    throw new MissingMethodException(type, method);
                harmony.Patch(target,
                    prefix: prefix == null ? null : new HarmonyMethod(typeof(RegistryMode), prefix),
                    postfix: postfix == null ? null : new HarmonyMethod(typeof(RegistryMode), postfix));
            }
            catch (Exception e)
            {
                Bootstrap.MarkBroken(type + "." + method, e);
            }
        }

        internal static int LoadedCount => loader != null ? loader.Loaded.Count() : 0;

        private static void Preload()
        {
            var dir = new DirectoryInfo("./Mods");
            if (dir.Exists)
            {
                try
                {
                    if (!SafeMode.On)
                        ModUpdates.InstallReady(dir.FullName);
                }
                catch (Exception e)
                {
                    Log.Warn("Mod updates not installed: " + e.Message);
                }
            }
            var jobs = FindJobs(dir).OrderBy(j => CSharpModInfo.Read(j.Folder.FullName)?.Active == false).OrderBy(j => DeSwitcher.Core.CodeLink.Waits(j.Folder.FullName)).ToList();
            preloadStarted = true;
            if (SafeMode.On)
            {
                foreach (var job in jobs)
                    loader.Rest(job);
                return;
            }
            if (jobs.Count == 0)
            {
                Log.Info("Preload: no mods found in " + dir.FullName);
                new Thread(() =>
                {
                    CheckFolders(dir.FullName);
                    StartRefresher(dir, new Dictionary<string, string>());
                }) { IsBackground = true }.Start();
                return;
            }
            ModReport.Done = 0;
            ModReport.Total = jobs.Count;
            ModReport.Busy = true;
            var atStart = System.Threading.Tasks.Task.Run(() => Refresher.Remember(jobs));
            int workers = Math.Min(jobs.Count, CompilerHost.Workers);
            var prepared = new CSharpModLoader.PreparedMod[jobs.Count];
            var finished = new bool[jobs.Count];
            int next = -1;
            int committed = 0;
            int built = 0;
            int running = workers;
            var gate = new object();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int w = 0; w < workers; w++)
            {
                new Thread(() =>
                {
                    int i;
                    while ((i = Interlocked.Increment(ref next)) < jobs.Count)
                    {
                        CSharpModLoader.PreparedMod result = null;
                        try
                        {
                            result = loader.Prepare(jobs[i].Source, jobs[i].Folder, jobs[i].WorkshopItem);
                        }
                        catch (Exception e)
                        {
                            Fail(jobs[i].Folder, e);
                        }
                        lock (gate)
                        {
                            prepared[i] = result;
                            finished[i] = true;
                            while (committed < jobs.Count && finished[committed])
                            {
                                try
                                {
                                    if (prepared[committed] != null)
                                    {
                                        built += prepared[committed].Compiled ? 1 : 0;
                                        loader.Commit(prepared[committed]);
                                    }
                                }
                                catch (Exception e)
                                {
                                    Fail(jobs[committed].Folder, e);
                                }
                                prepared[committed] = null;
                                committed++;
                                Interlocked.Increment(ref ModReport.Done);
                            }
                        }
                    }
                    if (Interlocked.Decrement(ref running) == 0)
                    {
                        CompilerHost.Stop();
                        ModUpdates.CheckInBackground(loader.Loaded.Where(m => m.Info.WorkshopItem == null)
                            .Select(m => new KeyValuePair<string, string>(m.Info.Folder, m.Info.Name)).ToList());
                        CheckFolders(dir.FullName);
                        WarnTwins();
                        ModReport.Busy = false;
                        Care.AfterUpdate();
                        Log.Info("Preloaded " + jobs.Count + " mods in " + watch.Elapsed.TotalSeconds.ToString("0.0") + " s on " + workers + " threads, " + built + " compiled");
                        StartRefresher(dir, atStart.Result);
                    }
                }) { IsBackground = true }.Start();
            }
        }

        private static void StartRefresher(DirectoryInfo dir, Dictionary<string, string> atStart) =>
            Refresher.Start(loader, () => FindJobs(dir), dir.FullName, DeSwitcher.Core.WorkshopFolders.ContentDir(Path.GetFullPath(".")), atStart);

        private static List<ModJob> FindJobs(DirectoryInfo dir)
        {
            var jobs = new List<ModJob>();
            if (Directory.Exists(dir.FullName))
            {
                var local = DeSwitcher.Core.SafeDir.EnumerateFiles(dir.FullName, "mod.json")
                    .Select(Path.GetDirectoryName)
                    .Where(d => d.IndexOf(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal) < 0
                        && !d.EndsWith(Path.DirectorySeparatorChar + "bin", StringComparison.Ordinal))
                    .OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
                    .Select(d => new DirectoryInfo(d));
                var source = Source(dir);
                jobs.AddRange(local.Select(d => new ModJob { Source = source, Folder = d }));
            }
            jobs.AddRange(WorkshopJobs(jobs));
            return jobs;
        }

        private static void CheckFolders(string mods)
        {
            try
            {
                foreach (var issue in DeSwitcher.Core.ModFolderCheck.Find(mods))
                {
                    Log.Warn("Mod folder problem, " + issue.Problem + ": " + issue.Path);
                    ModReport.Complain(issue.Path, issue.Name, issue.Problem.ToString());
                }
            }
            catch (Exception e)
            {
                Log.Warn("Mods folder not checked: " + e.Message);
            }
        }

        private static void Fail(DirectoryInfo folder, Exception e)
        {
            Log.Error("Preload " + folder.Name + " failed: " + e);
            ModReport.Add(folder.FullName, folder.Name, DeSwitcher.Core.ModStatus.Clean, false, true, error: e.ToString());
        }

        private static readonly Dictionary<string, ModFolderSource> sources = new Dictionary<string, ModFolderSource>(StringComparer.OrdinalIgnoreCase);

        private static ModFolderSource Source(DirectoryInfo dir)
        {
            if (sources.TryGetValue(dir.FullName, out var source))
                return source;
            source = new ModFolderSource(dir);
            source.Dispose();
            return sources[dir.FullName] = source;
        }

        internal static volatile bool WorkshopUnread;

        private static IEnumerable<ModJob> WorkshopJobs(List<ModJob> local)
        {
            var found = new List<ModJob>();
            WorkshopUnread = false;
            var skipped = new List<ModTwin>();
            try
            {
                string gameDir = Path.GetFullPath(".");
                var items = DeSwitcher.Core.WorkshopFolders.Installed(gameDir);
                if (items.Count == 0)
                    return found;
                var names = local.Select(j => CSharpModInfo.Read(j.Folder.FullName)).Where(i => i != null).GroupBy(Title, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
                var source = Source(new DirectoryInfo(DeSwitcher.Core.WorkshopFolders.ContentDir(gameDir)));
                foreach (var item in items)
                {
                    CSharpModInfo info = null;
                    try
                    {
                        info = CSharpModInfo.Read(item.Value.FullName);
                    }
                    catch (Exception e)
                    {
                        Log.Warn("Workshop " + item.Key + " not read: " + e.Message);
                    }
                    if (info == null)
                        continue;
                    if (names.TryGetValue(Title(info), out var own))
                    {
                        info.WorkshopItem = item.Key;
                        skipped.Add(new ModTwin { Kept = own, Other = info });
                        Log.Info("Workshop " + item.Key + " (" + info.Name + ") skipped: the same mod is in the Mods folder");
                        continue;
                    }
                    found.Add(new ModJob { Source = source, Folder = item.Value, WorkshopItem = item.Key });
                }
                Log.Info("Workshop: " + found.Count + " C# mods");
            }
            catch (Exception e)
            {
                WorkshopUnread = true;
                skipped = null;
                Log.Warn("Workshop mods not read: " + e.Message);
            }
            if (skipped != null)
                ModTwins.Workshop = skipped;
            return found;
        }

        internal static string Title(CSharpModInfo info) => info == null ? null : info.Name.Trim() + "\n" + string.Join(",", info.Authors).Trim();

        private static readonly FieldInfo catalogMain = AccessTools.Field(GameTypes.Find("CatalogBehaviour"), "Main");

        private static object CatalogMain() => catalogMain?.GetValue(null);

        private static void Start(LoadedMod lm, bool map)
        {
            lm.MainDone |= map;
            try
            {
                CSharpModLoader.EnsureMeta(lm);
                loader.InvokeOnLoad(lm);
                if (map)
                    loader.InvokeMain(lm);
            }
            catch (Exception e)
            {
                Log.Error("Mod " + lm.Info.Name + " did not start: " + e);
            }
        }

        internal static void WarnTwins()
        {
            foreach (var twins in loader.Loaded.Where(m => m.Assembly != null && m.Info.Active).GroupBy(m => Title(m.Info), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            {
                string name = twins.First().Info.Name, places = string.Join(", ", twins.Select(m => Path.GetFileName(m.Info.Folder)));
                Log.Warn("The same mod is loaded from several folders, " + name + ": " + places);
                ModReport.Say(name + " лежит сразу в нескольких папках: " + places + ". Оставьте одну", name + " is in several folders: " + places + ". Keep one of them");
            }
        }

        internal static void DriveInit()
        {
            if (loader == null)
                return;
            Refresher.Tick();
            MirrorLegacy();
            if (!GameStart.Ready)
                return;
            foreach (var lm in loader.Loaded)
            {
                if (!lm.Info.Active || lm.Assembly == null || lm.OnLoadTried)
                    continue;
                lm.OnLoadTried = true;
                Start(lm, false);
            }
            var main = CatalogMain() as UnityEngine.Object;
            if (main == null)
                return;
            foreach (var lm in loader.Loaded)
            {
                if (!lm.Info.Active || lm.Assembly == null || lm.MainDone)
                    continue;
                Start(lm, true);
                lateMods |= ReferenceEquals(populated, main);
            }
            if (lateMods && (!ModReport.Busy || Time.unscaledTime - lastLateRefresh > 3f))
            {
                lateMods = false;
                lastLateRefresh = Time.unscaledTime;
                AddLateItems(main);
            }
        }

        private static object populated;
        private static bool lateMods;
        private static float lastLateRefresh;
        private static readonly HashSet<object> applied = new HashSet<object>();
        private static readonly HashSet<Type> startedScripts = new HashSet<Type>();

        private static void AddLateItems(UnityEngine.Object main)
        {
            try
            {
                int categories = CategoryCount(main);
                int added = ApplyModifications();
                InstantiateBackgroundScripts();
                if (categories != builtCategories)
                    RebuildCategories(main);
                if (added > 0)
                    AccessTools.Method(main.GetType(), "CreateItemButtons")?.Invoke(main, null);
                Tiles(Shelves.Restore);
                HeldPrefabs.Hold();
                Log.Info("Added " + added + " items of mods that finished loading after the map opened");
            }
            catch (Exception e)
            {
                Log.Error("Late items failed: " + (e.InnerException ?? e));
            }
        }

        private static int builtCategories;

        private static int CategoryCount(object main) =>
            Traverse.Create(main).Property("ExtraCategoryCount").GetValue() is int count ? count : 0;

        private static void RebuildCategories(UnityEngine.Object main)
        {
            var container = Traverse.Create(main).Field("CategoryContainer").GetValue() as Transform;
            var create = AccessTools.Method(main.GetType(), "CreateCategoryButtons");
            if (container == null || create == null)
                return;
            CatalogDock.Around(() =>
            {
                foreach (var dropdown in container.GetComponentsInChildren<CatalogDropdownBehaviour>(true))
                    foreach (var extra in dropdown.CategoryContainers)
                        if (extra != null)
                            Discard(extra);
                foreach (var child in container.Cast<Transform>().ToList())
                    Discard(child.gameObject);
                create.Invoke(main, null);
            });
            builtCategories = CategoryCount(main);
        }

        private static void Discard(GameObject old)
        {
            old.SetActive(false);
            old.transform.SetParent(null, false);
            UnityEngine.Object.Destroy(old);
        }

        private static bool? oldLoader;

        internal static bool OldLoader
        {
            get
            {
                if (oldLoader == null)
                    try
                    {
                        ModSupport.CheckLocation("before the old mod list");
                        System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(ModLoader).TypeHandle);
                        oldLoader = true;
                    }
                    catch (Exception e)
                    {
                        oldLoader = false;
                        Log.Warn("The old mod list of the game does not work, mods go on without it: " + (e.InnerException ?? e));
                    }
                return oldLoader.Value;
            }
        }

        private static MethodInfo legacyListChange;
        private static object mirrored;
        private static int mirroredCount;

        private static void MirrorLegacy()
        {
            if (loader == null)
                return;
            bool changed = false, old = OldLoader;
            var now = loader.Loaded;
            bool recount = old && (!ReferenceEquals(now, mirrored) || ModLoader.LoadedMods.Count != mirroredCount);
            foreach (var lm in now)
            {
                CSharpModLoader.EnsureMeta(lm);
                var meta = lm.GameMeta as ModMetaData;
                if (meta == null)
                    continue;
                if (recount && !ModLoader.LoadedMods.Contains(meta))
                {
                    ModLoader.LoadedMods.Add(meta);
                    changed = true;
                }
                if (meta.Active != lm.Info.Active)
                {
                    if (meta.Active)
                        loader.Enable(lm.Mod);
                    else
                        loader.Disable(lm.Mod);
                    changed = true;
                }
            }
            mirrored = now;
            if (old)
                mirroredCount = ModLoader.LoadedMods.Count;
            if (changed)
                ListChanged();
        }

        internal static void ListChanged()
        {
            if (legacyListChange == null && OldLoader)
                legacyListChange = AccessTools.Method(typeof(ModLoader), "InvokeModListChange");
            try
            {
                legacyListChange?.Invoke(null, null);
            }
            catch (Exception e)
            {
                Log.Error("Legacy mod list change failed: " + (e.InnerException ?? e));
            }
            ModLoaderRegistry.OnModLoaded.Invoke();
        }

        public static void AfterInstantiate(object e, GameObject __result)
        {
            if (e == null || __result == null)
                return;
            try
            {
                PerformBeforeSpawn(e, __result);
                AfterSpawn(e, __result, !gameRaisesSpawned);
            }
            catch (Exception ex)
            {
                Log.Error("Spawn hook failed: " + ex);
            }
        }

        private static readonly bool gameRaisesSpawned = GameTypes.Find("ModEvents") != null;
        private static readonly Type spawnArgsType = GameTypes.Find("UserSpawnEventArgs");
        private static readonly FieldInfo shouldRemove = AccessTools.Field(GameTypes.Find("CatalogBehaviour"), "ShouldRemoveToRemoveWhenModded");

        private static readonly MethodInfo invokeBeforeSpawned = AccessTools.Method(GameTypes.Find("ModAPI"), "InvokeBeforeItemSpawned");
        private static readonly MethodInfo invokeSpawned = AccessTools.Method(GameTypes.Find("ModAPI"), "InvokeItemSpawned");

        private static readonly FieldInfo beforeSpawn = AccessTools.Field(GameTypes.Find("CatalogBehaviour"), "beforeSpawnByAsset");
        private static readonly FieldInfo afterSpawn = AccessTools.Field(GameTypes.Find("CatalogBehaviour"), "afterSpawnByAsset");
        private static readonly FieldInfo assetInfo = AccessTools.Field(typeof(SpawnableAsset), "RelevantModMetadata");

        private static void RaiseSpawnEvent(MethodInfo invoke, object asset, GameObject instance)
        {
            if (spawnArgsType == null || invoke == null)
                return;
            object args = Activator.CreateInstance(spawnArgsType, instance, asset);
            invoke.Invoke(null, new object[] { CatalogMain(), args });
        }

        private static bool BeforeLoadStep(object __instance, ref IEnumerator __result)
        {
            if (preloadStarted || (loader != null && loader.Loaded.Any()))
            {
                Traverse.Create(__instance).Property("RequestingLoad").SetValue(false);
                __result = Empty();
                return false;
            }
            return true;
        }

        private static IEnumerator Empty()
        {
            yield break;
        }

        private static readonly MethodInfo resetMain = AccessTools.Method(GameTypes.Find("ModificationManager"), "InvokeMain");

        private static void AfterPopulate(CatalogBehaviour __instance)
        {
            Tiles(() => Shelves.Learn(__instance));
            ModSupport.CheckLocation("before the map");
            try
            {
                resetMain?.Invoke(null, null);
            }
            catch (Exception e)
            {
                Log.Warn("Old mods of the game are not reset: " + (e.InnerException ?? e).Message);
            }
            try
            {
                ItemList("Modification")?.Clear();
                Traverse.Create(GameTypes.Find("ModAPI")).Property("Draw").SetValue(Traverse.Create(GameTypes.Find("ModdingApi")).Property("Draw").GetValue());
                applied.Clear();
                ModClashes.Clear();
                startedScripts.Clear();
                lateMods = false;
                HeldPrefabs.BeforeMods();
                foreach (var lm in loader.Loaded.Where(m => m.Info.Active && m.Assembly != null))
                {
                    Start(lm, true);
                }
                ApplyModifications();
                InstantiateBackgroundScripts();
                HeldPrefabs.AfterMods(__instance.Catalog.Items.Where(i => i != null && i.Prefab != null).Select(i => i.Prefab));
                builtCategories = CategoryCount(CatalogMain());
                populated = CatalogMain();
            }
            catch (Exception e)
            {
                Log.Error("Catalog population failed: " + e);
            }
        }

        public static void AfterCreateNew(GameObject __result)
        {
            var asset = __result != null ? __result.GetComponent<SerialiseInstructions>()?.OriginalSpawnableAsset : null;
            if (asset == null)
                return;
            try
            {
                PerformBeforeSpawn(asset, __result);
                PerformAfterSpawn(asset, __result);
            }
            catch (Exception ex)
            {
                Log.Error("Spawn hook failed: " + ex);
            }
        }

        private static readonly MethodInfo fillCatalog = AccessTools.Method(GameTypes.Find("CatalogBehaviour"), "ApplyModifications");
        private static int lastAdded;
        private static bool filled;

        private static int ApplyModifications()
        {
            lastAdded = 0;
            filled = false;
            try
            {
                fillCatalog?.Invoke(CatalogMain(), null);
            }
            catch (Exception e)
            {
                Log.Warn("A mod's catalog patch failed: " + (e.InnerException ?? e).Message);
            }
            if (!filled)
                FillCatalog();
            return lastAdded;
        }

        private static void FillCatalog()
        {
            filled = true;
            lastAdded = AddItems();
        }

        private static IDictionary ItemList(string key) =>
            GameTypes.Find("ModificationManager").GetFields(AccessTools.all)
                .FirstOrDefault(f => f.Name == "Modifications" && f.FieldType.GetGenericArguments()[0].Name == key)?.GetValue(null) as IDictionary;

        private static int AddItems()
        {
            int added = 0;
            var modifications = ItemList(nameof(SpawnableModification));
            if (modifications == null)
                return added;
            var old = ItemList("Modification");
            if (old != null)
                foreach (DictionaryEntry pair in old)
                    modifications[pair.Key] = pair.Value;
            var catalog = GameTypes.Find("CatalogBehaviour");
            object main = Traverse.Create(catalog).Field("Main").GetValue();
            var apply = AccessTools.Method(catalog, "ApplyModification");

            foreach (DictionaryEntry pair in modifications)
            {
                object mod = pair.Key;
                if (!applied.Add(mod))
                    continue;
                object gameMeta = pair.Value;
                object info = loader.InfoForGameMeta(gameMeta);
                if (info == null)
                    continue;
                try
                {
                    object original = Traverse.Create(mod).Field("OriginalItem").GetValue();
                    ModInvoker.WithMetadata(gameMeta, () => apply.Invoke(main, new[] { mod, info, original }));
                    added++;
                }
                catch (Exception e)
                {
                    if (!ModClashes.Note(mod as SpawnableModification, info as CSharpModInfo, main as CatalogBehaviour))
                        Log.Error("ApplyModification failed: " + e);
                }
            }
            return added;
        }

        private static void InstantiateBackgroundScripts()
        {
            var manager = GameTypes.Find("ModificationManager");
            var scripts = Traverse.Create(manager).Field("BackgroundScripts").GetValue() as IEnumerable;
            if (scripts == null)
                return;
            foreach (Type type in scripts.Cast<Type>().ToList())
            {
                if (!startedScripts.Add(type))
                    continue;
                try
                {
                    new GameObject("Background script: " + type.Name, type);
                }
                catch (Exception e)
                {
                    Log.Error("Background script " + type.Name + " failed: " + e);
                }
            }
        }

        private static void WireCompat()
        {
            var compat = GameTypes.Find("DeSwitcherCompat");
            if (compat == null)
                return;
            var before = Delegate.CreateDelegate(AccessTools.Field(compat, "BeforeSpawn").FieldType,
                AccessTools.Method(typeof(RegistryMode), nameof(PerformBeforeSpawn)));
            var after = Delegate.CreateDelegate(AccessTools.Field(compat, "AfterSpawn").FieldType,
                AccessTools.Method(typeof(RegistryMode), nameof(PerformAfterSpawn)));
            Traverse.Create(compat).Field("BeforeSpawn").SetValue(before);
            Traverse.Create(compat).Field("AfterSpawn").SetValue(after);
            Traverse.Create(compat).Field("FillCatalog").SetValue((Action)FillCatalog);
        }

        public static void PerformBeforeSpawn(object asset, GameObject instance)
        {
            RestoreLayout(asset, instance);
            PerformSpawn("beforeSpawnByAsset", asset, instance);
            RaiseSpawnEvent(invokeBeforeSpawned, asset, instance);
        }

        private static void RestoreLayout(object asset, GameObject instance)
        {
            if (!(asset is SpawnableAsset spawnable) || instance == null)
                return;
            object info = assetInfo?.GetValue(spawnable);
            if (info != null)
                GameFixes.RestoreLayout(spawnable, loader.GameMetaForInfo(info) as ModMetaData, instance);
        }

        public static void PerformAfterSpawn(object asset, GameObject instance) => AfterSpawn(asset, instance, true);

        private static void AfterSpawn(object asset, GameObject instance, bool raise)
        {
            shouldRemove?.SetValue(null, true);
            if (PerformSpawn("afterSpawnByAsset", asset, instance) && shouldRemove?.GetValue(null) is bool remove && remove)
                foreach (var extra in instance.GetComponentsInChildren<RemoveWhenModded>())
                    UnityEngine.Object.Destroy(extra.gameObject);
            if (raise)
                RaiseSpawnEvent(invokeSpawned, asset, instance);
        }

        private static bool PerformSpawn(string field, object asset, GameObject instance)
        {
            object main = CatalogMain();
            var map = (field == "beforeSpawnByAsset" ? beforeSpawn : afterSpawn)?.GetValue(main) as IDictionary;
            object info = assetInfo?.GetValue(asset);
            if (map == null || info == null || !map.Contains(asset))
                return false;
            var action = map[asset] as Action<GameObject>;
            if (action == null)
                return false;
            object gameMeta = loader.GameMetaForInfo(info);
            try
            {
                ModInvoker.WithMetadata(gameMeta, () => action(instance));
            }
            catch (Exception e)
            {
                Debug.LogError(e);
            }
            return true;
        }
    }

    internal sealed class ModInitDriver : MonoBehaviour
    {
        private void Awake()
        {
            DontDestroyOnLoad(gameObject);
        }

        private int announced;
        private float lastAnnounce;

        private float nextDrive;

        private void Update()
        {
            LoadMemory.Tick();
            if (Time.unscaledTime >= nextDrive)
            {
                nextDrive = Time.unscaledTime + (GameStart.Ready ? 0.25f : 0.05f);
                RegistryMode.DriveInit();
            }
            int count = RegistryMode.LoadedCount;
            if (count != announced && (!ModReport.Busy || Time.unscaledTime - lastAnnounce > 1f))
            {
                announced = count;
                lastAnnounce = Time.unscaledTime;
                ModLoaderRegistry.OnModLoaded.Invoke();
            }
        }
    }
}
