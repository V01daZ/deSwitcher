using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using DeSwitcher.Patcher.Logic;

namespace DeSwitcher.Patcher
{
    public partial class App : Application
    {
        internal static string VersionText
        {
            get
            {
                var v = typeof(App).Assembly.GetName().Version;
                return "deSwitcher " + v.ToString(3);
            }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetDefaultDllDirectories(uint flags);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetDllDirectory(string path);

        private static bool Incomplete()
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            foreach (string name in new[] { "deSwitcher.Core.dll", "deSwitcher.Patcher.Logic.dll", "Mono.Cecil.dll", "Newtonsoft.Json.dll", "deSwitcher.Boot.dll", Path.Combine("Doorstop", "version.dll") })
                if (!File.Exists(Path.Combine(dir, name)))
                    return true;
            return false;
        }

        private void OnStartup(object sender, StartupEventArgs e)
        {
            if (Incomplete())
            {
                bool ru = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru";
                MessageBox.Show(ru
                    ? "Рядом с deSwitcher.exe не хватает файлов. Распакуйте архив целиком в отдельную папку и запустите deSwitcher.exe оттуда. Если файлы удалил антивирус, распакуйте архив заново."
                    : "Some files next to deSwitcher.exe are missing. Extract the whole archive into its own folder and run deSwitcher.exe from there. If your antivirus removed files, extract the archive again.",
                    "deSwitcher", MessageBoxButton.OK, MessageBoxImage.Warning);
                Shutdown(3);
                return;
            }
            Begin(e);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private void Begin(StartupEventArgs e)
        {
            try
            {
                SetDefaultDllDirectories(0x00001000);
                SetDllDirectory("");
            }
            catch
            {
            }
            var args = e.Args;
            if (args.Length == 2 && (args[0] == "--install" || args[0] == "--remove" || args[0] == "--clean"))
            {
                Shutdown(RunHeadless(args[0], args[1]));
                return;
            }
            new MainWindow().Show();
        }

        private static int RunHeadless(string op, string game)
        {
            try
            {
                var ctx = new GameContext(AppDomain.CurrentDomain.BaseDirectory);
                if (!ctx.Locate(game))
                    return 2;
                if (op == "--install")
                    ctx.Install();
                else if (op == "--clean")
                    ctx.CleanForeign();
                else
                    ctx.Remove();
                return 0;
            }
            catch
            {
                return 1;
            }
        }
    }
}
