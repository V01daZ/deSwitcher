using System;
using System.IO;
using System.Threading;
using Newtonsoft.Json;

namespace DeSwitcher.Core
{
    public static class Store
    {
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> unread = new System.Collections.Concurrent.ConcurrentDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        public static T Read<T>(string file, out string problem) where T : class, new()
        {
            problem = null;
            if (!File.Exists(file))
                return new T();
            try
            {
                string text = Text(file);
                unread.TryRemove(file, out _);
                return JsonConvert.DeserializeObject<T>(text) ?? new T();
            }
            catch (JsonException e)
            {
                problem = e.Message;
                try
                {
                    File.Copy(file, file + ".broken", true);
                }
                catch (Exception copy) when (copy is IOException || copy is UnauthorizedAccessException)
                {
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                problem = e.Message;
                unread[file] = true;
            }
            return new T();
        }

        internal static string Text(string file)
        {
            for (int left = 4; ; left--)
                try
                {
                    return File.ReadAllText(file);
                }
                catch (IOException) when (left > 0)
                {
                    Thread.Sleep(40);
                }
        }

        public static bool WasBusy(string file) => unread.ContainsKey(file);

        public static void Write(string file, object value)
        {
            if (unread.ContainsKey(file) && File.Exists(file))
                throw new IOException(Path.GetFileName(file) + " was busy when it was read, it is left as it was until the next start");
            SafeFile.Write(file, JsonConvert.SerializeObject(value, Formatting.Indented));
        }
    }
}
