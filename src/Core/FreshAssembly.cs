using System;
using System.Collections.Generic;
using System.IO;
using Mono.Cecil;

namespace DeSwitcher.Core
{
    public static class FreshAssembly
    {
        public static string Name(byte[] data)
        {
            using (var asm = AssemblyDefinition.ReadAssembly(new MemoryStream(data)))
                return asm.Name.Name;
        }

        public static byte[] Rename(byte[] data, ICollection<string> taken, string referencesDir)
        {
            string name = Name(data);
            if (!taken.Contains(name))
                return data;
            int number = 2;
            while (taken.Contains(name + "-" + number))
                number++;
            using (var resolver = new DefaultAssemblyResolver())
            {
                if (referencesDir != null)
                    resolver.AddSearchDirectory(referencesDir);
                using (var asm = AssemblyDefinition.ReadAssembly(new MemoryStream(data), new ReaderParameters { AssemblyResolver = resolver }))
                using (var result = new MemoryStream())
                {
                    asm.Name.Name = name + "-" + number;
                    asm.MainModule.Mvid = Guid.NewGuid();
                    asm.Write(result);
                    return result.ToArray();
                }
            }
        }
    }
}
