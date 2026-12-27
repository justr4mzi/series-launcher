using System.Net;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace LeonidaLauncher.Diagnostics;

internal sealed record GpuContext(int? Workers, int? VramMb, int? Width, int? Height, string XeFg,
    string Dred, bool CachedPipelineSeen, string? RefusedCompute, string[] CompilingCompute,
    bool? ShadowGuard, string Manifest, int? RenderWidth, int? RenderHeight, int? ElapsedSeconds);

internal sealed record SessionLogs(string[] Engine, string[] Journal, string[] Stack, string? WindowsModule = null);

internal sealed record CrashEvidence(
    string Phase, string[] Signals, uint? DxgiReason = null, uint? Bugcheck = null, string? ShaderHash = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] GpuContext? Gpu = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SessionLogs? Logs = null);

internal sealed record CrashReport(
    int Schema, Guid Id, CrashBuild Build, string Outcome, uint? ExitCode, CrashEvidence Evidence);

internal sealed record CrashSession(Guid Id, string? BootId, DateTime StartedUtc, CrashBuild Build, string Phase = "starting", int Pid = 0);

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
        int schema = evidence.Logs != null ? 3 : evidence.Gpu != null ? 2 : 1;
        Write(PathFor(session.Id, "report"), new CrashReport(schema, session.Id, session.Build, outcome, exitCode, evidence));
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
        @"^\d{4}-\d\d-\d\dT\S+\s+(INFO|WARN|ERROR)\s+(larp_[a-z0-9_:]+): (.*)$",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly Regex DeviceReason = new(
        @"(?:device removed|device removal reason):\s*.*?\b0x(887A000[567]|887A0020)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    private static readonly Regex Active = new(@"make of [a-f0-9]{32} \[compute ([a-f0-9]{16})\] running for ",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly Regex Refused = new(@"shaders=\[compute ([a-f0-9]{16})\]");
    private static readonly Regex Size = new(@"output=\[([0-9]{1,5}), ([0-9]{1,5})\]");
    private static readonly Regex Render = new(@"render=\[([0-9]{1,5}), ([0-9]{1,5})\]");

    // Reconstruct diagnostic records from a fixed vocabulary. Never forward a
    // line, path, arbitrary DLL name, register dump or absolute stack address.
    internal static string Module(string name) => name.ToLowerInvariant() switch
    {
        "tequila.exe" or "tequila-native.exe" or "hustler.exe" or "hustler_game.dll" or "grand theft auto 6.exe" or "serieslauncher.vodka.exe" or "larp.exe" => "engine",
        "amdxc64.dll" or "amdxx64.dll" or "atidxx64.dll" => "amd_driver",
        "amd_fidelityfx_upscaler_dx12.dll" or "amd_fidelityfx_loader_dx12.dll" => "fsr",
        "nvwgf2umx.dll" => "nv_driver",
        "d3d12.dll" or "d3d12core.dll" => "d3d12",
        "dxgi.dll" => "dxgi",
        "libxess_fg.dll" or "libxess.dll" => "xess",
        "sdl3.dll" => "sdl",
        "ucrtbase.dll" or "vcruntime140.dll" or "vcruntime140_1.dll" => "crt",
        "kernel32.dll" or "kernelbase.dll" or "ntdll.dll" => "windows",
        var s when Regex.IsMatch(s, @"^larp-image-[0-9a-f]{16}\.dll$") => "title",
        _ => "other"
    };

    public static CrashEvidence WithJournal(CrashEvidence evidence, string[] records)
    {
        if (evidence.Logs is not { } logs) return evidence;
        var journal = new List<string>();
        var frames = new List<string>();
        foreach (var record in records)
        {
            string first = record.Split('\n', 2)[0];
            if (first.StartsWith("larp: host GPU failure: "))
            {
                journal.Add("gpu_failure");
                evidence = WithGpuFailure(evidence, record.Replace('\n', ' '));
                continue;
            }
            if (first.StartsWith("larp: panic on thread "))
            {
                journal.Add(record.Contains("panic in a function that cannot unwind") ? "panic_cannot_unwind" :
                    record.Contains("index out of bounds") ? "panic_bounds" :
                    record.Contains("called `Result::unwrap()") ? "panic_unwrap" : "panic");
                var location = Regex.Match(first, @"[\\/]([a-z_]+)\.rs:([0-9]{1,6}):([0-9]{1,4}):$");
                if (location.Success && location.Groups[1].Value is "panicking" or "draw" or "make" or "host" or "fsr" or "shader_replace" or "kernel" or "frame")
                    journal.Add($"site:{location.Groups[1].Value}:{location.Groups[2].Value}:{location.Groups[3].Value}");
            }
            else if (first.StartsWith("host abort (")) journal.Add("host_abort");
            else if (Regex.Match(first, @"^larp: unhandled exception 0x([a-fA-F0-9]{8})\b") is { Success: true } exception)
                journal.Add("exception:" + exception.Groups[1].Value.ToLowerInvariant());
            else continue;
            foreach (Match frame in Regex.Matches(record, @"(?i)(Grand Theft Auto 6\.exe|[a-z0-9_.-]{1,80}\.(?:dll|exe))\+0x([0-9a-f]{1,8})\b"))
            {
                if (frames.Count >= 32) break;
                string module = Module(frame.Groups[1].Value);
                if (module != "other") frames.Add(module + ":" + frame.Groups[2].Value.ToLowerInvariant());
            }
        }
        return evidence with { Logs = logs with { Journal = journal.ToArray(), Stack = frames.ToArray() } };
    }

    public static CrashEvidence WithGpuFailure(CrashEvidence evidence, string message)
    {
        var match = DeviceReason.Match(message);
        if (!match.Success) return evidence;
        var signals = new SortedSet<string>(evidence.Signals, StringComparer.Ordinal) { "dxgi_device_removed" };
        if (message.Contains("; page fault at ", StringComparison.Ordinal)) signals.Add("dred_page_fault");
        var gpu = evidence.Gpu;
        if (gpu != null)
        {
            if (signals.Contains("dred_page_fault")) gpu = gpu with { Dred = "page_fault" };
            else if (message.Contains("no list was in flight and no page fault", StringComparison.Ordinal))
                gpu = gpu with { Dred = "no_active_list" };
        }
        return evidence with { Signals = signals.ToArray(), DxgiReason = Convert.ToUInt32(match.Groups[1].Value, 16), Gpu = gpu };
    }

    // Only consume the file dedicated to this session. Keep raw lines and addresses on the PC.
    public static CrashEvidence ReadTail(string path, string phase, int? elapsedSeconds = null)
    {
        var signals = new SortedSet<string>(StringComparer.Ordinal);
        int? workers = null, vram = null, width = null, height = null, renderWidth = null, renderHeight = null;
        string? failure = null, refused = null;
        bool cached = false, warming = false;
        string xefg = "unknown", manifest = "unknown";
        bool? guard = null;
        string[] active = [];
        var trace = new Queue<string>();
        var shadows = new SortedSet<string>(StringComparer.Ordinal);
        DateTimeOffset? start = null;
        try
        {
            const int tailLimit = 256 * 1024;
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            long end = file.Length;
            // Keep startup hardware and worker settings even after a long session.
            int headLength = end > tailLimit ? 64 * 1024 : 0;
            var head = new byte[headLength];
            file.ReadExactly(head);
            var tail = new byte[(int)Math.Min(end - headLength, tailLimit)];
            file.Position = end - tail.Length;
            file.ReadExactly(tail);
            string text = System.Text.Encoding.UTF8.GetString(tail);
            if (end > headLength + tail.Length)
            {
                string prefix = System.Text.Encoding.UTF8.GetString(head);
                int firstBreak = text.IndexOf('\n');
                text = prefix[..(prefix.LastIndexOf('\n') + 1)] + "\n" + (firstBreak < 0 ? "" : text[(firstBreak + 1)..]);
            }
            else if (headLength > 0) text = System.Text.Encoding.UTF8.GetString(head) + text;
            using var reader = new StringReader(text);
            string? pending = null;
            while (reader.ReadLine() is { } line)
            {
                var match = Record.Match(line.Contains('\x1b') ? Ansi.Replace(line, "") : line);
                if (!match.Success && pending != null && line.Length <= 2048)
                    failure = pending + " " + line;
                pending = null;
                if (line.Contains("pipeline blobs: created [", StringComparison.Ordinal) && line.Contains("from its blob", StringComparison.Ordinal))
                    cached = true;
                if (!match.Success) continue;
                string target = match.Groups[2].Value;
                string message = match.Groups[3].Value;
                if (DateTimeOffset.TryParse(line.Split(' ', 2)[0], out var time)) start ??= time;
                void Note(string code)
                {
                    long ms = start == null ? 0 : Math.Clamp((long)(time - start.Value).TotalMilliseconds, 0, 999999999);
                    if (trace.Count >= 72) trace.Dequeue();
                    trace.Enqueue($"{ms}:{code}");
                }
                if (match.Groups[1].Value != "INFO")
                {
                    string area = target.Split(':')[0] switch { "larp_gpu" => "gpu", "larp_hle" => "hle", "larp_loader" => "loader", _ => "other" };
                    Note((match.Groups[1].Value == "ERROR" ? "error:" : "warn:") + area);
                }
                if (!target.StartsWith("larp_gpu::", StringComparison.Ordinal)) continue;
                if (Regex.Match(message, @"^pipelines: shadow (variant|complete) worker=([0-9]{1,3}) shader=([0-9a-f]{16})\b") is { Success: true } shadow)
                {
                    string hash = shadow.Groups[3].Value;
                    if (shadow.Groups[1].Value == "variant") shadows.Add(hash);
                    else shadows.Remove(hash);
                    Note($"shadow_{shadow.Groups[1].Value}:{shadow.Groups[2].Value}:{hash}");
                }
                if (Regex.Match(message, "^shader replaced hash=\"([0-9a-f]{16})\"") is { Success: true } replacement)
                    Note("replace:" + replacement.Groups[1].Value);
                if (message.StartsWith("FSR: overriding") && Regex.Match(message, @"\bselected=([0-9]{1,3}\.[0-9]{1,3}\.[0-9]{1,3})\b") is { Success: true } fsr)
                    Note("fsr_start:" + fsr.Groups[1].Value);
                if (message.StartsWith("FSR: the title's upscaler context made")) Note("fsr_ready");
                if (message.StartsWith("frame interval:")) Note("frame_interval");
                if (message.StartsWith("the driver's compiler crashed")) Note("compiler_crash");
                if (message.StartsWith("pipelines: AMD shadow guard enabled mode=drain")) Note("guard_drain");
                if (message.StartsWith("pipelines: those of the title") && Regex.Match(message, @"\bqueued=([0-9]{1,9})\b") is { Success: true } queued)
                    Note("queued:" + queued.Groups[1].Value);
                if (message.StartsWith("host pipeline workers: started ") &&
                    Regex.Match(message, @"\bworkers=([0-9]{1,2})\b") is { Success: true } w)
                {
                    workers = int.Parse(w.Groups[1].Value);
                    guard ??= false;
                }
                if (message.StartsWith("pipelines: AMD shadow guard enabled")) guard = true;
                if (message.StartsWith("pipeline warm manifest: loaded")) manifest = "loaded";
                if (message.StartsWith("pipeline warm manifest: made under another")) manifest = "mismatch";
                if (message.StartsWith("pipeline warm manifest: off")) manifest = "off";
                if (message.StartsWith("host device: selected ") &&
                    Regex.Match(message, @"\bvram_mb=([0-9]{1,6})\b") is { Success: true } v)
                    vram = int.Parse(v.Groups[1].Value);
                if (message.StartsWith("pipelines: those of the title's creations")) warming = true;
                if (message.StartsWith("pipelines: every queued one is made"))
                {
                    Note("ready");
                    shadows.Clear();
                    warming = false;
                    cached |= Regex.IsMatch(message, @"\b(?:loaded_with_blob|skipped_with_blob)=[1-9]");
                }
                if (message.Contains("the world's load is over") || message.Contains("FSR: dispatched dimensions")) warming = false;
                if (message.StartsWith("XeFG: waiting")) xefg = "waiting";
                if (message.StartsWith("XeFG: frame inputs")) xefg = "accepted";
                if (message.StartsWith("XeFG: SDK reported presented frames") && message.Contains("frames_presented=2")) xefg = "presenting";
                if (Size.Match(message) is { Success: true } size &&
                    int.TryParse(size.Groups[1].Value, out int x) && int.TryParse(size.Groups[2].Value, out int y))
                    (width, height) = (x, y);
                if (Render.Match(message) is { Success: true } render)
                    (renderWidth, renderHeight) = (int.Parse(render.Groups[1].Value), int.Parse(render.Groups[2].Value));
                if (match.Groups[1].Value == "INFO") continue;
                if (message.StartsWith("host pipeline: refused") && Refused.Match(message) is { Success: true } r)
                    refused = r.Groups[1].Value;
                if (message.StartsWith("device removal: "))
                    active = Active.Matches(message).Select(m => m.Groups[1].Value).Distinct().Take(32).ToArray();
                if (message.Contains("device removed:", StringComparison.OrdinalIgnoreCase) ||
                    message.Contains("device removal reason:", StringComparison.OrdinalIgnoreCase))
                {
                    failure = message;
                    if (!DeviceReason.IsMatch(message)) pending = message;
                }
                if (message.StartsWith("stall: ", StringComparison.Ordinal) && target == "larp_gpu::stall")
                    signals.Add("engine_stall");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        if (warming) active = active.Concat(shadows).Distinct().Take(32).ToArray();
        if (warming && xefg != "presenting") phase = "shader_compilation";
        var evidence = new CrashEvidence(phase, signals.ToArray(), Gpu:
            new(workers, vram, width, height, xefg, "unknown", cached, refused, active,
                guard, manifest, renderWidth, renderHeight, elapsedSeconds), Logs: new(trace.ToArray(), [], []));
        return failure == null ? evidence : WithGpuFailure(evidence, failure);
    }
}
