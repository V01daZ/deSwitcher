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

        public static bool Invoke(Assembly assembly, object metaData, string entryPoint, string methodName)
        {
            if (assembly == null || metaData == null)
                return false;
            Type type = assembly.GetType(entryPoint);
            MethodInfo method = type?.GetMethod(methodName, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (method == null)
                return false;

            try
            {
                WithMetadata(metaData, () => method.Invoke(null, null));
            }
            catch (Exception e)
            {
                Debug.LogError((e as TargetInvocationException)?.InnerException ?? e);
            }
            return true;
        }

        public static bool InsideMod => MetadataValid?.GetValue(null) is bool valid && valid;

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
