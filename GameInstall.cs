using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using MonoTorrent;

namespace LeonidaLauncher;

internal sealed record GameInstall(string Magnet, string ExecutableUrl, long ExecutableSize, string ExecutableSha256, Dictionary<string, long> Files)
{
    private const string FolderName = "Grand Theft Auto VI";
    private const string StagingSuffix = ".download";
    private const long DiskReserve = 512 * 1024 * 1024;
    private static readonly TimeSpan TorrentWaitLimit = TimeSpan.FromMinutes(5);
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(1) };

    public long Size => Files.Values.Sum();
    public sealed record Progress(long Bytes, double BytesPerSecond, string? Message = null, string? TorrentSources = null);

    public static GameInstall? Load()
    {
        using Stream? embedded = Assembly.GetExecutingAssembly().GetManifestResourceStream("game-install.json");
        if (embedded is null) return null;
        var install = JsonSerializer.Deserialize<GameInstall>(embedded);
        if (install is null || !MagnetLink.TryParse(install.Magnet, out var magnet) || magnet.InfoHashes.V1 is null ||
            !Uri.TryCreate(install.ExecutableUrl, UriKind.Absolute, out var url) ||
            url.Scheme != "https" || install.ExecutableSize <= 0 ||
            install.ExecutableSha256 is not { Length: 64 } || !install.ExecutableSha256.All(Uri.IsHexDigit) ||
            install.Files is null || !install.Files.TryGetValue(LauncherFiles.GameName, out long executableSize) ||
            executableSize != install.ExecutableSize || install.Files.Count < 2 ||
            install.Files.Any(file => file.Value < 0 || !IsRelativePath(file.Key)) ||
            install.Size == install.ExecutableSize ||
            install.Files.Keys.Distinct(StringComparer.OrdinalIgnoreCase).Count() != install.Files.Count)
            throw new InvalidDataException("La source torrent du jeu est invalide.");
        return install;
    }

    private static bool IsRelativePath(string path) => path.Split('/').All(part =>
        part.Length > 0 && !part.EndsWith('.') && !part.EndsWith(' ') &&
        part.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
        !Regex.IsMatch(part.Split('.')[0].TrimEnd(' '), @"^(CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|(?:COM|LPT)[1-9¹²³])$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));

    public string DefaultDestination()
    {
        var drives = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).ToArray();
        foreach (var candidate in drives.Select(d => Destination(Path.Combine(d.Name, "Jeux"))))
        {
            if (HasStagedDownload(candidate)) return candidate;
        }
        string? drive = drives
            .OrderByDescending(d => d.AvailableFreeSpace >= Size).ThenByDescending(d => d.AvailableFreeSpace)
            .FirstOrDefault()?.Name;
        return Destination(Path.Combine(drive ?? Path.GetPathRoot(LauncherFiles.Root)!, "Jeux"));
    }

    public static string Destination(string parent) => Path.Combine(parent, FolderName);

    public static string Staging(string destination) => NormalizeDestination(destination) + StagingSuffix;

    public static string NormalizeDestination(string path)
    {
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        string name = Path.GetFileName(full);
        return name.Length > StagingSuffix.Length && name.EndsWith(StagingSuffix, StringComparison.OrdinalIgnoreCase)
            ? full[..^StagingSuffix.Length] : full;
    }

    public static string DestinationFromSelection(string path)
    {
        string selected = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        string normalized = NormalizeDestination(selected);
        return !string.Equals(selected, normalized, StringComparison.OrdinalIgnoreCase) || HasStagedDownload(normalized) ||
            Path.GetFileName(normalized).Equals(FolderName, StringComparison.OrdinalIgnoreCase)
            ? normalized : Destination(normalized);
    }

    public static string RestoreDestination(string path)
    {
        // Earlier installers could save a destination nested inside the selected .download.
        for (var dir = new DirectoryInfo(path); dir is not null; dir = dir.Parent)
        {
            string normalized = NormalizeDestination(dir.FullName);
            if (normalized != dir.FullName && HasStagedDownload(normalized)) return normalized;
        }
        return NormalizeDestination(path);
    }

    public static bool HasStagedDownload(string destination)
    {
        if (!Path.IsPathFullyQualified(destination)) return false;
        string staging = Staging(destination);
        return Directory.Exists(staging) && (File.Exists(Path.Combine(staging, "source.sha256")) ||
            File.Exists(Path.Combine(staging, "cache", "source.torrent")) || Directory.Exists(Path.Combine(staging, "files")));
    }

    public long FreeSpace(string destination)
    {
        if (!Path.IsPathFullyQualified(destination)) throw new InvalidOperationException("Choisis un dossier sur un disque local.");
        string root = Path.GetPathRoot(destination)!;
        var drive = new DriveInfo(root);
        if (drive.DriveType is not (DriveType.Fixed or DriveType.Removable) || !drive.IsReady ||
            (drive.DriveFormat is "FAT32" or "FAT" && Files.Values.Max() > uint.MaxValue))
            throw new InvalidOperationException("Choisis un disque local prêt qui accepte les fichiers de plus de 4 Go.");
        return drive.AvailableFreeSpace;
    }

    public async Task<string> Download(string destination, IProgress<Progress> progress, CancellationToken token,
        bool allowIncomingConnections = false, bool tcpOnly = false, int connectionLimit = Preferences.DefaultTorrentConnectionLimit)
    {
        FreeSpace(destination);
        destination = NormalizeDestination(destination);
        using var wakeLock = DownloadWakeLock.Acquire();
        if (wakeLock is null) progress.Report(new(0, 0, "Windows n’a pas activé l’anti-veille. L’installation peut continuer."));
        try { return await DownloadCore(destination, progress, token, allowIncomingConnections, tcpOnly, connectionLimit); }
        catch (IOException ex) when ((ex.HResult & 0xffff) is 39 or 112)
        {
            throw new IOException("Le disque est plein. Libère de l’espace, puis clique sur Reprendre. Les fichiers déjà écrits sont conservés.", ex);
        }
    }

    private async Task<string> DownloadCore(string destination, IProgress<Progress> progress, CancellationToken token,
        bool allowIncomingConnections, bool tcpOnly, int connectionLimit)
    {
        string staging = Staging(destination);
        if (Directory.Exists(destination) || File.Exists(destination))
        {
            if (HasStagedDownload(destination) && Directory.Exists(destination) &&
                Files.All(file => HasSize(Path.Combine(destination, file.Key), file.Value)) &&
                await ValidExecutable(Path.Combine(destination, LauncherFiles.GameName), token))
                return destination; // Interrupted after the final rename, before the launcher's settings were saved.
            throw new InvalidOperationException("Ce dossier existe déjà. Choisis-le avec « J’ai déjà le jeu » ou change l’emplacement.");
        }
        string files = Path.Combine(staging, "files");
        string cache = Path.Combine(staging, "cache");
        string marker = Path.Combine(staging, "source.sha256");
        CheckDirectoryChain(staging);
        Directory.CreateDirectory(staging);
        byte[] identity = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(this));
        if (!File.Exists(marker))
        {
            var existing = EnumerateTree(staging).ToArray();
            if (existing.Length != 0 && !CanRecoverOwnership(staging, files, cache, existing))
                throw new InvalidOperationException("Ce dossier .download ne correspond pas au téléchargement du jeu. Aucun fichier n’a été remplacé.");
        }
        using (var ownership = new FileStream(marker, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            var entries = EnumerateTree(staging).ToArray();
            if (Directory.Exists(destination) || File.Exists(destination))
                throw new InvalidOperationException("Ce dossier existe déjà. Choisis-le avec « J’ai déjà le jeu » ou change l’emplacement.");
            bool newStage = entries.Length == 1;
            bool recognizable = !newStage && ownership.Length != identity.Length &&
                CanRecoverOwnership(staging, files, cache, entries);
            if (ownership.Length == 0 && newStage || recognizable)
            {
                ownership.SetLength(0);
                ownership.Write(identity);
                ownership.Flush(true);
            }
            else
            {
                var existing = new byte[identity.Length];
                if (ownership.Length != existing.Length || ownership.ReadAtLeast(existing, existing.Length, false) != existing.Length ||
                    !existing.AsSpan().SequenceEqual(identity))
                    throw new InvalidOperationException("Un autre téléchargement occupe cet emplacement. Choisis un autre dossier.");
            }

            var (gameFolder, torrent) = await DownloadTorrent(destination, files, cache, progress, token,
                allowIncomingConnections, tcpOnly, connectionLimit);
            progress.Report(new(Size - ExecutableSize, 0, "Vérification des fichiers du jeu…"));
            if (torrent.Files.Any(file => !HasSize(Path.Combine(files, file.Path), file.Length)))
                throw new InvalidDataException("Certains fichiers du torrent sont manquants ou incomplets.");

            await DownloadExecutableIfNeeded(Path.Combine(gameFolder, LauncherFiles.GameName),
                Path.Combine(cache, "game-executable.part"), token, progress);
            var installedFiles = EnumerateTree(gameFolder).OfType<FileInfo>()
                .Select(file => Path.GetRelativePath(gameFolder, file.FullName).Replace('\\', '/'));
            if (!Files.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(installedFiles))
                throw new InvalidDataException("Le dossier de téléchargement contient des fichiers inattendus.");
            token.ThrowIfCancellationRequested();
            Directory.Move(gameFolder, destination);
        }

        try
        {
            Directory.Delete(cache, true);
            if (Directory.Exists(files))
            {
                // After the move, only the torrent's enclosing directories can remain.
                var dir = new DirectoryInfo(files);
                var empty = dir.EnumerateDirectories("*", SearchOption.AllDirectories).OrderByDescending(entry => entry.FullName.Length);
                foreach (var child in empty) child.Delete();
                dir.Delete();
            }
            File.Delete(marker);
            Directory.Delete(staging);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return destination;
    }

    private bool CanRecoverOwnership(string staging, string files, string cache, FileSystemInfo[] entries)
    {
        string metadata = Path.Combine(cache, "source.torrent");
        if (!Torrent.TryLoad(metadata, out var torrent) || !MatchesMagnet(torrent, MagnetLink.Parse(Magnet)))
            return false;
        string prefix = GetTorrentPrefix(torrent);
        var known = torrent.Files.Select(file => Path.GetFullPath(Path.Combine(files, file.Path)))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        known.Add(Path.Combine(files, prefix, LauncherFiles.GameName));
        return entries.Where(entry => entry is FileInfo).All(file =>
            file.FullName.StartsWith(cache + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
            file.FullName.Equals(Path.Combine(staging, "source.sha256"), StringComparison.OrdinalIgnoreCase) ||
            known.Contains(file.FullName));
    }

    private async Task<(string Folder, Torrent Torrent)> DownloadTorrent(string destination, string files, string cache,
        IProgress<Progress> progress, CancellationToken token, bool allowIncomingConnections, bool tcpOnly, int connectionLimit)
    {
        var magnet = MagnetLink.Parse(Magnet);
        Directory.CreateDirectory(cache);
        string hash = magnet.InfoHashes.V1!.ToHex().ToLowerInvariant();
        string engineProfile = Path.Combine(cache, "qbittorrent-v2");
        string resume = Path.Combine(engineProfile, "qBittorrent", "data", "BT_backup", hash + ".fastresume");
        string checkpoint = Path.Combine(cache, "verified-resume.txt");
        bool trusted = MatchesCheckpoint(checkpoint, files, resume);
        File.Delete(checkpoint); // Once a run begins, only a clean shutdown may mark this snapshot verified.
        if (!trusted && Directory.Exists(engineProfile))
            Directory.Move(engineProfile, engineProfile + $"-secours-{Guid.NewGuid():N}");

        var engine = await QBitTorrent.Start(engineProfile, token, allowIncomingConnections, tcpOnly, connectionLimit);
        bool verified = false;
        try
        {
            string metadata = Path.Combine(cache, "source.torrent");
            Torrent torrent = await ReadTorrent(engine, magnet, metadata, progress, token);
            string gameFolder = Path.Combine(files, GetTorrentPrefix(torrent));
            bool hasPayload = Directory.Exists(files) && Directory.EnumerateFiles(files, "*", SearchOption.AllDirectories).Any();
            long remaining = ExecutableSize - Math.Min(ExecutableSize, Math.Max(AllocatedBytes(Path.Combine(gameFolder, LauncherFiles.GameName)),
                AllocatedBytes(Path.Combine(cache, "game-executable.part")))) +
                torrent.Files.Sum(file => Math.Max(0, file.Length - AllocatedBytes(Path.Combine(files, file.Path))));
            long free = FreeSpace(destination);
            if (remaining > 0 && free < remaining + DiskReserve)
                throw new InvalidOperationException($"Espace insuffisant : libère environ {FormatSize(remaining + DiskReserve - free)} de plus sur {Path.GetPathRoot(destination)}, puis clique sur Reprendre.");

            Directory.CreateDirectory(files);
            QBitTorrent.Transfer? transfer = await engine.GetTransfer(hash, token);
            bool added = transfer is null;
            if (transfer is null)
            {
                await engine.Add(hash, metadata, files, token);
                transfer = await engine.WaitForTransfer(hash, token);
            }
            var target = torrent.Files.Select(file => (Path: file.Path.Replace('\\', '/'), file.Length)).ToHashSet();
            var actual = await engine.GetFiles(hash, token);
            if (!string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(transfer.SavePath)), files, StringComparison.OrdinalIgnoreCase) ||
                actual.Count != target.Count || !target.SetEquals(actual))
                throw new InvalidDataException("Le dossier ou les chemins du téléchargement ne correspondent pas au manifeste du jeu.");

            if (hasPayload && (!trusted || added || transfer.State is "error" or "missingFiles"))
            {
                progress.Report(new(0, 0, "Vérification des fichiers déjà téléchargés…"));
                await engine.Recheck(hash, token);
                while (true)
                {
                    transfer = await engine.GetTransfer(hash, token) ?? throw new IOException("Le téléchargement torrent est introuvable.");
                    if (transfer.State is "error" or "missingFiles") throw TransferFailure(destination);
                    if (transfer.State is not ("checkingResumeData" or "checkingDL" or "checkingUP")) break;
                    progress.Report(new(0, 0, $"Vérification des fichiers existants : {Math.Clamp(transfer.Progress, 0, 1):P0}"));
                    await Task.Delay(500, token);
                }
            }
            verified = true;
            await engine.StartTransfer(hash, token);
            long torrentSize = Size - ExecutableSize;
            long lastReceived = -1;
            var noData = Stopwatch.StartNew();
            while (true)
            {
                transfer = await engine.GetTransfer(hash, token) ?? throw new IOException("Le téléchargement torrent est introuvable.");
                if (transfer.State is "error" or "missingFiles")
                {
                    verified = false;
                    throw TransferFailure(destination);
                }
                if (transfer.Completed == torrentSize && transfer.Left == 0 && transfer.State is "uploading" or "stalledUP" or "queuedUP" or "forcedUP" or "stoppedUP")
                    break;

                string? verification = transfer.State switch
                {
                    "checkingResumeData" => "Lecture de la progression enregistrée…",
                    "checkingDL" or "checkingUP" => $"Vérification des fichiers existants : {Math.Clamp(transfer.Progress, 0, 1):P0}",
                    "moving" => "Déplacement des fichiers…",
                    _ => null
                };
                if (verification is not null || transfer.Received != lastReceived) noData.Restart();
                lastReceived = transfer.Received;
                string sources = $"Sources connectées : {transfer.Seeds} · Autres pairs : {transfer.Peers}";
                string? message = verification ?? (transfer.Speed > 0 ? null : $"En attente de données… {sources}");
                if (noData.Elapsed >= TorrentWaitLimit)
                    throw new IOException($"Aucune donnée reçue depuis 5 minutes. {message}\nVérifie qu’une source partage le torrent, puis clique sur Reprendre.");
                progress.Report(new(Math.Clamp(transfer.Completed, 0, torrentSize), Math.Max(0, transfer.Speed), message, sources));
                await Task.Delay(500, token);
            }
            return (gameFolder, torrent);
        }
        finally
        {
            await engine.DisposeAsync();
            if (verified && engine.StoppedCleanly) SaveCheckpoint(checkpoint, files, resume);
        }
    }

    private async Task<Torrent> ReadTorrent(QBitTorrent engine, MagnetLink magnet, string metadata,
        IProgress<Progress> progress, CancellationToken token)
    {
        if (Torrent.TryLoad(metadata, out var cached) && MatchesMagnet(cached, magnet)) return cached;

        ReadOnlyMemory<byte> data;
        using Stream? bundled = Assembly.GetExecutingAssembly().GetManifestResourceStream("source.torrent");
        if (bundled is not null)
        {
            using var buffer = new MemoryStream();
            await bundled.CopyToAsync(buffer, token);
            data = buffer.ToArray();
        }
        else
        {
            progress.Report(new(0, 0, "Recherche de sources et des métadonnées du torrent…"));
            using var metadataTimeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            metadataTimeout.CancelAfter(TorrentWaitLimit);
            try { data = await engine.GetMetadata(Magnet, metadataTimeout.Token); }
            catch (OperationCanceledException) when (!token.IsCancellationRequested && metadataTimeout.IsCancellationRequested)
            {
                throw new IOException("Métadonnées BitTorrent introuvables après 5 minutes. Vérifie que le torrent est en partage, puis réessaie.");
            }
        }
        if (!Torrent.TryLoad(data.Span, out var loaded) || !MatchesMagnet(loaded, magnet))
            throw new InvalidDataException("Les métadonnées reçues ne correspondent pas au lien magnet.");
        string stagedMetadata = metadata + ".new";
        await File.WriteAllBytesAsync(stagedMetadata, data.ToArray(), token);
        File.Move(stagedMetadata, metadata, overwrite: true);
        return loaded;
    }

    private IOException TransferFailure(string destination) => new(FreeSpace(destination) < DiskReserve
        ? "Le disque est presque plein. Libère de l’espace, puis clique sur Reprendre."
        : "Le torrent a été interrompu. Vérifie l’accès au dossier et clique sur Reprendre pour vérifier les fichiers existants.");

    private static bool MatchesCheckpoint(string checkpoint, string files, string resume)
    {
        try { return File.Exists(checkpoint) && CheckpointValue(files, resume) is { } value && File.ReadAllText(checkpoint) == value; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    private static string? CheckpointValue(string files, string resume)
    {
        if (!File.Exists(resume)) return null;
        using var stream = File.OpenRead(resume);
        return $"{files}\n{Convert.ToHexString(SHA256.HashData(stream))}";
    }

    private static void SaveCheckpoint(string checkpoint, string files, string resume)
    {
        try
        {
            if (CheckpointValue(files, resume) is not { } value) return;
            string pending = checkpoint + ".new";
            using (var stream = new FileStream(pending, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(System.Text.Encoding.UTF8.GetBytes(value));
                stream.Flush(flushToDisk: true);
            }
            File.Move(pending, checkpoint, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static bool MatchesMagnet(Torrent torrent, MagnetLink magnet) =>
        (magnet.InfoHashes.V1 is null || torrent.InfoHashes.V1 == magnet.InfoHashes.V1) &&
        (magnet.InfoHashes.V2 is null || torrent.InfoHashes.V2 == magnet.InfoHashes.V2);

    private string GetTorrentPrefix(Torrent torrent)
    {
        var expected = new Dictionary<string, long>(Files, StringComparer.OrdinalIgnoreCase);
        expected.Remove(LauncherFiles.GameName);
        var paths = torrent.Files.Select(file => (Path: file.Path.Replace('\\', '/'), file.Length)).ToArray();
        if (paths.Length == expected.Count && paths.All(file => IsRelativePath(file.Path)))
        {
            // Some torrents contain an extra folder around the game files.
            string first = paths[0].Path;
            int prefixLength = 0;
            while (true)
            {
                string prefix = first[..prefixLength];
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (paths.All(file => file.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                    seen.Add(file.Path[prefixLength..]) && expected.TryGetValue(file.Path[prefixLength..], out long length) &&
                    length == file.Length))
                    return prefix.TrimEnd('/');
                int next = first.IndexOf('/', prefixLength);
                if (next < 0) break;
                prefixLength = next + 1;
            }
        }
        throw new InvalidDataException("Les fichiers du torrent ne correspondent pas au manifeste du jeu (hors exécutable).");
    }

    private async Task DownloadExecutableIfNeeded(string executablePath, string staged, CancellationToken token, IProgress<Progress> progress)
    {
        if (await ValidExecutable(executablePath, token)) return;
        if (await ValidExecutable(staged, token))
        {
            File.Move(staged, executablePath, true);
            return;
        }
        File.Delete(staged);
        progress.Report(new(Size - ExecutableSize, 0, "Téléchargement de l’exécutable…"));
        using var response = await GetExecutableResponse(new Uri(ExecutableUrl), token);
        if (response.Content.Headers.ContentLength is long length && length != ExecutableSize)
            throw new InvalidDataException("Le serveur ne fournit pas un exécutable de la taille attendue.");

        await using (var input = await response.Content.ReadAsStreamAsync(token))
        await using (var output = new FileStream(staged, FileMode.Create, FileAccess.Write, FileShare.None, 65536, true))
        {
            var buffer = new byte[128 * 1024];
            var elapsed = Stopwatch.StartNew();
            using var inactivity = CancellationTokenSource.CreateLinkedTokenSource(token);
            long received = 0;
            long previous = 0;
            while (true)
            {
                inactivity.CancelAfter(TimeSpan.FromMinutes(1));
                int count = await input.ReadAsync(buffer, inactivity.Token);
                inactivity.CancelAfter(Timeout.InfiniteTimeSpan);
                if (count == 0) break;
                received += count;
                if (received > ExecutableSize) throw new InvalidDataException("L’exécutable dépasse la taille attendue.");
                await output.WriteAsync(buffer.AsMemory(0, count), token);
                if (elapsed.ElapsedMilliseconds >= 500)
                {
                    progress.Report(new(Size - ExecutableSize + received, (received - previous) / elapsed.Elapsed.TotalSeconds, "Téléchargement de l’exécutable…"));
                    previous = received;
                    elapsed.Restart();
                }
            }
        }
        progress.Report(new(Size, 0, "Vérification de l’exécutable…"));
        if (!await ValidExecutable(staged, token))
        {
            File.Delete(staged);
            throw new InvalidDataException("L’exécutable téléchargé ne correspond pas à l’empreinte attendue.");
        }
        File.Move(staged, executablePath, true);
    }

    private static async Task<HttpResponseMessage> GetExecutableResponse(Uri url, CancellationToken token)
    {
        if (url.Host == "drive.google.com" && Regex.Match(url.AbsolutePath, @"^/file/d/([\w-]+)(?:/|$)") is { Success: true } match)
        {
            var query = HttpUtility.ParseQueryString(url.Query);
            query["id"] = match.Groups[1].Value;
            query["export"] = "download";
            url = new UriBuilder("https://drive.google.com/uc") { Query = query.ToString() }.Uri;
        }

        for (int attempt = 0; attempt < 2; attempt++)
        {
            var response = await Client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
            try
            {
                if (response.RequestMessage?.RequestUri is not { Scheme: "https" } finalUrl)
                    throw new InvalidDataException("Le lien de l’exécutable doit utiliser HTTPS.");
                if (!response.IsSuccessStatusCode && IsDrive(finalUrl))
                    throw new IOException($"Google Drive refuse le téléchargement de l’EXE (HTTP {(int)response.StatusCode}). Vérifie le partage et le quota.");
                response.EnsureSuccessStatusCode();
                if (!string.Equals(response.Content.Headers.ContentType?.MediaType, "text/html", StringComparison.OrdinalIgnoreCase))
                    return response;

                if (attempt == 0 && IsDrive(finalUrl))
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                    timeout.CancelAfter(TimeSpan.FromMinutes(1));
                    await response.Content.LoadIntoBufferAsync(512 * 1024).WaitAsync(timeout.Token);
                    string html = await response.Content.ReadAsStringAsync(timeout.Token);
                    if (GetDriveConfirmation(finalUrl, html) is { } confirmation)
                    {
                        url = confirmation;
                        response.Dispose();
                        continue;
                    }
                }
                throw new InvalidDataException("Le lien de l’EXE renvoie une page web. Vérifie le partage public et le quota de téléchargement.");
            }
            catch
            {
                response.Dispose();
                throw;
            }
        }
        throw new InvalidDataException("Impossible de confirmer le téléchargement de l’EXE sur Google Drive.");
    }

    private static bool IsDrive(Uri url) => url.Host is "drive.google.com" or "drive.usercontent.google.com" or "docs.google.com";

    private static Uri? GetDriveConfirmation(Uri page, string html)
    {
        Match download = Regex.Match(html, @"""downloadUrl""\s*:\s*""([^""]+)""", RegexOptions.IgnoreCase);
        if (download.Success)
        {
            string value = download.Groups[1].Value.Replace("\\u003d", "=").Replace("\\u0026", "&");
            if (Uri.TryCreate(value, UriKind.Absolute, out var direct) && direct.Scheme == "https" && IsDrive(direct))
                return direct;
        }

        Match href = Regex.Match(html, @"href\s*=\s*""(/uc\?export=download[^""]+)""", RegexOptions.IgnoreCase);
        if (href.Success && Uri.TryCreate(page, WebUtility.HtmlDecode(href.Groups[1].Value).Replace("&amp;", "&"), out var linked)
            && linked.Scheme == "https" && IsDrive(linked))
            return linked;

        foreach (Match form in Regex.Matches(html, @"<form\b([^>]*)>(.*?)</form\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline))
        {
            string attributes = form.Groups[1].Value;
            if (Attribute(attributes, "id") != "download-form" || Attribute(attributes, "action") is not { } action ||
                !Uri.TryCreate(page, action, out var target) || target.Scheme != "https" || !IsDrive(target)) continue;
            var query = HttpUtility.ParseQueryString(target.Query);
            foreach (Match input in Regex.Matches(form.Groups[2].Value, @"<input\b([^>]*)>", RegexOptions.IgnoreCase))
            {
                string fields = input.Groups[1].Value;
                if (Attribute(fields, "type") == "hidden" && Attribute(fields, "name") is { } name)
                    query[name] = Attribute(fields, "value");
            }
            return new UriBuilder(target) { Query = query.ToString() }.Uri;
        }
        return null;
    }

    private static string? Attribute(string attributes, string name)
    {
        Match match = Regex.Match(attributes, $@"(?:^|\s){name}\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))", RegexOptions.IgnoreCase);
        return match.Success ? WebUtility.HtmlDecode(match.Groups.Values.Skip(1).First(group => group.Success).Value) : null;
    }

    private async Task<bool> ValidExecutable(string path, CancellationToken token)
    {
        if (!HasSize(path, ExecutableSize)) return false;
        await using var stream = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, token)).Equals(ExecutableSha256, StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasSize(string path, long size) => new FileInfo(path) is { Exists: true } file && file.Length == size;

    private static void CheckDirectoryChain(string path)
    {
        for (var dir = new DirectoryInfo(path); dir is not null; dir = dir.Parent)
            if (dir.Exists && dir.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidOperationException("Choisis un emplacement sans lien ni jonction Windows.");
    }

    private static IEnumerable<FileSystemInfo> EnumerateTree(string path)
    {
        foreach (var entry in new DirectoryInfo(path).EnumerateFileSystemInfos())
        {
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidOperationException("Le dossier de téléchargement contient un lien ou une jonction Windows.");
            yield return entry;
            if (entry is DirectoryInfo directory)
                foreach (var child in EnumerateTree(directory.FullName)) yield return child;
        }
    }

    private static long AllocatedBytes(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists) return 0;
        // A sparse file can have its full logical size before its torrent pieces arrive.
        if ((file.Attributes & (FileAttributes.SparseFile | FileAttributes.Compressed)) == 0) return file.Length;
        uint low = GetCompressedFileSize(path, out uint high);
        return low == uint.MaxValue && Marshal.GetLastPInvokeError() != 0 ? 0 : (long)high << 32 | low;
    }

    [DllImport("kernel32.dll", EntryPoint = "GetCompressedFileSizeW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetCompressedFileSize(string path, out uint high);

    public static string FormatSize(double bytes) => bytes >= 1_000_000_000 ? $"{bytes / 1e9:N1} Go" : $"{bytes / 1e6:N1} Mo";
}
