using System;
using System.IO;

namespace DeSwitcher.Runtime
{
    public static class Log
    {
        private static readonly object Gate = new object();
        private static string file;

        public static void Init(string homeDir)
        {
            file = Path.Combine(homeDir, "deSwitcher.log");
            try
            {
                if (File.Exists(file) && new FileInfo(file).Length > 2 * 1024 * 1024)
                    KeepEnd(file, 512 * 1024);
            }
            catch
            {
            }
        }

        private static void KeepEnd(string path, int size)
        {
            byte[] end = new byte[size];
            int read = 0;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                stream.Seek(-size, SeekOrigin.End);
                for (int got; read < size && (got = stream.Read(end, read, size - read)) > 0;)
                    read += got;
            }
            int from = Array.IndexOf(end, (byte)'\n', 0, read) + 1;
            using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read))
                stream.Write(end, from, read - from);
        }

        private static readonly System.Collections.Generic.Queue<string> recent = new System.Collections.Generic.Queue<string>();

        public static System.Collections.Generic.List<string> Recent()
        {
            lock (Gate)
                return new System.Collections.Generic.List<string>(recent);
        }

        public static void Info(string line) => Write("INFO", line);

        public static void Warn(string line) => Write("WARN", line);

        public static void Error(string line) => Write("ERROR", line);

        private static string last;
        private static int repeats;

        private static void Write(string level, string line)
        {
            if (file == null)
                return;
            lock (Gate)
            {
                if (level != "INFO" && line == last)
                {
                    repeats++;
                    return;
                }
                string text = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + level + " " + line;
                if (level != "INFO")
                {
                    recent.Enqueue(text);
                    if (recent.Count > 80)
                        recent.Dequeue();
                }
                try
                {
                    File.AppendAllText(file, (repeats > 0 ? DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " INFO The line above came " + repeats + " more times" + Environment.NewLine : "") + text + Environment.NewLine);
                }
                catch
                {
                }
                last = level == "INFO" ? null : line;
                repeats = 0;
            }
        }
    }
}
