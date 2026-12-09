using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace LeonidaLauncher;

// Derived from Save Garage, copyright (C) 2026 NotHGM, with its additional terms (see licenses/).
// ASAV code is derived in part from gta6-ps5-to-victory, copyright (c) 2026 Noamb15 (MIT).
// GTA VI story saves in the game's ASAV container, PS5 (version 1) to Xbox/LARP (version 2).
// Ported from Save Garage v1.55.0 engine/xboxsave.py and engine/platforms.py (GPL-3.0; ASAV parts from
// gta6-ps5-to-victory by Noamb15, MIT). The ciphertext stays exactly as the game wrote it: only the version,
// the header checksum and the integrity trailer change, and both sides are decoded and compared.
internal static class SaveConvert
{
    public const int Hdr = 0x170;
    private const int Tag = 32;
    private const uint Seed = 0x4BF672ED;
    private const int OffClear = 0x18, OffTime = 0x20, OffTitle = 0x28, OffSlot = 0x128, OffList = 0x154;
    private const int OffChecksum = 0x160, OffEnd = 0x168;
    public const int Ps5 = 1, Xbox = 2;
    private const int MaxFile = 32 * 1024 * 1024, MaxJsav = 64 * 1024 * 1024;
    private const string BlobData = "Save Game Data", BlobHeader = "Save Game Header";
    private static readonly Regex SlotName = new("^SARC[0-9]{4}$");

    // The values that decrypt the game's saves are not part of this source. As gta6-ps5-to-victory and Save Garage do,
    // they are read (never run) from one reviewed commit of alfizari/GTA-6-Save-decrypt, checked by SHA-256, and must
    // match Save Garage's fingerprint of the values.
    public const string KeysUrl = "https://raw.githubusercontent.com/alfizari/GTA-6-Save-decrypt/ea3b8f4b83cd50c49c253016258994c5e912d7a9/gta6_save_tool.py";
    private const string KeysFileSha256 = "c3d68ab1112b276d2bb91ceab80ad757e29e5216860b111b9e23ed3574605be4";
    private const string KeysFingerprint = "b988fa760a79070220eefecbf274a5fc549f49d4d983a1d54cb6ac878ec09ebb";

    internal sealed record Keys(byte[] Key, byte[] Counter, uint[] Inner, uint[] Outer);

    internal sealed record Header(int Version, int Kind, int Mode, int Flags, int Clear, int Decoded, string Slot, int End, bool ChecksumOk);

