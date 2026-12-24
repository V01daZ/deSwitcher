using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace DeSwitcher.Runtime
{
    internal static class FolderWindow
    {
        private static readonly bool Wine = GetProcAddress(GetModuleHandleW("ntdll.dll"), "wine_get_version") != IntPtr.Zero;

        public static void Open(string path)
        {
            string target = Target(path, Wine);
            if (target == null)
                return;
            if (Wine && Start("winebrowser.exe", Quote(target)))
                return;
            Process.Start("explorer.exe", target == path && !Directory.Exists(path) ? "/select," + Quote(path) : Quote(target))?.Dispose();
        }

        public static string Target(string path, bool wine)
        {
            if (string.IsNullOrEmpty(path))
                return null;
            if (Directory.Exists(path))
                return path.TrimEnd('\\', '/').EndsWith(":") ? path : path.TrimEnd('\\', '/');
            if (!File.Exists(path))
                return null;
            return wine ? Path.GetDirectoryName(Path.GetFullPath(path)) : path;
        }

        private static bool Start(string program, string arguments)
        {
            try
            {
                using (var process = Process.Start(new ProcessStartInfo(program, arguments) { UseShellExecute = false }))
                    return process != null;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static string Quote(string path) => "\"" + path + "\"";

        [DllImport("kernel32", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandleW(string name);

        [DllImport("kernel32", CharSet = CharSet.Ansi)]
        private static extern IntPtr GetProcAddress(IntPtr module, string name);
    }
}
