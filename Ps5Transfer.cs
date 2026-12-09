using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace LeonidaLauncher;

internal delegate Task<byte[]> KeyOracle(byte[] client, byte[] server, CancellationToken cancel);

internal sealed record Ps5Console(string Host, string HostId, string Firmware, string Name);

// PS5 Data Transfer: discovery (UDP 1006), the one-time pairing where the PC appears as a PS5 in Data Transfer
// (TCP 1004), and the download of a save from the PS5 (TCP 1004-1005). Ported from GarlicTransfer v0.3.7's
// poc/dt_discovery.py, dt_pair.py, dt_download.py and dt_backend.py as Save Garage v1.55.0 ships them (GPL-3.0).
internal static class Ps5Transfer
{
    public const int DiscoveryPort = 1006, CommandPort = 1004, DataPort = 1005;
    private const string PairingName = "GTA VI Launcher";
    private const string PairingHostId = "020000000001";
    private static readonly byte[] Srch = Encoding.ASCII.GetBytes("SRCH * HTTP/1.1\ndevice-discovery-protocol-version:00030000\n");
    private static readonly byte[] Launch4 = Encoding.ASCII.GetBytes("LAUNCH4 * HTTP/1.1\ndevice-discovery-protocol-version:00030000\n");
    private static readonly byte[] CapturedBody = Convert.FromHexString(
        "c6e469cc8242a4e1c3dbdaf6e206d6c67bab7d471e62dc60cae6b9596a783b7e5c843cc6d72700002c01000002000000" +
        "82020000010000006e7000000000000000000000000000000000000007006013" + "0100000007006013");
    public static readonly string[] GtaTitles = ["PPSA01547", "PPSA38500", "PPSA29660"];
    private static readonly Regex SaveFile = new(@"^sdimg_(SAVEDATASARC[0-9]{4}|sce_sdmemory)$");

