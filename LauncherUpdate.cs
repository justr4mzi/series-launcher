using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;

namespace LeonidaLauncher;

internal static class LauncherUpdate
{
    private const string Exe = "Grand Theft Auto VI.exe";
    private const string Asset = "Grand-Theft-Auto-VI.exe";
    private const string DottedAsset = "Grand.Theft.Auto.VI.exe";
    private const string Title = "Mise à jour Grand Theft Auto VI";
    private const string Repository = "justr4mzi/series-launcher";
    public const string ReleasesPage = $"https://github.com/{Repository}/releases/latest";
    private static readonly string Installation = Path.Combine(LauncherFiles.Root, "launcher-location.txt");
    private static readonly string Downloads = Path.Combine(LauncherFiles.Root, "updates");
    private static readonly HttpClient Client = new() { Timeout = Timeout.InfiniteTimeSpan };

    internal sealed record Release(Version Version, Uri Download, long Size, string Digest, bool RequiresLogin);

    public static async Task<Release?> Check(string executable)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var uri = new Uri($"https://api.github.com/repos/{Repository}/releases/latest");
        var current = VersionOf(executable);
        using var request = ReleaseRequest(uri, "application/vnd.github+json");
        using var response = await Client.SendAsync(request, limit.Token);
        if (response.IsSuccessStatusCode) return await ReadRelease(response, requiresLogin: false);
        if (response.StatusCode != System.Net.HttpStatusCode.NotFound) return null;

        string? token = await GitHubToken(limit.Token);
        if (token is null) return null;
        using var privateRequest = ReleaseRequest(uri, "application/vnd.github+json", token);
        using var privateResponse = await Client.SendAsync(privateRequest, limit.Token);
        return privateResponse.IsSuccessStatusCode ? await ReadRelease(privateResponse, requiresLogin: true) : null;

