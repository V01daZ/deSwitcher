using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeSwitcher.Core;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeSwitcher.Runtime
{
    public sealed class DangerWindow : MonoBehaviour
    {
        private const float LockSeconds = 5f, SafeSeconds = 0.7f;

        private DangerEntry current;
        private readonly List<DangerEntry> mods = new List<DangerEntry>();
        private readonly HashSet<DangerEntry> marked = new HashSet<DangerEntry>(), open = new HashSet<DangerEntry>();
        private float shownAt;
        private Vector2 scroll;
        private Action picked;
        private static bool ru => Bootstrap.Ru;
        private GUIStyle titleStyle, placeStyle, bodyStyle, leftStyle, smallStyle, rowStyle;
        private float tall = 300f, inside = 200f;
        private static DangerWindow instance;

        public static bool Showing => instance != null && (instance.current != null || instance.mods.Count > 0);

        private void EnsureStyles()
        {
            Ui.Ensure();
            if (titleStyle != null)
                return;
            titleStyle = new GUIStyle(Ui.Title) { alignment = TextAnchor.UpperCenter, wordWrap = true, fontSize = 20, richText = false };
            placeStyle = new GUIStyle(Ui.Small) { alignment = TextAnchor.UpperCenter, richText = false };
            bodyStyle = new GUIStyle(Ui.Body) { alignment = TextAnchor.UpperCenter, richText = false };
            leftStyle = new GUIStyle(Ui.Body) { richText = false };
            smallStyle = new GUIStyle(Ui.Small) { wordWrap = true, richText = false };
            rowStyle = new GUIStyle(Ui.Body) { alignment = TextAnchor.MiddleLeft, wordWrap = false, richText = false, clipping = TextClipping.Clip };
        }

        private void Awake()
        {
            instance = this;
            DontDestroyOnLoad(gameObject);
        }

        private float nextMenuCheck;
        private Type menuType;

        private void Update()
        {
            if (current == null && DangerQueue.Count > 0)
            {
                current = DangerQueue.TakeLoader();
                if (current != null)
                    shownAt = Time.realtimeSinceStartup;
                else if (!ModReport.Busy)
                    Take(DangerQueue.TakeMods());
            }

            if (Showing && Input.GetKeyDown(KeyCode.Escape) && Time.realtimeSinceStartup - shownAt >= (current != null ? LockSeconds : SafeSeconds))
            {
                if (current != null)
                    Finish(null);
                else
                    Leave(mods.ToList());
            }

            useGUILayout = Showing;
            Shield.Set(Showing || Overlay.WindowOpen);

            if (Time.unscaledTime >= nextMenuCheck)
            {
                nextMenuCheck = Time.unscaledTime + 0.5f;
                if (!ModReport.Busy)
                    Protection.Flush();
                TryAttachCredit();
            }
        }

        private void OnApplicationFocus(bool focus)
        {
            if (!focus)
                return;
            try
            {
                Bootstrap.RereadLanguage();
                AutoRefresh.Forget();
                if (Guard.Reread())
                    Leave(mods.Where(m => m.Verdict.CanTrust && (Guard.State.TrustedHashes.Contains(m.Verdict.Hash ?? "") || Guard.State.TrustedHashes.Contains(m.Verdict.Code ?? ""))).ToList());
            }
            catch (Exception e)
            {
                Log.Warn("Changes from the launcher not read: " + e.Message);
            }
        }

        private void Take(List<DangerEntry> fresh)
        {
            if (fresh.Count == 0)
                return;
            Leave(mods.Where(m => fresh.Any(f => f.Folder == m.Folder)).ToList());
            if (mods.Count == 0)
            {
                scroll = Vector2.zero;
                shownAt = Time.realtimeSinceStartup;
            }
            mods.AddRange(fresh);
            mods.Sort((a, b) => SecurityBook.RiskOf(b.Verdict).CompareTo(SecurityBook.RiskOf(a.Verdict)));
            if (mods.Count == 1 && mods[0].Verdict.CanTrust)
                marked.Add(mods[0]);
        }

        private void Leave(List<DangerEntry> gone)
        {
            foreach (var mod in gone)
            {
                mods.Remove(mod);
                marked.Remove(mod);
                open.Remove(mod);
            }
        }

        private void TryAttachCredit()
        {
            try
            {
                if (SceneManager.GetActiveScene().name != "Menu")
                    return;
                if (FindObjectOfType<MenuSwitch>() != null)
                    return;
                if (menuType == null)
                    menuType = GameTypes.Find("MenuController");
                var menu = menuType != null ? FindObjectOfType(menuType) : null;
                if (menu != null)
                    MenuSwitch.Attach(menu);
            }
            catch
            {
            }
        }

        private void OnGUI()
        {
            if (!Showing)
                return;
            EnsureStyles();
            Ui.Begin();

            GUI.depth = -1000;
            Ui.Overlay();

            var box = Ui.Window(720f, tall);
            GUILayout.BeginArea(new Rect(box.x + 22, box.y + 22, box.width - 44, Screen.height));
            GUILayout.BeginVertical();
            if (current != null && current.Rival)
                DrawRival();
            else if (current != null)
                DrawLoader();
            else
                DrawMods();
            GUILayout.EndVertical();
            if (Event.current.type == EventType.Repaint)
                tall = GUILayoutUtility.GetLastRect().height + 36f;
            Ui.Language(new Rect(box.width - 44f - 96f, 0f, 96f, 30f));
            GUILayout.EndArea();
            var act = picked;
            picked = null;
            act?.Invoke();
        }

        private void Say(string title, string place, string body)
        {
            GUILayout.Label(title, titleStyle);
            GUILayout.Label("deSwitcher  -  " + Ui.Cut(place, 80), placeStyle);
            GUILayout.Space(12);
            GUILayout.Label(body, bodyStyle);
        }

        private void Buttons(float wait, params (string Text, Color Color, Action Act)[] buttons)
        {
            float elapsed = Time.realtimeSinceStartup - shownAt;
            GUILayout.Space(16);
            if (wait >= LockSeconds)
            {
                var bar = GUILayoutUtility.GetRect(1f, 3f, GUILayout.ExpandWidth(true));
                Ui.Fill(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(elapsed / wait), bar.height), Color.white);
                GUILayout.Space(16);
            }
            GUILayout.BeginHorizontal();
            foreach (var b in buttons)
            {
                GUI.enabled = elapsed >= wait && b.Act != null;
                if (Ui.Button(b.Text, b.Color, GUILayout.Height(42), GUILayout.Width(676f / buttons.Length - 4f)))
                    picked = b.Act;
            }
            GUILayout.EndHorizontal();
            GUI.enabled = true;
        }

        internal static Color ColorOf(Risk risk) => risk == Risk.Known ? Ui.Danger : risk == Risk.Elevated ? Ui.Warning : risk == Risk.Attention ? Ui.Attention : Ui.Text;

        private void Tinted(string text, GUIStyle style, Color color)
        {
            var old = style.normal.textColor;
            style.normal.textColor = color;
            GUILayout.Label(text, style);
            style.normal.textColor = old;
        }

        private void DrawMods()
        {
            var ready = mods.Where(m => m.Verdict.CanTrust).ToList();
            Say(mods.Count == 1 ? (ru ? "Мод ждёт вашего решения" : "A mod needs your decision") : (ru ? "Моды ждут вашего решения: " : "Mods need your decision: ") + mods.Count, ru ? "защита" : "protection",
                ready.Count > 1 ? (ru ? "deSwitcher пока не загрузил эти моды. Нажмите на те, которым доверяете." : "deSwitcher did not load these mods yet. Click the ones you trust.")
                : mods.Count > 1 ? (ru ? "deSwitcher пока не загрузил эти моды. Остальные работают как обычно." : "deSwitcher did not load these mods yet. The others work as usual.")
                : (ru ? "deSwitcher пока не загрузил этот мод. Остальные работают как обычно." : "deSwitcher did not load this mod yet. The others work as usual."));
            GUILayout.Space(12);
            var e = Event.current;
            bool every = ready.Count > 0 && ready.All(marked.Contains);
            if (ready.Count > 1)
            {
                GUILayout.BeginHorizontal();
                GUILayout.FlexibleSpace();
                if (Ui.Button(every ? (ru ? "Снять выбор" : "Clear selection") : (ru ? "Выбрать все" : "Select all"), GUILayout.Width(180), GUILayout.Height(34)) || e.type == EventType.KeyDown && e.control && e.keyCode == KeyCode.A)
                    picked = () => Mark(ready, !every);
                GUILayout.Space(10);
                GUILayout.EndHorizontal();
                GUILayout.Space(6);
            }
            scroll = GUILayout.BeginScrollView(scroll, false, false, GUIStyle.none, Ui.ScrollBar, GUIStyle.none, GUILayout.Height(Mathf.Min(inside, Mathf.Max(160f, Ui.H - 400f))));
            GUILayout.BeginVertical();
            foreach (var mod in mods)
                DrawRow(mod);
            GUILayout.EndVertical();
            if (e.type == EventType.Repaint)
                inside = GUILayoutUtility.GetLastRect().height + 4f;
            GUILayout.EndScrollView();
            GUILayout.Space(8);
            if (ready.Count > 0)
                GUILayout.Label(ru
                    ? "Проверка видит, что мод умеет, но не знает, зачем это автору. Разрешённый мод получит доступ к тому же, что и вы: файлам, паролям, аккаунтам. Если он изменится, deSwitcher спросит снова."
                    : "The check sees what a mod can do, but not why its author needs it. An allowed mod can reach everything you can: files, passwords, accounts. If it changes, deSwitcher asks again.", smallStyle);
            var chosen = mods.Where(marked.Contains).ToList();
            var off = chosen.Count > 0 ? chosen : mods.ToList();
            string count = mods.Count > 1 && chosen.Count > 0 ? " (" + chosen.Count + ")" : "";
            var refuse = ((off.Count == mods.Count && mods.Count > 1 ? (ru ? "Не включать все" : "Keep all disabled") : (ru ? "Не включать" : "Keep disabled") + count), Color.white, (Action)(() => Refuse(off)));
            var later = (ru ? "Решить позже" : "Decide later", Color.white, (Action)(() => Leave(mods.ToList())));
            if (ready.Count > 0)
                Buttons(SafeSeconds, ((ru ? "Доверяю" : "Trust") + count, Ui.Warning, chosen.Count > 0 ? () => Done(chosen, m => Trust(m, false)) : (Action)null), refuse, later);
            else
                Buttons(SafeSeconds, refuse, later);
        }

        private void Mark(List<DangerEntry> list, bool on)
        {
            foreach (var mod in list)
                if (on)
                    marked.Add(mod);
                else
                    marked.Remove(mod);
        }

        private void DrawRow(DangerEntry mod)
        {
            var risk = SecurityBook.RiskOf(mod.Verdict);
            bool shown = open.Contains(mod), on = marked.Contains(mod), pickable = mod.Verdict.CanTrust && mods.Count > 1;
            GUILayout.BeginHorizontal(GUILayout.Height(50));
            var mark = GUILayoutUtility.GetRect(5f, 48f, GUILayout.Width(5f));
            Ui.Fill(new Rect(mark.x, mark.y + 5f, 4f, 38f), ColorOf(risk));
            GUILayout.Space(10);
            if (pickable)
            {
                var box = GUILayoutUtility.GetRect(22f, 48f, GUILayout.Width(22f));
                box = new Rect(box.x, box.y + 13f, 22f, 22f);
                Ui.Fill(box, on ? Color.white : Ui.Dim);
                Ui.Fill(new Rect(box.x + 2f, box.y + 2f, 18f, 18f), Color.black);
                if (on)
                    Ui.Fill(new Rect(box.x + 5f, box.y + 5f, 12f, 12f), Color.white);
                GUILayout.Space(10);
            }
            GUILayout.BeginVertical();
            GUILayout.Label(Ui.Cut(mod.Name, 54), rowStyle, GUILayout.Width(450f), GUILayout.Height(25));
            bool brings = mod.Verdict.Status == ModStatus.Dangerous && Abilities.BringsCode(mod.Verdict.Findings);
            Tinted(brings ? (ru ? "похоже, качает код из интернета и запускает его" : "looks like it downloads code and runs it")
                : Ui.Cut(mod.Verdict.Status == ModStatus.Dangerous ? Abilities.List(SecurityBook.RulesOf(mod.Verdict.Findings), ru) : Abilities.Level(risk, ru), 66), smallStyle, risk == Risk.Known ? Ui.Danger : brings ? Ui.Warning : Ui.Dim);
            GUILayout.EndVertical();
            GUILayout.FlexibleSpace();
            if (Ui.Button(shown ? (ru ? "Скрыть" : "Hide") : (ru ? "Что делает" : "What it does"), GUILayout.Width(150), GUILayout.Height(40)))
                picked = () =>
                {
                    if (!open.Remove(mod))
                        open.Add(mod);
                };
            GUILayout.Space(10);
            GUILayout.EndHorizontal();
            var row = GUILayoutUtility.GetLastRect();
            var e = Event.current;
            if (pickable && e.type == EventType.MouseDown && e.button == 0 && row.Contains(e.mousePosition) && e.mousePosition.x < row.xMax - 165f)
            {
                e.Use();
                Ui.Blip();
                picked = () => Mark(new List<DangerEntry> { mod }, !on);
            }
            if (shown)
                DrawAbout(mod);
            GUILayout.Space(5);
        }

        private void DrawAbout(DangerEntry mod)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Space(15);
            GUILayout.BeginVertical();
            var findings = mod.Verdict.Findings;
            if (mod.Verdict.Status == ModStatus.Tampered)
                Tinted(ru ? "Это платный мод, но его файлы изменены или это не ваша копия. Скачайте мод заново на deswitchstudio.com под своим аккаунтом."
                    : "This is a paid mod, but its files were changed or this is not your copy. Download the mod again at deswitchstudio.com under your account.", smallStyle, Color.white);
            else if (mod.Verdict.Status == ModStatus.Blocked)
            {
                Tinted(ru ? "Этот мод есть в списке подтверждённых угроз, включить его нельзя." : "This mod is on the list of confirmed threats and cannot be turned on.", smallStyle, Ui.Danger);
                if (!string.IsNullOrEmpty(mod.Verdict.Reason))
                    Tinted(Ui.Cut(mod.Verdict.Reason, 200), smallStyle, Color.white);
            }
            else
            {
                if (Abilities.BringsCode(findings))
                {
                    Tinted(ru ? "Похоже, мод скачивает из интернета код и запускает его. Что в этом коде, заранее не видно, и автор может его поменять." : "It looks like the mod downloads code from the internet and runs it. That code cannot be checked in advance, and the author can change it.", leftStyle, Ui.Warning);
                    GUILayout.Space(8);
                }
                string hosts = Abilities.Hosts(findings);
                foreach (string rule in SecurityBook.RulesOf(findings))
                {
                    bool strong = findings.Any(f => f.RuleId == (rule == "download" ? "net" : rule) && f.Severity == Severity.Dangerous);
                    Tinted(Abilities.Name(rule, ru), leftStyle, strong ? Ui.Warning : Ui.Attention);
                    Tinted(Abilities.Why(rule, ru), smallStyle, Color.white);
                    if (rule == "net" && hosts != "")
                        Tinted((ru ? "Адреса в коде: " : "Addresses in the code: ") + hosts, smallStyle, Color.white);
                    foreach (var finding in findings.Where(f => f.RuleId == rule && f.Severity != Severity.Info).GroupBy(f => f.Detail).Select(g => g.First()).Take(2))
                        GUILayout.Label(Ui.Cut(finding.Detail, 100), smallStyle);
                    GUILayout.Space(8);
                }
                if (Downloads.Expected(findings))
                    GUILayout.Label(ru ? "При первом запуске игра может зависнуть на несколько минут, пока мод качает файлы. Не закрывайте её." : "On the first start the game can freeze for a few minutes while the mod downloads files. Do not close it.", smallStyle);
                string absent = Abilities.Absent(findings, ru);
                if (absent != "")
                    GUILayout.Label((ru ? "В видимом коде не нашлось: " : "Not found in the visible code: ") + absent, smallStyle);
                News(mod);
            }
            GUILayout.Space(8);
            GUILayout.BeginHorizontal();
            if (mod.Verdict.CanTrust && AutoRefresh.Supported && Ui.Button(ru ? "Разрешить один раз" : "Trust once", GUILayout.Width(210), GUILayout.Height(36)))
                picked = () => Done(new List<DangerEntry> { mod }, m => Trust(m, true));
            if (Ui.Button(ru ? "Открыть папку" : "Open folder", GUILayout.Width(180), GUILayout.Height(36)))
                picked = () => OpenFolder(mod);
            if (mod.Verdict.Status != ModStatus.Tampered && Ui.Button(ru ? "В карантин" : "Quarantine", GUILayout.Width(180), GUILayout.Height(36)))
                picked = () => Done(new List<DangerEntry> { mod }, Quarantine);
            GUILayout.EndHorizontal();
            GUILayout.Space(8);
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
        }

        private void News(DangerEntry chosen)
        {
            var seen = Protection.Seen(chosen.Folder);
            if (seen?.Added == null || seen.Hash != chosen.Verdict.Hash)
                return;
            GUILayout.Space(6);
            Tinted((ru ? "Новое после обновления" : "New after the update") + (string.IsNullOrEmpty(seen.From) ? "" : (ru ? " с версии " : " from version ") + Ui.Cut(seen.From, 20)) + ": " + Abilities.List(seen.Added, ru), bodyStyle, Ui.Warning);
        }

        private static void OpenFolder(DangerEntry chosen)
        {
            try
            {
                FolderWindow.Open(chosen.Folder);
            }
            catch (Exception e)
            {
                Log.Warn("Folder not opened: " + e.Message);
            }
        }

        private static void Trust(DangerEntry chosen, bool once)
        {
            Protection.KeepOff(chosen.Verdict.Hash, false);
            if (once)
                Guard.TrustOnce(chosen.Verdict.Hash);
            else
                Guard.Trust(chosen.Verdict.Hash, chosen.Verdict.Code);
            Protection.Note(once ? SecurityBook.Once : SecurityBook.Trust, chosen.Name, null, chosen.Verdict.Hash);
        }

        private static void KeepOff(DangerEntry entry)
        {
            Protection.KeepOff(entry.Verdict.Hash, true);
            Protection.Note(SecurityBook.Off, entry.Name, null, entry.Verdict.Hash);
        }

        private void Refuse(List<DangerEntry> list)
        {
            Done(list, KeepOff);
            ModReport.Say("не включено модов: " + list.Count + ", передумать можно в списке модов", "mods kept disabled: " + list.Count + ", you can change your mind in the mod list");
        }

        private void Done(List<DangerEntry> list, Action<DangerEntry> act)
        {
            foreach (var mod in list)
                Try(() => act(mod));
            Leave(list);
        }

        private void DrawRival()
        {
            Say(ru ? "Два загрузчика модов" : "Two mod loaders", "RE_PPG", ru
                ? "В игре стоит ещё и RE_PPG. Оба загружают одни и те же моды, поэтому предметы могут двоиться, а игра вылетать. Моды для RE_PPG работают и в deSwitcher, так что хватит одного. RE_PPG можно выключить: его файлы останутся, а включить обратно можно, удалив RE_PPG\\disable-runtime.flag."
                : "RE_PPG is installed too. Both load the same mods, so items can appear twice and the game can crash. Mods made for RE_PPG also run in deSwitcher, so one loader is enough. You can turn RE_PPG off: its files stay, and deleting RE_PPG\\disable-runtime.flag turns it back on.");
            Buttons(LockSeconds, (ru ? "Выключить RE_PPG" : "Turn RE_PPG off", Color.white, () => Finish(() =>
                {
                    File.WriteAllText(Path.Combine(current.Folder, DeSwitcher.Core.ForeignLoaders.RePpgOffFile), "");
                    Protection.Note(SecurityBook.RivalOff, "RE_PPG");
                })),
                (ru ? "Позже" : "Later", Color.white, () => Finish(null)));
        }

        private void DrawLoader()
        {
            string game = Path.GetDirectoryName(Bootstrap.HomeDir);
            Say(ru ? "Посторонний загрузчик" : "Unknown code loader", current.Folder.Substring(Math.Min(game.Length + 1, current.Folder.Length)), ru
                ? "Этот файл запускает свой код при каждом старте игры, в обход проверки модов. Так работают BepInEx и MelonLoader, но так же прячутся вирусы, которые качают код из интернета. Если вы не ставили его сами, уберите его."
                : "This file runs its own code every time the game starts, bypassing the mod checks. BepInEx and MelonLoader work this way, but so do viruses that download code from the internet. If you did not install it yourself, remove it.");
            Buttons(LockSeconds, (ru ? "Убрать" : "Remove", Color.white, () => Finish(RemoveLoader)),
                (ru ? "Это моё, оставить" : "It's mine, keep it", Ui.Warning, () => Finish(() =>
                {
                    Guard.Trust(current.LoaderHash);
                    Protection.Note(SecurityBook.LoaderKept, current.Name, null, current.LoaderHash);
                })),
                (ru ? "Позже" : "Later", Color.white, () => Finish(null)));
        }

        private void RemoveLoader()
        {
            string root = Path.Combine(Bootstrap.HomeDir, "Removed loaders");
            Directory.CreateDirectory(root);
            string dest = Path.Combine(root, current.Name);
            int n = 2;
            while (File.Exists(dest))
                dest = Path.Combine(root, current.Name + "." + n++);
            try
            {
                File.Move(current.Folder, dest);
                Log.Info("Loader moved to " + dest);
                Protection.Note(SecurityBook.LoaderRemoved, current.Name, null, current.LoaderHash);
            }
            catch (Exception e)
            {
                Log.Warn("Could not move loader: " + e.Message);
                FolderWindow.Open(current.Folder);
            }
        }

        private void Finish(Action act)
        {
            Try(act);
            current = null;
            shownAt = Time.realtimeSinceStartup;
        }

        private static void Try(Action act)
        {
            try
            {
                act?.Invoke();
            }
            catch (Exception e)
            {
                Log.Error("Danger action failed: " + e);
                ModReport.Say("не получилось: " + e.Message, "that did not work: " + e.Message);
            }
        }

        public static event Action Changed;

        private static void Quarantine(DangerEntry chosen)
        {
            HeldMods.Put(Path.GetDirectoryName(Bootstrap.HomeDir), chosen.Folder);
            Changed?.Invoke();
            Protection.Note(SecurityBook.Quarantine, chosen.Name, null, chosen.Verdict.Hash);
        }
    }
}
