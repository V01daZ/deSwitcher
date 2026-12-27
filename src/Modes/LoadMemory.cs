using System;
using System.Threading;
using DeSwitcher.Runtime;
using UnityEngine;
using UnityEngine.Scripting;

namespace DeSwitcher.Modes
{
    internal static class LoadMemory
    {
        private const int ManyMods = 40, EnoughMemoryMb = 12000, LookEveryMs = 60;
        private const long Room = 256L * 1048576;
        private static volatile bool holding;
        private static bool over;

        public static void Tick()
        {
            if (over || (!holding && !ModReport.Busy && ModReport.Total == 0) || (holding && ModReport.Busy))
                return;
            try
            {
                if (holding)
                {
                    over = true;
                    holding = false;
                    GarbageCollector.GCMode = GarbageCollector.Mode.Enabled;
                    return;
                }
                if (IntPtr.Size == 4 || !ModReport.Busy || ModReport.Total < ManyMods || SystemInfo.systemMemorySize < EnoughMemoryMb || GarbageCollector.GCMode != GarbageCollector.Mode.Enabled)
                {
                    over = true;
                    return;
                }
                GarbageCollector.GCMode = GarbageCollector.Mode.Manual;
                holding = true;
                new Thread(Watch) { IsBackground = true }.Start();
            }
            catch (Exception e)
            {
                over = true;
                holding = false;
                Log.Warn("Memory pauses stay as they are: " + e.Message);
            }
        }

        private static void Watch()
        {
            long floor = GC.GetTotalMemory(false);
            while (holding)
            {
                if (GC.GetTotalMemory(false) - floor > Room)
                {
                    GC.Collect();
                    floor = GC.GetTotalMemory(false);
                }
                Thread.Sleep(LookEveryMs);
            }
        }
    }
}
