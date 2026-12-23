using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace LeonidaLauncher;

internal sealed class QBitTorrent(Process process, HttpClient http, SafeFileHandle job, int connectionLimit) : IAsyncDisposable
{
    private bool connected;
    private string? activeTransfer;
    public bool StoppedCleanly { get; private set; }

    internal sealed record Transfer(
        [property: JsonPropertyName("state")] string State,
        [property: JsonPropertyName("save_path")] string SavePath,
        [property: JsonPropertyName("completed")] long Completed,
        [property: JsonPropertyName("amount_left")] long Left,
        [property: JsonPropertyName("progress")] double Progress,
        [property: JsonPropertyName("downloaded_session")] long Received,
        [property: JsonPropertyName("dlspeed")] long Speed,
        [property: JsonPropertyName("num_seeds")] int Seeds,
        [property: JsonPropertyName("num_leechs")] int Peers);

    public static async Task<QBitTorrent> Start(string profile, CancellationToken token,
        bool allowIncomingConnections = false, bool tcpOnly = false, int connectionLimit = Preferences.DefaultTorrentConnectionLimit)
    {
        string program = Extract();
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        string password = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 100000, HashAlgorithmName.SHA512, 64);
        string config = Path.Combine(profile, "qBittorrent", "config");
        Directory.CreateDirectory(config);
        string settings = Path.Combine(config, "qBittorrent.ini");
        const string portKey = @"Session\Port=";
        string peerPort = "";
        if (File.Exists(settings))
        {
            foreach (string line in await File.ReadAllLinesAsync(settings, token))
            {
                if (!line.StartsWith(portKey, StringComparison.Ordinal) ||
                    !ushort.TryParse(line.AsSpan(portKey.Length), out ushort value) || value < 1024) continue;
                peerPort = portKey + value;
                break;
            }
        }
        string stagedSettings = settings + ".new";
        await File.WriteAllTextAsync(stagedSettings, $"""
            [Meta]
            MigrationVersion=12
            [LegalNotice]
            Accepted=true
            [WebUI]
            Enabled=true
            Address=127.0.0.1
            Port={port}
            LocalHostAuth=true
            AuthSubnetWhitelistEnabled=false
            UseUPnP=false
            Password_PBKDF2="@ByteArray({Convert.ToBase64String(salt)}:{Convert.ToBase64String(hash)})"
            [Network]
            PortForwardingEnabled={(allowIncomingConnections ? "true" : "false")}
            [BitTorrent]
            Session\AddExtensionToIncompleteFiles=false
            Session\BTProtocol={(tcpOnly ? "TCP" : "Both")}
            Session\MaxConnectionsPerTorrent={connectionLimit.ToString(System.Globalization.CultureInfo.InvariantCulture)}
            Session\TempPathEnabled=false
            Session\RefreshInterval=500
            Session\SaveResumeDataInterval=1
            {peerPort}
            """, token);
        File.Move(stagedSettings, settings, overwrite: true);

