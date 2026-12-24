using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using DeSwitcher.Core;
using DeSwitcher.Runtime;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DeSwitcher.Modes
{
    internal sealed class HiddenAd
    {
        public string Title;
        public DialogButton[] Buttons;
        public GameObject Window;
        public string Link;
        public List<string> Links;
    }

    internal static class AdGuard
    {
        private const float Reaction = 0.5f, BrowserReaction = 2f;

        private static readonly Dictionary<Assembly, bool> foreign = new Dictionary<Assembly, bool>();
        private static readonly Dictionary<string, List<HiddenAd>> hidden = new Dictionary<string, List<HiddenAd>>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<int> counted = new HashSet<int>();
        private static readonly Dictionary<int, bool> asked = new Dictionary<int, bool>();
        private static float lastInput = -100f;
        private static bool inBox, showing;
        private static AdWatch watch;

        public static bool On => Profiles.Book.HideAds;

        public static void Apply(Harmony harmony)
        {
            Patch(harmony, () => AccessTools.Method(typeof(DialogBoxManager), "Dialog"), null, nameof(AfterDialog));
            Patch(harmony, () => AccessTools.Method(typeof(DialogBox), "Start"), nameof(BeforeBox), nameof(AfterBox));
            Patch(harmony, () => AccessTools.Method(typeof(DialogBox), "OnDestroy"), nameof(BeforeBoxGone), null);
            Patch(harmony, () => AccessTools.Method(typeof(UnityEvent), "AddListener", new[] { typeof(UnityAction) }), null, nameof(AfterListener));
            Patch(harmony, () => AccessTools.Method(typeof(Application), "OpenURL"), nameof(BeforeBrowser), null);
            Patch(harmony, () => AccessTools.Method(AccessTools.TypeByName("Steamworks.SteamFriends"), "OpenWebOverlay"), nameof(BeforeOverlay), null);
            var host = new GameObject("deSwitcherAds");
            UnityEngine.Object.DontDestroyOnLoad(host);
            watch = host.AddComponent<AdWatch>();
        }

        private static void Patch(Harmony harmony, Func<MethodInfo> target, string prefix, string postfix)
        {
            try
            {
                harmony.Patch(target(),
                    prefix: prefix == null ? null : new HarmonyMethod(typeof(AdGuard), prefix),
                    postfix: postfix == null ? null : new HarmonyMethod(typeof(AdGuard), postfix));
            }
            catch (Exception e)
            {
                Log.Warn("Ad blocking is partial, " + (prefix ?? postfix) + ": " + e.Message.Split('\n')[0]);
            }
        }

        public static void Touched() => lastInput = Time.unscaledTime;

        public static bool Asked(float reaction = Reaction) => showing || CSharpModLoader.Starting == null && Time.unscaledTime - lastInput < reaction;

        private static bool Foreign(Assembly assembly)
        {
            if (assembly == null)
                return false;
            if (foreign.TryGetValue(assembly, out bool known))
                return known;
            string place = "";
            try
            {
                place = assembly.Location;
            }
            catch (Exception e)
            {
                if (!(e is NotSupportedException))
                    Log.Warn("Place of " + assembly.GetName().Name + " is unknown: " + e.Message);
            }
            bool mod = assembly != typeof(DialogBox).Assembly && !assembly.GetName().Name.StartsWith("deSwitcher", StringComparison.OrdinalIgnoreCase)
                && (string.IsNullOrEmpty(place) || place.IndexOf("_Data" + Path.DirectorySeparatorChar + "Managed", StringComparison.OrdinalIgnoreCase) < 0);
            foreign[assembly] = mod;
            return mod;
        }

        private static LoadedMod Owner(Assembly assembly)
        {
            var loader = CSharpModLoader.Instance;
            if (loader == null || assembly == null)
                return CSharpModLoader.Starting;
            var own = loader.Loaded.FirstOrDefault(m => m.Assembly == assembly);
            if (own != null || CSharpModLoader.Starting != null)
                return own ?? CSharpModLoader.Starting;
            string file = assembly.GetName().Name + ".dll";
            return loader.Loaded.FirstOrDefault(m => m.Assembly != null && m.Info.Folder != null && Has(m.Info.Folder, file));
        }

        private static bool Has(string folder, string file)
        {
            try
            {
                return Directory.Exists(folder) && SafeDir.EnumerateFiles(folder, "*.dll").Any(f => string.Equals(Path.GetFileName(f), file, StringComparison.OrdinalIgnoreCase));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return false;
            }
        }

        public static bool Allowed(CSharpModInfo info) => info != null && Allowed(ItemSource.Ref(info));

        private static bool Allowed(ModRef mod) => Profiles.Book.AdsFrom != null && Profiles.Book.AdsFrom.Any(m => ModPack.Same(m, mod));

        public static void Allow(CSharpModInfo info, bool on)
        {
            var book = Profiles.Book;
            var mod = ItemSource.Ref(info);
            book.AdsFrom = (book.AdsFrom ?? new List<ModRef>()).Where(m => !ModPack.Same(m, mod)).ToList();
            if (on)
                book.AdsFrom.Add(mod);
            if (book.AdsFrom.Count == 0)
                book.AdsFrom = null;
            Profiles.Save();
        }

        public static void Switch(bool on)
        {
            Profiles.Book.HideAds = on;
            Profiles.Save();
        }

        public static bool FirstTime(LoadedMod mod, string other, IEnumerable<string> links)
        {
            var known = mod == null ? null : ItemSource.Ref(mod.Info);
            if (!Profiles.Book.FirstAd(AdRules.Stamp(known?.Workshop ?? known?.Name ?? other, links)))
                return false;
            Profiles.Save();
            Log.Info("Ad shown once: " + (mod?.Info.Name ?? other));
            return true;
        }

        public static int HiddenOf(string folder) => folder != null && hidden.TryGetValue(folder, out var list) ? list.Count : 0;

        public static void Show(string folder)
        {
            if (folder == null || !hidden.TryGetValue(folder, out var list) || DialogBoxManager.Main == null)
                return;
            showing = true;
            try
            {
                foreach (var ad in list.ToList())
                    if (ad.Buttons != null)
                        asked[DialogBoxManager.Dialog(ad.Title, ad.Buttons).GetInstanceID()] = true;
                    else if (ad.Window != null && ad.Window.GetComponent<AdWindow>() is AdWindow window)
                        window.Reveal();
                    else if (ad.Links != null && ad.Links.Count > 0)
                        asked[DialogBoxManager.Dialog(Kit.T("Ссылки из скрытого окна:", "Links from the hidden window:"),
                            ad.Links.Take(4).Select(l => new DialogButton(new Uri(l).Host, false, () => Utils.OpenURL(l))).Concat(new[] { new DialogButton(Kit.T("Закрыть", "Close"), true) }).ToArray()).GetInstanceID()] = true;
                    else if (ad.Link != null)
                    {
                        string link = ad.Link;
                        asked[DialogBoxManager.Dialog(Kit.T("Мод хотел сам открыть в браузере:", "The mod wanted to open this in the browser by itself:") + "\n" + Kit.Safe(link),
                            new DialogButton(Kit.T("Открыть", "Open"), true, () => Utils.OpenURL(link)),
                            new DialogButton(Kit.T("Закрыть", "Close"), true)).GetInstanceID()] = true;
                    }
            }
            finally
            {
                showing = false;
            }
        }

        public static void Note(LoadedMod mod, HiddenAd ad, string what)
        {
            string folder = mod?.Info.Folder ?? "";
            if (!hidden.TryGetValue(folder, out var list))
                hidden[folder] = list = new List<HiddenAd>();
            if (list.Any(a => a.Title == ad.Title && a.Link == ad.Link))
                return;
            list.Add(ad);
            Log.Info("Ad hidden: " + what + " of " + (mod?.Info.Name ?? "a mod"));
        }

        private static void AfterDialog(DialogBox __result)
        {
            if (__result != null)
                asked[__result.GetInstanceID()] = Asked();
        }

        private static bool BeforeBox(DialogBox __instance)
        {
            inBox = true;
            try
            {
                if (!Hide(__instance))
                    return true;
                inBox = false;
                return false;
            }
            catch (Exception e)
            {
                Log.Warn("Dialog left as it is: " + e.Message);
                return true;
            }
        }

        private static void AfterBox(DialogBox __instance, bool __runOriginal)
        {
            inBox = false;
            if (__runOriginal)
                counted.Add(__instance.GetInstanceID());
        }

        private static bool BeforeBoxGone(DialogBox __instance)
        {
            int id = __instance.GetInstanceID();
            asked.Remove(id);
            return counted.Remove(id);
        }

        private static bool Hide(DialogBox box)
        {
            if (!On || box.Buttons == null || box.ShowTextBox || box.ShowKeyBox || asked.TryGetValue(box.GetInstanceID(), out bool wanted) && wanted)
                return false;
            var first = box.Buttons.SelectMany(b => b.Actions ?? new UnityAction[0]).FirstOrDefault(a => a != null && Foreign(a.Method.Module.Assembly));
            if (first == null)
                return false;
            var buttons = box.Buttons.Select(b => AdReader.Of(b.Actions)).ToList();
            if (!AdRules.IsAd(box.Title + "\n" + string.Join("\n", box.Buttons.Where((b, i) => !buttons[i].Opens).Select(b => b.Label)), buttons, false))
                return false;
            var mod = Owner(first.Method.Module.Assembly);
            if (mod != null && Allowed(mod.Info))
                return false;
            if (FirstTime(mod, first.Method.Module.Assembly.GetName().Name, buttons.SelectMany(b => b.Links)))
                return false;
            Veil(box.gameObject);
            Note(mod, new HiddenAd { Title = box.Title, Buttons = box.Buttons }, "a window");
            int close = buttons.FindIndex(b => !b.Opens);
            if (close >= 0 && buttons[close].State && !buttons[close].Windows)
                foreach (var act in box.Buttons[close].Actions)
                    try
                    {
                        act?.Invoke();
                    }
                    catch (Exception e)
                    {
                        Log.Warn("Close button of a hidden window failed: " + e.Message);
                    }
            return true;
        }

        public static CanvasGroup Veil(GameObject window)
        {
            var veil = window.GetComponent<CanvasGroup>() ?? window.AddComponent<CanvasGroup>();
            veil.alpha = 0f;
            veil.blocksRaycasts = veil.interactable = false;
            return veil;
        }

        private static bool BeforeBrowser(string url) => MayOpen(url);

        private static bool BeforeOverlay(string url) => MayOpen(url);

        private static bool MayOpen(string url)
        {
            try
            {
                return Browser(url);
            }
            catch (Exception e)
            {
                Log.Warn("Link left as it is: " + e.Message);
                return true;
            }
        }

        private static bool Browser(string url)
        {
            if (!On || Asked(BrowserReaction) || !AdRules.IsPromo(url))
                return true;
            var from = (new StackTrace(2, false).GetFrames() ?? new StackFrame[0]).Select(f => f.GetMethod()?.DeclaringType?.Assembly).Where(Foreign).Distinct().ToList();
            if (from.Count == 0)
                return true;
            var mod = from.Select(Owner).FirstOrDefault(m => m != null);
            if (mod != null && Allowed(mod.Info))
                return true;
            Note(mod, new HiddenAd { Link = url }, "a browser page");
            return false;
        }

        private static void AfterListener(UnityEvent __instance, UnityAction call)
        {
            if (inBox || call == null || watch == null || !On)
                return;
            try
            {
                if (!Foreign(call.Method.Module.Assembly))
                    return;
                var button = AdReader.Of(call);
                if (button.Opens && button.Links.Any(AdRules.IsPromo))
                    watch.Look(__instance, Owner(call.Method.Module.Assembly), Asked());
            }
            catch (Exception e)
            {
                Log.Warn("Button left as it is: " + e.Message);
            }
        }
    }

    internal sealed class AdWatch : MonoBehaviour
    {
        private readonly List<KeyValuePair<UnityEvent, KeyValuePair<LoadedMod, bool>>> found = new List<KeyValuePair<UnityEvent, KeyValuePair<LoadedMod, bool>>>();
        private int frame;

        public void Look(UnityEvent source, LoadedMod mod, bool asked)
        {
            found.Add(new KeyValuePair<UnityEvent, KeyValuePair<LoadedMod, bool>>(source, new KeyValuePair<LoadedMod, bool>(mod, asked)));
            frame = Time.frameCount;
        }

        private void Update()
        {
            if (Input.anyKeyDown || Input.GetMouseButtonUp(0) || Input.GetMouseButtonUp(1))
                AdGuard.Touched();
            if (found.Count == 0 || Time.frameCount == frame)
                return;
            var buttons = Resources.FindObjectsOfTypeAll<Button>();
            foreach (var one in found)
            {
                var button = buttons.FirstOrDefault(b => b != null && ReferenceEquals(b.onClick, one.Key));
                var root = button == null || !button.gameObject.scene.IsValid() ? null : Root(button.transform);
                if (root != null && root.GetComponent<AdWindow>() == null)
                    root.gameObject.AddComponent<AdWindow>().Begin(one.Value.Key, one.Value.Value);
            }
            found.Clear();
        }

        private static RectTransform Root(Transform button)
        {
            for (var up = button; up != null; up = up.parent)
                if (up.GetComponent<CatalogBehaviour>() != null || up.GetComponent<DialogBox>() != null)
                    return null;
            var top = button;
            while (top.parent != null && !(top.GetComponent<Canvas>() is Canvas canvas && canvas.isRootCanvas))
            {
                var above = top.parent;
                if (above.GetComponent<Canvas>() is Canvas shared && shared.isRootCanvas && shared.name == "Canvas" && !shared.transform.root.name.EndsWith("(Clone)", StringComparison.Ordinal) || above.GetComponent<DialogBoxManager>() != null)
                    break;
                top = above;
            }
            return top as RectTransform;
        }
    }

    internal sealed class AdWindow : MonoBehaviour
    {
        private const float Patience = 60f;
        private static readonly FieldInfo calls = AccessTools.Field(typeof(UnityEventBase), "m_Calls");
        private static readonly FieldInfo runtime = AccessTools.Field(AccessTools.TypeByName("UnityEngine.Events.InvokableCallList"), "m_RuntimeCalls");
        private static readonly FieldInfo action = AccessTools.Field(AccessTools.TypeByName("UnityEngine.Events.InvokableCall"), "Delegate");

        private LoadedMod mod;
        private bool asked, begun, hidden, trusted, resting;
        private Button closing;
        private float closedAt;
        private float since;
        private string kept;
        private int blockers;
        private CanvasGroup veil;

        public void Begin(LoadedMod owner, bool wanted)
        {
            mod = owner;
            asked = wanted;
            begun = true;
            since = Time.unscaledTime;
            Check();
        }

        private void OnEnable()
        {
            if (!begun)
                return;
            asked = AdGuard.Asked();
            trusted = false;
            since = Time.unscaledTime;
            resting = false;
            closing = null;
            if (!hidden)
                return;
            Unveil();
            Check();
        }

        private void OnDisable() => Unblock();

        private void Keep(string why)
        {
            if (kept == why)
                return;
            kept = why;
            Log.Info("Window with links left: " + name + " of " + (mod?.Info.Name ?? "a mod") + ", " + why);
        }

        private void Unveil()
        {
            hidden = false;
            if (veil == null)
                return;
            veil.alpha = 1f;
            veil.blocksRaycasts = veil.interactable = true;
        }

        public void Reveal()
        {
            trusted = true;
            Unblock();
            Unveil();
            gameObject.SetActive(true);
        }

        private void Update()
        {
            if (resting)
                return;
            if (!(closing is null))
            {
                if (Time.unscaledTime - closedAt < 1f)
                    return;
                if (closing == null || !closing.gameObject.activeInHierarchy)
                    Unveil();
                closing = null;
                resting = true;
                return;
            }
            if (Time.unscaledTime - since > Patience || asked || trusted)
            {
                resting = true;
                return;
            }
            if (Time.frameCount % 15 == 0)
                Check();
        }

        private void Check()
        {
            try
            {
                if (trusted || asked || !gameObject.activeInHierarchy || !AdGuard.On || mod != null && AdGuard.Allowed(mod.Info))
                    return;
                var buttons = GetComponentsInChildren<Button>(true).Where(b => !Idle(b)).ToDictionary(b => b, Read);
                if (!hidden)
                {
                    if (GetComponentsInChildren<Selectable>(true).Any(s => !(s is Button) && !(s is Scrollbar) && !Searches(s)))
                    {
                        Keep("it has fields to fill in");
                        return;
                    }
                    if (!Covers())
                    {
                        Keep("it is small");
                        return;
                    }
                    string text = string.Join("\n", GetComponentsInChildren<TMP_Text>().Select(t => t.text).Concat(GetComponentsInChildren<Text>().Select(t => t.text)));
                    if (!AdRules.IsAd(text, buttons.Values, false))
                    {
                        Keep(buttons.Values.Any(b => b.Unknown) ? "a button does something else" : "it does not look like an ad");
                        return;
                    }
                    if (AdGuard.FirstTime(mod, name, buttons.Values.SelectMany(b => b.Links)))
                    {
                        trusted = true;
                        return;
                    }
                    veil = AdGuard.Veil(gameObject);
                    hidden = true;
                    AdGuard.Note(mod, new HiddenAd { Title = name, Window = gameObject, Links = buttons.Values.SelectMany(b => b.Links).Distinct(StringComparer.OrdinalIgnoreCase).ToList() }, "an overlay");
                    if (Global.main != null && Global.main.ActiveUiBlockers > 0)
                    {
                        blockers = Global.main.ActiveUiBlockers;
                        Global.main.ActiveUiBlockers = 0;
                    }
                }
                var close = buttons.Where(b => !b.Value.Opens && !b.Value.Unknown && b.Value.State && b.Key.enabled && b.Key.gameObject.activeInHierarchy && Usable(b.Key)).Select(b => b.Key).FirstOrDefault();
                if (close == null)
                    return;
                Unblock();
                closing = close;
                closedAt = Time.unscaledTime;
                close.onClick.Invoke();
            }
            catch (Exception e)
            {
                resting = true;
                Log.Warn("Overlay left as it is: " + e.Message);
            }
        }

        private static bool Usable(Button button) => button.GetComponent<Button>().interactable;

        private void Unblock()
        {
            if (blockers > 0 && Global.main != null)
                Global.main.ActiveUiBlockers += blockers;
            blockers = 0;
        }

        private static bool Searches(Selectable field)
        {
            string hint = field is TMP_InputField modern ? (modern.placeholder as TMP_Text)?.text : field is InputField old ? (old.placeholder as Text)?.text : null;
            if (hint == null)
                return false;
            hint += " " + field.name;
            return hint.IndexOf("search", StringComparison.OrdinalIgnoreCase) >= 0 || hint.IndexOf("поиск", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool Idle(Button button) =>
            button.onClick.GetPersistentEventCount() == 0 && runtime?.GetValue(calls.GetValue(button.onClick)) is ICollection list && list.Count == 0;

        private static AdButton Read(Button button)
        {
            var read = new AdButton();
            for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
            {
                string method = button.onClick.GetPersistentMethodName(i);
                if (method == "SetActive" || method == "set_enabled")
                    read.State = true;
                else
                    read.Unknown = true;
            }
            if (!(runtime?.GetValue(calls.GetValue(button.onClick)) is IEnumerable list))
            {
                read.Unknown = true;
                return read;
            }
            foreach (object call in list)
                if (action.DeclaringType.IsInstanceOfType(call) && action.GetValue(call) is UnityAction act)
                {
                    if (act.Method.DeclaringType == typeof(UISoundBehaviour))
                        continue;
                    var one = AdReader.Of(new[] { act });
                    read.Links.AddRange(one.Links);
                    read.Opens |= one.Opens;
                    read.Unknown |= one.Unknown;
                    read.State |= one.State;
                    read.Windows |= one.Windows;
                }
                else
                    read.Unknown = true;
            return read;
        }

        private bool Covers()
        {
            var canvas = GetComponentInParent<Canvas>()?.rootCanvas;
            if (canvas == null || canvas.renderMode == RenderMode.WorldSpace)
                return false;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var corners = new Vector3[4];
            Vector2 low = new Vector2(Screen.width, Screen.height), high = Vector2.zero;
            float sum = 0f;
            foreach (var graphic in GetComponentsInChildren<Graphic>())
            {
                if (!graphic.isActiveAndEnabled || graphic.color.a < 0.05f || graphic is TMP_Text || graphic is Text)
                    continue;
                graphic.rectTransform.GetWorldCorners(corners);
                Vector2 min = RectTransformUtility.WorldToScreenPoint(camera, corners[0]), max = RectTransformUtility.WorldToScreenPoint(camera, corners[2]);
                min = Vector2.Max(min, Vector2.zero);
                max = Vector2.Min(max, new Vector2(Screen.width, Screen.height));
                if (max.x <= min.x || max.y <= min.y)
                    continue;
                float share = (max.x - min.x) * (max.y - min.y) / (Screen.width * (float)Screen.height);
                bool middle = min.x < Screen.width * 0.5f && max.x > Screen.width * 0.5f && min.y < Screen.height * 0.5f && max.y > Screen.height * 0.5f;
                if (share >= 0.4f || middle && share >= 0.06f)
                    return true;
                sum += share;
                low = Vector2.Min(low, min);
                high = Vector2.Max(high, max);
            }
            return sum >= 0.1f && low.x < Screen.width * 0.5f && high.x > Screen.width * 0.5f && low.y < Screen.height * 0.5f && high.y > Screen.height * 0.5f;
        }
    }
}
