using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using DeSwitcher.Core;
using DeSwitcher.Runtime;
using HarmonyLib;
using UnityEngine;

namespace DeSwitcher.Modes
{
    public sealed class LoadedMod
    {
        public CSharpModInfo Info;
        public Assembly Assembly;
        public Mod Mod;
        public object GameMeta;
        public bool MetaTried;
        public string Hash;
        public string Plain;
        public bool Initialised;
        public bool MainDone;
        public bool OnLoadTried;
        public bool OffNext;
        public int PrepareMs;
        public int CompileMs;
        public int LoadMs;
        public int MainMs;
        public int Maps;
        public string Error;
        public System.Exception StartError;
        public string StartedIn;
        public bool NoEntry;
        public Sprite Thumbnail;
        public bool ThumbnailResolved;
    }

    public sealed class CSharpModLoader : IModLoader
    {
        internal static CSharpModLoader Instance;
        internal static LoadedMod Starting;

        private readonly Assembly game;
        private readonly string[] references;
        private readonly Dictionary<string, string> rewrites;
        private readonly List<LoadedMod> mods = new List<LoadedMod>();

        public CSharpModLoader(Assembly game)
        {
            Instance = this;
            this.game = game;
            references = Bootstrap.ReferenceLocations(game);
            rewrites = DeSwitcher.Core.CompatRewrites.Create();
        }

        private volatile LoadedMod[] all = new LoadedMod[0];

        public IEnumerable<LoadedMod> Loaded => all;

        public IEnumerable<Mod> GetMods() => all.Select(m => m.Mod);

        public Task<bool> TryLoadAsync(IModSource source, DirectoryInfo directory)
        {
            var prepared = Prepare(source, directory, null);
            if (prepared == null)
                return Task.FromResult(false);
            Commit(prepared);
            return Task.FromResult(true);
        }

        internal sealed class PreparedMod
        {
            public LoadedMod Mod;
            public Action Report;
            public bool Compiled;
        }

        internal PreparedMod Prepare(IModSource source, DirectoryInfo directory, string workshopItem, bool again = false)
        {
            var info = CSharpModInfo.Read(directory.FullName);
            if (info == null)
                return null;
            info.WorkshopItem = workshopItem;
            var watch = System.Diagnostics.Stopwatch.StartNew();

            if (!again && all.Any(m => string.Equals(m.Info.Folder, info.Folder, StringComparison.OrdinalIgnoreCase)))
                return null;

            if (CrashGuard.ShouldSkip(info.Name))
            {
                var skipped = new Mod(info, this, source, new FileInfo(Path.Combine(info.Folder, "mod.json")));
                skipped.Errors = new[] { "Skipped by deSwitcher: this mod closed the game twice in a row" };
                info.Active = false;
                return new PreparedMod
                {
                    Mod = new LoadedMod { Info = info, Assembly = null, Mod = skipped },
                    Report = () =>
                    {
                        ModReport.Add(info.Folder, info.Name, DeSwitcher.Core.ModStatus.Clean, false, true, true);
                        Log.Warn("Skipped " + info.Name + ": crashed the game twice");
                    }
                };
            }

            string noCode = CodeLink.Restore(info.Folder, workshopItem == null, text => Log.Info(info.Name + ": " + text));
            if (noCode != null)
            {
                var empty = new Mod(info, this, source, new FileInfo(Path.Combine(info.Folder, "mod.json")));
                empty.Errors = new[] { noCode };
                info.Active = false;
                return new PreparedMod
                {
                    Mod = new LoadedMod { Info = info, Assembly = null, Mod = empty },
                    Report = () =>
                    {
                        Log.Warn(info.Name + " has no code yet. " + noCode);
                        ModReport.Add(info.Folder, info.Name, DeSwitcher.Core.ModStatus.Clean, false, true, error: noCode);
                    }
                };
            }

            string[] sources = DeSwitcher.Core.SafeDir.ScriptEntries(info.Scripts)
                .Select(s => DeSwitcher.Core.SafeDir.ResolveScript(info.Folder, s))
                .ToArray();

            if (sources.Any(s => s == null))
            {
                var bad = new Mod(info, this, source, new FileInfo(Path.Combine(info.Folder, "mod.json")));
                bad.Errors = new[] { "Scripts point outside the mod folder" };
                info.Active = false;
                return new PreparedMod
                {
                    Mod = new LoadedMod { Info = info, Assembly = null, Mod = bad },
                    Report = () => ModReport.Add(info.Folder, info.Name, DeSwitcher.Core.ModStatus.Dangerous, false, true, error: bad.Errors[0])
                };
            }

            var result = ModPipeline.Process(info.Folder, sources, info.AssemblyName ?? info.Name,
                info.WorkshopItem ?? info.Identifier, info.Name, references, rewrites, info.Version, !info.Active);

            var mod = new Mod(info, this, source, new FileInfo(Path.Combine(info.Folder, "mod.json")));
            if (result.Verdict != null && !result.Verdict.MayLoad)
            {
                mod.Errors = new[] { "Blocked by deSwitcher (" + result.Verdict.Status + ")" };
                info.Active = false;
            }
            else if (result.Error != null && result.Assembly == null)
            {
                mod.Errors = new[] { result.Error };
                info.Active = false;
            }

            return new PreparedMod
            {
                Mod = new LoadedMod { Info = info, Assembly = result.Assembly, Mod = mod, Hash = result.Verdict?.Hash, Plain = result.Verdict?.Plain ?? result.Verdict?.Hash, CompileMs = result.CompileMs, PrepareMs = (int)watch.ElapsedMilliseconds },
                Compiled = result.Compiled,
                Report = () =>
                {
                    bool failed = result.Assembly == null && (result.Verdict == null || result.Verdict.MayLoad);
                    Log.Info("Loaded mod " + info.Name + (info.WorkshopItem != null ? " (Workshop " + info.WorkshopItem + ")" : "")
                        + " -> " + (result.Verdict != null ? result.Verdict.Status.ToString() : "error") + (failed ? ", not built: " + result.Error : ""));
                    ModReport.Add(info.Folder, info.Name, result.Verdict != null ? result.Verdict.Status : DeSwitcher.Core.ModStatus.Clean,
                        result.Assembly != null, failed, false, result.Verdict?.CatalogSlug, result.Verdict, result.Error);
                }
            };
        }

