using System;
using System.IO;

namespace DeSwitcher.Core
{
    public static class GameBits
    {
        private const int X86 = 0x14c, X64 = 0x8664;

        public static bool Is32(string gameDir) => Machine(gameDir) == X86;

        public static bool Unfit(string gameDir, string dll)
        {
            int game = Machine(gameDir), file = Read(dll);
            return game != 0 && file != 0 && game != file;
        }

        private static int Machine(string gameDir)
        {
            int player = Read(Path.Combine(gameDir, "UnityPlayer.dll"));
            return player != 0 ? player : Read(Path.Combine(gameDir, "People Playground.exe"));
        }

        private static int Read(string file)
        {
            try
            {
                using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new BinaryReader(stream))
                {
                    if (stream.Length < 64 || reader.ReadUInt16() != 0x5A4D)
                        return 0;
                    stream.Position = 60;
                    int header = reader.ReadInt32();
                    if (header < 64 || header > stream.Length - 6)
                        return 0;
                    stream.Position = header;
                    if (reader.ReadInt32() != 0x4550)
                        return 0;
                    int machine = reader.ReadUInt16();
                    return machine == X86 || machine == X64 ? machine : 0;
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return 0;
            }
        }
    }
}
