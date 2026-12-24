using System;
using System.IO;
using System.Runtime.InteropServices;

namespace DeSwitcher.Runtime
{
    public static class SafeMode
    {
        public enum Why
        {
            Asked,
            Shift,
            Crashes
        }

        private const int Tries = 2;

        [DllImport("user32")]
        private static extern short GetAsyncKeyState(int key);

        private static bool shift;
        private static bool reached;

        public static bool On { get; private set; }
        public static Why Reason { get; private set; }
        public static bool Supported { get; private set; }
        public static event Action Left;

        private static string Flag => Path.Combine(Bootstrap.HomeDir, "safe-mode.txt");
        private static string Starts => Path.Combine(Bootstrap.HomeDir, "starting.txt");

        internal static void Watch() => shift = ShiftHeld();

        public static void Decide(bool blamed)
        {
            Supported = true;
            try
            {
                int failed = 0;
                if (File.Exists(Starts))
                    int.TryParse(File.ReadAllText(Starts).Trim(), out failed);
                if (blamed)
                    failed = 0;
                if (File.Exists(Flag))
                {
                    File.Delete(Flag);
                    Enter(Why.Asked);
                }
                else if (shift && ShiftHeld())
                    Enter(Why.Shift);
                else if (failed >= Tries)
                    Enter(Why.Crashes);
                if (On)
                    File.Delete(Starts);
                else
                    File.WriteAllText(Starts, (failed + 1).ToString());
                UnityEngine.Application.quitting += Reached;
            }
            catch (Exception e)
            {
                Log.Warn("Safe mode: " + e.Message);
            }
        }

        private static void Enter(Why reason)
        {
            On = true;
            Reason = reason;
            Log.Warn("Safe mode, no mods are loaded: " + reason);
        }

        private static bool ShiftHeld()
        {
            try
            {
                return (GetAsyncKeyState(0x10) & 0x8000) != 0;
            }
            catch
            {
                return false;
            }
        }

        public static void Reached()
        {
            if (reached || !Supported)
                return;
            reached = true;
            try
            {
                File.Delete(Starts);
            }
            catch (Exception e)
            {
                Log.Warn("Start mark not removed: " + e.Message);
            }
        }

        public static bool Next
        {
            get => File.Exists(Flag);
            set
            {
                try
                {
                    if (value)
                        File.WriteAllText(Flag, "");
                    else
                        File.Delete(Flag);
                }
                catch (Exception e)
                {
                    Log.Warn("Safe mode mark: " + e.Message);
                }
            }
        }

        public static void Leave()
        {
            if (!On)
                return;
            On = false;
            Log.Info("Safe mode is over, loading mods");
            Left?.Invoke();
        }
    }
}
