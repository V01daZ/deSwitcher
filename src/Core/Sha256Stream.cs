using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace DeSwitcher.Core
{
    public sealed class Sha256Stream : IDisposable
    {
        private static readonly IntPtr Provider = OpenProvider();
        private readonly byte[] buffer = new byte[256 * 1024];
        private IntPtr native;
        private SHA256 managed;

        public Sha256Stream(bool allowNative = true)
        {
            if (allowNative && Provider != IntPtr.Zero
                && BCryptCreateHash(Provider, out native, IntPtr.Zero, 0, IntPtr.Zero, 0, 0) == 0)
                return;
            native = IntPtr.Zero;
            managed = SHA256.Create();
        }

        public static bool NativeAvailable => Provider != IntPtr.Zero;

        public void Append(byte[] data) => Append(data, data.Length);

        public void Append(byte[] data, int count)
        {
            if (count == 0)
                return;
            if (managed != null)
                managed.TransformBlock(data, 0, count, null, 0);
            else if (BCryptHashData(native, data, count, 0) != 0)
                throw new CryptographicException("BCryptHashData");
        }

        public long AppendFile(Stream stream)
        {
            long total = 0;
            int read;
            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                Append(buffer, read);
                total += read;
            }
            return total;
        }

        public byte[] Finish()
        {
            if (managed != null)
            {
                managed.TransformFinalBlock(new byte[0], 0, 0);
                return managed.Hash;
            }
            var hash = new byte[32];
            if (BCryptFinishHash(native, hash, hash.Length, 0) != 0)
                throw new CryptographicException("BCryptFinishHash");
            return hash;
        }

        public void Dispose()
        {
            if (native != IntPtr.Zero)
                BCryptDestroyHash(native);
            native = IntPtr.Zero;
            managed?.Dispose();
            managed = null;
        }

        private static IntPtr OpenProvider()
        {
            try
            {
                return BCryptOpenAlgorithmProvider(out var handle, "SHA256", null, 0) == 0 ? handle : IntPtr.Zero;
            }
            catch
            {
                return IntPtr.Zero;
            }
        }

        [DllImport("bcrypt.dll", CharSet = CharSet.Unicode)]
        private static extern int BCryptOpenAlgorithmProvider(out IntPtr algorithm, string id, string implementation, int flags);

        [DllImport("bcrypt.dll")]
        private static extern int BCryptCreateHash(IntPtr algorithm, out IntPtr hash, IntPtr hashObject, int hashObjectSize, IntPtr secret, int secretSize, int flags);

        [DllImport("bcrypt.dll")]
        private static extern int BCryptHashData(IntPtr hash, byte[] input, int size, int flags);

        [DllImport("bcrypt.dll")]
        private static extern int BCryptFinishHash(IntPtr hash, byte[] output, int size, int flags);

        [DllImport("bcrypt.dll")]
        private static extern int BCryptDestroyHash(IntPtr hash);
    }
}
