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
using DeSwitcher.Core;
using DeSwitcher.Patcher;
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
        Cancelled = 8,
        Antivirus = 9,
        Blocked = 10,
        NoDotNet = 11
    }

    internal struct Report
    {
        private const int InGame = 0x1000;
        private const int Exited = 0x800000;

        public readonly Outcome Outcome;
        public readonly int Code;

        public Report(Outcome outcome, int code = 0)
        {
            Outcome = outcome;
            Code = code & 0xFFFFFF;
        }

        public static implicit operator Report(Outcome outcome) => new Report(outcome);

        public static Report Missing(Package package, string file, bool inGame) =>
            new Report(Outcome.FilesMissing, package.Names.IndexOf(file) + 1 | (inGame ? InGame : 0));

        public static Report Stopped(int exitCode) => new Report(Outcome.Failed, exitCode & 0xFFFF | Exited);

        public int ExitCode => (int)Outcome | Code << 8;

        public static Report FromExit(int exitCode) =>
            Enum.IsDefined(typeof(Outcome), exitCode & 0xFF) ? new Report((Outcome)(exitCode & 0xFF), exitCode >> 8) : Stopped(exitCode);

        public string Detail(Package package)
        {
            if (Code == 0)
                return "";
            if (Outcome == Outcome.FilesMissing)
            {
                int index = (Code & InGame - 1) - 1;
                string file = package != null && index >= 0 && index < package.Names.Count ? package.Names[index] : "?";
                return file + ((Code & InGame) != 0 ? " (game)" : " (unpack)");
            }
            if ((Code & Exited) != 0)
                return "deSwitcher.exe: " + (Code & 0xFFFF);
            return "Error " + Code + (Outcome == Outcome.Antivirus ? "" : ": " + new Win32Exception(Code).Message);
        }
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
                    foreach (Match m in Regex.Matches(ReadShared(libraries), "\"path\"\\s+\"([^\"]+)\""))
                        places.Add(InLibrary(m.Groups[1].Value.Replace(@"\\", @"\")));
                places.Add(InLibrary(steam));
            }
            string found = places.FirstOrDefault(IsGame);
            return found == null ? null : Path.GetFullPath(found);
        }

        private static string ReadShared(string file)
        {
            try
            {
                using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new StreamReader(stream))
                    return reader.ReadToEnd();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return "";
            }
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
            if (!File.Exists(core) || !(File.Exists(Path.Combine(game, Package.Proxy)) || File.Exists(Path.Combine(game, Package.SecondProxy))) || !File.Exists(config) || !IsOurs(config))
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

        private static bool IsOurs(string config)
        {
            try
            {
                return File.ReadAllText(config).Contains(@"deSwitcher\deSwitcher.Boot.dll");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return false;
            }
        }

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

        public static Report Install(string game, Package package)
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
                string bad = package.Extract(temp);
                if (bad != null)
                    return Report.Missing(package, bad, false);
                int first = Launcher(temp, "--install", game);
                if (first == DotNet.ExitCode)
                    return Outcome.NoDotNet;
                if (first != 0)
                {
                    Launcher(temp, "--clean", game);
                    int exit = Launcher(temp, "--install", game);
                    if (exit != 0)
                    {
                        bad = package.FirstBad(temp);
                        return exit == 5 || IsPatched(game) ? Outcome.NeedsVerify : bad != null ? Report.Missing(package, bad, false) : Report.Stopped(exit);
                    }
                }
                if (IsPatched(game))
                    return Outcome.NeedsVerify;
                foreach (string stray in Directory.GetFiles(Managed(game), "deSwitcher*.dll"))
                    File.Delete(stray);
                bad = FirstBad(game, package);
                return bad == null ? Outcome.Done : Report.Missing(package, bad, true);
            }
            catch (UnauthorizedAccessException e)
            {
                return new Report(Outcome.NoAccess, e.HResult & 0xFFFF);
            }
            catch (InvalidDataException)
            {
                return Outcome.BadPackage;
            }
            catch (IOException e)
            {
                return Refused(e.HResult & 0xFFFF, Outcome.Failed);
            }
            catch (Win32Exception e)
            {
                return File.Exists(Path.Combine(temp, "deSwitcher.exe"))
                    ? Refused(e.NativeErrorCode, Outcome.Blocked)
                    : Report.Missing(package, "deSwitcher.exe", false);
            }
            finally
            {
                Drop(temp);
            }
        }

        private static Report Refused(int code, Outcome otherwise) =>
            new Report(code == 225 || code == 226 ? Outcome.Antivirus : otherwise, code);

        private static string FirstBad(string game, Package package)
        {
            string bad = package.FirstBad(Home(game));
            if (bad != null)
                return bad;
            if (!package.Hashes.TryGetValue(GameBits.Is32(game) ? Path.Combine("Doorstop", "x86", Package.Proxy) : Path.Combine("Doorstop", Package.Proxy), out string proxy) || !Package.Matches(Path.Combine(game, Package.Proxy), proxy) && !Package.Matches(Path.Combine(game, Package.SecondProxy), proxy))
                return Package.Proxy;
            string config = Path.Combine(game, Package.Config);
            return File.Exists(config) && IsOurs(config) ? null : Package.Config;
        }

        private static bool IsPatched(string game)
        {
            string text = Encoding.GetEncoding(28591).GetString(File.ReadAllBytes(GameDll(game)));
            return new[] { "deSwitcher.Boot", "FastComp", "DeswitchCredit", "PpgModRuntimeBridge" }.Any(name => text.IndexOf(name + "\0", StringComparison.Ordinal) >= 0);
        }

        private static int Launcher(string temp, string op, string game)
        {
            var start = new ProcessStartInfo(Path.Combine(temp, "deSwitcher.exe"), op + " \"" + game.TrimEnd('\\', '/') + "\"")
            {
                UseShellExecute = false,
                WorkingDirectory = temp
            };
            using (var process = Process.Start(start))
            {
                if (process.WaitForExit(120000))
                    return process.ExitCode;
                process.Kill();
                return 258;
            }
        }

        public static Report Elevated(string game, string lang)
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
                    return Report.FromExit(process.ExitCode);
                }
            }
            catch (Win32Exception e)
            {
                return e.NativeErrorCode == 1223 ? Outcome.Cancelled : Refused(e.NativeErrorCode, Outcome.Blocked);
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
