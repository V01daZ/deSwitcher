using System;
using System.Linq;
using DeSwitcher.Runtime;
using UnityEngine;

namespace DeSwitcher.Modes
{
    internal static class GameStart
    {
        private const float Patience = 15f;
        private static bool ready;
        private static MapLoadStep step;
        private static float since = -1f;

        public static bool Ready
        {
            get
            {
                if (ready)
                    return true;
                if (since < 0f)
                    since = Time.unscaledTime;
                try
                {
                    ready = MapsKnown();
                }
                catch (Exception e)
                {
                    Log.Warn("Start of the game not followed: " + e.Message);
                    ready = true;
                }
                if (!ready && Time.unscaledTime - since > Patience)
                {
                    Log.Warn("The game did not register its maps in time, mods start without them");
                    ready = true;
                }
                return ready;
            }
        }

        private static bool MapsKnown()
        {
            if (!step)
                step = UnityEngine.Object.FindObjectOfType<MapLoadStep>();
            if (!step || step.RequestingLoad)
                return false;
            var known = MapRegistry.GetAllMaps().ToList();
            return step.BuiltInMaps == null || step.BuiltInMaps.All(m => !m || known.Contains(m));
        }
    }
}
