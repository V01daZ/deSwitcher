using System.IO;

namespace DeSwitcher.Core
{
    public static class SafeFile
    {
        public static void Unlock(string path)
        {
            if (Directory.Exists(path))
                foreach (string file in SafeDir.EnumerateFiles(path, "*"))
                    Free(file);
            else if (File.Exists(path))
                Free(path);
        }

        private static void Free(string file)
        {
            try
            {
                var now = File.GetAttributes(file);
                if ((now & FileAttributes.ReadOnly) != 0)
                    File.SetAttributes(file, now & ~FileAttributes.ReadOnly);
            }
            catch (System.Exception e) when (e is IOException || e is System.UnauthorizedAccessException)
            {
            }
        }

        public static void Write(string file, string text)
        {
            Unlock(file);
            string fresh = file + ".tmp";
            File.WriteAllText(fresh, text);
            if (!File.Exists(file))
            {
                File.Move(fresh, file);
                return;
            }
            try
            {
                File.Replace(fresh, file, null);
            }
            catch (System.Exception e) when (e is IOException || e is System.UnauthorizedAccessException || e is System.NotSupportedException)
            {
                File.Copy(fresh, file, true);
                File.Delete(fresh);
            }
        }
    }
}
