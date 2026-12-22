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
        private bool ru;
        private bool listOpen;
        private bool welcome;
        private bool welcomeChecked;
        private bool migrated;
        private Vector2 scroll;
        private bool crashSeen;
        private string updatedTo;

        private static bool InMenu;
        private static string UpdatedFile => Path.Combine(Bootstrap.HomeDir, "updated.txt");
        private static string WelcomeFile => Path.Combine(Bootstrap.HomeDir, "welcome-3.txt");
        private static string MigratedFile => Path.Combine(Bootstrap.HomeDir, "migrated.txt");
        private static string LauncherExe => Path.Combine(Bootstrap.HomeDir, "deSwitcher.exe");

        private void Awake()
        {
            ru = Bootstrap.Ru;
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
            InMenu = scene.name == "Menu";
            useGUILayout = InMenu;
            enabled = InMenu;
            WindowOpen &= InMenu;
        }

        private bool CrashShown => !crashSeen && !ModReport.Busy && CrashGuard.SkippedNow.Count > 0;

        internal static bool WindowOpen { get; private set; }

        private void Update()
        {
            if (listOpen && Input.GetKeyDown(KeyCode.Escape))
                listOpen = false;
            WindowOpen = InMenu && (CrashShown || welcome || listOpen);
            if (welcomeChecked || Bootstrap.Mixed || ModReport.Busy || !InMenu || Time.realtimeSinceStartup < 3f)
                return;
            welcomeChecked = true;
            Bootstrap.ConfirmUpdate();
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
            else if (welcome)
                DrawWelcome();
            else if (listOpen)
                DrawList();
        }

        private void DrawBadge()
        {
            var mods = ModReport.Snapshot();
            string text;
            bool broken = Bootstrap.UnsupportedReason != null || Bootstrap.Broken.Count > 0;
            if (Bootstrap.Mixed)
                text = "deSwitcher " + Bootstrap.Version + "  ·  " + (ru ? "файлы перемешаны, установите deSwitcher заново" : "files are mixed, install deSwitcher again");
            else if (broken)
                text = "deSwitcher " + Bootstrap.Version + "  ·  " + (ru ? "нужно обновить deSwitcher" : "deSwitcher needs an update");
            else if (ModReport.Busy)
                text = "deSwitcher  ·  " + (ru ? "загрузка модов " : "loading mods ") + ModReport.Done + " / " + ModReport.Total;
            else if (!Bootstrap.GuardReady)
                text = "deSwitcher " + Bootstrap.Version + "  ·  " + (ru ? "защита выключена" : "protection off");
            else
                text = "deSwitcher " + Bootstrap.Version + "  ·  " + mods.Count(m => m.Loaded) + (ru ? " модов  ·  защита вкл" : " mods  ·  protected") + News();

            var size = Ui.Pill.CalcSize(new GUIContent(text));
            var rect = new Rect(16, Ui.H - 16 - size.y, size.x, size.y);
            if (GUI.Button(rect, text, Ui.Pill) && !ModReport.Busy)
                listOpen = !listOpen;
            Ui.Icon(new Rect(rect.x + 10, rect.y + rect.height / 2f - 4.5f, 16, 9), Bootstrap.GuardReady && !broken ? Ui.Amber : Ui.Danger);
            WinterUi.Cap(rect, 8f);
            if (ModReport.Busy && ModReport.Total > 0)
            {
                float w = rect.width - 24;
                Ui.Fill(new Rect(rect.x + 12, rect.yMax - 4, w, 2), Ui.Border);
                Ui.Fill(new Rect(rect.x + 12, rect.yMax - 4, w * ModReport.Done / ModReport.Total, 2), Ui.Amber);
            }
        }

        private string News()
        {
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
                GUILayout.Label(text, new GUIStyle(Ui.Small) { normal = { textColor = Ui.Amber }, alignment = TextAnchor.MiddleRight }, GUILayout.Width(130), GUILayout.Height(32));
            else if (GUILayout.Button(text, new GUIStyle(Ui.Secondary) { fontSize = 11 }, GUILayout.Width(130), GUILayout.Height(24)))
                ModUpdates.Start(update);
        }

        private void DrawWelcome()
        {
            var mods = ModReport.Snapshot();
            int loaded = mods.Count(m => m.Loaded);
            int blocked = mods.Count(m => !m.Loaded && !m.Failed);

            Ui.Overlay();
            var box = Center(440, migrated ? 230 : 200);
            GUI.Box(box, GUIContent.none, Ui.Panel);
            WinterUi.Fall(box);
            WinterUi.Cap(box, 12f);
            GUILayout.BeginArea(new Rect(box.x + 26, box.y + 22, box.width - 52, box.height - 44));
            Ui.Header(ru ? "deswitcher включён" : "deswitcher is on", Ui.Title);
            GUILayout.Space(8);
            GUILayout.Label(ru
                ? "Проверено модов: " + loaded + ", заблокировано: " + blocked + "."
                : loaded + " mods checked, " + blocked + " blocked.", Ui.Body);
            if (migrated)
                GUILayout.Label(ru ? "Старая версия deSwitcher снята, файлы игры снова оригинальные." : "The old deSwitcher patch was removed, your game files are original again.", Ui.Body);
            GUILayout.Space(4);
            GUILayout.Label(ru ? "Нажмите на плашку deSwitcher внизу слева, чтобы увидеть список модов." : "Click the deSwitcher badge in the bottom left to see your mods.", Ui.Small);
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(ru ? "Понятно" : "Got it", Ui.Primary, GUILayout.Width(120), GUILayout.Height(36)))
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

        private void DrawCrash()
        {
            string names;
            lock (CrashGuard.SkippedNow)
                names = string.Join(", ", CrashGuard.SkippedNow);
            Ui.Overlay();
            var box = Center(460, 220);
            GUI.Box(box, GUIContent.none, Ui.Panel);
            GUILayout.BeginArea(new Rect(box.x + 26, box.y + 22, box.width - 52, box.height - 44));
            Ui.Header(ru ? "мод отключён" : "mod turned off", new GUIStyle(Ui.Title) { normal = { textColor = Ui.Danger } });
            GUILayout.Space(8);
            GUILayout.Label(ru
                ? names + " дважды подряд закрыл игру, поэтому в этот раз он не загружен. Остальные моды работают."
                : names + " closed the game twice in a row, so it was not loaded this time. Your other mods work.", Ui.Body);
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ru ? "Загрузить в следующий раз" : "Load it next time", Ui.Secondary, GUILayout.Height(36)))
            {
                CrashGuard.Forgive();
                crashSeen = true;
            }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("OK", Ui.Primary, GUILayout.Width(100), GUILayout.Height(36)))
                crashSeen = true;
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private void DrawList()
        {
            var mods = ModReport.Snapshot();
            Ui.Overlay();
            var box = Center(500, Mathf.Min(Ui.H - 80, 200 + Mathf.Max(1, mods.Count) * 33));
            GUI.Box(box, GUIContent.none, Ui.Panel);
            WinterUi.Fall(box);
            WinterUi.Cap(box, 12f);
            GUILayout.BeginArea(new Rect(box.x + 26, box.y + 22, box.width - 52, box.height - 44));
            GUILayout.BeginHorizontal();
            Ui.Header(ru ? "моды" : "mods", Ui.Title);
            GUILayout.FlexibleSpace();
            GUILayout.Label(mods.Count.ToString(), new GUIStyle(Ui.Mono) { alignment = TextAnchor.MiddleRight }, GUILayout.Height(Ui.Title.lineHeight + 6));
            GUILayout.EndHorizontal();
            GUILayout.Space(10);
            if (Bootstrap.UnsupportedReason != null || Bootstrap.Broken.Count > 0)
            {
                GUILayout.Label(ru
                    ? "Обновление игры изменило часть того, на чём держится deSwitcher. Эти функции выключены, игра и остальное работают. Скачайте новую версию deSwitcher на deswitchstudio.com."
                    : "A game update changed something deSwitcher relies on. Those features are off, the game and everything else still work. Get the latest deSwitcher on deswitchstudio.com.",
                    new GUIStyle(Ui.Body) { normal = { textColor = Ui.Danger } });
                GUILayout.Space(8);
            }
            if (ModUpdates.NewSelfVersion != null)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(ru
                    ? "Вышел deSwitcher " + ModUpdates.NewSelfVersion + ". Подпишитесь на него в мастерской Steam, и он будет обновляться сам."
                    : "deSwitcher " + ModUpdates.NewSelfVersion + " is out. Subscribe to it in the Steam Workshop and it will update by itself.",
                    new GUIStyle(Ui.Body) { normal = { textColor = Ui.Amber } });
                if (GUILayout.Button(ru ? "Скачать" : "Download", Ui.Secondary, GUILayout.Width(110), GUILayout.Height(30)))
                    ModUpdates.OpenSelfPage();
                GUILayout.EndHorizontal();
                GUILayout.Space(8);
            }
            var skinBar = GUI.skin.verticalScrollbar;
            var skinThumb = GUI.skin.verticalScrollbarThumb;
            GUI.skin.verticalScrollbar = Ui.ScrollBar;
            GUI.skin.verticalScrollbarThumb = Ui.ScrollThumb;
            scroll = GUILayout.BeginScrollView(scroll, false, false, GUIStyle.none, Ui.ScrollBar, GUIStyle.none);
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
                GUILayout.Label(tag, style, GUILayout.Width(110), GUILayout.Height(32));
                GUILayout.Space(10);
                GUILayout.EndHorizontal();
                Ui.Fill(GUILayoutUtility.GetRect(1, 1, GUILayout.ExpandWidth(true)), new Color(1f, 1f, 1f, 0.07f));
            }
            GUILayout.EndScrollView();
            GUI.skin.verticalScrollbar = skinBar;
            GUI.skin.verticalScrollbarThumb = skinThumb;
            GUILayout.Space(14);
            GUILayout.BeginHorizontal();
            if (File.Exists(LauncherExe) && GUILayout.Button(ru ? "Открыть лаунчер" : "Open launcher", Ui.Secondary, GUILayout.Height(36)))
            {
                try
                {
                    System.Diagnostics.Process.Start(LauncherExe);
                }
                catch (Exception e)
                {
                    Log.Warn("Launcher start failed: " + e.Message);
                }
            }
            GUILayout.FlexibleSpace();
            bool close = GUILayout.Button(ru ? "Закрыть" : "Close", Ui.Primary, GUILayout.Width(120), GUILayout.Height(36));
            WinterUi.Cap(GUILayoutUtility.GetLastRect(), 7f);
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
                return (ru ? "не распакован" : "not unpacked", Ui.Amber);
            if (m.Problem == "BrokenJson")
                return (ru ? "сломан mod.json" : "broken mod.json", Ui.Amber);
            if (m.Problem == "NoJson")
                return (ru ? "нет mod.json" : "no mod.json", Ui.Amber);
            if (m.Failed)
                return (ru ? "ошибка" : "error", Ui.Muted);
            if (m.Status == ModStatus.Tampered)
                return (ru ? "изменён" : "modified", Ui.Danger);
            if (!m.Loaded)
                return (ru ? "заблокирован" : "blocked", Ui.Danger);
            switch (m.Status)
            {
                case ModStatus.FromSite: return (ru ? "с сайта" : "from site", Ui.Amber);
                case ModStatus.Trusted: return (ru ? "доверенный" : "trusted", Ui.Trusted);
                case ModStatus.Suspicious: return (ru ? "подозрительный" : "suspicious", Ui.Amber);
                case ModStatus.Dangerous: return (ru ? "опасный, разрешён" : "dangerous, allowed", Ui.Danger);
                default: return (ru ? "чисто" : "clean", Ui.Ok);
            }
        }

        private static Rect Center(float w, float h) => new Rect((Ui.W - w) / 2f, (Ui.H - h) / 2f, w, h);
    }
}