        internal bool Commit(PreparedMod prepared)
        {
            var lm = prepared.Mod;
            var twin = lm.Assembly == null || lm.Hash == null ? null : all.FirstOrDefault(m => m.Assembly != null && m.Hash == lm.Hash);
            if (twin != null && (twin.Info.Active || !lm.Info.Active))
            {
                Log.Warn("Skipped " + lm.Info.Folder + ": the same mod is already loaded from " + twin.Info.Folder);
                ModTwins.Same(twin.Info, lm.Info);
                return false;
            }
            Add(lm);
            prepared.Report?.Invoke();
            return true;
        }

        internal static void EnsureMeta(LoadedMod lm)
        {
            if (lm.MetaTried || lm.Assembly == null)
                return;
            lm.MetaTried = true;
            lm.GameMeta = BuildGameMeta(Path.Combine(lm.Info.Folder, "mod.json"), lm.Info.Active) ?? RepairGameMeta(lm.Info);
        }

        private void Add(LoadedMod lm)
        {
            lock (mods)
            {
                mods.Add(lm);
                all = mods.ToArray();
            }
        }

        internal void Remove(LoadedMod lm)
        {
            lock (mods)
            {
                mods.Remove(lm);
                all = mods.ToArray();
            }
        }

        public bool HasModWithId(string id) => all.Any(m => m.Info.Identifier == id);

        public bool TryGetModById(string id, out Mod mod)
        {
            var found = all.FirstOrDefault(m => m.Info.Identifier == id);
            mod = found?.Mod;
            return found != null;
        }

        public Sprite GetThumbnail(Mod mod)
        {
            var lm = Find(mod);
            if (lm == null)
                return null;
            if (lm.ThumbnailResolved)
                return lm.Thumbnail;
            lm.ThumbnailResolved = true;
            try
            {
                string path = Path.Combine(lm.Info.Folder, lm.Info.ThumbnailPath);
                if (File.Exists(path))
                {
                    var tex = new Texture2D(2, 2);
                    tex.LoadImage(File.ReadAllBytes(path));
                    lm.Thumbnail = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
                }
            }
            catch
            {
                lm.Thumbnail = null;
            }
            return lm.Thumbnail;
        }

        public void Reload(Mod mod)
        {
        }

        public void Unload(Mod mod)
        {
            var lm = Find(mod);
            if (lm != null && lm.Initialised)
            {
                ModInvoker.Invoke(lm.Assembly, lm.GameMeta, lm.Info.EntryPoint, "OnUnload");
                lm.Initialised = false;
            }
        }

        public void Enable(Mod mod)
        {
            var lm = Find(mod);
            if (lm == null || lm.Mod.HasErrors)
                return;
            lm.Info.Active = true;
            lm.OffNext = false;
            lm.Info.SaveActive();
            SyncMetaActive(lm);
            InvokeOnLoad(lm);
        }