        var start = new ProcessStartInfo(program) {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(program)!
        };
        foreach (string key in start.Environment.Keys.Where(key => key.StartsWith("QBT_", StringComparison.OrdinalIgnoreCase)).ToArray())
            start.Environment.Remove(key);
        start.ArgumentList.Add($"--profile={profile}");
        start.ArgumentList.Add($"--webui-port={port}");
        token.ThrowIfCancellationRequested();
        var job = CreateDownloadJob();
        Process child;
        try { child = Process.Start(start) ?? throw new IOException("Impossible de démarrer le moteur BitTorrent."); }
        catch { job.Dispose(); throw; }
        var api = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false }) {
            BaseAddress = new Uri($"http://127.0.0.1:{port}/api/v2/"), Timeout = TimeSpan.FromSeconds(4)
        };
        var engine = new QBitTorrent(child, api, job, connectionLimit);
        try
        {
            if (!AssignProcessToJobObject(job, child.SafeHandle)) throw new Win32Exception();
            var elapsed = Stopwatch.StartNew();
            while (elapsed.Elapsed < TimeSpan.FromSeconds(15) && !child.HasExited)
            {
                try
                {
                    using var credentials = Form(("username", "admin"), ("password", password));
                    using var login = await api.PostAsync("auth/login", credentials, token);
                    if (login.IsSuccessStatusCode && login.Headers.TryGetValues("Set-Cookie", out var cookies) &&
                        cookies.Any(cookie => cookie.StartsWith("QBT_SID_", StringComparison.Ordinal)))
                    {
                        engine.connected = true;
                        return engine;
                    }
                }
                catch (Exception ex) when (!token.IsCancellationRequested && ex is HttpRequestException or TaskCanceledException) { }
                await Task.Delay(150, token);
            }
            string detail = child.HasExited ? $" (code 0x{child.ExitCode:X8})" : "";
            throw new IOException($"Le moteur BitTorrent intégré n’a pas démarré{detail}.");
        }
        catch
        {
            await engine.DisposeAsync();
            throw;
        }
    }

    private static string Extract()
    {
        using Stream zip = Assembly.GetExecutingAssembly().GetManifestResourceStream("qbittorrent-nox.zip") ??
            throw new InvalidOperationException("Moteur BitTorrent absent de cette version du lanceur.");
        string checksum = Convert.ToHexString(SHA256.HashData(zip));
        string root = Path.Combine(LauncherFiles.Root, "torrent-engines");
        string bin = Path.Combine(root, checksum);
        const string exe = "qbittorrent-nox.exe";
        string program = Path.Combine(bin, exe);
        if (File.Exists(program)) return program;
        Directory.CreateDirectory(root);
        string staged = Path.Combine(root, Guid.NewGuid().ToString("N"));
        try
        {
            zip.Position = 0;
            using var archive = new ZipArchive(zip, ZipArchiveMode.Read);
            archive.ExtractToDirectory(staged);
            if (!File.Exists(Path.Combine(staged, exe)))
                throw new InvalidDataException("Le paquet du moteur BitTorrent est incomplet.");
            try { Directory.Move(staged, bin); }
            catch (IOException) when (File.Exists(program)) { }
        }
        finally { if (Directory.Exists(staged)) Directory.Delete(staged, true); }
        return program;
    }

    public async Task<byte[]> GetMetadata(string magnet, CancellationToken token)
    {
        using var source = Form(("source", magnet));
        using var request = await http.PostAsync("torrents/fetchMetadata", source, token);
        request.EnsureSuccessStatusCode();
        string path = "torrents/saveMetadata?source=" + Uri.EscapeDataString(magnet);
        while (true)
        {
            using var response = await http.GetAsync(path, token);
            if (response.IsSuccessStatusCode) return await response.Content.ReadAsByteArrayAsync(token);
            if (response.StatusCode != HttpStatusCode.Conflict) response.EnsureSuccessStatusCode();
            await Task.Delay(500, token);
        }
    }

    public async Task Add(string hash, string metadata, string files, CancellationToken token)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(await File.ReadAllBytesAsync(metadata, token)), "torrents", "source.torrent");
        form.Add(new StringContent(files), "savepath");
        form.Add(new StringContent("NoSubfolder"), "contentLayout");
        form.Add(new StringContent("true"), "stopped");
        form.Add(new StringContent("false"), "autoTMM");
        form.Add(new StringContent("false"), "useDownloadPath");
        using var response = await http.PostAsync("torrents/add", form, token);
        response.EnsureSuccessStatusCode();
        using var result = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        if (!result.RootElement.GetProperty("added_torrent_ids").EnumerateArray().Any(id => id.GetString() == hash))
            throw new InvalidDataException("Le moteur BitTorrent n’a pas reconnu le torrent attendu.");
    }

    public async Task<Transfer?> GetTransfer(string hash, CancellationToken token)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                byte[] data = await http.GetByteArrayAsync("torrents/info?hashes=" + hash, token);
                return JsonSerializer.Deserialize<Transfer[]>(data)?.SingleOrDefault();
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested && attempt < 2 && !process.HasExited)
            {
                // A busy disk can delay the local API; retry this read without interrupting the transfer.
                await Task.Delay(250, token);
            }
        }
    }

    public async Task<Transfer> WaitForTransfer(string hash, CancellationToken token)
    {
        var elapsed = Stopwatch.StartNew();
        do
        {
            if (await GetTransfer(hash, token) is { } transfer) return transfer;
            await Task.Delay(100, token);
        } while (elapsed.Elapsed < TimeSpan.FromSeconds(10));
        throw new IOException("Le téléchargement torrent n’a pas démarré.");
    }

    public async Task<List<(string Path, long Length)>> GetFiles(string hash, CancellationToken token)
    {
        using var data = JsonDocument.Parse(await http.GetByteArrayAsync("torrents/files?hash=" + hash, token));
        return data.RootElement.EnumerateArray()
            .Select(file => (file.GetProperty("name").GetString()!, file.GetProperty("size").GetInt64())).ToList();
    }

    public async Task StartTransfer(string hash, CancellationToken token)
    {
        using var properties = JsonDocument.Parse(await http.GetByteArrayAsync("torrents/properties?hash=" + hash, token));
        if (properties.RootElement.GetProperty("nb_connections_limit").GetInt32() != connectionLimit)
        {
            // Resume data retains its own limit. qBittorrent only updates it when the session limit changes.
            await SetConnectionLimit(connectionLimit == 100 ? 200 : 100, token);
            await SetConnectionLimit(connectionLimit, token);
        }
        activeTransfer = hash;
        using var transfer = Form(("hashes", hash));
        using var response = await http.PostAsync("torrents/start", transfer, token);
        response.EnsureSuccessStatusCode();
    }

    public async Task Recheck(string hash, CancellationToken token)
    {
        activeTransfer = hash;
        using var transfer = Form(("hashes", hash));
        using var response = await http.PostAsync("torrents/recheck", transfer, token);
        response.EnsureSuccessStatusCode();
    }

    private async Task SetConnectionLimit(int limit, CancellationToken token)
    {
        using var preference = Form(("json", JsonSerializer.Serialize(new { max_connec_per_torrent = limit })));
        using var response = await http.PostAsync("app/setPreferences", preference, token);
        response.EnsureSuccessStatusCode();
    }

    public async ValueTask DisposeAsync()
    {
        using (process)
        using (http)
        using (job)
        {
            if (process.HasExited) return;
            if (connected)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                try
                {
                    if (activeTransfer is { } hash)
                    {
                        using var transfer = Form(("hashes", hash));
                        using var stopped = await http.PostAsync("torrents/stop", transfer, timeout.Token);
                        stopped.EnsureSuccessStatusCode();
                    }
                    using var shutdown = await http.PostAsync("app/shutdown", null, timeout.Token);
                    shutdown.EnsureSuccessStatusCode();
                    await process.WaitForExitAsync(timeout.Token);
                    StoppedCleanly = process.ExitCode == 0;
                    return;
                }
                catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException) { }
            }
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) when (process.HasExited) { }
            await process.WaitForExitAsync();
        }
    }

    private static FormUrlEncodedContent Form(params (string Name, string Value)[] fields) =>
        new(fields.Select(field => new KeyValuePair<string, string>(field.Name, field.Value)));

    private static SafeFileHandle CreateDownloadJob()
    {
        const uint killOnJobClose = 0x2000;
        const int extendedLimitInformation = 9;
        var handle = CreateJobObject(IntPtr.Zero, IntPtr.Zero);
        var limits = new JobLimits { LimitFlags = killOnJobClose };
        if (!handle.IsInvalid && SetInformationJobObject(handle, extendedLimitInformation, in limits, Marshal.SizeOf<JobLimits>()))
            return handle;
        var error = new Win32Exception();
        handle.Dispose();
        throw error;
    }

    // JOBOBJECT_EXTENDED_LIMIT_INFORMATION; the unused limits and counters stay zero.
    [StructLayout(LayoutKind.Sequential)]
    private struct JobLimits
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass, SchedulingClass;
        public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount;
        public ulong ReadTransferCount, WriteTransferCount, OtherTransferCount;
        public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateJobObjectW", SetLastError = true)]
    private static extern SafeFileHandle CreateJobObject(IntPtr securityAttributes, IntPtr name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(SafeFileHandle job, int informationClass, in JobLimits limits, int length);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);
}
