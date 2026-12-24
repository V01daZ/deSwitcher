using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace DeSwitcher.Runtime
{
    public static class ModSupport
    {
        private static Assembly game;
        private static string gameFile;
        private static MethodInfo location;
        private static byte[] locationStart;

        public static void Apply(Harmony harmony, Assembly assembly, string file)
        {
            game = assembly;
            gameFile = file;
            OwnPatches.Begin(Log.Warn, typeof(ModSupport).Assembly, typeof(DeSwitcher.Core.Verdict).Assembly, typeof(DeSwitcher.Boot.MixedFiles).Assembly);
            try
            {
                PatchLocation(harmony);
            }
            catch (Exception e)
            {
                Log.Warn("Mod support is partial, Assembly.Location: " + e.Message);
            }
            Patch(harmony, "Harmony targets", AccessTools.Method(typeof(PatchClassProcessor), "GetBulkMethods"), nameof(AfterTargets));
            Patch(harmony, "Harmony native methods", AccessTools.Method(typeof(Harmony).Assembly.GetType("HarmonyLib.PatchFunctions"), "UpdateWrapper"), null, nameof(BeforeWrapper));
            Patch(harmony, "Harmony.PatchAll", AccessTools.Method(typeof(Harmony), "PatchAll", new[] { typeof(Assembly) }), null, nameof(BeforePatchAll));
            Limit(harmony, "Harmony.UnpatchAll", AccessTools.Method(typeof(Harmony), "UnpatchAll", new[] { typeof(string) }), nameof(OwnPatches.BeforeUnpatchAll));
            Limit(harmony, "Harmony.Unpatch", AccessTools.Method(typeof(Harmony), "Unpatch", new[] { typeof(MethodBase), typeof(HarmonyPatchType), typeof(string) }), nameof(OwnPatches.BeforeUnpatch));
            OwnPatches.Remember();
        }

        private static void PatchLocation(Harmony harmony)
        {
            var getter = AccessTools.PropertyGetter(game.GetType(), "Location").GetDeclaredMember();
            var others = PatchCheck.OtherTools(AppDomain.CurrentDomain.GetAssemblies(), typeof(Harmony).Assembly);
            if (others.Count > 0)
                Log.Info("Other mod tools in the game: " + string.Join(", ", others));
            var error = PatchCheck.Broken(game, typeof(object).Assembly);
            if (error != null)
            {
                Log.Warn("Assembly.Location is broken by another program, left as it is: " + error.GetType().Name + ", " + PatchCheck.Describe(getter));
                return;
            }
            if (!string.IsNullOrEmpty(game.Location))
                return;
            locationStart = PatchCheck.Read(getter);
            Patch(harmony, "Assembly.Location", getter, nameof(AfterLocation));
            location = getter;
            CheckLocation("at the start");
        }

        public static void CheckLocation(string when)
        {
            if (location == null)
                return;
            var error = PatchCheck.Broken(game, typeof(object).Assembly);
            if (error == null)
                return;
            Log.Warn("Assembly.Location stopped working " + when + ": " + error.GetType().Name + ", " + PatchCheck.Describe(location));
            bool off = false;
            try
            {
                off = PatchCheck.Restore(location, locationStart);
            }
            catch (Exception e)
            {
                Log.Warn("Assembly.Location is not restored: " + e.Message);
            }
            Log.Warn("Assembly.Location, our change " + (off ? "is taken off" : "stays") + ", the function " + (PatchCheck.Broken(game, typeof(object).Assembly) == null ? "works again" : "is still broken") + ", " + PatchCheck.Describe(location));
            location = null;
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
