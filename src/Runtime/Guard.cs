using System;
using System.IO;
using System.Net;
using System.Threading;
using DeSwitcher.Core;

namespace DeSwitcher.Runtime
{
    public static class Guard
    {
        private const int FirstWait = 8;
        private static readonly object Gate = new object();
        public static GuardLists Lists { get; private set; } = GuardLists.Empty;
        public static GuardState State { get; private set; } = new GuardState();
        public static string StateDir { get; private set; }

        public static void Load(string stateDir)
        {
            StateDir = stateDir;
            lock (Gate)
            {
                State = GuardState.Load(stateDir);
                Lists = GuardLists.Load(stateDir, Offline);
            }
            if (!File.Exists(Path.Combine(stateDir, "lists", "blocklist.json")))
                patience = DateTime.UtcNow.AddSeconds(FirstWait);
            new Thread(Refresh) { IsBackground = true }.Start();
        }

        private static readonly ManualResetEvent Settled = new ManualResetEvent(false);
        private static DateTime patience;

        public static volatile int Version;

        public static void Settle()
        {
            int left = (int)(patience - DateTime.UtcNow).TotalMilliseconds;
            if (left > 0)
                Settled.WaitOne(left);
        }

        public static void Trust(params string[] hashes)
        {
            lock (Gate)
            {
                var next = new GuardState();
                next.TrustedHashes.UnionWith(State.TrustedHashes);
                next.TrustedHashes.UnionWith(System.Linq.Enumerable.Where(hashes, h => !string.IsNullOrEmpty(h)));
                State = next;
                next.Save(StateDir);
            }
        }

        private static void Refresh()
        {
            try
            {
                var fresh = GuardLists.Load(StateDir, Download);
                lock (Gate)
                    Lists = fresh;
                Version++;
                Log.Info("Guard lists: blocklist " + fresh.Blocklist.Hashes.Count + " hashes, " + fresh.Blocklist.Names.Count + " names, catalog " + fresh.Catalog.Mods.Count + " mods, fresh=" + fresh.Fresh);
            }
            catch (Exception e)
            {
                Log.Warn("Guard refresh failed: " + e.Message);
            }
            finally
            {
                Settled.Set();
            }
        }

        private static byte[] Offline(string url) => throw new IOException("offline");

        private static byte[] Download(string url)
        {
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = "deSwitcher";
            request.Timeout = 10000;
            request.ReadWriteTimeout = 10000;
            using (var response = request.GetResponse())
            using (var stream = response.GetResponseStream())
            using (var ms = new MemoryStream())
            {
                stream.CopyTo(ms);
                return ms.ToArray();
            }
        }
    }
}
