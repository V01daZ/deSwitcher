using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using DeSwitcher.Core;
using UnityEngine;

namespace DeSwitcher.Runtime
{
    public static class Diagnostics
    {
        private const int Most = 60000;

        public static Func<IEnumerable<string>> Mods;

        public static void Copy()
        {
            try
            {
                GUIUtility.systemCopyBuffer = Build();
                ModReport.Say("отчёт скопирован, вставьте его в сообщение", "the report is copied, paste it into a message");
            }
            catch (Exception e)
            {
                Log.Warn("Report not copied: " + e);
                ModReport.Say("отчёт не скопирован", "the report was not copied");
            }
        }

        public static string Build()
        {
            var text = new StringBuilder();
            void Line(string name, string value) => text.Append(name).Append(": ").Append(value).Append("\r\n");
            Line("deSwitcher report", DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
            Line("deSwitcher", Bootstrap.Version + ", " + Bootstrap.Shape);
            Line("Game", Bootstrap.GameVersion + ", Unity " + Application.unityVersion + (IntPtr.Size == 4 ? ", 32-bit" : ""));
            Line("System", InGameCompiler.Wine != null ? "Linux, Wine " + InGameCompiler.Wine : SystemInfo.operatingSystem);
            Line("Computer", SystemInfo.processorType.Trim() + " x" + SystemInfo.processorCount + ", " + Mathf.RoundToInt(SystemInfo.systemMemorySize / 1024f) + " GB, " + SystemInfo.graphicsDeviceName + ", " + Screen.width + "x" + Screen.height);
            Line("Protection", Bootstrap.GuardReady ? "on" : "OFF");
            Line("Mod reload", !AutoRefresh.Supported ? "not available" : AutoRefresh.On ? "on" : "off");
            if (Bootstrap.Trouble != Trouble.None)
                Line("Trouble", Bootstrap.Trouble + ", " + TroubleText.Details(Bootstrap.UnsupportedReason, Bootstrap.Broken));
            if (SafeMode.On)
                Line("Safe mode", SafeMode.Reason.ToString());
            try
            {
                string game = Path.GetDirectoryName(Bootstrap.HomeDir), own = SecondDoor.Source(Bootstrap.HomeDir, game);
                var others = ForeignLoaders.Find(game, own).Select(Path.GetFileName).ToList();
                if (ForeignLoaders.ActiveRePpg(game, own) != null)
                    others.Insert(0, "RE_PPG");
                if (others.Count > 0)
                    Line("Other loaders", string.Join(", ", others));
            }
            catch (Exception e)
            {
                Line("Other loaders", "not checked, " + e.Message);
            }
            text.Append("\r\n");
            foreach (string line in Mods != null ? Mods() : ModReport.Snapshot().Select(m => m.Name + ", " + m.Status + (m.Loaded ? "" : ", not loaded")))
                text.Append(line).Append("\r\n");
            var recent = Log.Recent();
            if (recent.Count > 0)
            {
                text.Append("\r\nWarnings and errors of this start\r\n");
                foreach (string line in recent)
                    text.Append(line.Length > 700 ? line.Substring(0, 700) + "..." : line).Append("\r\n");
            }
            string clean = ReportText.Clean(text.ToString(), Environment.UserName, Environment.MachineName, new[] { Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) });
            return clean.Length > Most ? clean.Substring(0, Most) + "\r\n..." : clean;
        }
    }
}
