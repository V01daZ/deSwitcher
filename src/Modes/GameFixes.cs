using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using DeSwitcher.Core;
using DeSwitcher.Runtime;
using HarmonyLib;
using UnityEngine;

namespace DeSwitcher.Modes
{
    internal static class GameFixes
    {
        private static Func<Assembly, object> metaForAssembly;

        private static readonly Dictionary<string, string> movedParts = new Dictionary<string, string>
        {
            ["Head/Tire"] = "Tire",
            ["Container/Tire (1)"] = "Tire (1)",
            ["Container/Tire (2)"] = "Tire (2)",
            ["Container/Tire (3)"] = "Tire (3)",
            ["Container/Tire (4)"] = "Tire (4)",
            ["Bus/Tire (1)"] = "Tire (1)",
            ["Bus/Tire (2)"] = "Tire (2)",
            ["highlight1"] = "glow/highlight1",
            ["highlight2"] = "glow/highlight2",
            ["lcd background"] = "screen/lcd background",
            ["value"] = "screen/value",
            ["unit"] = "screen/unit",
            ["Text"] = "GameObject/Text",
            ["Line"] = "GameObject/Line",
            ["Blade"] = "blades/Blade",
            ["SecondBlade"] = "blades/SecondBlade",
            ["light1"] = "lights/light1",
            ["light2"] = "lights/light2",
            ["light3"] = "lights/light3",
            ["light1 (1)"] = "lights/light1 (1)",
            ["glow"] = "lights/glow",
        };

        public static void Apply(Harmony harmony, Func<Assembly, object> metaLookup)
        {
            metaForAssembly = metaLookup;
            Patch(harmony, "MigrationEvent", "IsApplicable", nameof(BeforeIsApplicable), null);
            Patch(harmony, "ModAPI", "FindSpawnable", null, nameof(AfterFindSpawnable));
            Patch(harmony, "PhysicalBehaviour", "CalculateSlidingRolling", nameof(BeforeSlidingRolling), null);
            Patch(harmony, "UnityEngine.Transform", "Find", null, nameof(AfterFind));
            Patch(harmony, "SteamworksInitialiser", "OnDestroy", nameof(BeforeSteamClosed), null);
            Patch(harmony, "ContraptionSerialiser", "GetAllContraptions", null, nameof(AfterContraptions));
            foreach (string late in new[] { "LoadSprite", "LoadTexture", "LoadSound" })
                Patch(harmony, "ModAPI", late, nameof(BeforeLateLoad), null, nameof(AfterLateLoad));
            Patch(harmony, "ModAPI", "get_Metadata", nameof(BeforeMetadata), null);
        }

        private static void BeforeLateLoad(out bool __state)
        {
            __state = false;
            if (ModInvoker.InsideMod)
                return;
            var meta = CallingMod();
            if (meta == null)
                return;
            ModInvoker.Enter(meta);
            __state = true;
        }

        private static void AfterLateLoad(bool __state)
        {
            if (__state)
                ModInvoker.Leave();
        }

        private static bool BeforeMetadata(ref ModMetaData __result)
        {
            if (ModInvoker.InsideMod)
                return true;
            var meta = CallingMod();
            if (meta == null)
                return true;
            __result = meta;
            return false;
        }

        private static bool BeforeSteamClosed(SteamworksInitialiser __instance)
        {
            bool copy = UnityEngine.Object.FindObjectsOfType<SteamworksInitialiser>().Any(s => !ReferenceEquals(s, __instance));
            if (copy)
                Log.Info("Extra Steam object removed, Steam stays connected");
            return !copy;
        }

        private static void AfterContraptions(ref IEnumerable<ContraptionMetaData> __result) => __result = Readable(__result);

        private static IEnumerable<ContraptionMetaData> Readable(IEnumerable<ContraptionMetaData> all)
        {
            using (var each = all.GetEnumerator())
                while (Next(each))
                    yield return each.Current;
        }

        private static bool Next(IEnumerator<ContraptionMetaData> each)
        {
            try
            {
                return each.MoveNext();
            }
            catch (Exception e)
            {
                Log.Warn("Some contraptions not read: " + e.Message);
                return false;
            }
        }

        private static void Patch(Harmony harmony, string type, string method, string prefix, string postfix, string finalizer = null)
        {
            try
            {
                var owner = GameTypes.Find(type);
                var target = owner == null ? null : AccessTools.Method(owner, method);
                if (target == null)
                {
                    Log.Info("Game fix not needed here: " + type + "." + method);
                    return;
                }
                harmony.Patch(target,
                    prefix: prefix == null ? null : new HarmonyMethod(typeof(GameFixes), prefix),
                    postfix: postfix == null ? null : new HarmonyMethod(typeof(GameFixes), postfix),
                    finalizer: finalizer == null ? null : new HarmonyMethod(typeof(GameFixes), finalizer));
            }
            catch (Exception e)
            {
                Bootstrap.MarkBroken(type + "." + method, e);
            }
        }

        private static void BeforeIsApplicable(ref string originVersion)
        {
            originVersion = ModTargetVersion.Normalize(originVersion);
        }

        private static void AfterFindSpawnable(ref SpawnableAsset __result)
        {
            if (__result == null || __result.MigrationEvents == null || __result.MigrationEvents.Length == 0 || ModInvoker.InsideMod)
                return;
            var meta = CallingMod();
            if (meta == null)
                return;
            foreach (var migration in __result.MigrationEvents)
                if (migration != null && migration.IsApplicable(meta.GameVersion))
                {
                    __result = migration.ToSpawnInstead;
                    return;
                }
        }

        private static ModMetaData CallingMod()
        {
            foreach (var frame in new StackTrace(2, false).GetFrames() ?? new StackFrame[0])
            {
                var assembly = frame.GetMethod()?.DeclaringType?.Assembly;
                if (assembly != null && metaForAssembly(assembly) is ModMetaData meta)
                    return meta;
            }
            return null;
        }

        private static bool BeforeSlidingRolling(ContactPoint2D contact, ref bool ___isSliding, ref bool ___isRolling, ref float ___slideIntensity)
        {
            if (contact.rigidbody != null && contact.otherRigidbody != null)
                return true;
            ___isRolling = false;
            ___slideIntensity = contact.relativeVelocity.magnitude * 0.025f;
            ___isSliding = ___slideIntensity > 0.1f;
            return false;
        }

        private static void AfterFind(Transform __instance, string n, ref Transform __result)
        {
            if (!ReferenceEquals(__result, null) || n == null || !movedParts.TryGetValue(n, out string moved))
                return;
            __result = __instance.Find(moved);
        }

        public static void RestoreLayout(SpawnableAsset asset, ModMetaData meta, GameObject instance)
        {
            if (asset == null || asset.Prefab == null || meta == null || !ModTargetVersion.UsesOldLayout(meta.GameVersion))
                return;
            var root = instance.transform;
            switch (asset.Prefab.name)
            {
                case "Truck":
                case "Bus":
                    foreach (var tire in root.Cast<Transform>().Where(t => t.name.StartsWith("Tire", StringComparison.Ordinal)).ToList())
                        tire.SetAsLastSibling();
                    break;
                case "Flashlight Attachment":
                    var glow = root.Find("glow");
                    if (glow == null)
                        return;
                    int index = 0;
                    foreach (var light in glow.Cast<Transform>().ToList())
                    {
                        light.SetParent(root, true);
                        light.SetSiblingIndex(index++);
                    }
                    break;
            }
        }
    }
}
