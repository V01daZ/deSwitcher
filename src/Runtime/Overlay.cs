using System;
using System.IO;
using System.Linq;
using DeSwitcher.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeSwitcher.Runtime
{
    public sealed class Overlay : MonoBehaviour
    {
        private static bool historyOpen;
        private System.Collections.Generic.List<SecurityNote> notes;

        public static void ShowHistory() => historyOpen = true;

        private static bool ru => Bootstrap.Ru;
        private bool listOpen;
        private bool welcome;
        private bool welcomeChecked;
        private bool migrated;
        private Vector2 scroll;
        private bool crashSeen;
        private bool safeSeen;
        private string updatedTo;

        private static bool InMenu;
        private static string UpdatedFile => Path.Combine(Bootstrap.HomeDir, "updated.txt");
        private static string WelcomeFile => Path.Combine(Bootstrap.HomeDir, "welcome-3.txt");
        private static string MigratedFile => Path.Combine(Bootstrap.HomeDir, "migrated.txt");
        private static string LauncherExe => Path.Combine(Bootstrap.HomeDir, "deSwitcher.exe");

        private void Awake()
        {
            SceneManager.activeSceneChanged += (from, to) => SceneChanged(to);
            SceneChanged(SceneManager.GetActiveScene());
            try
            {
                if (File.Exists(UpdatedFile))
                {
                    updatedTo = File.ReadAllText(UpdatedFile).Trim();
                    File.Delete(UpdatedFile);
                }
            }
            catch (Exception e)
            {
                Log.Warn("Update note not read: " + e.Message);
            }
        }

        private void SceneChanged(Scene scene)
        {
            if (InMenu)
                SafeMode.Reached();
            InMenu = scene.name == "Menu";
            useGUILayout = InMenu;
            enabled = InMenu;
            WindowOpen &= InMenu;
            historyOpen = false;
        }

        private bool CrashShown => !crashSeen && !ModReport.Busy && CrashGuard.SkippedNow.Count > 0;

        private bool SafeShown => SafeMode.On && !safeSeen && !ModReport.Busy;

        internal static bool WindowOpen { get; private set; }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape) && !DangerWindow.Showing)
            {
                crashSeen |= CrashShown;
                safeSeen |= SafeShown;
                if (!historyOpen)
                    listOpen = false;
                historyOpen = false;
            }
            WindowOpen = InMenu && (CrashShown || SafeShown || welcome || listOpen || historyOpen);
            if (!historyOpen)
                notes = null;
            if (welcomeChecked || ModReport.Busy || !InMenu || Time.realtimeSinceStartup < 3f)
                return;
            welcomeChecked = true;
            Bootstrap.ConfirmUpdate();
            SafeMode.Reached();
            migrated = File.Exists(MigratedFile);
            welcome = migrated || !File.Exists(WelcomeFile);
        }

        private void OnGUI()
        {
            if (!InMenu)
                return;
            Ui.Begin();
            GUI.depth = -900;
            DrawBadge();
            if (DangerWindow.Showing)
                return;
            if (CrashShown)
                DrawCrash();
            else if (SafeShown)
                DrawSafe();
            else if (welcome)
                DrawWelcome();
            else if (historyOpen)
                DrawHistory();
            else if (listOpen)
                DrawList();
        }

        private void DrawHistory()
        {
            if (notes == null)
                notes = Protection.Notes();
            Ui.Overlay();
            var box = Ui.Window(820, Mathf.Min(Ui.H - 80, 190 + Mathf.Max(2, notes.Count) * 54));
            GUILayout.BeginArea(new Rect(box.x + 26, box.y + 22, box.width - 52, box.height - 44));
            Ui.Header(ru ? "журнал защиты" : "protection history", Ui.Title);
            GUILayout.Space(10);
            scroll = Ui.BeginScroll(scroll);
            if (notes.Count == 0)
                GUILayout.Label(ru ? "Пока пусто: предупреждений и решений не было." : "Nothing yet: no warnings and no decisions.", Ui.Small);
            var name = new GUIStyle(Ui.Body) { wordWrap = false, richText = false, clipping = TextClipping.Clip };
            var line = new GUIStyle(Ui.Small) { richText = false, wordWrap = false, clipping = TextClipping.Overflow };
            var date = new GUIStyle(Ui.Small) { alignment = TextAnchor.UpperRight };
            foreach (var note in notes.Take(100))
            {
                GUILayout.BeginHorizontal(GUILayout.Height(49));
                GUILayout.BeginVertical();
                GUILayout.Label(Ui.Cut(note.Mod, 60), name, GUILayout.Width(580), GUILayout.Height(23));
                GUILayout.Label(Ui.Cut(Abilities.Event(note, ru), 95), line, GUILayout.Width(580), GUILayout.Height(22));
                GUILayout.EndVertical();
                GUILayout.FlexibleSpace();
                GUILayout.Label(note.Time.ToString(ru ? "dd.MM.yyyy HH:mm" : "yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture), date, GUILayout.Width(140));
                GUILayout.Space(10);
                GUILayout.EndHorizontal();
                Ui.Fill(GUILayoutUtility.GetRect(1, 1, GUILayout.ExpandWidth(true)), new Color(1f, 1f, 1f, 0.07f));
            }
            Ui.EndScroll();
            GUILayout.Space(14);
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (Ui.Button(ru ? "Закрыть" : "Close", GUILayout.Width(170), GUILayout.Height(42)))
                historyOpen = false;
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private const float Closed = 34f, Slide = 0.22f, Linger = 5f;
        private float open = 1f, calmSince;

        private void DrawBadge()
        {
            var mods = ModReport.Snapshot();
            string text;
            bool broken = Bootstrap.Trouble != Trouble.None;
            if (broken)
                text = "deSwitcher " + Bootstrap.Version + "  ·  " + TroubleText.Badge(Bootstrap.Trouble, ru);
            else if (ModReport.Busy)
                text = "deSwitcher  ·  " + (ru ? "загрузка модов " : "loading mods ") + ModReport.Done + " / " + ModReport.Total + (DeSwitcher.Core.CodeLink.Loading ? (ru ? ", качаем код с GitHub" : ", getting code from GitHub") : "");
            else if (SafeMode.On)
                text = "deSwitcher " + Bootstrap.Version + "  ·  " + (ru ? "игра без модов, нажмите, чтобы вернуть" : "no mods this time, click to bring them back") + News();
            else if (!Bootstrap.GuardReady)
                text = "deSwitcher " + Bootstrap.Version + "  ·  " + (ru ? "защита выключена" : "protection off");
            else
                text = "deSwitcher " + Bootstrap.Version + "  ·  " + mods.Count(m => m.Loaded) + (ru ? " модов  ·  защита вкл" : " mods  ·  protected") + News();

            var size = Ui.Pill.CalcSize(new GUIContent(text));
            float slide = open * open * (3f - 2f * open);
            var rect = new Rect(8, Ui.H - 12 - size.y, Mathf.Lerp(Closed, size.x + 8f, slide), size.y);
            bool over = rect.Contains(Event.current.mousePosition);
            if (ModReport.Busy)
                calmSince = Time.unscaledTime;
            if (Event.current.type == EventType.Repaint)
            {
                bool show = over || broken || SafeMode.On || ModReport.Busy || !Bootstrap.GuardReady || ModReport.Notice(ru) != null || Time.unscaledTime - calmSince < Linger;
                open = Mathf.MoveTowards(open, show ? 1f : 0f, Time.unscaledDeltaTime / Slide);
                Ui.Fill(rect, new Color(0.07f, 0.07f, 0.075f, 0.94f * slide));
            }
            if (GUI.Button(rect, GUIContent.none, GUIStyle.none) && !ModReport.Busy)
            {
                Ui.Blip();
                Click(broken);
            }
            if (slide > 0f)
            {
                float shade = over && !ModReport.Busy ? 0.753f : 1f;
                GUI.BeginClip(rect);
                Ui.Outlined(new Rect(0, 0, size.x, size.y), text, Ui.Pill, new Color(shade, shade, shade, slide));
                GUI.EndClip();
            }
            Ui.Icon(new Rect(rect.x + 4, rect.y + rect.height / 2f - 7f, 24.5f, 14f), Bootstrap.GuardReady && !broken ? Ui.Amber : Ui.Danger);
            if (slide < 1f && (ModUpdates.NewSelfVersion != null || ModUpdates.Count > 0))
                Ui.Fill(new Rect(rect.x + 27f, rect.y + rect.height / 2f - 11f, 5f, 5f), new Color(0.05f, 0.85f, 0.05f, 1f - slide));
            if (ModReport.Busy && ModReport.Total > 0)
            {
                float w = rect.width - 36;
                Ui.Fill(new Rect(rect.x + 36, rect.yMax, w, 3), Ui.Border);
                Ui.Fill(new Rect(rect.x + 36, rect.yMax, w * ModReport.Done / ModReport.Total, 3), Color.white);
            }
        }

        private void Click(bool broken)
        {
            if (SafeMode.On && !broken)
            {
                safeSeen = false;
                return;
            }
            if (listOpen || broken || ModUpdates.NewSelfVersion != null || ModUpdates.Count > 0 || !File.Exists(LauncherExe) || InGameCompiler.Wine != null)
                listOpen = !listOpen;
            else
                OpenLauncher();
        }

        private static void OpenLauncher()
        {
            if (!File.Exists(LauncherExe))
                return;
            try
            {
                System.Diagnostics.Process.Start(LauncherExe);
            }
            catch (Exception e)
            {
                Log.Warn("Launcher start failed: " + e.Message);
            }
        }

        private string News()
        {
            string notice = ModReport.Notice(ru);
            if (notice != null)
                return "  ·  " + Ui.Cut(notice, Mathf.Max(40, (int)((Ui.W - 400f) / 8f)));
            if (updatedTo != null)
                return ru ? "  ·  обновлён" : "  ·  just updated";
            if (ModUpdates.NewSelfVersion != null)
                return (ru ? "  ·  вышла версия " : "  ·  new version ") + ModUpdates.NewSelfVersion;
            return ModUpdates.Count == 0 ? "" : (ru ? "  ·  обновления модов: " : "  ·  mod updates: ") + ModUpdates.Count;
        }

        private void DrawUpdate(ModUpdate update)
        {
            string text;
            switch (update.State)
            {
                case UpdateState.Downloading: text = ru ? "качается..." : "loading..."; break;
                case UpdateState.Ready: text = ru ? "после перезапуска" : "after restart"; break;
                case UpdateState.Failed: text = ru ? "ещё раз" : "try again"; break;
                default: text = (ru ? "обновить до " : "update to ") + update.Version; break;
            }
            if (update.State == UpdateState.Downloading || update.State == UpdateState.Ready)
                GUILayout.Label(text, new GUIStyle(Ui.Small) { normal = { textColor = Ui.Warning }, alignment = TextAnchor.MiddleRight }, GUILayout.Width(170), GUILayout.Height(32));
            else if (GUILayout.Button(text, new GUIStyle(Ui.Secondary) { fontSize = 14 }, GUILayout.Width(170), GUILayout.Height(30)))
                ModUpdates.Start(update);
        }

        private void DrawWelcome()
        {
            var mods = ModReport.Snapshot();
            int loaded = mods.Count(m => m.Loaded);
            int blocked = mods.Count(m => !m.Loaded && !m.Failed);

            Ui.Overlay();
            var box = Ui.Window(640, migrated ? 290 : 250);
            GUILayout.BeginArea(new Rect(box.x + 26, box.y + 22, box.width - 52, box.height - 44));
            Ui.Header(ru ? "deswitcher включён" : "deswitcher is on", Ui.Title);
            Ui.Language(new Rect(box.width - 52f - 96f, 0f, 96f, 30f));
            GUILayout.Space(8);
            GUILayout.Label(ru
                ? "Проверено модов: " + loaded + ", заблокировано: " + blocked + "."
                : loaded + " mods checked, " + blocked + " blocked.", Ui.Body);
            if (migrated)
                GUILayout.Label(ru ? "Старая версия deSwitcher снята, файлы игры снова оригинальные." : "The old deSwitcher patch was removed, your game files are original again.", Ui.Body);
            GUILayout.Space(4);
            GUILayout.Label(ru ? "Нажмите на плашку deSwitcher внизу слева, чтобы открыть лаунчер." : "Click the deSwitcher badge in the bottom left to open the launcher.", Ui.Small);
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (Ui.Button(ru ? "Понятно" : "Got it", GUILayout.Width(170), GUILayout.Height(42)))
            {
                welcome = false;
                try
                {
                    File.WriteAllText(WelcomeFile, Bootstrap.Version);
                    if (migrated)
                        File.Delete(MigratedFile);
                }
                catch (Exception e)
                {
                    Log.Warn("Welcome state not saved: " + e.Message);
                }
            }
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private void DrawSafe()
        {
            Ui.Overlay();
            var box = Ui.Window(640, 270);
            GUILayout.BeginArea(new Rect(box.x + 26, box.y + 22, box.width - 52, box.height - 44));
            Ui.Header(ru ? "игра запущена без модов" : "the game runs without mods", Ui.Title);
            GUILayout.Space(8);
            GUILayout.Label(SafeMode.Reason == SafeMode.Why.Crashes
                ? (ru ? "Игра два раза подряд не дошла до меню, поэтому deSwitcher не стал загружать моды." : "The game did not reach the menu twice in a row, so deSwitcher did not load any mods.")
                : SafeMode.Reason == SafeMode.Why.Shift
                    ? (ru ? "При запуске был зажат Shift, поэтому моды не загружены." : "Shift was held at the start, so the mods were not loaded.")
                    : (ru ? "Вы просили запустить игру без модов." : "You asked to start the game without mods."), Ui.Body);
            GUILayout.Label(ru ? "Моды и настройки на месте. В меню модов можно выключить те, что мешают, а потом загрузить остальные." : "Your mods and settings are in place. Turn off the ones that cause trouble in the mods menu, then load the rest.", Ui.Body);
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            if (Ui.Button(ru ? "Загрузить моды" : "Load the mods", GUILayout.Width(200), GUILayout.Height(42)))
            {
                safeSeen = true;
                SafeMode.Leave();
            }
            GUILayout.FlexibleSpace();
            if (Ui.Button(ru ? "Пока без модов" : "Not now", GUILayout.Width(200), GUILayout.Height(42)))
                safeSeen = true;
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private void DrawCrash()
        {
            string names;
            lock (CrashGuard.SkippedNow)
            {
                int more = CrashGuard.SkippedNow.Count - 4;
                names = string.Join(", ", CrashGuard.SkippedNow.Take(4).Select(n => Ui.Cut(n, 40))) + (more > 0 ? (ru ? " и ещё " : " and ") + more + (ru ? "" : " more") : "");
            }
            Ui.Overlay();
            var box = Ui.Window(640, 260);
            GUILayout.BeginArea(new Rect(box.x + 26, box.y + 22, box.width - 52, box.height - 44));
            Ui.Header(ru ? "мод отключён" : "mod turned off", new GUIStyle(Ui.Title) { normal = { textColor = Ui.Danger } });
            GUILayout.Space(8);
            GUILayout.Label(ru
                ? names + " дважды подряд закрыл игру, поэтому в этот раз он не загружен. Остальные моды работают."
                : names + " closed the game twice in a row, so it was not loaded this time. Your other mods work.", Ui.Body);
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            if (Ui.Button(ru ? "Загрузить в следующий раз" : "Load it next time", GUILayout.Height(42)))
            {
                CrashGuard.Forgive();
                crashSeen = true;
            }
            GUILayout.FlexibleSpace();
            if (Ui.Button("OK", GUILayout.Width(100), GUILayout.Height(42)))
                crashSeen = true;
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private void DrawList()
        {
            var mods = ModReport.Snapshot();
            Ui.Overlay();
            var box = Ui.Window(760, Mathf.Min(Ui.H - 80, 230 + Mathf.Max(1, mods.Count) * 33));
            GUILayout.BeginArea(new Rect(box.x + 26, box.y + 22, box.width - 52, box.height - 44));
            GUILayout.BeginHorizontal();
            Ui.Header(ru ? "моды" : "mods", Ui.Title);
            GUILayout.FlexibleSpace();
            Ui.Language(GUILayoutUtility.GetRect(96f, 30f, GUILayout.Width(96f), GUILayout.Height(30f)));
            GUILayout.Space(12);
            GUILayout.Label(mods.Count.ToString(), new GUIStyle(Ui.Mono) { alignment = TextAnchor.MiddleRight }, GUILayout.Height(Ui.Title.lineHeight + 6));
            GUILayout.EndHorizontal();
            GUILayout.Space(10);
            if (Bootstrap.Trouble != Trouble.None)
            {
                GUILayout.Label(TroubleText.Help(Bootstrap.Trouble, ru), new GUIStyle(Ui.Body) { normal = { textColor = Ui.Danger } });
                GUILayout.Label((ru ? "Подробности: " : "Details: ") + TroubleText.Details(Bootstrap.UnsupportedReason, Bootstrap.Broken), new GUIStyle(Ui.Small) { wordWrap = true });
                GUILayout.Space(8);
            }
            if (ModUpdates.NewSelfVersion != null)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(ru
                    ? "Вышел deSwitcher " + ModUpdates.NewSelfVersion + ". Подпишитесь на него в мастерской Steam, и он будет обновляться сам."
                    : "deSwitcher " + ModUpdates.NewSelfVersion + " is out. Subscribe to it in the Steam Workshop and it will update by itself.",
                    new GUIStyle(Ui.Body) { normal = { textColor = Ui.Warning } });
                if (Ui.Button(ru ? "Скачать" : "Download", GUILayout.Width(150), GUILayout.Height(36)))
                    ModUpdates.OpenSelfPage();
                GUILayout.EndHorizontal();
                GUILayout.Space(8);
            }
            scroll = Ui.BeginScroll(scroll);
            if (mods.Count == 0)
                GUILayout.Label(ru ? "Модов пока нет." : "No mods yet.", Ui.Small);
            foreach (var m in mods)
            {
                GUILayout.BeginHorizontal(GUILayout.Height(32));
                GUILayout.Label(m.Name, new GUIStyle(Ui.Body) { alignment = TextAnchor.MiddleLeft, wordWrap = false }, GUILayout.Height(32));
                GUILayout.FlexibleSpace();
                var update = ModUpdates.For(m.Folder);
                if (update != null)
                    DrawUpdate(update);
                var (tag, color) = Tag(m);
                var style = new GUIStyle(Ui.Small) { normal = { textColor = color }, alignment = TextAnchor.MiddleRight };
                GUILayout.Label(tag, style, GUILayout.Width(170), GUILayout.Height(32));
                GUILayout.Space(10);
                GUILayout.EndHorizontal();
                Ui.Fill(GUILayoutUtility.GetRect(1, 1, GUILayout.ExpandWidth(true)), new Color(1f, 1f, 1f, 0.07f));
            }
            Ui.EndScroll();
            GUILayout.Space(14);
            GUILayout.BeginHorizontal();
            if (File.Exists(LauncherExe) && Ui.Button(ru ? "Открыть лаунчер" : "Open launcher", GUILayout.Height(42)))
                OpenLauncher();
            if (AutoRefresh.Supported && Ui.Button((ru ? "Без перезапуска: " : "No restart: ") + (AutoRefresh.On ? (ru ? "вкл" : "on") : (ru ? "выкл" : "off")), GUILayout.Height(42)))
                AutoRefresh.On = !AutoRefresh.On;
            if (Ui.Button(ru ? "Журнал" : "History", GUILayout.Height(42)))
                historyOpen = true;
            if (Ui.Button(ru ? "Скопировать отчёт" : "Copy report", GUILayout.Height(42)))
                Diagnostics.Copy();
            GUILayout.FlexibleSpace();
            bool close = Ui.Button(ru ? "Закрыть" : "Close", GUILayout.Width(110), GUILayout.Height(42));
            if (close)
                listOpen = false;
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private (string, Color) Tag(ModReportEntry m)
        {
            if (m.Crashed)
                return (ru ? "отключён" : "turned off", Ui.Danger);
            if (m.Problem == "Archive")
                return (ru ? "не распакован" : "not unpacked", Ui.Warning);
            if (m.Problem == "BrokenJson")
                return (ru ? "сломан mod.json" : "broken mod.json", Ui.Warning);
            if (m.Problem == "NoJson")
                return (ru ? "нет mod.json" : "no mod.json", Ui.Warning);
            if (m.Failed)
                return (ru ? "ошибка" : "error", Ui.Muted);
            if (m.Status == ModStatus.Tampered)
                return (ru ? "изменён" : "modified", Ui.Danger);
            if (!m.Loaded)
                return m.Status == ModStatus.Dangerous ? (ru ? "ждёт решения" : "needs decision", Ui.Warning) : (ru ? "известная угроза" : "known threat", Ui.Danger);
            switch (m.Status)
            {
                case ModStatus.FromSite: return (ru ? "с сайта" : "from site", Ui.Ok);
                case ModStatus.Trusted: return (ru ? "доверенный" : "trusted", Ui.Trusted);
                case ModStatus.Suspicious: return (ru ? "внимание" : "attention", Ui.Attention);
                case ModStatus.Dangerous: return (ru ? "повышенный риск" : "elevated risk", Ui.Warning);
                default: return (ru ? "ничего не найдено" : "nothing found", Ui.Dim);
            }
        }

    }
}
