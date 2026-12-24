using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;

namespace LeonidaLauncher;

internal static class UpdateDelta
{
    // SLD1: source SHA-256, then (source offset or -1 for literal, length) and literal data.
    internal static void Apply(string source, string patch, string destination, long size, string digest, CancellationToken token)
    {
        using var original = File.OpenRead(source);
        using var input = new BinaryReader(File.OpenRead(patch));
        if (input.ReadUInt32() != 0x31444c53 ||
            !CryptographicOperations.FixedTimeEquals(input.ReadBytes(32), SHA256.HashData(original)))
            throw new InvalidDataException("La version locale diffère de la version de référence.");
        using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[131072];
        int commands = 0;
        while (output.Position < size)
        {
            int offset = input.ReadInt32(), length = input.ReadInt32();
            if (++commands > 262144 || offset < -1 || length <= 0 || length > size-output.Position ||
                (offset >= 0 && length > original.Length-offset)) throw new InvalidDataException();
            if (offset >= 0) original.Position = offset;
            Stream from = offset < 0 ? input.BaseStream : original;
            while (length > 0)
            {
                token.ThrowIfCancellationRequested();
                int n = Math.Min(buffer.Length, length);
                from.ReadExactly(buffer,0,n);
                output.Write(buffer,0,n);
                hash.AppendData(buffer,0,n);
                length -= n;
            }
        }
        if (input.BaseStream.Position != input.BaseStream.Length ||
            !Convert.ToHexString(hash.GetHashAndReset()).Equals(digest,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("La mise à jour reconstruite ne correspond pas à la release.");
    }
}
