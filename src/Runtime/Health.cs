using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using DeSwitcher.Boot;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeSwitcher.Runtime
{
    public static class Health
    {
        public static void Start(Assembly game, string homeDir)
        {
            Log.Init(homeDir);
            bool ru = IsRussian(homeDir);
            var check = MixedFiles.InGame(homeDir);
            if (check.Broken)
            {
                foreach (string file in check.Mixed)
                    Log.Error("File of another version: " + file + ", the newest one is " + check.Highest);
                foreach (string file in check.Missing)
                    Log.Error("File is missing: " + file);
                Log.Error("deSwitcher is not started. Close the game and the launcher, then install deSwitcher again");
                Show(game, Describe(check, ru));
                return;
            }
            try
            {
                Run(game, homeDir);
            }
            catch (Exception e)
            {
                Log.Error("Start failed: " + e);
                Show(game, ru ? "не запустился, причина в deSwitcher.log" : "did not start, the reason is in deSwitcher.log");
            }
        }

        internal static string Describe(FileCheck check, bool ru)
        {
            if (check.Missing.Count == 0)
                return ru ? "файлы разных версий, установите deSwitcher заново" : "files of different versions, install deSwitcher again";
            string name = check.Missing[0].Split('/').Last() + (check.Missing.Count > 1 ? " +" + (check.Missing.Count - 1) : "");
            return ru ? "нет файла " + name + ", установите deSwitcher заново" : name + " is missing, install deSwitcher again";
        }

        public static bool IsRussian(string homeDir)
        {
            try
            {
                foreach (string file in LanguageFiles(homeDir))
                {
                    string code = File.Exists(file) ? File.ReadAllText(file).Trim() : "";
                    if (code == "ru" || code == "en")
                        return code == "ru";
                }
            }
            catch (Exception e)
            {
                Log.Warn("Language not read: " + e.Message);
            }
            return Application.systemLanguage == SystemLanguage.Russian;
        }

        public static void SaveLanguage(string homeDir, bool ru)
        {
            foreach (string file in LanguageFiles(homeDir))
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    File.WriteAllText(file, ru ? "ru" : "en");
                }
                catch (Exception e)
                {
                    Log.Warn("Language not saved: " + e.Message);
                }
        }

        private static string[] LanguageFiles(string homeDir) => new[]
        {
            Path.Combine(homeDir, "lang.txt"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "deSwitcher", "lang.txt")
        };

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Run(Assembly game, string homeDir) => Bootstrap.Start(game, homeDir);

        private static void Show(Assembly game, string reason)
        {
            if (game == null)
                return;
            var badge = new GameObject("deSwitcher trouble");
            UnityEngine.Object.DontDestroyOnLoad(badge);
            badge.AddComponent<TroubleBadge>().Text = "deSwitcher " + typeof(Health).Assembly.GetName().Version.ToString(3) + "  ·  " + reason;
        }
    }

    public sealed class TroubleBadge : MonoBehaviour
    {
        public string Text;

        private void OnGUI()
        {
            if (SceneManager.GetActiveScene().name != "Menu")
                return;
            Ui.Begin();
            GUI.depth = -900;
            var size = Ui.Pill.CalcSize(new GUIContent(Text));
            var rect = new Rect(16, Ui.H - 16 - size.y, size.x, size.y);
            GUI.Label(rect, Text, Ui.Pill);
            Ui.Icon(new Rect(rect.x + 10, rect.y + rect.height / 2f - 4.5f, 16, 9), Ui.Danger);
        }
    }
}
