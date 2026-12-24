using System;
using System.Collections.Generic;
using System.Linq;
using DeSwitcher.Runtime;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeSwitcher.Modes
{
    internal static class HeldPrefabs
    {
        private static readonly HashSet<GameObject> held = new HashSet<GameObject>();
        private static readonly HashSet<UnityEngine.Object> before = new HashSet<UnityEngine.Object>();
        private static readonly List<Component> parts = new List<Component>();
        private static bool watching;

        public static IEnumerable<GameObject> All => held.Where(p => p != null);

        public static void Watch()
        {
            if (watching)
                return;
            watching = true;
            SceneManager.sceneUnloaded += scene => Hold();
        }

        public static void Hold()
        {
            try
            {
                held.RemoveWhere(p => p == null);
                int known = held.Count;
                foreach (var thing in Resources.FindObjectsOfTypeAll<GameObject>())
                    if (thing.GetInstanceID() > 0 && !held.Contains(thing) && !thing.scene.IsValid() && Touched(thing))
                        held.Add(thing);
                if (held.Count > known)
                    Log.Info("Game objects with scripts of mods kept in memory: " + held.Count);
            }
            catch (Exception e)
            {
                Log.Warn("Game objects with scripts of mods not checked: " + e.Message);
            }
        }

        public static void BeforeMods()
        {
            before.Clear();
            foreach (var prefab in All)
                before.UnionWith(Added(prefab));
        }

        public static void AfterMods(IEnumerable<GameObject> catalog)
        {
            Hold();
            if (before.Count == 0)
                return;
            var items = new HashSet<GameObject>(catalog);
            foreach (var prefab in All.Where(p => !items.Contains(p.transform.root.gameObject)).ToList())
            {
                var added = Added(prefab);
                var fresh = new HashSet<string>(added.Where(a => !before.Contains(a)).Select(Kind));
                foreach (var old in added.Where(a => before.Contains(a) && fresh.Contains(Kind(a))))
                    UnityEngine.Object.DestroyImmediate(old, true);
            }
            before.Clear();
        }

        private static bool Touched(GameObject prefab)
        {
            prefab.GetComponents(parts);
            bool found = false;
            foreach (var part in parts)
                found |= part != null && part.GetInstanceID() < 0;
            parts.Clear();
            var place = prefab.transform;
            for (int i = 0; i < place.childCount && !found; i++)
                found = place.GetChild(i).gameObject.GetInstanceID() < 0;
            return found;
        }

        private static string Kind(UnityEngine.Object thing) => thing is GameObject ? "child " + thing.name : thing.GetType().AssemblyQualifiedName;

        private static List<UnityEngine.Object> Added(GameObject prefab)
        {
            var found = new List<UnityEngine.Object>();
            prefab.GetComponents(parts);
            foreach (var part in parts)
                if (part != null && part.GetInstanceID() < 0)
                    found.Add(part);
            parts.Clear();
            var place = prefab.transform;
            for (int i = 0; i < place.childCount; i++)
                if (place.GetChild(i).gameObject.GetInstanceID() < 0)
                    found.Add(place.GetChild(i).gameObject);
            return found;
        }
    }
}
