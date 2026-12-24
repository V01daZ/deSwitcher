using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace DeSwitcher.Runtime
{
    public static class OwnPatches
    {
        public const string NativeOwner = "deSwitcher.native";

        private const int Kinds = 6;

        private static readonly HashSet<Assembly> own = new HashSet<Assembly>();
        private static readonly Dictionary<MethodBase, Patch[][]> kept = new Dictionary<MethodBase, Patch[][]>();
        private static readonly HashSet<string> told = new HashSet<string>();
        private static Action<string> say = _ => { };
        [ThreadStatic] private static bool releasing;

        public static void Begin(Action<string> log, params Assembly[] assemblies)
        {
            say = log;
            Own(assemblies);
        }

        public static void Own(params Assembly[] assemblies)
        {
            lock (own)
                own.UnionWith(assemblies);
        }

        public static void Remember()
        {
            lock (kept)
                foreach (var original in Harmony.GetAllPatchedMethods().ToList())
                    Keep(original, Of(Harmony.GetPatchInfo(original)));
        }

        public static void Release(Harmony harmony, MethodBase original, MethodInfo patch)
        {
            releasing = true;
            try
            {
                harmony.Unpatch(original, patch);
            }
            finally
            {
                releasing = false;
            }
        }

        public static void BeforeWrapper(MethodBase original, PatchInfo patchInfo)
        {
            if (original == null || patchInfo == null)
                return;
            if (IsOwn(original))
                for (int kind = 0; kind < Kinds; kind++)
                {
                    var given = Get(patchInfo, kind);
                    var strangers = given.Where(p => !IsOwn(p.PatchMethod)).ToArray();
                    if (strangers.Length == 0)
                        continue;
                    Set(patchInfo, kind, given.Where(p => IsOwn(p.PatchMethod)).ToArray());
                    foreach (var stranger in strangers)
                        Say(NameOf(stranger.PatchMethod) + " tried to change the code of deSwitcher (" + original.DeclaringType?.Name + "." + original.Name + "), this is not allowed");
                }
            lock (kept)
            {
                if (!releasing && kept.TryGetValue(original, out var before))
                    for (int kind = 0; kind < Kinds; kind++)
                    {
                        var now = Get(patchInfo, kind);
                        var lost = before[kind].Where(p => now.All(n => n.PatchMethod != p.PatchMethod)).ToArray();
                        if (lost.Length == 0)
                            continue;
                        Set(patchInfo, kind, now.Concat(lost).ToArray());
                        Say("A mod tried to turn off a part of deSwitcher (" + original.DeclaringType?.Name + "." + original.Name + "), it stays on");
                    }
                Keep(original, Enumerable.Range(0, Kinds).Select(k => Get(patchInfo, k)));
            }
        }

        private static void Keep(MethodBase original, IEnumerable<IEnumerable<Patch>> patches)
        {
            var mine = patches.Select(k => k.Where(p => p.owner != NativeOwner && IsOwn(p.PatchMethod)).ToArray()).ToArray();
            if (mine.Any(m => m.Length > 0))
                kept[original] = mine;
            else
                kept.Remove(original);
        }

        private static IEnumerable<Patch>[] Of(Patches info) =>
            new IEnumerable<Patch>[] { info.Prefixes, info.Postfixes, info.Transpilers, info.Finalizers, info.InnerPrefixes, info.InnerPostfixes };

        public static bool BeforeUnpatchAll(Harmony __instance, string harmonyID)
        {
            if (harmonyID != null)
                return true;
            var mod = Caller();
            foreach (var original in Harmony.GetAllPatchedMethods().ToList())
                TakeOff(__instance, original, HarmonyPatchType.All, mod);
            Say(NameOf(mod) + " turned off all patches at once, only its own ones were removed");
            return false;
        }

        public static bool BeforeUnpatch(Harmony __instance, MethodBase original, HarmonyPatchType type, string harmonyID)
        {
            if (harmonyID != "*" || original == null)
                return true;
            TakeOff(__instance, original, type, Caller());
            return false;
        }

        private static void TakeOff(Harmony harmony, MethodBase original, HarmonyPatchType type, Assembly mod)
        {
            var info = Harmony.GetPatchInfo(original);
            if (info == null)
                return;
            var given = Of(info);
            var types = new[] { HarmonyPatchType.Prefix, HarmonyPatchType.Postfix, HarmonyPatchType.Transpiler, HarmonyPatchType.Finalizer, HarmonyPatchType.InnerPrefix, HarmonyPatchType.InnerPostfix };
            for (int kind = 0; kind < Kinds; kind++)
                if (type == HarmonyPatchType.All || type == types[kind])
                    foreach (var patch in given[kind].Where(p => !IsOwn(p.PatchMethod) && (p.owner == harmony.Id || mod != null && AssemblyOf(p.PatchMethod) == mod)).ToList())
                        harmony.Unpatch(original, patch.PatchMethod);
        }

        private static Assembly Caller()
        {
            foreach (var frame in new StackTrace(false).GetFrames() ?? new StackFrame[0])
            {
                var from = AssemblyOf(frame.GetMethod());
                if (from == null || from.IsDynamic || from == typeof(Harmony).Assembly || from == typeof(OwnPatches).Assembly || from == typeof(object).Assembly)
                    continue;
                return IsOwn(from) ? null : from;
            }
            return null;
        }

        private static Assembly AssemblyOf(MethodBase method) => method?.DeclaringType?.Assembly;

        private static bool IsOwn(MethodBase method) => IsOwn(AssemblyOf(method));

        private static bool IsOwn(Assembly assembly)
        {
            if (assembly == null)
                return false;
            lock (own)
                return own.Contains(assembly);
        }

        private static string NameOf(MethodBase method) => NameOf(AssemblyOf(method));

        private static string NameOf(Assembly assembly) => assembly?.GetName().Name ?? "A mod";

        private static void Say(string text)
        {
            lock (told)
                if (!told.Add(text))
                    return;
            say(text);
        }

        private static Patch[] Get(PatchInfo info, int kind) =>
            (kind == 0 ? info.prefixes : kind == 1 ? info.postfixes : kind == 2 ? info.transpilers : kind == 3 ? info.finalizers : kind == 4 ? info.innerprefixes : info.innerpostfixes) ?? new Patch[0];

        private static void Set(PatchInfo info, int kind, Patch[] patches)
        {
            if (kind == 0)
                info.prefixes = patches;
            else if (kind == 1)
                info.postfixes = patches;
            else if (kind == 2)
                info.transpilers = patches;
            else if (kind == 3)
                info.finalizers = patches;
            else if (kind == 4)
                info.innerprefixes = patches;
            else
                info.innerpostfixes = patches;
        }
    }
}
