using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DeSwitcher.Runtime
{
    public static class ModInvoker
    {
        private static readonly FieldInfo Metadata = AccessTools.Field(GameTypes.Find("ModAPI"), "metadata");
        private static readonly FieldInfo MetadataValid = AccessTools.Field(GameTypes.Find("ModAPI"), "metaDataIsValid");

        public static Exception Failure { get; private set; }

        public static bool Invoke(Assembly assembly, object metaData, string entryPoint, string methodName)
        {
            Failure = null;
            if (assembly == null || metaData == null)
                return false;
            try
            {
                MethodInfo method = assembly.GetType(entryPoint)?.GetMethod(methodName, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                if (method == null)
                    return false;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                WithMetadata(metaData, () => method.Invoke(null, null));
                if (watch.ElapsedMilliseconds > 2000)
                    Log.Info("Slow mod: " + assembly.GetName().Name + " spent " + (watch.ElapsedMilliseconds / 1000f).ToString("0.0") + " s in " + methodName);
            }
            catch (Exception e)
            {
                Failure = (e as TargetInvocationException)?.InnerException ?? e;
                Debug.LogError(Failure);
            }
            return true;
        }

        public static bool InsideMod => MetadataValid?.GetValue(null) is bool valid && valid;

        public static void Enter(object metaData)
        {
            Metadata?.SetValue(null, metaData);
            MetadataValid?.SetValue(null, true);
        }

        public static void Leave() => MetadataValid?.SetValue(null, false);

        public static void WithMetadata(object metaData, Action action)
        {
            object previous = Metadata?.GetValue(null);
            bool wasValid = InsideMod;
            Metadata?.SetValue(null, metaData);
            MetadataValid?.SetValue(null, true);
            try
            {
                action();
            }
            finally
            {
                Metadata?.SetValue(null, previous);
                MetadataValid?.SetValue(null, wasValid);
            }
        }
    }
}
