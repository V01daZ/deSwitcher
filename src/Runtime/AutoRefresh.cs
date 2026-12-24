using System;
using System.IO;

namespace DeSwitcher.Runtime
{
    public static class AutoRefresh
    {
        public static bool Supported;

        private static bool? on;
        private static string OffFile => Path.Combine(Bootstrap.HomeDir, "refresh-off.txt");

        public static void Forget() => on = null;

        public static bool On
        {
            get
            {
                if (on == null)
                    on = !File.Exists(OffFile);
                return on.Value;
            }
            set
            {
                on = value;
                try
                {
                    if (value)
                        File.Delete(OffFile);
                    else
                        File.WriteAllText(OffFile, "");
                }
                catch (Exception e)
                {
                    Log.Warn("Refresh setting not saved: " + e.Message);
                }
            }
        }
    }
}
