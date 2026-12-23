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
        private GUIStyle titleStyle, placeStyle, bodyStyle, findingStyle, slowStyle;
        private float tall = 300f;
        private static DangerWindow instance;

        public static bool Showing => instance != null && instance.current != null;

        private void EnsureStyles()
        {
            Ui.Ensure();
            if (titleStyle != null)
                return;
            titleStyle = new GUIStyle(Ui.Title) { alignment = TextAnchor.UpperCenter, wordWrap = true, fontSize = 20, richText = false };
            placeStyle = new GUIStyle(Ui.Small) { alignment = TextAnchor.UpperCenter, richText = false };
            bodyStyle = new GUIStyle(Ui.Body) { alignment = TextAnchor.UpperCenter };
            findingStyle = new GUIStyle(bodyStyle) { normal = { textColor = Ui.Danger } };
            slowStyle = new GUIStyle(bodyStyle) { normal = { textColor = Ui.Warning } };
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

            if (current != null && Input.GetKeyDown(KeyCode.Escape) && Time.realtimeSinceStartup - shownAt >= LockSeconds)
                Finish(null);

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

            var box = Ui.Window(720f, tall);
            GUILayout.BeginArea(new Rect(box.x + 22, box.y + 22, box.width - 44, Screen.height));
            GUILayout.BeginVertical();
            if (current.Rival)
                DrawRival();
            else if (current.LoaderHash != null)
                DrawLoader();
            else if (current.Verdict != null && current.Verdict.Status == ModStatus.Tampered)
                DrawTampered();
            else if (trustStage)
                DrawTrust();
            else
                DrawMod();
            GUILayout.EndVertical();
            if (Event.current.type == EventType.Repaint)
                tall = GUILayoutUtility.GetLastRect().height + 36f;
            GUILayout.EndArea();
        }

        private void Say(string title, string place, string body)
        {
            GUILayout.Label(title, titleStyle);
            GUILayout.Label("deSwitcher  -  " + Ui.Cut(place, 80), placeStyle);
            GUILayout.Space(12);
            GUILayout.Label(body, bodyStyle);
        }

        private void Buttons(params (string Text, Color Color, Action Act)[] buttons)
        {
            float elapsed = Time.realtimeSinceStartup - shownAt;
            GUILayout.Space(16);
            var bar = GUILayoutUtility.GetRect(1f, 3f, GUILayout.ExpandWidth(true));
            Ui.Fill(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(elapsed / LockSeconds), bar.height), Color.white);
            GUILayout.Space(16);
            GUI.enabled = elapsed >= LockSeconds;
            GUILayout.BeginHorizontal();
            Action picked = null;
            foreach (var b in buttons)
                if (Ui.Button(b.Text, b.Color, GUILayout.Height(42), GUILayout.Width(676f / buttons.Length - 4f)))
                    picked = b.Act;
            GUILayout.EndHorizontal();
            GUI.enabled = true;
            picked?.Invoke();
        }

        private void DrawMod()
        {
            Say((ru ? "Опасный мод: " : "Dangerous mod: ") + Ui.Cut(current.Name, 80), Place(current.Folder),
                ru ? "Этот мод пытается делать то, что модам не нужно. Мы его не загрузили. Так часто выглядят вирусы, которые крадут аккаунты и пароли." : "This mod tries to do things a mod never needs. We did not load it. Viruses that steal accounts and passwords often look like this.");
            GUILayout.Space(10);
            foreach (var f in current.Verdict.Findings.Where(x => x.Severity == Severity.Dangerous).Select(x => x.RuleId).Distinct().Take(4))
                GUILayout.Label(FindingText(f), findingStyle);

            var quarantine = (ru ? "В карантин" : "Quarantine", Color.white, (Action)(() => Finish(Quarantine)));
            var leave = (ru ? "Уберу сам" : "I'll remove it", Color.white, (Action)(() => Finish(null)));
            if (current.Verdict.CanTrust)
                Buttons(quarantine, leave, (ru ? "Доверяю..." : "Trust anyway...", Ui.Warning, () =>
                {
                    trustStage = true;
                    shownAt = Time.realtimeSinceStartup;
                }));
            else
                Buttons(quarantine, leave);
        }

        private void DrawTrust()
        {
            Say((ru ? "Опасный мод: " : "Dangerous mod: ") + Ui.Cut(current.Name, 80), Place(current.Folder),
                ru ? "Если вы ошибётесь, вирус из этого мода получит доступ ко всему, к чему есть доступ у вас: файлам, паролям, аккаунтам. Делайте это, только если доверяете автору." : "If you are wrong, a virus in this mod gets access to everything you can: files, passwords, accounts. Only do this if you trust the author.");
            if (Downloads.Expected(current.Verdict.Findings))
            {
                GUILayout.Space(10);
                GUILayout.Label(ru ? "Похоже, этот мод сам качает файлы из интернета. При первом запуске игра может зависнуть на несколько минут, не закрывайте её." : "This mod seems to download files from the internet by itself. On the first start the game may freeze for a few minutes, do not close it.", slowStyle);
            }
            Buttons((ru ? "Всё равно доверяю" : "Trust it anyway", Ui.Warning, () => Finish(() => Guard.Trust(current.Verdict.Hash, current.Verdict.Code))),
                (ru ? "Отмена" : "Cancel", Color.white, () => trustStage = false));
        }

        private static string Place(string folder)
        {
            string id = Path.GetFileName(folder);
            return (folder.Replace('\\', '/').IndexOf("/workshop/content/", StringComparison.OrdinalIgnoreCase) >= 0 ? "Steam Workshop/" : "Mods/") + id;
        }

        private void DrawTampered()
        {
            Say((ru ? "Изменённый платный мод: " : "Modified paid mod: ") + Ui.Cut(current.Name, 80), "Mods/" + Path.GetFileName(current.Folder), ru
                ? "Это платный мод, но его файлы изменены или это не ваша копия. Мы его не загрузили. Скачайте мод заново на deswitchstudio.com под своим аккаунтом."
                : "This is a paid mod, but its files were changed or this is not your copy. We did not load it. Download the mod again at deswitchstudio.com under your account.");
            Buttons((ru ? "Понятно" : "Got it", Color.white, () => Finish(null)));
        }

        private void DrawRival()
        {
            Say(ru ? "Два загрузчика модов" : "Two mod loaders", "RE_PPG", ru
                ? "В игре стоит ещё и RE_PPG. Оба загружают одни и те же моды, поэтому предметы могут двоиться, а игра вылетать. Моды для RE_PPG работают и в deSwitcher, так что хватит одного. RE_PPG можно выключить: его файлы останутся, а включить обратно можно, удалив RE_PPG\\disable-runtime.flag."
                : "RE_PPG is installed too. Both load the same mods, so items can appear twice and the game can crash. Mods made for RE_PPG also run in deSwitcher, so one loader is enough. You can turn RE_PPG off: its files stay, and deleting RE_PPG\\disable-runtime.flag turns it back on.");
            Buttons((ru ? "Выключить RE_PPG" : "Turn RE_PPG off", Color.white, () => Finish(() => File.WriteAllText(Path.Combine(current.Folder, DeSwitcher.Core.ForeignLoaders.RePpgOffFile), ""))),
                (ru ? "Позже" : "Later", Color.white, () => Finish(null)));
        }

        private void DrawLoader()
        {
            string game = Path.GetDirectoryName(Bootstrap.HomeDir);
            Say(ru ? "Посторонний загрузчик" : "Unknown code loader", current.Folder.Substring(Math.Min(game.Length + 1, current.Folder.Length)), ru
                ? "Этот файл запускает свой код при каждом старте игры, в обход проверки модов. Так работают BepInEx и MelonLoader, но так же прячутся вирусы, которые качают код из интернета. Если вы не ставили его сами, уберите его."
                : "This file runs its own code every time the game starts, bypassing the mod checks. BepInEx and MelonLoader work this way, but so do viruses that download code from the internet. If you did not install it yourself, remove it.");
            Buttons((ru ? "Убрать" : "Remove", Color.white, () => Finish(RemoveLoader)),
                (ru ? "Это моё, оставить" : "It's mine, keep it", Ui.Warning, () => Finish(() => Guard.Trust(current.LoaderHash))),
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
                ModReport.Say("не получилось: " + e.Message, "that did not work: " + e.Message);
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
                case "env": return ru ? "чтение данных системы" : "reads system data";
                case "obfuscation": return ru ? "запутанный код" : "obfuscated code";
                case "unsafe": return ru ? "работа с памятью напрямую" : "raw memory access";
                case "unreadable": return ru ? "повреждённый код" : "corrupt code";
                default: return rule;
            }
        }
    }
}
