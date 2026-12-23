using System;
using System.Collections.Generic;
using System.IO;
using DeSwitcher.Runtime;
using Newtonsoft.Json;

namespace DeSwitcher.Modes
{
    internal enum Dock
    {
        Default,
        Top,
        Bottom,
        Right,
        Window
    }

    internal sealed class Layout
    {
        public Dock Catalog = Dock.Default;
        public int Rows = 2;
        public float RightWidth = 636.9f;
        public float X = 40f, Y = 100f, Width = 1403.6f, Height = 1000f;
        public float Off = 600f, On = 600f;
        public bool HintShown;
        public Dictionary<string, string> Keys = new Dictionary<string, string>();

        private static Layout current;
        private static string File => Path.Combine(Bootstrap.HomeDir, "layout.json");

        public static Layout Current
        {
            get
            {
                if (current != null)
                    return current;
                try
                {
                    if (System.IO.File.Exists(File))
                        current = JsonConvert.DeserializeObject<Layout>(System.IO.File.ReadAllText(File));
                }
                catch (Exception e)
                {
                    Log.Warn("Layout not read: " + e.Message);
                }
                current = current ?? new Layout();
                current.Keys = current.Keys ?? new Dictionary<string, string>();
                return current;
            }
        }

        public static void Save()
        {
            try
            {
                System.IO.File.WriteAllText(File, JsonConvert.SerializeObject(Current, Formatting.Indented));
            }
            catch (Exception e)
            {
                Log.Warn("Layout not saved: " + e.Message);
            }
        }
    }
}
