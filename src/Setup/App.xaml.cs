using System;
using System.Runtime.InteropServices;
using System.Windows;

namespace DeSwitcher.Setup
{
    public partial class App : Application
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetDefaultDllDirectories(uint flags);

        private void OnStartup(object sender, StartupEventArgs e)
        {
            try
            {
                SetDefaultDllDirectories(0x00001000);
            }
            catch (EntryPointNotFoundException)
            {
            }
            if (e.Args.Length >= 2 && e.Args[0] == "--install")
            {
                if (e.Args.Length > 2)
                    Words.Russian = e.Args[2] == "ru";
                Words.Save();
                Shutdown(Installer.Install(e.Args[1], Package.Open()).ExitCode);
                return;
            }
            new MainWindow().Show();
        }
    }
}
