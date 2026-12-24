using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using HarmonyLib;

namespace DeSwitcher.Runtime
{
    public static class PatchCheck
    {
        private const int Start = 32;

        [DllImport("kernel32")]
        private static extern bool VirtualProtect(IntPtr address, UIntPtr size, uint access, out uint before);

        [DllImport("kernel32")]
        private static extern bool FlushInstructionCache(IntPtr process, IntPtr address, UIntPtr size);

        [DllImport("kernel32")]
        private static extern IntPtr GetCurrentProcess();

        private static readonly string[] Tools = { "BepInEx", "MelonLoader", "MonoMod", "0Harmony", "HarmonyX" };

        public static Exception Broken(params Assembly[] assemblies)
        {
            foreach (var assembly in assemblies)
                try
                {
                    _ = assembly.Location;
                }
                catch (NotSupportedException)
                {
                }
                catch (Exception e)
                {
                    return e;
                }
            return null;
        }

        public static bool TakeOff(MethodBase original)
        {
            if (!(AccessTools.Field(typeof(Harmony).Assembly.GetType("HarmonyLib.PatchTools"), "detours")?.GetValue(null) is System.Collections.IDictionary detours))
                return false;
            Monitor.Enter(detours);
            try
            {
                if (!(detours[original] is IDisposable detour))
                    return false;
                detour.Dispose();
                detours.Remove(original);
                return true;
            }
            finally
            {
                Monitor.Exit(detours);
            }
        }

        public static byte[] Read(MethodBase original)
        {
            var bytes = new byte[Start];
            Marshal.Copy(original.MethodHandle.GetFunctionPointer(), bytes, 0, bytes.Length);
            return bytes;
        }

        public static bool Write(MethodBase original, byte[] bytes)
        {
            IntPtr start = original.MethodHandle.GetFunctionPointer();
            var size = (UIntPtr)bytes.Length;
            if (!VirtualProtect(start, size, 0x40, out uint before))
                return false;
            Marshal.Copy(bytes, 0, start, bytes.Length);
            VirtualProtect(start, size, before, out _);
            FlushInstructionCache(GetCurrentProcess(), start, size);
            return true;
        }

        public static bool Restore(MethodBase original, byte[] start) => TakeOff(original) | (!Read(original).SequenceEqual(start) && Write(original, start));

        public static string Describe(MethodBase original)
        {
            try
            {
                return original.MethodHandle.GetFunctionPointer().ToInt64().ToString("x") + " " + BitConverter.ToString(Read(original), 0, 16) + (IntPtr.Size == 4 ? ", 32-bit" : "");
            }
            catch (Exception e)
            {
                return "not readable, " + e.Message;
            }
        }

        public static List<string> OtherTools(IEnumerable<Assembly> assemblies, Assembly own) =>
            assemblies.Where(a => a != own).Select(a => a.GetName())
                .Where(n => Tools.Any(t => n.Name.StartsWith(t, StringComparison.OrdinalIgnoreCase)))
                .Select(n => n.Name + " " + n.Version).Distinct().OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