    public static async Task<Keys> LoadKeys(string cacheFile, HttpClient http, CancellationToken cancel)
    {
        byte[]? data = null;
        try
        {
            data = File.ReadAllBytes(cacheFile);
            if (Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant() != KeysFileSha256) data = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        if (data is null)
        {
            try { data = await http.GetByteArrayAsync(KeysUrl, cancel); }
            catch (HttpRequestException) { throw new InvalidDataException("Impossible de télécharger les paramètres de conversion des sauvegardes. Vérifie la connexion Internet."); }
            if (data.Length > 256 * 1024 || Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant() != KeysFileSha256)
                throw new InvalidDataException("Les paramètres de conversion téléchargés ne correspondent pas à la version vérifiée.");
            Directory.CreateDirectory(Path.GetDirectoryName(cacheFile)!);
            string staged = cacheFile + $".{Guid.NewGuid():N}.tmp";
            File.WriteAllBytes(staged, data);
            File.Move(staged, cacheFile, true);
        }
        return ParseKeys(Encoding.UTF8.GetString(data));
    }

    public static Keys ParseKeys(string text)
    {
        static Match Need(Match m) => m.Success ? m : throw new InvalidDataException("Paramètres de conversion introuvables.");
        byte[] Hex(string name) => Convert.FromHexString(Need(Regex.Match(text, $@"^{name}\s*=\s*bytes\.fromhex\(\s*""([0-9a-fA-F]+)""\s*\)", RegexOptions.Multiline)).Groups[1].Value);
        uint[] Words(string name) => Regex.Matches(Need(Regex.Match(text, $@"^{name}\s*=\s*\(([^)]*)\)", RegexOptions.Multiline)).Groups[1].Value, @"0[xX]([0-9a-fA-F]{1,8})\b")
            .Select(m => Convert.ToUInt32(m.Groups[1].Value, 16)).ToArray();
        var keys = new Keys(Hex("SAVE_KEY"), Hex("INITIAL_COUNTER"), Words("INNER_STATE"), Words("OUTER_STATE"));
        if (keys.Key.Length != 32 || keys.Counter.Length != 16 || keys.Inner.Length != 8 || keys.Outer.Length != 8)
            throw new InvalidDataException("Paramètres de conversion invalides.");
        var fp = new List<byte>(Encoding.ASCII.GetBytes("save-garage xbox keys v1\0"));
        fp.AddRange(keys.Key);
        fp.AddRange(keys.Counter);
        foreach (uint w in keys.Inner.Concat(keys.Outer)) { var b = new byte[4]; BinaryPrimitives.WriteUInt32BigEndian(b, w); fp.AddRange(b); }
        if (Convert.ToHexString(SHA256.HashData(fp.ToArray())).ToLowerInvariant() != KeysFingerprint)
            throw new InvalidDataException("Les paramètres de conversion ne sont pas ceux du jeu.");
        return keys;
    }

    public static uint Joaat(ReadOnlySpan<byte> data, uint seed = Seed)
    {
        uint x = seed;
        foreach (byte c in data)
        {
            x = unchecked(x + (uint)(sbyte)c);
            x = unchecked(x + (x << 10));
            x ^= x >> 6;
        }
        x = unchecked(x + (x << 3));
        x ^= x >> 11;
        return unchecked(x + (x << 15));
    }

    private static uint HeaderChecksum(ReadOnlySpan<byte> raw)
    {
        byte[] h = raw[..Hdr].ToArray();
        h.AsSpan(OffChecksum, 4).Clear();
        return Joaat(h);
    }

    public static Header ParseHeader(ReadOnlySpan<byte> raw)
    {
        if (raw.Length < Hdr || !raw[..4].SequenceEqual("ASAV"u8)) throw new InvalidDataException("Ce fichier n’est pas une sauvegarde GTA VI.");
        var r = raw;
        int[] v = new int[0x170 / 4];
        for (int k = 0; k < v.Length; k++) v[k] = BinaryPrimitives.ReadInt32LittleEndian(r[(4 * k)..]);
        int I(int o) => v[o / 4];
        if (I(0x14) != Hdr) throw new InvalidDataException("En-tête de sauvegarde invalide.");
        var slotBytes = raw[OffSlot..0x150];
        int nul = slotBytes.IndexOf((byte)0);
        string slot = Encoding.ASCII.GetString(nul < 0 ? slotBytes : slotBytes[..nul]);
        return new Header(I(4), I(8), I(0xC), I(0x10), I(OffClear), I(0x1C), slot, I(OffEnd),
            BinaryPrimitives.ReadUInt32LittleEndian(raw[OffChecksum..]) == HeaderChecksum(raw));
    }

    private static void CheckStory(Header h, int rawLength)
    {
        if (h.Version is not (Ps5 or Xbox) || h.Kind != 1 || !SlotName.IsMatch(h.Slot) || h.Flags != 0x180 || h.Mode != 3)
            throw new InvalidDataException("Ce fichier n’est pas une sauvegarde d’histoire reconnue.");
        if (!h.ChecksumOk) throw new InvalidDataException("La somme de contrôle de la sauvegarde ne correspond pas.");
        if (h.End < Hdr + 16 + Tag || (h.End - Hdr - Tag) % 16 != 0 || h.End > rawLength ||
            !(Hdr < h.Clear && h.Clear <= h.End - Tag) || !(Hdr < h.Decoded && h.Decoded <= Hdr + MaxJsav))
            throw new InvalidDataException("La sauvegarde est tronquée ou son en-tête est invalide.");
    }

    // ------------------------------------------------------------ SHA-256 resumed from a given state (the trailer)
    private static readonly uint[] K256 =
    {
        0x428a2f98, 0x71374491, 0xb5c0fbcf, 0xe9b5dba5, 0x3956c25b, 0x59f111f1, 0x923f82a4, 0xab1c5ed5,
        0xd807aa98, 0x12835b01, 0x243185be, 0x550c7dc3, 0x72be5d74, 0x80deb1fe, 0x9bdc06a7, 0xc19bf174,
        0xe49b69c1, 0xefbe4786, 0x0fc19dc6, 0x240ca1cc, 0x2de92c6f, 0x4a7484aa, 0x5cb0a9dc, 0x76f988da,
        0x983e5152, 0xa831c66d, 0xb00327c8, 0xbf597fc7, 0xc6e00bf3, 0xd5a79147, 0x06ca6351, 0x14292967,
        0x27b70a85, 0x2e1b2138, 0x4d2c6dfc, 0x53380d13, 0x650a7354, 0x766a0abb, 0x81c2c92e, 0x92722c85,
        0xa2bfe8a1, 0xa81a664b, 0xc24b8b70, 0xc76c51a3, 0xd192e819, 0xd6990624, 0xf40e3585, 0x106aa070,
        0x19a4c116, 0x1e376c08, 0x2748774c, 0x34b0bcb5, 0x391c0cb3, 0x4ed8aa4a, 0x5b9cca4f, 0x682e6ff3,
        0x748f82ee, 0x78a5636f, 0x84c87814, 0x8cc70208, 0x90befffa, 0xa4506ceb, 0xbef9a3f7, 0xc67178f2,
    };

    private static uint R(uint x, int n) => (x >> n) | (x << (32 - n));

    private static void Blocks(uint[] s, ReadOnlySpan<byte> data)
    {
        Span<uint> w = stackalloc uint[64];
        for (int off = 0; off < data.Length; off += 64)
        {
            for (int i = 0; i < 16; i++) w[i] = BinaryPrimitives.ReadUInt32BigEndian(data[(off + 4 * i)..]);
            for (int i = 16; i < 64; i++)
                w[i] = unchecked(w[i - 16] + w[i - 7] + (R(w[i - 15], 7) ^ R(w[i - 15], 18) ^ (w[i - 15] >> 3)) + (R(w[i - 2], 17) ^ R(w[i - 2], 19) ^ (w[i - 2] >> 10)));
            uint a = s[0], b = s[1], c = s[2], d = s[3], e = s[4], f = s[5], g = s[6], h = s[7];
            for (int i = 0; i < 64; i++)
            {
                uint t1 = unchecked(h + (R(e, 6) ^ R(e, 11) ^ R(e, 25)) + (g ^ (e & (f ^ g))) + K256[i] + w[i]);
                uint t2 = unchecked((R(a, 2) ^ R(a, 13) ^ R(a, 22)) + ((a & b) | (c & (a | b))));
                h = g; g = f; f = e; e = unchecked(d + t1); d = c; c = b; b = a; a = unchecked(t1 + t2);
            }
            unchecked { s[0] += a; s[1] += b; s[2] += c; s[3] += d; s[4] += e; s[5] += f; s[6] += g; s[7] += h; }
        }
    }

    private static byte[] Sha256Resume(uint[] state, ReadOnlySpan<byte> message)
    {
        long total = 64 + message.Length;
        int pad = (int)((55 - total) % 64 + 64) % 64;
        byte[] padded = new byte[message.Length + 1 + pad + 8];
        message.CopyTo(padded);
        padded[message.Length] = 0x80;
        BinaryPrimitives.WriteUInt64BigEndian(padded.AsSpan(padded.Length - 8), unchecked((ulong)total * 8));
        uint[] s = (uint[])state.Clone();
        Blocks(s, padded);
        byte[] output = new byte[32];
        for (int i = 0; i < 8; i++) BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(4 * i), s[i]);
        return output;
    }

