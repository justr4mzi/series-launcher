using System.Net;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace LeonidaLauncher.Diagnostics;

internal sealed record CrashEvidence(
    string Phase, string[] Signals, uint? DxgiReason = null, uint? Bugcheck = null, string? ShaderHash = null);

internal sealed record CrashReport(
    int Schema, Guid Id, CrashBuild Build, string Outcome, uint? ExitCode, CrashEvidence Evidence);

internal sealed record CrashSession(Guid Id, string? BootId, DateTime StartedUtc, CrashBuild Build, string Phase = "starting");

internal sealed class CrashReports
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
    private const int MaxReports = 32;
    private static readonly TimeSpan Retention = TimeSpan.FromDays(7);
    private readonly string root;

    public CrashReports(string directory)
    {
        root = Path.GetFullPath(directory);
        Directory.CreateDirectory(root);
    }

    // The launcher needs to run this from a supervisor that outlives the WPF window.
    public void SaveSession(CrashSession session) => Write(PathFor(session.Id, "session"), session);

    public void Discard(CrashSession session) => File.Delete(PathFor(session.Id, "session"));

    public void ObserveExit(CrashSession session, int exitCode, CrashEvidence evidence)
    {
        if (exitCode != 0)
            Complete(session, "process_failed", unchecked((uint)exitCode), evidence);
        else
            Discard(session);
    }

    // Only recover records from an earlier Windows boot. A missing process on the
    // same boot can also mean the supervisor itself was closed.
    public void Recover(string? bootId, Func<CrashSession, CrashEvidence> readEvidence)
    {
        if (bootId is null) return;
        using FileStream? recoveryLock = TryLock("recovery.lock");
        if (recoveryLock is null) return;
        foreach (var file in Entries("session"))
        {
            var session = Read<CrashSession>(file.FullName, out bool invalid);
            if (invalid || (session is not null && file.Name != $"{session.Id:N}.session"))
            {
                File.Delete(file.FullName);
                continue;
            }
            if (session?.BootId is null || session.BootId == bootId) continue;

            if (File.Exists(PathFor(session.Id, "report")))
                File.Delete(file.FullName);
            else
                Complete(session, "interrupted_session", null, readEvidence(session));
        }
    }

    public bool HasReports => Directory.EnumerateFiles(root, "*.report").Any();

    public async Task<bool> DeliverAsync(Uri endpoint)
    {
        if (!endpoint.IsAbsoluteUri || endpoint.UserInfo.Length != 0 ||
            (endpoint.Scheme != Uri.UriSchemeHttps && !(endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback)))
            throw new ArgumentException("Crash report endpoint requires HTTPS.", nameof(endpoint));

        using FileStream? deliveryLock = TryLock("delivery.lock");
        if (deliveryLock is null) return false;

        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            Timeout = TimeSpan.FromSeconds(10)
        };
        foreach (var file in Entries("report", MaxReports))
        {
            try
            {
                CrashReport? report = Read<CrashReport>(file.FullName, out bool invalid);
                if (invalid || (report is not null && file.Name != $"{report.Id:N}.report"))
                {
                    File.Delete(file.FullName);
                    continue;
                }
                if (report is null) continue;

                using var body = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(report, Json));
                body.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                using var request = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = body };
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                if (response.StatusCode is HttpStatusCode.OK or HttpStatusCode.Created)
                {
                    if (response.Content.Headers.ContentLength is not (>= 1 and <= 256)) return false;
                    using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
                    var ack = new byte[response.Content.Headers.ContentLength.Value];
                    await stream.ReadExactlyAsync(ack, timeout.Token);
                    using var json = JsonDocument.Parse(ack);
                    if (json.RootElement.ValueKind != JsonValueKind.Object ||
                        !json.RootElement.TryGetProperty("accepted", out var accepted) || accepted.ValueKind != JsonValueKind.True)
                        return false;
                    File.Delete(file.FullName);
                }
                else if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict
                    or HttpStatusCode.RequestEntityTooLarge or HttpStatusCode.UnsupportedMediaType
                    or HttpStatusCode.UnprocessableEntity)
                {
                    File.Delete(file.FullName);
                }
                else
                {
                    // Outage, rate limiting, or a temporarily misconfigured endpoint.
                    return false;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or
                OperationCanceledException or JsonException)
            {
                return false;
            }
        }
        return true;
    }

    private void Complete(CrashSession session, string outcome, uint? exitCode, CrashEvidence evidence)
    {
        Write(PathFor(session.Id, "report"), new CrashReport(1, session.Id, session.Build, outcome, exitCode, evidence));
        File.Delete(PathFor(session.Id, "session"));
    }

    private string PathFor(Guid id, string extension) => Path.Combine(root, $"{id:N}.{extension}");

    private IEnumerable<FileInfo> Entries(string extension, int max = int.MaxValue)
    {
        var cutoff = DateTime.UtcNow - Retention;
        var files = new DirectoryInfo(root).GetFiles($"*.{extension}").OrderByDescending(file => file.LastWriteTimeUtc);
        int kept = 0;
        foreach (var file in files)
        {
            if (file.LastWriteTimeUtc < cutoff || kept >= max)
            {
                File.Delete(file.FullName);
                continue;
            }
            kept++;
            yield return file;
        }
    }

    private FileStream? TryLock(string name)
    {
        try { return new FileStream(Path.Combine(root, name), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { return null; }
    }

    private static T? Read<T>(string path, out bool invalid) where T : class
    {
        invalid = false;
        try
        {
            using var file = File.OpenRead(path);
            if (file.Length <= 8192 && JsonSerializer.Deserialize<T>(file, Json) is { } record) return record;
            invalid = true;
        }
        catch (JsonException) { invalid = true; }
        catch (FileNotFoundException) { }
        return null;
    }

    private static void Write<T>(string path, T value)
    {
        string temporary = path + $".{Guid.NewGuid():N}.tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, value, Json);
                file.Flush(flushToDisk: true);
            }
            if (OperatingSystem.IsWindows())
            {
                const int replaceExistingAndWriteThrough = 0x9;
                if (!MoveFileEx(temporary, path, replaceExistingAndWriteThrough))
                    throw new IOException("Unable to persist the crash journal.", Marshal.GetHRForLastWin32Error());
            }
            else
            {
                File.Move(temporary, path, overwrite: true);
            }
        }
        finally { File.Delete(temporary); }
    }

    [DllImport("kernel32.dll", EntryPoint = "MoveFileExW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool MoveFileEx(string existing, string destination, int flags);
}

internal static class EngineCrashEvidence
{
    private static readonly Regex Ansi = new(@"\x1b\[[0-?]*[ -/]*[@-~]",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly Regex Record = new(
        @"^\d{4}-\d\d-\d\dT\S+\s+(WARN|ERROR)\s+(larp_[a-z0-9_:]+): (.*)$",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly Regex DeviceReason = new(
        @"(?:device removed|device removal reason): .*?\b0x(887A000[567]|887A0020)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    // Only consume the file dedicated to this session. Keep raw lines and addresses on the PC.
    public static CrashEvidence ReadTail(string path, string phase)
    {
        var signals = new SortedSet<string>(StringComparer.Ordinal);
        uint? reason = null;
        try
        {
            const int tailLimit = 256 * 1024;
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            long end = file.Length;
            var tail = new byte[(int)Math.Min(end, tailLimit)];
            bool startsMidLog = end > tail.Length;
            file.Position = end - tail.Length;
            file.ReadExactly(tail);
            using var reader = new StringReader(System.Text.Encoding.UTF8.GetString(tail));
            if (startsMidLog) reader.ReadLine();
            while (reader.ReadLine() is { } line)
            {
                var match = Record.Match(line.Contains('\x1b') ? Ansi.Replace(line, "") : line);
                if (!match.Success) continue;
                string target = match.Groups[2].Value;
                string message = match.Groups[3].Value;
                if (!target.StartsWith("larp_gpu::", StringComparison.Ordinal)) continue;
                var removed = DeviceReason.Match(message);
                if (removed.Success)
                {
                    reason = Convert.ToUInt32(removed.Groups[1].Value, 16);
                    signals.Add("dxgi_device_removed");
                }
                if (message.StartsWith("stall: ", StringComparison.Ordinal) && target == "larp_gpu::stall")
                    signals.Add("engine_stall");
                if (removed.Success && message.Contains("; page fault at ", StringComparison.Ordinal))
                    signals.Add("dred_page_fault");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return new(phase, signals.ToArray(), reason);
    }
}
