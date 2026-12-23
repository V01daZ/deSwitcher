using System.IO;
using Newtonsoft.Json.Linq;

namespace DeSwitcher.Patcher.Logic
{
    public static class PanelLayout
    {
        public static void Reset(string file)
        {
            if (!File.Exists(file))
                return;
            JToken keys = null;
            try
            {
                keys = JObject.Parse(File.ReadAllText(file))["Keys"];
            }
            catch (Newtonsoft.Json.JsonException)
            {
            }
            var kept = new JObject { ["HintShown"] = true };
            if (keys is JObject)
                kept["Keys"] = keys;
            File.WriteAllText(file, kept.ToString());
        }
    }
}
