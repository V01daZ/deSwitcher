using System;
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
        private const float LockSeconds = 5f;
        private DangerEntry current;
        private float shownAt;
        private bool trustStage;
        private bool ru;
        private GUIStyle titleStyle;
        private GUIStyle siteStyle;
        private static DangerWindow instance;

        public static bool Showing => instance != null && instance.current != null;

        private void EnsureStyles()
        {
            Ui.Ensure();
            if (titleStyle != null)
                return;
            titleStyle = new GUIStyle(Ui.Title) { normal = { textColor = Ui.Danger } };
            siteStyle = new GUIStyle(Ui.Small) { normal = { textColor = Ui.Amber } };
        }

        private void Awake()
        {
            ru = Bootstrap.Ru;
            instance = this;
            DontDestroyOnLoad(gameObject);
        }

        private float nextMenuCheck;
        private Type menuType;

        private void Update()
        {
            if (current == null)
            {
                current = DangerQueue.Take();
                if (current != null)
                {
                    shownAt = Time.realtimeSinceStartup;
                    trustStage = false;
                }
            }

            useGUILayout = current != null;
            Shield.Set(current != null || Overlay.WindowOpen);

            if (Time.unscaledTime >= nextMenuCheck)
            {
                nextMenuCheck = Time.unscaledTime + 0.5f;
                TryAttachCredit();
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
            if (current == null)
                return;
            EnsureStyles();
            Ui.Begin();

            GUI.depth = -1000;
            Ui.Overlay();

            float w = 560, h = 360;
            var box = new Rect((Ui.W - w) / 2f, (Ui.H - h) / 2f, w, h);
            GUI.Box(box, GUIContent.none, Ui.Panel);

            float elapsed = Time.realtimeSinceStartup - shownAt;
            bool locked = elapsed < LockSeconds;

            if (locked)
                Ui.Fill(new Rect(box.x + 14, box.y + 1, (box.width - 28) * Mathf.Clamp01(elapsed / LockSeconds), 2f), Ui.Amber);

            GUILayout.BeginArea(new Rect(box.x + 26, box.y + 22, box.width - 52, box.height - 44));

            if (current.Rival)
            {
                DrawRival(locked);
                GUILayout.EndArea();
                return;
            }

            if (current.LoaderHash != null)
            {
                DrawLoader(locked);
                GUILayout.EndArea();
                return;
            }

            if (current.Verdict != null && current.Verdict.Status == ModStatus.Tampered)
            {
                DrawTampered(locked);
                GUILayout.EndArea();
                return;
            }

            Ui.Header(ru ? "опасный мод" : "dangerous mod", titleStyle);
            GUILayout.Label(current.Name + "  -  " + Place(current.Folder), Ui.Small);
            GUILayout.Space(10);
            GUILayout.Label(trustStage
                ? (ru ? "Если вы ошибётесь, вирус из этого мода получит доступ ко всему, к чему есть доступ у вас: файлам, паролям, аккаунтам. Делайте это, только если доверяете автору." : "If you are wrong, a virus in this mod gets access to everything you can: files, passwords, accounts. Only do this if you trust the author.")
                : (ru ? "Этот мод пытается делать то, что модам не нужно. Мы его не загрузили. Так часто выглядят вирусы, которые крадут аккаунты и пароли." : "This mod tries to do things a mod never needs. We did not load it. Viruses that steal accounts and passwords often look like this."),
                Ui.Body);

            if (!trustStage)
            {
                GUILayout.Space(8);
                foreach (var f in current.Verdict.Findings.Where(x => x.Severity == Severity.Dangerous).Select(x => x.RuleId).Distinct().Take(4))
                    GUILayout.Label("-  " + FindingText(f), Ui.Small);
            }

            GUILayout.Space(10);
            GUILayout.Label("deswitchstudio.com", siteStyle);

            GUILayout.FlexibleSpace();
            GUI.enabled = !locked;
            GUILayout.BeginHorizontal();
            if (!trustStage)
            {
                if (GUILayout.Button(ru ? "В карантин" : "Quarantine", Ui.Primary, GUILayout.Height(36)))
                    Finish(() => Quarantine());
                if (GUILayout.Button(ru ? "Уберу сам" : "I'll remove it", Ui.Secondary, GUILayout.Height(36)))
                    Finish(null);
                if (current.Verdict.CanTrust && GUILayout.Button(ru ? "Доверяю..." : "Trust anyway...", Ui.Secondary, GUILayout.Height(36)))
                {
                    trustStage = true;
                    shownAt = Time.realtimeSinceStartup;
                }
            }
            else
            {
                if (GUILayout.Button(ru ? "Всё равно доверяю" : "Trust it anyway", Ui.Secondary, GUILayout.Height(36)))
                    Finish(() => Guard.Trust(current.Verdict.Hash));
                if (GUILayout.Button(ru ? "Отмена" : "Cancel", Ui.Primary, GUILayout.Height(36)))
                    trustStage = false;
            }
            GUILayout.EndHorizontal();
            GUI.enabled = true;
            GUILayout.EndArea();
        }

        private static string Place(string folder)
        {
            string id = Path.GetFileName(folder);
            return (folder.Replace('\\', '/').IndexOf("/workshop/content/", StringComparison.OrdinalIgnoreCase) >= 0 ? "Steam Workshop/" : "Mods/") + id;
        }

        private void DrawTampered(bool locked)
        {
            Ui.Header(ru ? "изменённый платный мод" : "modified paid mod", titleStyle);
            GUILayout.Label(current.Name + "  -  Mods/" + Path.GetFileName(current.Folder), Ui.Small);
            GUILayout.Space(10);
            GUILayout.Label(ru
                ? "Это платный мод, но его файлы изменены или это не ваша копия. Мы его не загрузили. Скачайте мод заново на deswitchstudio.com под своим аккаунтом."
                : "This is a paid mod, but its files were changed or this is not your copy. We did not load it. Download the mod again at deswitchstudio.com under your account.",
                Ui.Body);
            GUILayout.Space(10);
            GUILayout.Label("deswitchstudio.com", siteStyle);
            GUILayout.FlexibleSpace();
            GUI.enabled = !locked;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ru ? "Понятно" : "Got it", Ui.Primary, GUILayout.Height(36)))
                Finish(null);
            GUILayout.EndHorizontal();
            GUI.enabled = true;
        }

        private void DrawRival(bool locked)
        {
            Ui.Header(ru ? "два загрузчика модов" : "two mod loaders", titleStyle);
            GUILayout.Label("deSwitcher + RE_PPG", Ui.Small);
            GUILayout.Space(10);
            GUILayout.Label(ru
                ? "В игре стоит ещё и RE_PPG. Оба загружают одни и те же моды, поэтому предметы могут двоиться, а игра вылетать. Моды для RE_PPG работают и в deSwitcher, так что хватит одного. RE_PPG можно выключить: его файлы останутся, а включить обратно можно, удалив RE_PPG\\disable-runtime.flag."
                : "RE_PPG is installed too. Both load the same mods, so items can appear twice and the game can crash. Mods made for RE_PPG also run in deSwitcher, so one loader is enough. You can turn RE_PPG off: its files stay, and deleting RE_PPG\\disable-runtime.flag turns it back on.",
                Ui.Body);
            GUILayout.FlexibleSpace();
            GUI.enabled = !locked;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ru ? "Выключить RE_PPG" : "Turn RE_PPG off", Ui.Primary, GUILayout.Height(36)))
                Finish(() => File.WriteAllText(Path.Combine(current.Folder, DeSwitcher.Core.ForeignLoaders.RePpgOffFile), ""));
            if (GUILayout.Button(ru ? "Позже" : "Later", Ui.Secondary, GUILayout.Height(36)))
                Finish(null);
            GUILayout.EndHorizontal();
            GUI.enabled = true;
        }

        private void DrawLoader(bool locked)
        {
            string game = Path.GetDirectoryName(Bootstrap.HomeDir);
            Ui.Header(ru ? "посторонний загрузчик" : "unknown code loader", titleStyle);
            GUILayout.Label(current.Folder.Substring(Math.Min(game.Length + 1, current.Folder.Length)), Ui.Small);
            GUILayout.Space(10);
            GUILayout.Label(ru
                ? "Этот файл запускает свой код при каждом старте игры, в обход проверки модов. Так работают BepInEx и MelonLoader, но так же прячутся вирусы, которые качают код из интернета. Если вы не ставили его сами, уберите его."
                : "This file runs its own code every time the game starts, bypassing the mod checks. BepInEx and MelonLoader work this way, but so do viruses that download code from the internet. If you did not install it yourself, remove it.",
                Ui.Body);
            GUILayout.Space(10);
            GUILayout.Label("deswitchstudio.com", siteStyle);
            GUILayout.FlexibleSpace();
            GUI.enabled = !locked;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ru ? "Убрать" : "Remove", Ui.Primary, GUILayout.Height(36)))
                Finish(RemoveLoader);
            if (GUILayout.Button(ru ? "Это моё, оставить" : "It's mine, keep it", Ui.Secondary, GUILayout.Height(36)))
                Finish(() => Guard.Trust(current.LoaderHash));
            if (GUILayout.Button(ru ? "Позже" : "Later", Ui.Secondary, GUILayout.Height(36)))
                Finish(null);
            GUILayout.EndHorizontal();
            GUI.enabled = true;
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
            }
            catch (Exception e)
            {
                Log.Warn("Could not move loader: " + e.Message);
                System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + current.Folder + "\"");
            }
        }

        private void Finish(Action act)
        {
            try
            {
                act?.Invoke();
            }
            catch (Exception e)
            {
                Log.Error("Danger action failed: " + e);
            }
            current = null;
        }

        private void Quarantine()
        {
            string root = Path.Combine(Bootstrap.HomeDir, "Quarantine");
            Directory.CreateDirectory(root);
            string dest = Path.Combine(root, Path.GetFileName(current.Folder));
            int n = 2;
            while (Directory.Exists(dest))
                dest = Path.Combine(root, Path.GetFileName(current.Folder) + " (" + n++ + ")");
            Directory.Move(current.Folder, dest);
        }

        private string FindingText(string rule)
        {
            switch (rule)
            {
                case "net": return ru ? "выход в интернет" : "connects to the internet";
                case "process": return ru ? "запуск программ" : "launches programs";
                case "fs-outside": return ru ? "доступ к файлам вне игры" : "reads files outside the game";
                case "fs-write": return ru ? "запись в файлы игры" : "writes into game files";
                case "registry": return ru ? "доступ к реестру" : "touches the registry";
                case "pinvoke": return ru ? "вызов системных библиотек" : "calls system libraries";
                case "asm-load": return ru ? "загрузка другого кода" : "loads other code";
                case "reflection-dangerous": return ru ? "скрытые вызовы" : "hidden calls";
                case "tamper": return ru ? "попытка отключить защиту" : "tries to disable protection";
                case "codegen": return ru ? "создание кода на лету" : "generates code at runtime";
                case "serialization": return ru ? "опасная распаковка данных" : "unsafe data unpacking";
                default: return rule;
            }
        }
    }
}