        async Task<Release?> ReadRelease(HttpResponseMessage reply, bool requiresLogin)
        {
            using var json = JsonDocument.Parse(await reply.Content.ReadAsStringAsync(limit.Token));
            return FindRelease(json.RootElement, current, requiresLogin);
        }
    }

    private static HttpRequestMessage ReleaseRequest(Uri uri, string accept, string? token = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.UserAgent.ParseAdd("SeriesLauncher/1.0");
        request.Headers.Accept.ParseAdd(accept);
        if (token is not null) request.Headers.Authorization = new("Bearer", token);
        return request;
    }

    private static async Task<string?> GitHubToken(CancellationToken cancellation)
    {
        var info = new ProcessStartInfo("gh.exe")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System)
        };
        foreach (string arg in new[] { "auth", "token", "--hostname", "github.com" }) info.ArgumentList.Add(arg);
        info.Environment["GH_PROMPT_DISABLED"] = "1";
        try
        {
            using var gh = Process.Start(info);
            if (gh is null) return null;
            var output = gh.StandardOutput.ReadToEndAsync(cancellation);
            var error = gh.StandardError.ReadToEndAsync(cancellation);
            try { await Task.WhenAll(gh.WaitForExitAsync(cancellation), output, error); }
            catch (OperationCanceledException)
            {
                try { gh.Kill(); }
                catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { }
                throw;
            }
            string token = (await output).Trim();
            return gh.ExitCode == 0 && token.Length > 0 && token.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') ? token : null;
        }
        catch (Win32Exception) { return null; }
    }

    internal static Release? FindRelease(JsonElement release, Version current, bool requiresLogin = false)
    {
        if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean()) return null;
        string? tag = release.GetProperty("tag_name").GetString();
        if (tag is null || !tag.StartsWith('v') || !Version.TryParse(tag[1..], out var version) ||
            version.Build < 0 || version.Revision >= 0) return null;
        version = new Version(version.Major, version.Minor, version.Build, 0);
        if (version <= current) return null;

        foreach (var asset in release.GetProperty("assets").EnumerateArray())
        {
            string? name = asset.GetProperty("name").GetString();
            if (name is not (Exe or DottedAsset or Asset)) continue;
            var uri = new Uri($"https://github.com/{Repository}/releases/download/{tag}/{Uri.EscapeDataString(name)}");
            if (asset.GetProperty("state").GetString() != "uploaded" ||
                asset.GetProperty("browser_download_url").GetString() != uri.AbsoluteUri ||
                !asset.GetProperty("size").TryGetInt64(out long size) || size is <= 0 or > 1_073_741_824 ||
                !asset.TryGetProperty("digest", out var digestValue)) continue;
            string? digest = digestValue.GetString();
            if (digest is not { Length: 71 } || !digest.StartsWith("sha256:", StringComparison.Ordinal) ||
                !digest[7..].All(Uri.IsHexDigit)) continue;
            if (requiresLogin)
            {
                if (!asset.TryGetProperty("id", out var assetId) || !assetId.TryGetInt64(out long id) || id <= 0) continue;
                uri = new Uri(FormattableString.Invariant($"https://api.github.com/repos/{Repository}/releases/assets/{id}"));
            }
            return new Release(version, uri, size, digest[7..], requiresLogin);
        }
        return null;
    }

    public static async Task DownloadAndStart(Release release, string target, IProgress<int> progress)
    {
        EnsureGameClosed();
        Directory.CreateDirectory(Downloads);
        string downloaded = Path.Combine(Downloads, $"update-{Guid.NewGuid():N}.exe");
        string staged = downloaded + ".part";
        bool started = false;
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(30));
            string? token = release.RequiresLogin ? await GitHubToken(limit.Token) : null;
            if (release.RequiresLogin && token is null)
                throw new InvalidOperationException("Connecte-toi de nouveau à GitHub CLI ou télécharge la mise à jour depuis le menu ⋯.");
            using var request = ReleaseRequest(release.Download, "application/octet-stream", token);
            using var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            response.EnsureSuccessStatusCode();
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var input = await response.Content.ReadAsStreamAsync(limit.Token))
            await using (var output = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, useAsync: true))
            {
                byte[] buffer = new byte[65536];
                long total = 0;
                int lastPercent = -1;
                int count;
                while ((count = await input.ReadAsync(buffer, limit.Token)) != 0)
                {
                    total += count;
                    if (total > release.Size) throw new InvalidDataException("La mise à jour est trop volumineuse.");
                    hash.AppendData(buffer, 0, count);
                    await output.WriteAsync(buffer.AsMemory(0, count), limit.Token);
                    int percent = (int)(total * 100 / release.Size);
                    if (percent != lastPercent) progress.Report(lastPercent = percent);
                }
                if (total != release.Size || !Convert.ToHexString(hash.GetHashAndReset()).Equals(release.Digest, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Le fichier téléchargé ne correspond pas à la release GitHub.");
            }
            if (VersionOf(staged) != release.Version) throw new InvalidDataException("La version du fichier téléchargé ne correspond pas à la release.");
            await Task.Run(LauncherFiles.PreserveEmbeddedAssets);
            EnsureGameClosed();
            File.Move(staged, downloaded);
            Start(downloaded, "--apply-update", Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture), target);
            started = true;
        }
        finally
        {
            TryDelete(staged);
            if (!started) TryDelete(downloaded);
        }
    }

    public static void ApplyDownloaded(string source, string target)
    {
        if (!IsDownloadedUpdate(source))
            throw new InvalidOperationException("Le fichier n’est pas une mise à jour téléchargée par le lanceur.");
        Replace(source, target);
    }

    public static void Relaunch(string target, string cleanup) => Start(target, "--finish-update", cleanup);

    public static void RelaunchOffline(string target, string backup) => Start(target, "--finish-offline-update", backup);

    public static async Task CleanDownload(string path, string target)
    {
        if (!IsDownloadedUpdate(path) || !IsLauncher(path) || !IsLauncher(target) || VersionOf(path) != VersionOf(target)) return;
        string backup = Path.ChangeExtension(path, ".previous");
        // The helper from an older build may have saved the old EXE beside the installation.
        if (!File.Exists(backup)) backup = target + ".previous";
        bool removeBackup = IsLauncher(backup) && VersionOf(backup) < VersionOf(target);
        for (int attempt = 0; attempt < 10; attempt++)
        {
            if (removeBackup) TryDelete(backup);
            TryDelete(path);
            if (!File.Exists(path) && (!removeBackup || !File.Exists(backup))) return;
            await Task.Delay(250);
        }
    }

    public static void CleanOfflineBackup(string backup, string target)
    {
        if (!string.Equals(Path.GetDirectoryName(backup), Downloads, StringComparison.OrdinalIgnoreCase)) return;
        string name = Path.GetFileName(backup);
        if (name.Length != 49 || !name.StartsWith("offline-", StringComparison.Ordinal) ||
            !name.EndsWith(".previous", StringComparison.Ordinal) || !Guid.TryParseExact(name.AsSpan(8, 32), "N", out _)) return;
        if (IsLauncher(backup) && IsLauncher(target) && VersionOf(backup) < VersionOf(target)) TryDelete(backup);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern void SHChangeNotify(int eventId, uint flags, string item, IntPtr reserved);

    public static void RefreshInstalledIcon(string path)
    {
        const int updateItem = 0x00002000;
        const uint pathW = 0x0005;
        SHChangeNotify(updateItem, pathW, path, IntPtr.Zero);
    }

    public static void RegisterStartMenu(string executable)
    {
        string name = Path.GetFileName(executable);
        object? shell = null;
        object? link = null;
        try
        {
            string programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (string.IsNullOrEmpty(programs) || shellType is null) return;
            Directory.CreateDirectory(programs);
            string path = Path.Combine(programs, "Grand Theft Auto 6 (GTA 6).lnk");
            shell = Activator.CreateInstance(shellType);
            link = ((dynamic)shell!).CreateShortcut(path);
            dynamic shortcut = link!;
            string current = shortcut.TargetPath;
            if (current.Equals(executable, StringComparison.OrdinalIgnoreCase)) return;
            if (File.Exists(current) && (!IsLauncher(current) ||
                !name.Equals(Exe, StringComparison.OrdinalIgnoreCase))) return;

            shortcut.TargetPath = executable;
            shortcut.WorkingDirectory = Path.GetDirectoryName(executable)!;
            shortcut.IconLocation = executable + ",0";
            shortcut.Description = "Grand Theft Auto VI — GTA 6";
            shortcut.Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException) { }
        finally
        {
            if (link is not null) Marshal.FinalReleaseComObject(link);
            if (shell is not null) Marshal.FinalReleaseComObject(shell);
        }
    }

    private static bool IsDownloadedUpdate(string path)
    {
        if (!Path.IsPathFullyQualified(path) || !string.Equals(Path.GetDirectoryName(path), Downloads, StringComparison.OrdinalIgnoreCase)) return false;
        string name = Path.GetFileName(path);
        return name.Length == 43 && name.StartsWith("update-", StringComparison.Ordinal) &&
            name.EndsWith(".exe", StringComparison.Ordinal) && Guid.TryParseExact(name.AsSpan(7, 32), "N", out _);
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static void Start(string executable, params string[] arguments)
    {
        var info = new ProcessStartInfo(executable) { WorkingDirectory = Path.GetDirectoryName(executable)!, UseShellExecute = false };
        foreach (string argument in arguments) info.ArgumentList.Add(argument);
        using var process = Process.Start(info) ?? throw new InvalidOperationException("Impossible de démarrer le lanceur.");
    }

    private static void EnsureGameClosed()
    {
        if (LauncherFiles.GameRunning()) throw new InvalidOperationException("Ferme le jeu avant d’appliquer la mise à jour.");
    }

    public static void Remember(string path)
    {
        string name = Path.GetFileName(path);
        if (!name.Equals(Exe, StringComparison.OrdinalIgnoreCase) &&
            !name.Equals(DottedAsset, StringComparison.OrdinalIgnoreCase) &&
            !name.Equals(Asset, StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            Directory.CreateDirectory(LauncherFiles.Root);
            File.WriteAllText(Installation + ".new", path);
            File.Move(Installation + ".new", Installation, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static string? KnownInstallation(string source)
    {
        string? last = null;
        try { last = File.ReadAllText(Installation).Trim(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        foreach (string? path in new[]
        {
            last,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Exe),
            Path.Combine(Path.GetDirectoryName(source)!, Exe)
        })
        {
            if (path is not null && !path.Equals(source, StringComparison.OrdinalIgnoreCase) && IsLauncher(path))
                return path;
        }
        return null;
    }

    private static bool IsLauncher(string path)
    {
        if (!File.Exists(path)) return false;
        var attributes = File.GetAttributes(path);
        if (attributes.HasFlag(FileAttributes.ReparsePoint)) return false;
        var version = FileVersionInfo.GetVersionInfo(path);
        return (version.ProductName is "Grand Theft Auto VI" or "Series Launcher") && version.OriginalFilename == "Grand Theft Auto VI.dll";
    }

    public static async Task<(string Target, string Backup)?> Run(string source)
    {
        try
        {
            EnsureGameClosed();
            string? target = KnownInstallation(source);
            if (target is null)
            {
                var picker = new OpenFileDialog
                {
                    Title = "Choisis le lanceur Grand Theft Auto VI à mettre à jour",
                    Filter = "Lanceur Grand Theft Auto VI (*.exe)|*.exe",
                    CheckFileExists = true
                };
                if (picker.ShowDialog() != true) return null;
                target = picker.FileName;
            }
            Version next = VersionOf(source);
            Version current = VersionOf(target);
            if (next <= current)
            {
                MessageBox.Show($"Ce lanceur est déjà à jour ({current.ToString(3)}).", Title);
                return null;
            }

            if (MessageBox.Show($"Passer de la version {current.ToString(3)} à {next.ToString(3)} ?\n\nLes réglages, sauvegardes et caches restent à leur emplacement.",
                    Title, MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return null;

            string backup = await Task.Run(() => Replace(source, target));
            return (target, backup);
        }
        catch (InvalidOperationException e) { MessageBox.Show(e.Message, Title, MessageBoxButton.OK, MessageBoxImage.Information); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            MessageBox.Show("Impossible d’appliquer la mise à jour. Ferme l’ancien lanceur et vérifie que son dossier est accessible en écriture.", Title);
        }
        return null;
    }

    private static Version VersionOf(string path)
    {
        if (!IsLauncher(path)) throw new InvalidOperationException("Le fichier sélectionné n’est pas ce lanceur Grand Theft Auto VI.");
        var info = FileVersionInfo.GetVersionInfo(path);
        return new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart, info.FilePrivatePart);
    }

    internal static string Replace(string source, string target)
    {
        if (VersionOf(source) <= VersionOf(target))
            throw new InvalidOperationException("La mise à jour doit être plus récente que le lanceur installé.");

        EnsureGameClosed();
        Directory.CreateDirectory(Downloads);
        string backup = IsDownloadedUpdate(source) ? Path.ChangeExtension(source, ".previous") :
            Path.Combine(Downloads, $"offline-{Guid.NewGuid():N}.previous");
        string staged = Path.ChangeExtension(backup, ".part");
        string? otherVolumeStage = null;
        try
        {
            if (!string.Equals(Path.GetPathRoot(target), Path.GetPathRoot(Downloads), StringComparison.OrdinalIgnoreCase))
            {
                otherVolumeStage = Path.Combine(Path.GetDirectoryName(target)!, $".series-update-{Guid.NewGuid():N}");
                Directory.CreateDirectory(otherVolumeStage);
                File.SetAttributes(otherVolumeStage, FileAttributes.Directory | FileAttributes.Hidden);
                staged = Path.Combine(otherVolumeStage, Exe);
            }
            File.Copy(source, staged);
            if (new FileInfo(staged).Length != new FileInfo(source).Length || VersionOf(staged) != VersionOf(source))
                throw new IOException("Copie de la mise à jour incomplète.");
            EnsureGameClosed();
            if (otherVolumeStage is null)
            {
                File.Replace(staged, target, backup, true);
            }
            else
            {
                File.Copy(target, backup);
                File.Replace(staged, target, null, true);
            }
            RefreshInstalledIcon(target);
            return backup;
        }
        finally
        {
            TryDelete(staged);
            if (otherVolumeStage is not null)
            {
                try { Directory.Delete(otherVolumeStage); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
    }
}
