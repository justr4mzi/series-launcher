using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace LeonidaLauncher;

internal sealed record GameInstall(string Source, Dictionary<string, long> Files)
{
    private const string FolderName = "Grand Theft Auto VI";
    private const string UvHash = "4A12FCDD93F9502EE58F5919C4492C70CEEFF9380990F5A8EB296837AFA2DEFD";
    private const string UvUrl = "https://github.com/astral-sh/uv/releases/download/0.13.13/uv-x86_64-pc-windows-msvc.zip";
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(3) };

    public long Size => Files.Values.Sum();
    public sealed record Progress(long Bytes, double BytesPerSecond, string? Message = null);

    public static GameInstall? Load()
    {
        using Stream? embedded = Assembly.GetExecutingAssembly().GetManifestResourceStream("game-install.json");
        if (embedded is null) return null;
        var install = JsonSerializer.Deserialize<GameInstall>(embedded);
        if (install is null || !Uri.TryCreate(install.Source, UriKind.Absolute, out var url) ||
            url.Scheme != "https" || url.Host != "drive.google.com" || !url.IsDefaultPort || url.UserInfo.Length != 0 ||
            !url.AbsolutePath.StartsWith("/drive/folders/", StringComparison.Ordinal) ||
            install.Files is null || !install.Files.ContainsKey(LauncherFiles.GameName) ||
            install.Files.Any(file => file.Value <= 0 || !IsRelativePath(file.Key)) ||
            install.Files.Keys.Distinct(StringComparer.OrdinalIgnoreCase).Count() != install.Files.Count)
            throw new InvalidDataException("La source du jeu est invalide.");
        return install;
    }

    private static bool IsRelativePath(string path) => path.Split('/').All(part =>
        part.Length > 0 && !part.EndsWith('.') && !part.EndsWith(' ') &&
        part.IndexOfAny(Path.GetInvalidFileNameChars()) < 0);

    public string DefaultDestination()
    {
        string? drive = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady)
            .OrderByDescending(d => d.AvailableFreeSpace >= Size).ThenByDescending(d => d.AvailableFreeSpace)
            .FirstOrDefault()?.Name;
        return Destination(Path.Combine(drive ?? Path.GetPathRoot(LauncherFiles.Root)!, "Jeux"));
    }

    public static string Destination(string parent) => Path.Combine(parent, FolderName);

    public long FreeSpace(string destination)
    {
        if (!Path.IsPathFullyQualified(destination))
            throw new InvalidOperationException("Choisis un dossier sur un disque local.");
        string root = Path.GetPathRoot(destination)!;
        var drive = new DriveInfo(root);
        if (drive.DriveType is not (DriveType.Fixed or DriveType.Removable) || !drive.IsReady ||
            (drive.DriveFormat is "FAT32" or "FAT" && Files.Values.Max() > uint.MaxValue))
            throw new InvalidOperationException("Choisis un disque local prêt qui accepte les fichiers de plus de 4 Go.");
        return drive.AvailableFreeSpace;
    }

    public async Task<string> Download(string destination, IProgress<Progress> progress, CancellationToken token)
    {
        long free = FreeSpace(destination);
        if (Directory.Exists(destination) || File.Exists(destination))
            throw new InvalidOperationException("Ce dossier existe déjà. Choisis-le avec « J’ai déjà le jeu » ou change l’emplacement.");
        string staging = destination + ".download";
        string files = Path.Combine(staging, "files");
        string marker = Path.Combine(staging, "source.sha256");
        string identity = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(this)));
        CheckDirectoryChain(staging);
        const long reserve = 512 * 1024 * 1024;
        long already = 0;
        if (Directory.Exists(staging))
        {
            if (!File.Exists(marker) || File.GetAttributes(marker).HasFlag(FileAttributes.ReparsePoint) || File.ReadAllText(marker) != identity)
                throw new InvalidOperationException("Un autre téléchargement occupe cet emplacement. Choisis un autre dossier.");
            if (Directory.Exists(files)) already = CountBytes(files, verify: true);
        }
        long needed = Size - already;
        if (needed > 0 && free < needed + reserve)
            throw new InvalidOperationException($"Espace insuffisant : prévois encore {FormatSize(needed + reserve)} libres sur {Path.GetPathRoot(destination)}.");
        if (!Directory.Exists(staging))
        {
            Directory.CreateDirectory(staging);
            File.WriteAllText(marker, identity);
        }
        Directory.CreateDirectory(files);

        if (already < Size || !Complete(files))
        {
            progress.Report(new(already, 0, "Préparation de l’outil de téléchargement…"));
            string uv = await PrepareUv(token);
            progress.Report(new(already, 0, "Vérification des fichiers sur Google Drive…"));
            string listing = await Run(uv, token, "--folder", "--json", "--quiet", "--no-cookies", "--timeout", "45", Source);
            var paths = JsonSerializer.Deserialize<DriveFile[]>(listing)?.Select(file => file.path.Replace('\\', '/')).ToArray();
            if (paths is null || paths.Length != Files.Count || !Files.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(paths))
                throw new InvalidDataException("Le contenu du dossier Google Drive a changé. L’installation a été arrêtée.");

            using var monitor = CancellationTokenSource.CreateLinkedTokenSource(token);
            Task reporting = MonitorProgress(files, already, progress, monitor.Token);
            try
            {
                await Run(uv, token, "--folder", "--no-cookies", "--continue", "--retries", "5",
                    "--timeout", "45", "--output", files, Source);
            }
            finally
            {
                monitor.Cancel();
                try { await reporting; }
                catch (OperationCanceledException) when (monitor.IsCancellationRequested) { }
            }
        }

        token.ThrowIfCancellationRequested();
        progress.Report(new(Size, 0, "Vérification de l’installation…"));
        if (CountBytes(files, verify: true) != Size || !Complete(files))
            throw new InvalidDataException("Des fichiers sont manquants ou incomplets. Le dossier n’a pas été activé.");
        Directory.Move(files, destination);
        try
        {
            File.Delete(marker);
            Directory.Delete(staging);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return destination;
    }

    private sealed record DriveFile(string path);

    private bool Complete(string folder) => Files.All(entry =>
        new FileInfo(Path.Combine(folder, entry.Key)) is { Exists: true } file && file.Length == entry.Value);

    private static void CheckDirectoryChain(string path)
    {
        for (var dir = new DirectoryInfo(path); dir is not null; dir = dir.Parent)
            if (dir.Exists && dir.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidOperationException("Choisis un emplacement sans lien ni jonction Windows.");
    }

    private long CountBytes(string folder, bool verify)
    {
        long bytes = 0;
        var partials = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var file in Enumerate(folder))
        {
            string relative = Path.GetRelativePath(folder, file.FullName).Replace('\\', '/');
            if (Files.TryGetValue(relative, out long expected))
            {
                if (verify && file.Length != expected)
                    throw new InvalidDataException($"Taille incorrecte pour {relative}. Déplace ce fichier hors du dossier de téléchargement, puis réessaie.");
                bytes += Math.Min(file.Length, expected);
            }
            // gdown 6.5.2 appends eight random characters and then .part.
            else if (relative.Length > 13 && relative.EndsWith(".part", StringComparison.Ordinal) &&
                Files.TryGetValue(relative[..^13], out expected) &&
                partials.TryAdd(relative[..^13], Math.Min(file.Length, expected)))
            {
                if (verify && file.Length > expected)
                    throw new InvalidDataException($"Le fichier temporaire {relative} dépasse la taille prévue.");
            }
            else if (verify) throw new InvalidDataException($"Fichier inattendu dans le téléchargement : {relative}.");
        }
        foreach (var partial in partials)
        {
            if (!File.Exists(Path.Combine(folder, partial.Key))) bytes += partial.Value;
            else if (verify) throw new InvalidDataException($"Un fichier temporaire et un fichier complet existent pour {partial.Key}.");
        }
        return bytes;

        IEnumerable<FileInfo> Enumerate(string directory)
        {
            if (File.GetAttributes(directory).HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("Le dossier de téléchargement contient un lien Windows.");
            foreach (var entry in new DirectoryInfo(directory).EnumerateFileSystemInfos())
            {
                if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    throw new InvalidDataException("Le dossier de téléchargement contient un lien Windows.");
                if (entry is FileInfo file) yield return file;
                else foreach (var child in Enumerate(entry.FullName)) yield return child;
            }
        }
    }

    private async Task MonitorProgress(string folder, long previous, IProgress<Progress> progress, CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        var elapsed = Stopwatch.StartNew();
        double rate = 0;
        while (await timer.WaitForNextTickAsync(token))
        {
            long bytes;
            try { bytes = CountBytes(folder, verify: false); }
            catch (FileNotFoundException) { continue; } // gdown may have just renamed a .part file.
            double sample = Math.Max(0, bytes - previous) / elapsed.Elapsed.TotalSeconds;
            elapsed.Restart();
            rate = sample == 0 ? 0 : rate == 0 ? sample : 0.3 * sample + 0.7 * rate;
            previous = bytes;
            progress.Report(new(bytes, rate));
        }
    }

    public static string FormatSize(double bytes) => bytes >= 1_000_000_000 ? $"{bytes / 1e9:N1} Go" : $"{bytes / 1e6:N1} Mo";

    private static async Task<string> PrepareUv(CancellationToken token)
    {
        // The .bat may already have installed exactly this copy.
        string existing = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "gdrive-dl", "uv.exe");
        if (ValidUv(existing)) return existing;

        string directory = Path.Combine(LauncherFiles.Root, "download-tools");
        Directory.CreateDirectory(directory);
        string uv = Path.Combine(directory, "uv.exe");
        if (ValidUv(uv)) return uv;
        string staged = uv + ".part";
        try
        {
            byte[] data = await Client.GetByteArrayAsync(UvUrl, token);
            using var zip = new ZipArchive(new MemoryStream(data), ZipArchiveMode.Read);
            var binary = zip.Entries.Single(entry => entry.Name == "uv.exe");
            binary.ExtractToFile(staged, true);
            if (!ValidUv(staged)) throw new InvalidDataException("L’outil de téléchargement ne correspond pas à la version attendue.");
            File.Move(staged, uv, true);
        }
        finally { File.Delete(staged); }
        return uv;

        static bool ValidUv(string path)
        {
            if (!File.Exists(path)) return false;
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream)) == UvHash;
        }
    }

    private static async Task<string> Run(string uv, CancellationToken token, params string[] arguments)
    {
        token.ThrowIfCancellationRequested();
        var info = new ProcessStartInfo(uv)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8, WorkingDirectory = LauncherFiles.Root
        };
        foreach (string key in info.Environment.Keys.Where(k => k.StartsWith("UV_", StringComparison.OrdinalIgnoreCase)).ToArray())
            info.Environment.Remove(key);
        info.Environment["PYTHONUTF8"] = "1";
        info.Environment["TQDM_DISABLE"] = "1";
        foreach (string argument in new[] { "tool", "run", "--no-config", "--python", "3.12", "--managed-python", "--from", "gdown==6.5.2", "gdown" }.Concat(arguments))
            info.ArgumentList.Add(argument);
        using var process = Process.Start(info) ?? throw new InvalidOperationException("Impossible de démarrer le téléchargement.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        try { await process.WaitForExitAsync(token); }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); }
            catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { }
            await Task.WhenAll(process.WaitForExitAsync(), output, error);
            throw;
        }
        string diagnostics = await error;
        if (process.ExitCode != 0)
        {
            if (diagnostics.Contains("Permission", StringComparison.OrdinalIgnoreCase) || diagnostics.Contains("quota", StringComparison.OrdinalIgnoreCase))
                throw new IOException("Google Drive refuse l’accès au dossier ou a atteint son quota. Tu peux reprendre plus tard.");
            throw new IOException("Le téléchargement a échoué. Vérifie la connexion et relance pour reprendre.");
        }
        return await output;
    }
}
