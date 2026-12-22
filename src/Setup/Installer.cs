using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace DeSwitcher.Setup
{
    internal enum Outcome
    {
        Done = 0,
        Failed = 1,
        NotGame = 2,
        BadPackage = 3,
        NeedsVerify = 4,
        NoAccess = 5,
        GameRunning = 6,
        FilesMissing = 7,
        Cancelled = 8
    }

    internal static class Installer
    {
        private const string TempPrefix = "deSwitcher-setup-";

        public static string FindGame()
        {
            string own = Path.GetDirectoryName(typeof(Installer).Assembly.Location);
            var places = new List<string> { own, Path.GetDirectoryName(own) };
            foreach (string steam in new[]
            {
                Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string,
                Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string
            })
            {
                if (string.IsNullOrEmpty(steam))
                    continue;
                string libraries = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
                if (File.Exists(libraries))
                    foreach (Match m in Regex.Matches(File.ReadAllText(libraries), "\"path\"\\s+\"([^\"]+)\""))
                        places.Add(InLibrary(m.Groups[1].Value.Replace(@"\\", @"\")));
                places.Add(InLibrary(steam));
            }
            string found = places.FirstOrDefault(IsGame);
            return found == null ? null : Path.GetFullPath(found);
        }

        private static string InLibrary(string library) => Path.Combine(library, "steamapps", "common", "People Playground");

        public static bool IsGame(string dir) => !string.IsNullOrEmpty(dir) && File.Exists(GameDll(dir));

        private static string Managed(string game) => Path.Combine(game, "People Playground_Data", "Managed");

        private static string GameDll(string game) => Path.Combine(Managed(game), "Assembly-CSharp.dll");

        private static string Home(string game) => Path.Combine(game, "deSwitcher");

        public static bool GameRunning()
        {
            var running = Process.GetProcessesByName("People Playground");
            foreach (var p in running)
                p.Dispose();
            return running.Length > 0;
        }

        public static Version Installed(string game)
        {
            string core = Path.Combine(Home(game), "deSwitcher.Core.dll");
            string config = Path.Combine(game, "doorstop_config.ini");
            if (!File.Exists(core) || !File.Exists(Path.Combine(game, "version.dll")) || !File.Exists(config) || !IsOurs(config))
                return null;
            try
            {
                var v = AssemblyName.GetAssemblyName(core).Version;
                return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
            }
            catch (Exception e) when (e is BadImageFormatException || e is IOException)
            {
                return null;
            }
        }

        private static bool IsOurs(string config) => File.ReadAllText(config).Contains(@"deSwitcher\deSwitcher.Boot.dll");

        public static bool CanWrite(string game)
        {
            try
            {
                foreach (string dir in new[] { game, Managed(game) })
                {
                    string probe = Path.Combine(dir, ".dsw_write_test");
                    File.WriteAllText(probe, "");
                    File.Delete(probe);
                }
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return false;
            }
        }

        public static Outcome Install(string game, Package package)
        {
            if (package == null)
                return Outcome.BadPackage;
            if (!IsGame(game))
                return Outcome.NotGame;
            if (GameRunning())
                return Outcome.GameRunning;
            string temp = Path.Combine(game, TempPrefix + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                foreach (string old in Directory.GetDirectories(game, TempPrefix + "*"))
                    Drop(old);
                Directory.CreateDirectory(temp);
                if (package.Extract(temp) != null)
                    return Outcome.FilesMissing;
                if (!Launcher(temp, "--install", game))
                {
                    Launcher(temp, "--clean", game);
                    if (!Launcher(temp, "--install", game))
                        return IsPatched(game) ? Outcome.NeedsVerify : Outcome.Failed;
                }
                if (IsPatched(game))
                    return Outcome.NeedsVerify;
                foreach (string stray in Directory.GetFiles(Managed(game), "deSwitcher*.dll"))
                    File.Delete(stray);
                return Check(game, package) ? Outcome.Done : Outcome.FilesMissing;
            }
            catch (UnauthorizedAccessException)
            {
                return Outcome.NoAccess;
            }
            catch (InvalidDataException)
            {
                return Outcome.BadPackage;
            }
            catch (IOException e)
            {
                return (e.HResult & 0xFFFF) == 225 ? Outcome.FilesMissing : Outcome.Failed;
            }
            catch (Win32Exception)
            {
                return Outcome.FilesMissing;
            }
            finally
            {
                Drop(temp);
            }
        }

        private static bool Check(string game, Package package)
        {
            string config = Path.Combine(game, "doorstop_config.ini");
            return package.FirstBad(Home(game)) == null
                && package.Hashes.TryGetValue(Path.Combine("Doorstop", "version.dll"), out string proxy)
                && Package.Matches(Path.Combine(game, "version.dll"), proxy)
                && File.Exists(config) && IsOurs(config);
        }

        private static bool IsPatched(string game)
        {
            string text = Encoding.GetEncoding(28591).GetString(File.ReadAllBytes(GameDll(game)));
            return new[] { "deSwitcher.Boot", "FastComp", "DeswitchCredit", "PpgModRuntimeBridge" }.Any(name => text.IndexOf(name + "\0", StringComparison.Ordinal) >= 0);
        }

        private static bool Launcher(string temp, string op, string game)
        {
            var start = new ProcessStartInfo(Path.Combine(temp, "deSwitcher.exe"), op + " \"" + game.TrimEnd('\\', '/') + "\"")
            {
                UseShellExecute = false,
                WorkingDirectory = temp
            };
            using (var process = Process.Start(start))
            {
                if (process.WaitForExit(120000))
                    return process.ExitCode == 0;
                process.Kill();
                return false;
            }
        }

        public static Outcome Elevated(string game, string lang)
        {
            var start = new ProcessStartInfo(typeof(Installer).Assembly.Location, "--install \"" + game.TrimEnd('\\', '/') + "\" " + lang)
            {
                UseShellExecute = true,
                Verb = "runas"
            };
            try
            {
                using (var process = Process.Start(start))
                {
                    process.WaitForExit();
                    return Enum.IsDefined(typeof(Outcome), process.ExitCode) ? (Outcome)process.ExitCode : Outcome.Failed;
                }
            }
            catch (Win32Exception)
            {
                return Outcome.Cancelled;
            }
        }

        private static void Drop(string dir)
        {
            for (int i = 0; i < 10 && Directory.Exists(dir); i++)
            {
                try
                {
                    Directory.Delete(dir, true);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    Thread.Sleep(200);
                }
            }
        }
    }
}