        public void Disable(Mod mod)
        {
            var lm = Find(mod);
            if (lm == null)
                return;
            lm.Info.Active = false;
            lm.OffNext = false;
            lm.Info.SaveActive();
            SyncMetaActive(lm);
            Unload(mod);
        }

        internal LoadedMod Of(CSharpModInfo info) => all.FirstOrDefault(m => ReferenceEquals(m.Info, info));

        internal void OffAfterRestart(LoadedMod lm, bool off)
        {
            lm.OffNext = off;
            lm.Info.SaveActive(!off);
        }

        internal void Stop(LoadedMod lm)
        {
            lm.Info.Active = false;
            lm.Mod.Errors = new[] { "Blocked by deSwitcher (" + DeSwitcher.Core.ModStatus.Blocked + ")" };
            SyncMetaActive(lm);
            Unload(lm.Mod);
        }

        public bool IsEnabled(Mod mod) => Find(mod)?.Info.Active ?? false;

        public void OnLoadMap(Map map)
        {
        }

        public void OnUpdate()
        {
        }

        private static readonly Color ErrorColor = new Color(1f, 0.24f, 0.35f);

        public void OnCreateModEntryUi(Mod mod, ModEntryUiBehaviour component)
        {
            var lm = Find(mod);
            if (lm == null || component == null)
                return;
            if (mod.HasErrors)
            {
                component.DescriptionText.text = string.Join("\n", mod.Errors);
                component.DescriptionText.color = ErrorColor;
                component.StatusText.text = "ERROR";
                component.StatusText.color = ErrorColor;
            }
            if (component.SelectButton != null)
            {
                component.SelectButton.onClick.RemoveAllListeners();
                component.SelectButton.onClick.AddListener(() => ShowDetails(lm, component));
            }
            foreach (var button in component.GetComponentsInChildren<UnityEngine.UI.Button>(true))
            {
                bool broken = false;
                for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
                {
                    if (button.onClick.GetPersistentTarget(i) == null)
                    {
                        button.onClick.SetPersistentListenerState(i, UnityEngine.Events.UnityEventCallState.Off);
                        broken = true;
                    }
                }
                if (!broken)
                    continue;
                button.onClick.RemoveAllListeners();
                if (!mod.HasErrors)
                    button.onClick.AddListener(() =>
                    {
                        mod.Loader.Toggle(mod);
                        component.UpdateUi();
                    });
            }
        }

        private static TMPro.TextMeshProUGUI detailsText;

        private static void ShowDetails(LoadedMod lm, Component from)
        {
            var info = lm.Info;
            string text = "<align=left><size=150%><b>" + Utils.EscapeRichText(info.Name) + "</b></size>\n"
                + "<alpha=#90>" + Utils.EscapeRichText("by " + string.Join(", ", info.Authors) + "  -  v" + info.Version + "  -  " + info.GameVersion) + "<alpha=#FF>\n\n"
                + Utils.EscapeRichText(info.Summary ?? "");
            if (lm.Mod.HasErrors)
                text += "\n\n<color=#FF3D5A>" + Utils.EscapeRichText(string.Join("\n", lm.Mod.Errors)) + "</color>";
            if (detailsText == null)
                detailsText = from.transform.root.GetComponentsInChildren<TMPro.TextMeshProUGUI>(true)
                    .FirstOrDefault(t => t.text != null && t.text.Contains("No mod selected"));
            if (detailsText != null)
                detailsText.text = text;
        }

        public void Dispose()
        {
            foreach (var lm in all)
                if (lm.Initialised)
                    ModInvoker.Invoke(lm.Assembly, lm.GameMeta, lm.Info.EntryPoint, "OnUnload");
            lock (mods)
            {
                mods.Clear();
                all = new LoadedMod[0];
            }
        }

        public void InvokeOnLoad(LoadedMod lm)
        {
            if (lm.Assembly == null || lm.GameMeta == null || lm.Initialised || !lm.Info.Active)
                return;
            Refresher.During(lm.Info.Folder, () => CrashGuard.Run(lm.Info.Name, () => lm.LoadMs = Measure(lm, () =>
            {
                if (ModInvoker.Invoke(lm.Assembly, lm.GameMeta, lm.Info.EntryPoint, "OnLoad"))
                    lm.Initialised = true;
                Remember(lm, "OnLoad");
            })));
        }