    private static byte[] SaveTag(Keys keys, ReadOnlySpan<byte> covered) => Sha256Resume(keys.Outer, Sha256Resume(keys.Inner, covered));

    private static byte[] CtrCrypt(Keys keys, ReadOnlySpan<byte> data)
    {
        using var aes = Aes.Create();
        aes.Key = keys.Key;
        byte[] counter = (byte[])keys.Counter.Clone();
        byte[] output = new byte[data.Length];
        byte[] block = new byte[16];
        for (int off = 0; off < data.Length; off += 16)
        {
            aes.EncryptEcb(counter, block, PaddingMode.None);
            int n = Math.Min(16, data.Length - off);
            for (int i = 0; i < n; i++) output[off + i] = (byte)(data[off + i] ^ block[i]);
            for (int i = 15; i >= 0 && ++counter[i] == 0; i--) { }
        }
        return output;
    }

    public static byte[] Lz4Decompress(ReadOnlySpan<byte> src, int limit)
    {
        var output = new List<byte>(Math.Min(limit, 16 * 1024 * 1024));
        int i = 0, n = src.Length;
        try
        {
            while (i < n)
            {
                int t = src[i++];
                int lit = t >> 4;
                if (lit == 15) { int b; do { b = src[i++]; lit += b; } while (b == 255); }
                if (i + lit > n || output.Count + lit > limit) throw new InvalidDataException("Bloc LZ4 invalide.");
                for (int k = 0; k < lit; k++) output.Add(src[i + k]);
                i += lit;
                if (i == n) break;
                int off = src[i] | (src[i + 1] << 8);
                i += 2;
                int m = t & 15;
                if (m == 15) { int b; do { b = src[i++]; m += b; } while (b == 255); }
                m += 4;
                if (off == 0 || off > output.Count || output.Count + m > limit) throw new InvalidDataException("Bloc LZ4 invalide.");
                int start = output.Count - off;
                for (int k = 0; k < m; k++) output.Add(output[start + k]);
            }
        }
        catch (IndexOutOfRangeException) { throw new InvalidDataException("Bloc LZ4 tronqué."); }
        return output.ToArray();
    }

