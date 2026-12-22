using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;

namespace DeSwitcher.Patcher.Logic
{
    public sealed class ForeignPatch
    {
        public string Id;
        public string[] Files;
    }

    public static class ForeignPatches
    {
        public const string DirtyId = "Assembly-CSharp.dll";
        private const string OldBackup = "Assembly-CSharp.dll.safemode.bak";
        private static readonly string[] PatchAssemblies = { "FastComp", "DeswitchCredit", "PpgModRuntimeBridge" };

        public static List<ForeignPatch> Detect(string game)
        {
            string managed = GameLocator.ManagedDir(game);
            var found = new List<ForeignPatch>();

            AddIfAny(found, "old-ppgmodsrestore", managed, OldBackup, "FastComp.dll", "DeswitchCredit.dll");

            if (File.Exists(Path.Combine(managed, "PpgModRuntimeBridge.dll")))
                AddIfAny(found, "flizan", managed, "PpgModRuntimeBridge.dll", "README.md", "LICENSE");

            if (found.Count == 0 && MissingReferences(managed, Hook.OriginalGameDll(managed)).Count > 0)
                found.Add(new ForeignPatch { Id = DirtyId, Files = new string[0] });

            return found;
        }

        private static void AddIfAny(List<ForeignPatch> into, string id, string managed, params string[] names)
        {
            var present = new List<string>();
            foreach (string name in names)
                if (File.Exists(Path.Combine(managed, name)))
                    present.Add(name);
            if (present.Count > 0)
                into.Add(new ForeignPatch { Id = id, Files = present.ToArray() });
        }

        public static void Clean(string game, ForeignPatch patch)
        {
            string managed = GameLocator.ManagedDir(game);
            string dll = Path.Combine(managed, "Assembly-CSharp.dll");
            string backup = Path.Combine(managed, OldBackup);
            if (File.Exists(backup) && !Hook.IsApplied(managed) && IsForeignPatched(managed, dll) && !IsForeignPatched(managed, backup))
                File.Copy(backup, dll, true);

            if (IsForeignPatched(managed, Hook.OriginalGameDll(managed)))
                return;

            foreach (string name in patch.Files)
            {
                string path = Path.Combine(managed, name);
                if (File.Exists(path))
                    File.Delete(path);
            }
        }

        private static bool IsForeignPatched(string managed, string dll) =>
            References(dll).Any(r => PatchAssemblies.Contains(r)) || MissingReferences(managed, dll).Count > 0;

        public static List<string> MissingReferences(string managed, string dll) =>
            References(dll)
                .Where(r => !r.StartsWith("deSwitcher.", StringComparison.Ordinal) && !File.Exists(Path.Combine(managed, r + ".dll")))
                .ToList();

        private static List<string> References(string dll)
        {
            if (!File.Exists(dll))
                return new List<string>();
            using (var asm = AssemblyDefinition.ReadAssembly(dll))
                return asm.MainModule.AssemblyReferences.Select(r => r.Name).ToList();
        }
    }
}