    // ------------------------------------------------------------ discovery
    private static Dictionary<string, string> Fields(byte[] response)
    {
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in Encoding.ASCII.GetString(response).Split('\n'))
        {
            int colon = line.IndexOf(':');
            if (colon > 0) fields[line[..colon].Trim()] = line[(colon + 1)..].Trim();
        }
        return fields;
    }

    private static Ps5Console? Parse(byte[] response, IPAddress from)
    {
        if (!Encoding.ASCII.GetString(response).StartsWith("HTTP/1.1 ", StringComparison.Ordinal)) return null;
        var f = Fields(response);
        if (!f.TryGetValue("host-id", out var id) || !Regex.IsMatch(id, "^[0-9A-Fa-f]{12}$") ||
            !f.TryGetValue("system-version", out var fw) || !Regex.IsMatch(fw, "^[0-9A-Fa-f]{8}$")) return null;
        if (f.TryGetValue("host-type", out var type) && !type.Equals("PS5", StringComparison.OrdinalIgnoreCase)) return null;
        return new Ps5Console(from.ToString(), id.ToUpperInvariant(), fw.ToUpperInvariant(), f.GetValueOrDefault("host-name", "PS5"));
    }

    // Searches the local network (or only `host` when given) for PS5 consoles.
    public static async Task<List<Ps5Console>> Discover(string? host, TimeSpan timeout, CancellationToken cancel)
    {
        var targets = new List<IPEndPoint>();
        if (host is not null) targets.Add(new IPEndPoint(IPAddress.Parse(host), DiscoveryPort));
        else
        {
            targets.Add(new IPEndPoint(IPAddress.Broadcast, DiscoveryPort));
            foreach (var nic in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                foreach (var ip in nic.GetIPProperties().UnicastAddresses)
                {
                    if (ip.Address.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(ip.Address) || ip.IPv4Mask is null) continue;
                    byte[] a = ip.Address.GetAddressBytes(), m = ip.IPv4Mask.GetAddressBytes();
                    targets.Add(new IPEndPoint(new IPAddress(a.Select((b, i) => (byte)(b | ~m[i])).ToArray()), DiscoveryPort));
                }
            }
        }
        using var udp = new UdpClient(AddressFamily.InterNetwork) { EnableBroadcast = true };
        const int SioUdpConnReset = -1744830452;
        try { udp.Client.IOControl(SioUdpConnReset, [0, 0, 0, 0], null); } catch (SocketException) { } catch (PlatformNotSupportedException) { }
        foreach (var target in targets.Distinct())
            try { await udp.SendAsync(Srch, target, cancel); } catch (SocketException) { }
        var found = new Dictionary<string, Ps5Console>();
        using var window = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        window.CancelAfter(timeout);
        try
        {
            while (true)
            {
                UdpReceiveResult r;
                try { r = await udp.ReceiveAsync(window.Token); }
                catch (SocketException) { continue; }
                if (Parse(r.Buffer, r.RemoteEndPoint.Address) is { } c) found[c.Host] = c;
            }
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { }
        return found.Values.ToList();
    }

    // ------------------------------------------------------------ the encrypted records
    private static async Task ReadExact(Stream s, Memory<byte> buffer, CancellationToken cancel)
    {
        int read = 0;
        while (read < buffer.Length)
        {
            int n = await s.ReadAsync(buffer[read..], cancel);
            if (n == 0) throw new EndOfStreamException("La PS5 a fermé la connexion.");
            read += n;
        }
    }

    private static byte[] Nonce(byte[] prefix, ulong sequence)
    {
        var nonce = new byte[12];
        prefix.CopyTo(nonce, 0);
        BinaryPrimitives.WriteUInt64LittleEndian(nonce.AsSpan(4), sequence);
        return nonce;
    }

    internal static async Task SendRecord(Stream s, byte[] key, byte[] noncePrefix, ulong sequence, ReadOnlyMemory<byte> plaintext, CancellationToken cancel)
    {
        int padCount = 16 - plaintext.Length % 16;
        byte[] padded = new byte[plaintext.Length + padCount];
        plaintext.CopyTo(padded);
        padded[^1] = (byte)padCount;
        byte[] record = new byte[24 + padded.Length + 16];
        BinaryPrimitives.WriteUInt64LittleEndian(record, 8);
        BinaryPrimitives.WriteUInt64LittleEndian(record.AsSpan(8), sequence);
        BinaryPrimitives.WriteUInt64LittleEndian(record.AsSpan(16), (ulong)padded.Length);
        using var gcm = new AesGcm(key, 16);
        gcm.Encrypt(Nonce(noncePrefix, sequence), padded, record.AsSpan(24, padded.Length), record.AsSpan(24 + padded.Length, 16), record.AsSpan(0, 24));
        await s.WriteAsync(record, cancel);
    }

    internal static async Task<byte[]> ReceiveRecord(Stream s, byte[] key, byte[] noncePrefix, ulong sequence, CancellationToken cancel)
    {
        byte[] header = new byte[24];
        await ReadExact(s, header, cancel);
        ulong version = BinaryPrimitives.ReadUInt64LittleEndian(header), wire = BinaryPrimitives.ReadUInt64LittleEndian(header.AsSpan(8));
        ulong size = BinaryPrimitives.ReadUInt64LittleEndian(header.AsSpan(16));
        if (version != 8 || wire != sequence || size > 0x400000 || size % 16 != 0 || size == 0) throw new InvalidDataException("Réponse de la PS5 invalide.");
        byte[] body = new byte[size + 16];
        await ReadExact(s, body, cancel);
        byte[] padded = new byte[size];
        using var gcm = new AesGcm(key, 16);
        try { gcm.Decrypt(Nonce(noncePrefix, sequence), body.AsSpan(0, (int)size), body.AsSpan((int)size), padded, header); }
        catch (AuthenticationTagMismatchException) { throw new InvalidDataException("Les données reçues de la PS5 sont corrompues."); }
        int count = padded[^1];
        if (count is < 1 or > 16) throw new InvalidDataException("Réponse de la PS5 invalide.");
        return padded[..^count];
    }

    internal static byte[] CommandHeader(byte cmd, ulong size, byte sub, ushort version)
    {
        var h = new byte[16];
        h[0] = cmd;
        h[1] = sub;
        BinaryPrimitives.WriteUInt16LittleEndian(h.AsSpan(2), version);
        BinaryPrimitives.WriteUInt64LittleEndian(h.AsSpan(8), size);
        return h;
    }

    // One encrypted Data Transfer channel from the PC to the PS5 (the PC plays the receiving PS5).
    internal sealed class Channel : IAsyncDisposable
    {
        private readonly TcpClient tcp;
        private readonly NetworkStream stream;
        private byte[] sendKey = [], receiveKey = [], sendNonce = [], receiveNonce = [];
        private ulong sendSequence = 1, receiveSequence;
        private byte sub = 1;
        private readonly ushort version;

        private Channel(TcpClient tcp, ushort version)
        {
            this.tcp = tcp;
            stream = tcp.GetStream();
            this.version = version;
        }

        public static async Task<Channel> Open(string host, int port, ushort version, KeyOracle oracle, CancellationToken cancel)
        {
            var tcp = new TcpClient(AddressFamily.InterNetwork) { NoDelay = true };
            try
            {
                using (var connect = CancellationTokenSource.CreateLinkedTokenSource(cancel))
                {
                    connect.CancelAfter(TimeSpan.FromSeconds(10));
                    try { await tcp.ConnectAsync(IPAddress.Parse(host), port, connect.Token); }
                    catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { throw new SocketException((int)SocketError.TimedOut); }
                }
                var channel = new Channel(tcp, version);
                byte[] client = RandomNumberGenerator.GetBytes(16);
                await channel.stream.WriteAsync(client.Concat(new byte[48]).ToArray(), cancel);
                byte[] frame = new byte[64];
                await channel.Timed(t => ReadExact(channel.stream, frame, t), 30, cancel);
                byte[] keys = await oracle(client, frame[..16], cancel);
                channel.sendKey = keys[..16];
                channel.receiveKey = keys[16..32];
                channel.sendNonce = keys[32..36];
                channel.receiveNonce = keys[36..40];
                await SendRecord(channel.stream, channel.sendKey, channel.sendNonce, 0, ReadOnlyMemory<byte>.Empty, cancel);
                return channel;
            }
            catch { tcp.Dispose(); throw; }
        }

        private async Task Timed(Func<CancellationToken, Task> work, int seconds, CancellationToken cancel)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            limit.CancelAfter(TimeSpan.FromSeconds(seconds));
            try { await work(limit.Token); }
            catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
            {
                throw new TimeoutException("La PS5 ne répond plus. Vérifie qu’elle est allumée et connectée au même réseau.");
            }
        }

        public async Task<byte> Request(byte cmd, byte[] body, CancellationToken cancel)
        {
            byte current = sub;
            sub = (byte)(sub + 1);
            await SendRecord(stream, sendKey, sendNonce, sendSequence++, CommandHeader(cmd, (ulong)body.Length, current, version), cancel);
            for (int offset = 0; offset < body.Length; offset += 0x200000)
                await SendRecord(stream, sendKey, sendNonce, sendSequence++, body.AsMemory(offset, Math.Min(0x200000, body.Length - offset)), cancel);
            return current;
        }

        public async Task<byte[]> Record(CancellationToken cancel, int seconds = 310)
        {
            byte[] record = [];
            await Timed(async t => record = await ReceiveRecord(stream, receiveKey, receiveNonce, receiveSequence, t), seconds, cancel);
            receiveSequence++;
            return record;
        }

        public async Task<byte[]> Body(ulong size, CancellationToken cancel)
        {
            if (size > 64 * 1024 * 1024) throw new InvalidDataException("Réponse de la PS5 trop grande.");
            var body = new MemoryStream();
            while ((ulong)body.Length < size)
            {
                byte[] chunk = await Record(cancel);
                if ((ulong)(body.Length + chunk.Length) > size) throw new InvalidDataException("Réponse de la PS5 invalide.");
                body.Write(chunk);
            }
            return body.ToArray();
        }

        public async Task<(uint Result, byte[] Body)> Response(byte cmd, byte sub, CancellationToken cancel, int seconds = 310)
        {
            byte[] h = await Record(cancel, seconds);
            if (h.Length != 16 || h[0] != cmd || h[1] != sub) throw new InvalidDataException("Réponse de la PS5 inattendue.");
            return (BinaryPrimitives.ReadUInt32LittleEndian(h.AsSpan(4)), await Body(BinaryPrimitives.ReadUInt64LittleEndian(h.AsSpan(8)), cancel));
        }

        public ValueTask DisposeAsync()
        {
            tcp.Dispose();
            return ValueTask.CompletedTask;
        }
    }

    // ------------------------------------------------------------ pairing: the PC appears as a PS5 in Data Transfer
    private static IPAddress LocalAddressFor(IPAddress ps5)
    {
        using var route = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        route.Connect(ps5, DiscoveryPort);
        var local = ((IPEndPoint)route.LocalEndPoint!).Address;
        return local.Equals(IPAddress.Any) ? throw new IOException("Aucune route réseau vers la PS5.") : local;
    }

    // Waits until the selected PS5 picks "GTA VI Launcher" in Data Transfer and returns the 32 bytes that identify its
    // PSN account in a power request (SHA-256 of the account ID). Nothing is answered on the encrypted channel.
    public static async Task<byte[]> Pair(Ps5Console console, KeyOracle oracle, Action<string> status, TimeSpan duration, CancellationToken cancel)
    {
        var ps5 = IPAddress.Parse(console.Host);
        var local = LocalAddressFor(ps5);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(duration);
        using var discovery = new UdpClient(AddressFamily.InterNetwork);
        discovery.Client.ExclusiveAddressUse = false;
        discovery.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        discovery.Client.Bind(new IPEndPoint(IPAddress.Any, DiscoveryPort));
        var listener = new TcpListener(local, CommandPort);
        listener.Start(1);
        try
        {
            status("Prêt. Sur la PS5, choisis « " + PairingName + " » dans Transfert de données.");
            var discoveryLoop = Task.Run(async () =>
            {
                while (!limit.IsCancellationRequested)
                {
                    UdpReceiveResult r;
                    try { r = await discovery.ReceiveAsync(limit.Token); }
                    catch (SocketException) { continue; }
                    if (!r.RemoteEndPoint.Address.Equals(ps5)) continue;
                    string command = Encoding.ASCII.GetString(r.Buffer).Split(' ', 2)[0];
                    string common = $"HTTP/1.1 200 Ok\nhost-id:{PairingHostId}\nhost-request-port:{CommandPort}\ndevice-discovery-protocol-version:00030010\n";
                    string? reply = command switch
                    {
                        "SRCH" => common + $"host-type:PS5\nhost-name:{PairingName}\nsystem-version:{console.Firmware}\n",
                        "LAUNCH4" => common + "host-network:0\nhost-address:" + Convert.ToHexString(local.MapToIPv6().GetAddressBytes()).ToLowerInvariant() + "\n",
                        _ => null
                    };
                    if (reply is not null) await discovery.SendAsync(Encoding.ASCII.GetBytes(reply), r.RemoteEndPoint, limit.Token);
                }
            }, limit.Token);
            while (true)
            {
                TcpClient client;
                try { client = await listener.AcceptTcpClientAsync(limit.Token); }
                catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
                {
                    throw new TimeoutException("La PS5 ne s’est pas connectée à temps. Recommence l’association.");
                }
                using (client)
                {
                    if (!((IPEndPoint)client.Client.RemoteEndPoint!).Address.Equals(ps5)) continue;
                    status("PS5 connectée. Lecture de la demande d’association…");
                    var s = client.GetStream();
                    byte[] server = RandomNumberGenerator.GetBytes(16);
                    await s.WriteAsync(server.Concat(new byte[48]).ToArray(), limit.Token);
                    byte[] frame = new byte[64];
                    await ReadExact(s, frame, limit.Token);
                    byte[] keys = await oracle(frame[..16], server, limit.Token);
                    byte[] key = keys[..16], nonce = keys[32..36];
                    if ((await ReceiveRecord(s, key, nonce, 0, limit.Token)).Length != 0) throw new InvalidDataException("Demande d’association invalide.");
                    byte[] header = await ReceiveRecord(s, key, nonce, 1, limit.Token);
                    if (header.Length != 16 || header[0] != 0x91 || BinaryPrimitives.ReadUInt64LittleEndian(header.AsSpan(8)) != 88)
                        throw new InvalidDataException("La PS5 n’a pas envoyé de demande de Transfert de données.");
                    var body = new List<byte>();
                    for (ulong sequence = 2; body.Count < 88; sequence++)
                    {
                        byte[] chunk = await ReceiveRecord(s, key, nonce, sequence, limit.Token);
                        if (chunk.Length == 0 || body.Count + chunk.Length > 88) throw new InvalidDataException("Demande d’association invalide.");
                        body.AddRange(chunk);
                    }
                    if (!Convert.ToHexString(body.GetRange(32, 6).ToArray()).Equals(console.HostId, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("La demande ne vient pas de la PS5 sélectionnée.");
                    return body.GetRange(0, 32).ToArray();
                }
            }
        }
        finally
        {
            limit.Cancel();
            listener.Stop();
        }
    }

    // ------------------------------------------------------------ the download
    internal sealed record Progress(string Message, bool NeedPower = false, long Received = 0, long Total = 0);

    private static ushort ProtocolVersion(string firmware) => Convert.ToUInt16(firmware[..2] + "0", 16);

    internal static byte[] PowerBody(Ps5Console console, byte[] prefix)
    {
        byte[] body = (byte[])CapturedBody.Clone();
        prefix.CopyTo(body, 0);
        Convert.FromHexString(console.HostId).CopyTo(body, 32);
        uint firmware = Convert.ToUInt32(console.Firmware, 16);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(44), 3);
        if (firmware >= 0x14220000) BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(48), 0x284);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(76), firmware);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(84), firmware);
        return body;
    }

    private static async Task Launch(Ps5Console console, CancellationToken cancel)
    {
        using var udp = new UdpClient(AddressFamily.InterNetwork);
        var target = new IPEndPoint(IPAddress.Parse(console.Host), DiscoveryPort);
        async Task<byte[]?> Ask(byte[] message)
        {
            await udp.SendAsync(message, target, cancel);
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            wait.CancelAfter(TimeSpan.FromSeconds(5));
            try { return (await udp.ReceiveAsync(wait.Token)).Buffer; }
            catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { return null; }
            catch (SocketException) { return null; }
        }
        byte[]? answer = await Ask(Srch);
        var found = answer is null ? null : Parse(answer, target.Address);
        if (found is null) throw new IOException("La PS5 ne répond pas. Allume-la et vérifie qu’elle est sur le même réseau que le PC.");
        if (!found.HostId.Equals(console.HostId, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Une autre PS5 répond à cette adresse. Refais l’association.");
        if (!found.Firmware.Equals(console.Firmware, StringComparison.OrdinalIgnoreCase))
            throw new Ps5PairingExpiredException();
        await Ask(Launch4);
    }

    // Downloads the GTA VI save images of the paired PSN account into output; returns their paths.
    public static async Task<List<string>> Download(Ps5Console console, byte[] prefix, KeyOracle oracle, string output,
        Action<Progress> report, CancellationToken cancel)
    {
        report(new("Connexion à la PS5…"));
        await Launch(console, cancel);
        ushort version = ProtocolVersion(console.Firmware);
        Channel? command = null, data = null;
        bool accepted = false, finished = false;
        try
        {
            command = await Channel.Open(console.Host, CommandPort, version, oracle, cancel);
            byte sub = await command.Request(0x91, PowerBody(console, prefix), cancel);
            var (result, _) = await command.Response(0x91, sub, cancel, 60);
            if (result == 33)
            {
                report(new("Appuie environ 1 seconde sur le bouton d’alimentation de la PS5, jusqu’au bip.", NeedPower: true));
                (result, _) = await command.Response(0x91, sub, cancel, 300);
            }
            if (result == 0x11) throw new Ps5PairingExpiredException();
            if (result != 0) throw new IOException($"La PS5 a refusé le Transfert de données (code 0x{result:x}).");
            accepted = true;

            report(new("Lecture de la liste des sauvegardes de la PS5…"));
            var deadline = DateTime.UtcNow.AddMinutes(2);
            while (true)
            {
                try { data = await Channel.Open(console.Host, DataPort, version, oracle, cancel); break; }
                catch (SocketException ex) when (ex.SocketErrorCode is SocketError.ConnectionRefused && DateTime.UtcNow < deadline) { await Task.Delay(2000, cancel); }
            }
            byte a0 = await data.Request(0xA0, BitConverter.GetBytes(11UL), cancel);
            var listDeadline = DateTime.UtcNow.AddMinutes(10);
            while (true)
            {
                var (r, _) = await data.Response(0xA0, a0, cancel);
                if (r == 0) break;
                if (r != 0x23 || DateTime.UtcNow > listDeadline) throw new IOException($"La PS5 n’a pas pu préparer la liste des sauvegardes (code 0x{r:x}).");
                await Task.Delay(500, cancel);
            }
            byte b2 = await data.Request(0xB2, [1, 0, 0, 0, 1, 0, 0, 0], cancel);
            var (mr, metadata) = await data.Response(0xB2, b2, cancel);
            if (mr != 0) throw new IOException($"La PS5 a refusé la liste des sauvegardes (code 0x{mr:x}).");
            Directory.CreateDirectory(output);
            string metadataFile = Path.Combine(output, "metadata.db");
            await File.WriteAllBytesAsync(metadataFile, metadata, cancel);
            var entry = Ps5Catalogue.ChooseSave(metadataFile, prefix);

            report(new("Téléchargement de la sauvegarde GTA VI…", Total: entry.Size));
            var files = await DownloadEntry(data, entry.Id, Path.Combine(output, "images"), report, entry.Size, cancel);
            if (files.Count == 0) throw new InvalidDataException("La PS5 n’a envoyé aucun fichier de sauvegarde GTA VI.");
            finished = true;
            return files;
        }
        finally
        {
            if (data is not null) await data.DisposeAsync();
            if (command is not null)
            {
                if (accepted)
                {
                    // End Data Transfer on the PS5 (it restarts), also after an error or a cancellation.
                    try
                    {
                        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                        byte d = await command.Request(0x94, new byte[8], end.Token);
                        await command.Response(0x94, d, end.Token, 15);
                    }
                    catch (Exception ex) when (ex is IOException or SocketException or InvalidDataException or OperationCanceledException or TimeoutException or ObjectDisposedException) { }
                }
                await command.DisposeAsync();
            }
            _ = finished;
        }
    }

    private static async Task<List<string>> DownloadEntry(Channel channel, long entryId, string output, Action<Progress> report, long total, CancellationToken cancel)
    {
        byte[] request = new byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(request, 2);
        BinaryPrimitives.WriteUInt32LittleEndian(request.AsSpan(4), (uint)entryId);
        byte sub = await channel.Request(0xB2, request, cancel);
        var (result, _) = await channel.Response(0xB2, sub, cancel);
        if (result != 0) throw new IOException($"La PS5 a refusé l’envoi de la sauvegarde (code 0x{result:x}).");
        Directory.CreateDirectory(output);
        var files = new List<string>();
        long received = 0, limit = 2L * 1024 * 1024 * 1024;
        var lastReport = DateTime.UtcNow;
        while (true)
        {
            byte[] header = await channel.Record(cancel);
            if (header.Length != 1304 || BinaryPrimitives.ReadUInt32LittleEndian(header) != 0x35504647 ||
                BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4)) != (uint)entryId)
                throw new InvalidDataException("La PS5 a envoyé un fichier inattendu.");
            if (header[274] != 0) break;
            int nul = Array.IndexOf(header, (byte)0, 276, 1024);
            string source = Encoding.UTF8.GetString(header, 276, (nul < 0 ? 1300 : nul) - 276);
            string name = source.Split('/').Last();
            ulong size = BinaryPrimitives.ReadUInt64LittleEndian(header.AsSpan(240));
            if (size > (ulong)(limit - received)) throw new InvalidDataException("La sauvegarde reçue dépasse 2 Go.");
            bool keep = SaveFile.IsMatch(name);
            string? target = keep ? Path.Combine(output, name) : null;
            if (target is not null && files.Contains(target)) throw new InvalidDataException("La PS5 a envoyé deux fois le même fichier.");
            using (Stream sink = target is null ? Stream.Null : new FileStream(target + ".part", FileMode.CreateNew, FileAccess.Write))
            {
                ulong remaining = size;
                while (remaining > 0)
                {
                    byte[] chunk = await channel.Record(cancel);
                    int n = (int)Math.Min((ulong)chunk.Length, remaining);
                    await sink.WriteAsync(chunk.AsMemory(0, n), cancel);
                    remaining -= (ulong)n;
                    received += n;
                    if (DateTime.UtcNow - lastReport > TimeSpan.FromMilliseconds(250))
                    {
                        lastReport = DateTime.UtcNow;
                        report(new("Téléchargement de la sauvegarde GTA VI…", Received: received, Total: total));
                    }
                }
            }
            if (target is null) continue;
            File.Move(target + ".part", target);
            files.Add(target);
        }
        return files;
    }
}

internal sealed class Ps5PairingExpiredException() : IOException("La PS5 ne reconnaît plus l’association (mise à jour système ou autre compte). Refais l’association.");