        private static void Remember(LoadedMod lm, string where)
        {
            if (ModInvoker.Failure == null)
            {
                if (lm.StartedIn == where)
                {
                    lm.StartError = null;
                    lm.StartedIn = null;
                }
                return;
            }
            lm.StartError = ModInvoker.Failure;
            lm.StartedIn = where;
        }

        internal void Rest(ModJob job)
        {
            var info = CSharpModInfo.Read(job.Folder.FullName);
            if (info == null)
                return;
            info.WorkshopItem = job.WorkshopItem;
            Add(new LoadedMod { Info = info, Mod = new Mod(info, this, job.Source, new FileInfo(Path.Combine(info.Folder, "mod.json"))) });
        }

        internal void Clear()
        {
            lock (mods)
            {
                mods.Clear();
                all = new LoadedMod[0];
            }
        }

        private static int Measure(LoadedMod lm, Action start)
        {
            int maps = MapRegistry.GetAllMaps().Count();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var outer = Starting;
            Starting = lm;
            try
            {
                start();
            }
            finally
            {
                Starting = outer;
            }
            lm.Maps += Math.Max(0, MapRegistry.GetAllMaps().Count() - maps);
            return (int)watch.ElapsedMilliseconds;
        }

        public void InvokeMain(LoadedMod lm)
        {
            if (lm.Assembly == null || lm.GameMeta == null || !lm.Info.Active)
                return;
            Refresher.During(lm.Info.Folder, () => CrashGuard.Run(lm.Info.Name, () => lm.MainMs = Measure(lm, () =>
            {
                lm.NoEntry = !ModInvoker.Invoke(lm.Assembly, lm.GameMeta, lm.Info.EntryPoint, "Main") && !lm.Initialised;
                if (lm.NoEntry)
                {
                    Log.Warn(lm.Info.Name + " has nothing to start: no Main in " + lm.Info.EntryPoint);
                }
                Remember(lm, "Main");
            })));
            CrashGuard.Passed(lm.Info.Name);
        }

        private static readonly MethodInfo loadMetaMethod = AccessTools.Method(GameTypes.Find("ModLoader"), "LoadModAt");

        private static object BuildGameMeta(string metaPath, bool active)
        {
            try
            {
                object meta = loadMetaMethod?.Invoke(null, new object[] { metaPath });
                if (meta != null)
                    Traverse.Create(meta).Field("Active").SetValue(active);
                return meta;
            }
            catch (Exception e)
            {
                Log.Warn("Metadata build failed for " + metaPath + ": " + e.Message);
                return null;
            }
        }

        private static object RepairGameMeta(CSharpModInfo info)
        {
            try
            {
                Type type = GameTypes.Find("ModMetaData");
                if (type == null)
                    return null;
                object meta = Activator.CreateInstance(type);
                var fields = Traverse.Create(meta);
                foreach (var pair in new Dictionary<string, object>
                {
                    ["Name"] = info.Name,
                    ["Author"] = string.Join(", ", info.Authors),
                    ["Description"] = info.Summary,
                    ["ModVersion"] = info.Version,
                    ["GameVersion"] = info.GameVersion,
                    ["ThumbnailPath"] = info.ThumbnailPath,
                    ["EntryPoint"] = info.EntryPoint,
                    ["Tags"] = info.Tags,
                    ["Scripts"] = info.Scripts,
                    ["Active"] = info.Active,
                    ["AssemblyName"] = info.AssemblyName,
                    ["MetaLocation"] = info.Folder,
                    ["MetaPath"] = Path.Combine(info.Folder, "mod.json")
                })
                    if (fields.Field(pair.Key).FieldExists())
                        fields.Field(pair.Key).SetValue(pair.Value);
                Log.Info("mod.json of " + info.Name + " is filled in an unusual way, read by deSwitcher itself");
                return meta;
            }
            catch (Exception e)
            {
                Log.Warn("Metadata of " + info.Name + " not repaired: " + e.Message);
                return null;
            }
        }

        private static void SyncMetaActive(LoadedMod lm)
        {
            if (lm.GameMeta != null)
                Traverse.Create(lm.GameMeta).Field("Active").SetValue(lm.Info.Active);
        }

        private LoadedMod Find(Mod mod) => all.FirstOrDefault(m => m.Mod == mod);

        public object InfoForGameMeta(object gameMeta) => all.FirstOrDefault(m => ReferenceEquals(m.GameMeta, gameMeta))?.Info;

        public object GameMetaForAssembly(Assembly assembly) => all.FirstOrDefault(m => m.Assembly == assembly)?.GameMeta;

        public object GameMetaForInfo(object info) => all.FirstOrDefault(m => ReferenceEquals(m.Info, info))?.GameMeta;
    }
}
