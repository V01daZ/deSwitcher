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
        public static GuardState Working { get; private set; } = new GuardState();
        private static readonly System.Collections.Generic.HashSet<string> once = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public static event Action Decided;

        private static void Combine()
        {
            var all = new GuardState();
            all.TrustedHashes.UnionWith(State.TrustedHashes);
            all.TrustedHashes.UnionWith(once);
            Working = all;
        }

        public static bool OnlyOnce(string hash)
        {
            lock (Gate)
                return hash != null && once.Contains(hash) && !State.TrustedHashes.Contains(hash);
        }

        public static void TrustOnce(string hash)
        {
            if (string.IsNullOrEmpty(hash))
                return;
            lock (Gate)
            {
                once.Add(hash);
                Combine();
            }
            Decided?.Invoke();
        }

        public static void Distrust(params string[] hashes)
        {
            lock (Gate)
            {
                once.ExceptWith(hashes);
                State = GuardState.Change(StateDir, State, null, hashes);
                stateTime = StateTime();
                Combine();
            }
        }

        public static void Load(string stateDir)
        {
            StateDir = stateDir;
            lock (Gate)
            {
                stateTime = StateTime();
                State = GuardState.Load(stateDir);
                Lists = GuardLists.Load(stateDir, Offline);
                Combine();
            }
            Protection.Allowed(State.TrustedHashes);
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
                State = GuardState.Change(StateDir, State, hashes, null);
                stateTime = StateTime();
                Combine();
            }
            Decided?.Invoke();
        }

        private static DateTime stateTime;

        private static DateTime StateTime() => File.GetLastWriteTimeUtc(GuardState.FileOf(StateDir));

        public static bool Reread()
        {
            if (StateDir == null)
                return false;
            bool more;
            lock (Gate)
            {
                var time = StateTime();
                if (time == stateTime || !File.Exists(GuardState.FileOf(StateDir)))
                    return false;
                var fresh = GuardState.Load(StateDir);
                if (fresh.Unread)
                    return false;
                stateTime = time;
                more = !fresh.TrustedHashes.IsSubsetOf(State.TrustedHashes);
                State = fresh;
                Combine();
            }
            if (!more)
                return false;
            Protection.Allowed(State.TrustedHashes);
            Log.Info("Trust changed in the launcher");
            Decided?.Invoke();
            return true;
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
