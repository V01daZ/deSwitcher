using System;
using System.Collections.Concurrent;
using System.Reflection;
using HarmonyLib;

namespace DeSwitcher.Runtime
{
    public static class GameTypes
    {
        private static readonly ConcurrentDictionary<string, Type> Cache = new ConcurrentDictionary<string, Type>(StringComparer.Ordinal);
        private static Assembly game;

        public static void Init(Assembly assembly)
        {
            game = assembly;
        }

        public static bool Has(string name)
        {
            if (string.IsNullOrEmpty(name) || game == null)
                return false;
            if (game.GetType(name, false) != null)
                return true;
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                if (assembly.GetName().Name.StartsWith("UnityEngine", StringComparison.Ordinal) && (assembly.GetType(name, false) ?? assembly.GetType("UnityEngine." + name, false)) != null)
                    return true;
            return false;
        }

        public static Type Find(string name) => Cache.GetOrAdd(name, Search);

        private static Type Search(string name) =>
            game?.GetType(name, false) ?? AccessTools.TypeByName(name);
    }
}
