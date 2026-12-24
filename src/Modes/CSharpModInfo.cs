using System;
using System.IO;
using DeSwitcher.Core;
using DeSwitcher.Runtime;
using Newtonsoft.Json.Linq;

namespace DeSwitcher.Modes
{
    public sealed class CSharpModInfo : IModInfo
    {
        public string Name { get; set; }
        public string Identifier { get; set; }
        public string[] Authors { get; set; }
        public string Summary { get; set; }
        public string Version { get; set; }
        public string GameVersion { get; set; }
        public string[] Tags { get; set; }
        public string[] Dependencies { get; set; }
        public string[] LoadBefore { get; set; }
        public string[] LoadAfter { get; set; }

        public string EntryPoint;
        public string AssemblyName;
        public string[] Scripts;
        public string Folder;
        public bool Active;
        public string WorkshopItem;
        public string ThumbnailPath;

        public static CSharpModInfo Read(string folder)
        {
            string file = Path.Combine(folder, "mod.json");
            if (!File.Exists(file))
                return null;
            JObject j;
            try
            {
                j = JObject.Parse(File.ReadAllText(file));
            }
            catch
            {
                return null;
            }
            string[] scripts = ModText.List(j["Scripts"]);
            if (scripts.Length == 0)
                return null;
            return new CSharpModInfo
            {
                Folder = folder,
                Name = ModText.Filled(j["Name"], new DirectoryInfo(folder).Name),
                Identifier = ModText.Of(j["UGCIdentity"]) ?? ModText.Filled(j["Name"], new DirectoryInfo(folder).Name),
                Authors = new[] { ModText.Of(j["Author"]) ?? "" },
                Summary = ModText.Of(j["Description"]) ?? "",
                Version = ModText.Filled(j["ModVersion"], "1.0"),
                GameVersion = ModText.Of(j["GameVersion"]) ?? "",
                Tags = ModText.List(j["Tags"]),
                Dependencies = new string[0],
                LoadBefore = new string[0],
                LoadAfter = new string[0],
                EntryPoint = ModText.Filled(j["EntryPoint"], "Mod.Mod"),
                AssemblyName = ModText.Filled(j["AssemblyName"], null),
                Scripts = scripts,
                Active = ModText.On(j["Active"]),
                ThumbnailPath = ModText.Filled(j["ThumbnailPath"], "thumb.png"),
            };
        }

        public void SaveActive() => SaveActive(Active);

        public void SaveActive(bool active)
        {
            string file = Path.Combine(Folder, "mod.json");
            try
            {
                var j = JObject.Parse(File.ReadAllText(file));
                j["Active"] = active;
                SafeFile.Write(file, j.ToString());
            }
            catch (Exception e)
            {
                Log.Warn("Choice for " + Name + " not saved: " + e.Message);
                ModReport.Say("не получилось запомнить выбор для " + Name + ": файл mod.json занят или закрыт для записи", "the choice for " + Name + " was not saved: mod.json is in use or write-protected");
            }
        }
    }
}
