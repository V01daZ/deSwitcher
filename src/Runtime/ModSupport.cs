using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace DeSwitcher.Runtime
{
    internal static class ModSupport
    {
        private static Assembly game;
        private static string gameFile;

        public static void Apply(Harmony harmony, Assembly assembly, string file)
        {
            game = assembly;
            gameFile = file;
            if (string.IsNullOrEmpty(assembly.Location))
                Patch(harmony, "Assembly.Location", AccessTools.PropertyGetter(assembly.GetType(), "Location").GetDeclaredMember(), nameof(AfterLocation));
            Patch(harmony, "Harmony targets", AccessTools.Method(typeof(PatchClassProcessor), "GetBulkMethods"), nameof(AfterTargets));
            Patch(harmony, "Harmony.PatchAll", AccessTools.Method(typeof(Harmony), "PatchAll", new[] { typeof(Assembly) }), null, nameof(BeforePatchAll));
        }

        private static void Patch(Harmony harmony, string name, MethodInfo target, string postfix, string prefix = null)
        {
            try
            {
                if (target == null)
                    throw new MissingMethodException(name);
                harmony.Patch(target,
                    prefix: prefix == null ? null : new HarmonyMethod(typeof(ModSupport), prefix),
                    postfix: postfix == null ? null : new HarmonyMethod(typeof(ModSupport), postfix));
            }
            catch (Exception e)
            {
                Log.Warn("Mod support is partial, " + name + ": " + e.Message);
            }
        }

        private static void AfterLocation(Assembly __instance, ref string __result)
        {
            if (string.IsNullOrEmpty(__result) && __instance == game)
                __result = gameFile;
        }

        private static bool BeforePatchAll(Harmony __instance, Assembly assembly)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            foreach (var type in AccessTools.GetTypesFromAssembly(assembly))
                try
                {
                    __instance.CreateClassProcessor(type).Patch();
                }
                catch (Exception e)
                {
                    Log.Warn("Patch " + type.FullName + " of " + assembly.GetName().Name + " is skipped: " + (e.InnerException ?? e).Message.Split('\n')[0]);
                }
            if (watch.ElapsedMilliseconds > 1000)
                Log.Info("Patches of " + assembly.GetName().Name + " took " + (watch.ElapsedMilliseconds / 1000f).ToString("0.0") + " s");
            return false;
        }

        private static void AfterTargets(List<MethodBase> __result)
        {
            if (__result == null)
                return;
            int skipped = __result.RemoveAll(m => m != null && m.ContainsGenericParameters);
            if (skipped > 0)
                Log.Info("Skipped " + skipped + " generic methods in a mod's patch list");
        }
    }
}