    private static void CheckJsav(byte[] b)
    {
        if (b.Length < 16 || !b.AsSpan(0, 4).SequenceEqual("JSAV"u8)) throw new InvalidDataException("Le contenu de la sauvegarde n’est pas reconnu.");
        uint version = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(4));
        long count = (long)BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(8)) + BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(12));
        if (version != 3 || count is <= 0 or > 4096 || 16 + 20 * count > b.Length) throw new InvalidDataException("Le contenu de la sauvegarde est invalide.");
        for (int k = 0; k < count; k++)
        {
            uint off = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(16 + 20 * k + 12));
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(16 + 20 * k + 16));
            if (off < 16 + 20 * count || (long)off + size > b.Length) throw new InvalidDataException("Le contenu de la sauvegarde est invalide.");
        }
        if (b.AsSpan().IndexOf("{\"CodeSaveBlocks\":["u8) < 0) throw new InvalidDataException("Le contenu de la sauvegarde est invalide.");
    }

    public static (byte[] Jsav, Header Header) Decode(byte[] raw, Keys keys, bool checkTag = true)
    {
        if (raw.Length > MaxFile + 2 * 1024 * 1024) throw new InvalidDataException("La sauvegarde est trop grande.");
        var h = ParseHeader(raw);
        CheckStory(h, raw.Length);
        if (checkTag && !SaveTag(keys, raw.AsSpan(0, h.End - Tag)).AsSpan().SequenceEqual(raw.AsSpan(h.End - Tag, Tag)))
            throw new InvalidDataException("Le contrôle d’intégrité de la sauvegarde a échoué.");
        byte[] padded = CtrCrypt(keys, raw.AsSpan(Hdr, h.End - Tag - Hdr));
        int pad = padded[^1];
        if (pad is < 1 or > 16 || padded.AsSpan(padded.Length - pad).IndexOfAnyExcept((byte)pad) >= 0)
            throw new InvalidDataException("Le déchiffrement de la sauvegarde a échoué.");
        var comp = padded.AsSpan(0, padded.Length - pad);
        if (Hdr + comp.Length != h.Clear) throw new InvalidDataException("La taille de la sauvegarde ne correspond pas.");
        byte[] jsav = Lz4Decompress(comp, h.Decoded - Hdr);
        if (Hdr + jsav.Length != h.Decoded) throw new InvalidDataException("La taille de la sauvegarde ne correspond pas.");
        CheckJsav(jsav);
        return (jsav, h);
    }

    // The same story save for the other platform, 1 to 1, checked on both sides (and against expect when given).
    public static byte[] ToVersion(byte[] raw, Keys keys, int version, byte[]? expect = null)
    {
        var (before, h) = Decode(raw, keys);
        if (expect is not null && !before.AsSpan().SequenceEqual(expect)) throw new InvalidDataException("La sauvegarde déchiffrée ne correspond pas à son conteneur.");
        byte[] output = new byte[h.End];
        raw.AsSpan(0, h.End - Tag).CopyTo(output);
        BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(4), version);
        BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(OffChecksum), HeaderChecksum(output));
        SaveTag(keys, output.AsSpan(0, h.End - Tag)).CopyTo(output.AsSpan(h.End - Tag));
        var (after, ah) = Decode(output, keys);
        if (!after.AsSpan().SequenceEqual(before) || ah.Version != version) throw new InvalidDataException("La conversion de la sauvegarde n’a pas pu être vérifiée.");
        return output;
    }

    // The Xbox "Save Game Header" blob (296 bytes) made from an Xbox "Save Game Data" container.
    public static byte[] SaveGameHeader(byte[] data)
    {
        var h = ParseHeader(data);
        CheckStory(h, data.Length);
        if (h.Version != Xbox || data.Length != h.End) throw new InvalidDataException("Conteneur Xbox invalide.");
        byte[] b = new byte[0x128];
        BinaryPrimitives.WriteUInt32LittleEndian(b, 6);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(4), data.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(8), Joaat(data, 0));
        data.AsSpan(OffTime, 8).CopyTo(b.AsSpan(0x10));
        data.AsSpan(OffList, 4).CopyTo(b.AsSpan(0x18));
        data.AsSpan(OffClear, 8).CopyTo(b.AsSpan(0x1C));
        data.AsSpan(OffTitle, OffSlot - OffTitle).CopyTo(b.AsSpan(0x24));
        uint x = 0;
        foreach (var (lo, hi) in new[] { (0x10, 0x18), (0x24, 0x124), (0x18, 0x1C), (0x1C, 0x20), (0x20, 0x24), (0x08, 0x0C) })
            x = Joaat(b.AsSpan(lo, hi - lo), x);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0x0C), x);
        return b;
    }

    // The container inside a GarlicSaves chives.dat ("SLAYER1\0", version, then entries), or null.
    public static byte[]? UnwrapSlayer(byte[] b)
    {
        if (b.Length < 12 || !b.AsSpan(0, 8).SequenceEqual("SLAYER1\0"u8)) return null;
        long at = 12;
        while (at + 4 <= b.Length)
        {
            at += 4 + BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan((int)at));
            if (at + 8 > b.Length) return null;
            ulong size = BinaryPrimitives.ReadUInt64LittleEndian(b.AsSpan((int)at));
            at += 8;
            if (size > (ulong)(b.Length - at)) return null;
            if (b.AsSpan((int)at).StartsWith("ASAV"u8)) return b.AsSpan((int)at, (int)size).ToArray();
            at += (long)size;
        }
        return null;
    }

    public static string ContainerFolder(string name)
    {
        ulong hash = 0xcbf29ce484222325UL;
        var readable = new StringBuilder();
        foreach (byte value in Encoding.UTF8.GetBytes(name))
        {
            hash = unchecked((hash ^ value) * 0x100000001b3UL);
            char c = (char)value;
            readable.Append(char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c.ToString() : $"%{value:X2}");
        }
        string folder = readable.ToString();
        return $"{(folder.Length > 100 ? folder[..100] : folder)}~{hash:x16}";
    }

    private static byte[] Manifest(params string[] names)
    {
        var output = new List<byte>();
        foreach (string name in names)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(name);
            var length = new byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(length, bytes.Length);
            output.AddRange(length);
            output.AddRange(bytes);
        }
        return output.ToArray();
    }

    // Writes the slot's container folder (<slot>~<hash>/v1/{0,1,manifest}) under output, from an Xbox container.
    public static string WriteSlot(byte[] xbox, string output)
    {
        var h = ParseHeader(xbox);
        string dir = Path.Combine(output, ContainerFolder(h.Slot), "v1");
        if (Directory.Exists(Path.GetDirectoryName(dir))) throw new InvalidDataException($"La sauvegarde contient deux fois l’emplacement {h.Slot}.");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "0"), xbox);
        File.WriteAllBytes(Path.Combine(dir, "1"), SaveGameHeader(xbox));
        File.WriteAllBytes(Path.Combine(dir, "manifest"), Manifest(h.Slot, h.Slot, BlobData, BlobHeader));
        return h.Slot;
    }
}
