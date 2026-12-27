using System;
using System.IO;
using System.Reflection;
using DeSwitcher.Core;
using DeSwitcher.Patcher.Logic;

namespace Doorstop
{
    public static class Entrypoint
    {
        public static void Start()
        {
            AppDomain.CurrentDomain.AssemblyResolve += DeSwitcher.Boot.Entry.Resolve;
            if (System.IO.File.Exists(System.IO.Path.Combine(DeSwitcher.Boot.Entry.HomeDir, "off.txt")))
            {
                DeSwitcher.Boot.Entry.Log("Turned off by off.txt");
                return;
            }
            DeSwitcher.Boot.SteamUpdate.Run(DeSwitcher.Boot.Entry.GameDir, DeSwitcher.Boot.Entry.HomeDir, DeSwitcher.Boot.Entry.Log);
            DeSwitcher.Boot.Preload.OpenSecondDoor();
            DeSwitcher.Boot.OwnLibraries.Load(DeSwitcher.Boot.Entry.HomeDir, DeSwitcher.Boot.OwnLibraries.BeforeGame, DeSwitcher.Boot.Entry.Log);
            DeSwitcher.Boot.Preload.Run();
        }
    }
}

namespace DeSwitcher.Boot
{
    internal static class Preload
    {
        public static void OpenSecondDoor()
        {
            try
            {
                string source = Path.Combine(Entry.HomeDir, "Doorstop", IntPtr.Size == 4 ? "x86" : "", "version.dll"), target = Path.Combine(Entry.GameDir, "winhttp.dll");
                if (!File.Exists(source) || File.Exists(target))
                    return;
                File.Copy(source, target);
                Entry.Log("winhttp.dll added next to version.dll");
            }
            catch (Exception e)
            {
                Entry.Log("winhttp.dll not added: " + e.Message);
            }
        }

        public static void Run()
        {
            try
            {
                string managed = Entry.ManagedDir;
                byte[] game = CleanGame(managed);
                if (game == null)
                {
                    SteamUpdate.DropTrial(Entry.HomeDir);
                    return;
                }
                byte[] boot = File.ReadAllBytes(typeof(Entry).Assembly.Location);
                Assembly.Load(Hook.Inject(game, boot, managed));
                Entry.Log("Game loaded in memory, files on disk untouched");
            }
            catch (Exception e)
            {
                Entry.Log("Preload failed: " + e);
            }
        }

        private static byte[] CleanGame(string managed)
        {
            string dll = Path.Combine(managed, "Assembly-CSharp.dll");
            if (Hook.IsApplied(managed))
            {
                try
                {
                    Hook.Remove(managed);
                    File.WriteAllText(Path.Combine(Entry.HomeDir, "migrated.txt"), "");
                    Entry.Log("Old deSwitcher patch removed from game files");
                }
                catch (Exception e)
                {
                    Entry.Log("Could not remove old patch: " + e.Message);
                    string backup = dll + ".deswitcher.bak";
                    return File.Exists(backup) ? File.ReadAllBytes(backup) : null;
                }
            }

            byte[] bytes = File.ReadAllBytes(dll);
            if (!GameFile.IsForeign(bytes))
                return bytes;

            string safemode = dll + ".safemode.bak";
            if (File.Exists(safemode) && !GameFile.IsForeign(File.ReadAllBytes(safemode)))
            {
                Entry.Log("Game files patched by another tool, using its clean backup");
                return File.ReadAllBytes(safemode);
            }
            Entry.Log("Game files patched by another tool and no clean copy found. Verify game files in Steam.");
            return null;
        }
    }
}
