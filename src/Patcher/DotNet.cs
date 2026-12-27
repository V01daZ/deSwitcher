using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;

namespace DeSwitcher.Patcher
{
    internal static class DotNet
    {
        public const int ExitCode = 6;
        public const string Page = "https://dotnet.microsoft.com/download/dotnet-framework/net48";
        public const string Repair = "DISM /Online /Cleanup-Image /RestoreHealth\nsfc /scannow";

        public static bool Works()
        {
            try
            {
                Assembly.Load("netstandard, Version=2.0.0.0, Culture=neutral, PublicKeyToken=cc7b13ffcd2ddd51");
                return true;
            }
            catch (Exception e) when (e is IOException || e is BadImageFormatException)
            {
                return false;
            }
        }

        public static void OpenPage()
        {
            try
            {
                using (Process.Start(new ProcessStartInfo(Page) { UseShellExecute = true }))
                {
                }
            }
            catch (Exception e) when (e is Win32Exception || e is FileNotFoundException)
            {
            }
        }
    }
}
