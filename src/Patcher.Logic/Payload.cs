using System.IO;

namespace DeSwitcher.Patcher.Logic
{
    public static class Payload
    {
        public static void LayDown(string payloadDir, string game) =>
            CopyDir(payloadDir, Paths.Home(game), skipTop: "Quarantine");

        public static void Clear(string game, bool runningFromHome)
        {
            string home = Paths.Home(game);
            string quarantine = Paths.Quarantine(game);
            if (Directory.Exists(quarantine) && Directory.GetDirectories(quarantine).Length > 0)
            {
                string kept = Path.Combine(game, "deSwitcher Quarantine");
                if (Directory.Exists(kept))
                    Directory.Delete(kept, true);
                Directory.Move(quarantine, kept);
            }
            if (runningFromHome)
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c ping -n 4 127.0.0.1 >nul & rmdir /s /q \"" + home + "\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WorkingDirectory = game
                });
            else if (Directory.Exists(home))
                Directory.Delete(home, true);
        }

        private static void CopyDir(string src, string dst, string skipTop)
        {
            if (!Directory.Exists(src))
                return;
            Directory.CreateDirectory(dst);
            foreach (string file in Directory.GetFiles(src))
                File.Copy(file, Path.Combine(dst, Path.GetFileName(file)), true);
            foreach (string dir in Directory.GetDirectories(src))
            {
                string name = Path.GetFileName(dir);
                if (name == skipTop)
                    continue;
                CopyDir(dir, Path.Combine(dst, name), null);
            }
        }
    }
}
