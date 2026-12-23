using System;

namespace DeSwitcher.Core
{
    public static class PeFile
    {
        public static bool Whole(byte[] data)
        {
            if (data == null || data.Length < 0x40 || data[0] != 'M' || data[1] != 'Z')
                return false;
            int header = BitConverter.ToInt32(data, 0x3C);
            if (header < 0x40 || header > data.Length - 24 || data[header] != 'P' || data[header + 1] != 'E')
                return false;
            int sections = BitConverter.ToUInt16(data, header + 6);
            int table = header + 24 + BitConverter.ToUInt16(data, header + 20);
            if (sections == 0 || table + sections * 40L > data.Length)
                return false;
            for (int i = 0; i < sections; i++)
            {
                long size = BitConverter.ToUInt32(data, table + i * 40 + 16);
                long start = BitConverter.ToUInt32(data, table + i * 40 + 20);
                if (start + size > data.Length)
                    return false;
            }
            return true;
        }
    }
}
