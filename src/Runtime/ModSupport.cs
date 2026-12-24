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
            OwnPatches.Begin(Log.Warn, typeof(ModSupport).Assembly, typeof(DeSwitcher.Core.Verdict).Assembly, typeof(DeSwitcher.Boot.MixedFiles).Assembly);
            if (string.IsNullOrEmpty(assembly.Location))
                Patch(harmony, "Assembly.Location", AccessTools.PropertyGetter(assembly.GetType(), "Location").GetDeclaredMember(), nameof(AfterLocation));
            Patch(harmony, "Harmony targets", AccessTools.Method(typeof(PatchClassProcessor), "GetBulkMethods"), nameof(AfterTargets));
            Patch(harmony, "Harmony native methods", AccessTools.Method(typeof(Harmony).Assembly.GetType("HarmonyLib.PatchFunctions"), "UpdateWrapper"), null, nameof(BeforeWrapper));
            Patch(harmony, "Harmony.PatchAll", AccessTools.Method(typeof(Harmony), "PatchAll", new[] { typeof(Assembly) }), null, nameof(BeforePatchAll));
            Limit(harmony, "Harmony.UnpatchAll", AccessTools.Method(typeof(Harmony), "UnpatchAll", new[] { typeof(string) }), nameof(OwnPatches.BeforeUnpatchAll));
            Limit(harmony, "Harmony.Unpatch", AccessTools.Method(typeof(Harmony), "Unpatch", new[] { typeof(MethodBase), typeof(HarmonyPatchType), typeof(string) }), nameof(OwnPatches.BeforeUnpatch));
            OwnPatches.Remember();
        }

        private static void Limit(Harmony harmony, string name, MethodInfo target, string prefix)
        {
            try
            {
                harmony.Patch(target ?? throw new MissingMethodException(name), prefix: new HarmonyMethod(typeof(OwnPatches), prefix));
            }
            catch (Exception e)
            {
                Log.Warn("Mod support is partial, " + name + ": " + e.Message);
            }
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

        private static void BeforeWrapper(MethodBase original, PatchInfo patchInfo)
        {
            OwnPatches.BeforeWrapper(original, patchInfo);
            NativeTwins.BeforeWrapper(original, patchInfo);
        }

        private static bool BeforePatchAll(Harmony __instance, Assembly assembly)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            foreach (var type in AccessTools.GetTypesFromAssembly(assembly))
                try
                {
                    if (HarmonyMethodExtensions.GetFromType(type).Count > 0)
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
