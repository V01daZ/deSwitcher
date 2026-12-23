using System;
using System.Collections.Generic;
using System.Linq;

namespace DeSwitcher.Core
{
    public static class Downloads
    {
        private static readonly string[] Clients =
        {
            "System.Net.WebClient::",
            "System.Net.WebRequest::",
            "System.Net.HttpWebRequest::",
            "System.Net.Http.HttpClient::",
            "UnityEngine.Networking.UnityWebRequest",
            "UnityEngine.Networking.DownloadHandlerFile::",
            "UnityEngine.WWW::",
            "Utils::HttpDownload"
        };

        public static bool Expected(IEnumerable<Finding> findings) =>
            findings != null && findings.Any(f => f.RuleId == "net" && f.Detail != null && Clients.Any(c => f.Detail.IndexOf(c, StringComparison.Ordinal) >= 0));
    }
}
