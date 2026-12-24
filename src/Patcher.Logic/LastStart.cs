using System;
using System.IO;

namespace DeSwitcher.Patcher.Logic
{
    public static class LastStart
    {
        public const string Mark = "deSwitcher is running";

        public static string GameLog => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "LocalLow", "Studio Minus", "People Playground", "Player.log");

        public static bool WentWithout(string game, string log)
        {
            try
            {
                if (!File.Exists(log) || File.Exists(Path.Combine(Paths.Home(game), "off.txt")))
                    return false;
                var played = File.GetLastWriteTimeUtc(log);
                foreach (string file in new[] { Paths.Proxy(game), Paths.SecondProxy(game), Paths.DoorstopConfig(game), Path.Combine(Paths.Home(game), "deSwitcher.Runtime.dll") })
                    if (File.Exists(file) && (File.GetLastWriteTimeUtc(file) > played || File.GetCreationTimeUtc(file) > played))
                        return false;
                using (var stream = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new StreamReader(stream))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                        if (line.StartsWith(Mark, StringComparison.Ordinal))
                            return false;
                }
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return false;
            }
        }
    }
}
