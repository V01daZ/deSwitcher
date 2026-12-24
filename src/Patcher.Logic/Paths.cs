using System.IO;

namespace DeSwitcher.Patcher.Logic
{
    public static class Paths
    {
        public static string Home(string game) => Path.Combine(game, "deSwitcher");

        public static string Quarantine(string game) => Path.Combine(Home(game), "Quarantine");

        public static string State(string game) => Home(game);

        public static string Mods(string game) => Path.Combine(game, "Mods");

        public static string Backup(string game) =>
            GameLocator.ManagedDll(game) + ".deswitcher.bak";

        public static string Proxy(string game) => Path.Combine(game, "version.dll");

        public static string SecondProxy(string game) => Path.Combine(game, DeSwitcher.Core.SecondDoor.Name);

        public static string DoorstopConfig(string game) => Path.Combine(game, "doorstop_config.ini");

        public static string DoorstopSource(string game) => Path.Combine(Home(game), "Doorstop");
    }
}
