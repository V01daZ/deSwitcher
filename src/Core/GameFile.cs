using System;
using System.IO;
using System.Linq;
using Mono.Cecil;

namespace DeSwitcher.Core
{
    public static class GameFile
    {
        private const string Boot = "deSwitcher.Boot";
        private static readonly string[] ForeignPatchers = { "FastComp", "DeswitchCredit", "PpgModRuntimeBridge" };

        public static string Clean(string dll)
        {
            try
            {
                string own = dll + ".deswitcher.bak", foreign = dll + ".safemode.bak";
                if (File.Exists(own) && Refers(File.ReadAllBytes(dll), Boot))
                    return own;
                if (File.Exists(foreign) && IsForeign(File.ReadAllBytes(dll)) && !IsForeign(File.ReadAllBytes(foreign)))
                    return foreign;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is BadImageFormatException)
            {
            }
            return dll;
        }

        public static string Shim(string game, string shim, string folder)
        {
            try
            {
                using (var resolver = new DefaultAssemblyResolver())
                using (var module = ModuleDefinition.ReadModule(new MemoryStream(File.ReadAllBytes(shim)), new ReaderParameters { AssemblyResolver = resolver }))
                using (var own = ModuleDefinition.ReadModule(new MemoryStream(File.ReadAllBytes(game))))
                {
                    var twins = module.Types.Where(t => t.IsPublic && own.GetType(t.FullName) != null).ToList();
                    if (twins.Count == 0)
                        return shim;
                    resolver.AddSearchDirectory(Path.GetDirectoryName(game));
                    foreach (var twin in twins)
                        module.Types.Remove(twin);
                    Directory.CreateDirectory(folder);
                    string file = Path.Combine(folder, Path.GetFileName(shim));
                    module.Write(file);
                    return file;
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is BadImageFormatException)
            {
                return shim;
            }
        }

        public static bool IsForeign(byte[] dll) => Refers(dll, ForeignPatchers);

        private static bool Refers(byte[] dll, params string[] names)
        {
            using (var module = ModuleDefinition.ReadModule(new MemoryStream(dll)))
                return module.AssemblyReferences.Any(r => names.Contains(r.Name));
        }
    }
}
