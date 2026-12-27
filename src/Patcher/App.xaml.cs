using System;
using System.Diagnostics;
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
            if (!DotNet.Works())
            {
                if (e.Args.Length == 0)
                    OfferDotNet();
                Shutdown(DotNet.ExitCode);
                return;
            }
            Begin(e);
        }

        private static void OfferDotNet()
        {
            bool ru = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru";
            string text = ru
                ? "В Windows повреждён .NET Framework 4.8, без него этот лаунчер не работает. Моды в игре работают и так.\n\nЧтобы починить лаунчер, установите его заново и перезагрузите компьютер.\n\nЕсли Windows пишет, что он уже установлен, выполните в командной строке от имени администратора:\n\n" + DotNet.Repair + "\n\nОткрыть страницу Microsoft, чтобы скачать .NET?"
                : ".NET Framework 4.8 is damaged in your Windows, and this launcher cannot work without it. Mods in the game still work.\n\nTo fix the launcher, install .NET again and restart your PC.\n\nIf Windows says it is already installed, run this in Command Prompt as administrator:\n\n" + DotNet.Repair + "\n\nOpen the Microsoft page to download .NET?";
            if (MessageBox.Show(text, "deSwitcher", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                DotNet.OpenPage();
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
            DispatcherUnhandledException += OnTrouble;
            if (Second())
            {
                Shutdown(0);
                return;
            }
            new MainWindow().Show();
        }

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr window);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr window, int command);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr window);

        private static System.Threading.Mutex single;

        private static bool Second()
        {
            string own = System.Reflection.Assembly.GetEntryAssembly().Location.ToLowerInvariant();
            bool first;
            try
            {
                single = new System.Threading.Mutex(true, "deSwitcher.Launcher." + own.Replace('\\', '/'), out first);
            }
            catch (UnauthorizedAccessException)
            {
                first = false;
            }
            if (first)
                return Raise();
            for (int i = 0; i < 30; i++)
            {
                if (Raise())
                    return true;
                System.Threading.Thread.Sleep(100);
            }
            return false;
        }

        private void OnTrouble(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
        {
            e.Handled = true;
            MessageBox.Show(Loc.T("crash") + "\n\n" + e.Exception.GetType().Name + ": " + e.Exception.Message, "deSwitcher", MessageBoxButton.OK, MessageBoxImage.Warning);
            if (MainWindow == null || !MainWindow.IsLoaded)
                Shutdown(1);
        }

        private static bool Raise()
        {
            using (var own = Process.GetCurrentProcess())
                foreach (var other in Process.GetProcessesByName(own.ProcessName))
                    using (other)
                    {
                        try
                        {
                            if (other.Id == own.Id || other.MainWindowHandle == IntPtr.Zero || !string.Equals(other.MainModule.FileName, own.MainModule.FileName, StringComparison.OrdinalIgnoreCase))
                                continue;
                            if (IsIconic(other.MainWindowHandle))
                                ShowWindow(other.MainWindowHandle, 9);
                            return SetForegroundWindow(other.MainWindowHandle);
                        }
                        catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is InvalidOperationException)
                        {
                        }
                    }
            return false;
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
            catch (GameFilesException)
            {
                return GameFilesException.ExitCode;
            }
            catch (BadImageFormatException)
            {
                return GameFilesException.ExitCode;
            }
            catch
            {
                return 1;
            }
        }
    }
}
