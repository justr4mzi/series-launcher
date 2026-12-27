using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Security;
using System.Text.Json;
using LeonidaLauncher.Diagnostics;

string? testProfile = Environment.GetEnvironmentVariable("LEONIDA_LAUNCHER_PROFILE");
bool isolated = !string.IsNullOrEmpty(testProfile) && Path.IsPathFullyQualified(testProfile);
string profile = isolated ? testProfile! :
    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Grand Theft Auto VI Launcher");
string root = Path.Combine(profile, CrashProtocol.DiagnosticFolder);
string logDirectory = Path.Combine(profile, "logs", CrashProtocol.DiagnosticFolder);

try
{
    if (args is ["--recover"])
    {
        if (Directory.Exists(root)) await RecoverAndDeliver(new CrashReports(root));
        return 0;
    }
    if (args is ["--launch", var key, var engine, var metadata, .. var gameArguments] &&
        Guid.TryParseExact(key, "N", out Guid id) && IsEngine(engine))
    {
        await Supervise(id, engine, metadata, gameArguments);
        return 0;
    }
}
catch (Exception ex) when (LocalFailure(ex)) { return 1; }
return 2;

bool IsEngine(string path) => Path.IsPathFullyQualified(path) &&
    (CrashProtocol.IsTequila(path) ||
     Path.GetFileName(path).Equals(CrashProtocol.EngineName, StringComparison.OrdinalIgnoreCase) ||
     Path.GetFileName(path).Equals(CrashProtocol.VodkaEngineName, StringComparison.OrdinalIgnoreCase)) &&
    Path.GetFullPath(path).StartsWith(Path.TrimEndingDirectorySeparator(
        Path.GetFullPath(Path.Combine(profile, "engines-v1"))) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

async Task Supervise(Guid id, string engine, string metadata, string[] arguments)
{
    using var pipe = new NamedPipeClientStream(".", CrashProtocol.PipePrefix + id.ToString("N"),
        PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
    using var handshake = new CancellationTokenSource(TimeSpan.FromSeconds(18));
    await pipe.ConnectAsync(handshake.Token);
    byte[] permission = new byte[1];
    await pipe.ReadExactlyAsync(permission, handshake.Token);
    if (permission[0] != 1) return;

    var launch = new ProcessStartInfo(engine)
    {
        WorkingDirectory = Path.GetFileName(engine).Equals(CrashProtocol.EngineName,StringComparison.OrdinalIgnoreCase)
            ? Path.Combine(profile,"data") : Path.GetDirectoryName(engine)!,
        UseShellExecute = false,
        CreateNoWindow = true
    };
    foreach (string argument in arguments) launch.ArgumentList.Add(argument);
    string? embed=launch.Environment.EnvironmentValue("TEQUILA_NATIVE_EMBED_DIR");
    launch.RedirectStandardOutput=CrashProtocol.IsTequila(engine) && embed!=null;
    if (isolated) launch.Environment.Remove("LEONIDA_CRASH_TEST_ENDPOINT");
    CrashReports? store = null;
    CrashSession? session = null;
    try
    {
        if (JsonSerializer.Deserialize<CrashBuild>(Convert.FromBase64String(metadata)) is { } build)
        {
            store = new CrashReports(root);
            session = new(id, WindowsCrashEvidence.CurrentBoot()?.Id, DateTime.UtcNow, build);
            store.SaveSession(session);
            Directory.CreateDirectory(logDirectory);
            if (build.Engine is "amd" or "nvidia")
                launch.RedirectStandardError = true;
        }
    }
    catch (Exception ex) when (LocalFailure(ex)) { }

    Process? engineProcess;
    try { engineProcess = Process.Start(launch); }
    catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { engineProcess = null; }
    if (engineProcess is null)
    {
        await Send(-1);
        if (session is not null) store?.Discard(session);
        return;
    }

    using (engineProcess)
    {
        using var drainEnd = new CancellationTokenSource();
        Task output=launch.RedirectStandardOutput?CrashProtocol.ReadNativeOutput(engineProcess,embed!):Task.CompletedTask;
        Task drain = launch.RedirectStandardError ? CaptureErrors(engineProcess, LogPath(id), drainEnd.Token) : Task.CompletedTask;
        await Send(engineProcess.Id);
        Task exit = engineProcess.WaitForExitAsync();
        if (session is not null && store is not null)
        {
            session = session with { Pid = engineProcess.Id };
            try { store.SaveSession(session); }
            catch (Exception ex) when (LocalFailure(ex)) { }
            string? progress = launch.Environment.EnvironmentValue("LARP_LAUNCHER_SHADER_PROGRESS");
            while (true)
            {
                string phase = SamplePhase(engineProcess, progress, session.Phase);
                if (phase != session.Phase)
                {
                    session = session with { Phase = phase };
                    try { store.SaveSession(session); }
                    catch (Exception ex) when (LocalFailure(ex)) { }
                }
                if (exit.IsCompleted) break;
                await Task.WhenAny(exit, Task.Delay(750));
            }
        }
        await exit;
        drainEnd.CancelAfter(TimeSpan.FromSeconds(2));
        await drain;
        await Task.WhenAny(output,Task.Delay(2000));
        int code = engineProcess.ExitCode;
        await Send(code);
        pipe.Dispose();
        if (session is not null && store is not null)
        {
            if((session.Build.Engine=="amd" && code is 75 or 1223) ||
               (CrashProtocol.IsTequila(engine) && (code==76 || (embed!=null && File.Exists(Path.Combine(embed,"cancelled"))))))
            { store.Discard(session); return; }
            var evidence = code == 0 ? new CrashEvidence(session.Phase, []) : ReadEvidence(session, null);
            store.ObserveExit(session, code, evidence);
            await RecoverAndDeliver(store);
        }
    }

    async Task Send(int value)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await pipe.WriteAsync(BitConverter.GetBytes(value), timeout.Token);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException or OperationCanceledException) { }
    }
}

async Task RecoverAndDeliver(CrashReports store)
{
    var boot = WindowsCrashEvidence.CurrentBoot();
    store.Recover(boot?.Id, session => ReadEvidence(session, boot));
    PruneLogs();
    Uri? endpoint = isolated
        ? Uri.TryCreate(Environment.GetEnvironmentVariable("LEONIDA_CRASH_TEST_ENDPOINT"), UriKind.Absolute, out var test) &&
          test.IsLoopback && test.Scheme == "http" ? test : null
        : new Uri(CrashProtocol.Endpoint);
    if (endpoint is null) return;
    int delay = 5;
    while (store.HasReports && !await store.DeliverAsync(endpoint))
    {
        await Task.Delay(TimeSpan.FromSeconds(delay));
        delay = Math.Min(300, delay * 3);
    }
}

CrashEvidence ReadEvidence(CrashSession session, WindowsBoot? boot)
{
    double seconds = (DateTime.UtcNow - session.StartedUtc).TotalSeconds;
    // A reboot does not tell us when the process stopped.
    int? elapsed = boot == null && seconds is >= 0 and <= 604800 ? (int)seconds : null;
    var evidence = EngineCrashEvidence.ReadTail(LogPath(session.Id), session.Phase, elapsed);
    if (session.Pid > 0 && session.Build.Engine == "amd")
    {
        var records = GpuJournal.Read(profile, new DateTimeOffset(session.StartedUtc).ToUnixTimeSeconds(),
            session.Pid, new DateTimeOffset(boot?.StartedUtc ?? DateTime.UtcNow).ToUnixTimeSeconds());
        evidence = EngineCrashEvidence.WithJournal(evidence, records);
    }
    return WindowsCrashEvidence.AddSystemSignals(session, boot, evidence);
}

string LogPath(Guid id) => Path.Combine(logDirectory, id.ToString("N") + ".log");

void PruneLogs()
{
    try
    {
        if (!Directory.Exists(logDirectory)) return;
        var cutoff = DateTime.UtcNow.AddDays(-7);
        foreach (var file in new DirectoryInfo(logDirectory).EnumerateFiles("*.log"))
        {
            if (file.LastWriteTimeUtc < cutoff && Guid.TryParseExact(Path.GetFileNameWithoutExtension(file.Name), "N", out _))
                file.Delete();
        }
    }
    catch (Exception ex) when (LocalFailure(ex)) { }
}

static string SamplePhase(Process process, string? progress, string previous)
{
    if (previous == "game_window") return previous;
    try
    {
        process.Refresh();
        if (!process.HasExited && process.MainWindowHandle != IntPtr.Zero) return "game_window";
        if (progress is null) return previous;
        using var file = new FileStream(progress, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(file);
        return reader.ReadLine()?.Split(' ') switch
        {
            [_, _, "cache"] => "shader_cache",
            [_, _, "compile"] => "shader_compilation",
            _ => previous
        };
    }
    catch (Exception ex) when (LocalFailure(ex)) { return previous; }
}

static async Task CaptureErrors(Process process, string log, CancellationToken token)
{
    using var source = process.StandardError.BaseStream;
    try
    {
        using var file = new FileStream(log, FileMode.CreateNew, FileAccess.Write, FileShare.Read,
            bufferSize: 4096, FileOptions.Asynchronous);
        await source.CopyToAsync(file, 8192, token);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        // Keep draining even when the log directory is inaccessible, so the engine
        // cannot block on a full pipe.
        try { await source.CopyToAsync(Stream.Null, 8192, token); }
        catch (Exception failure) when (failure is IOException or OperationCanceledException) { }
    }
    catch (OperationCanceledException) { }
}

static bool LocalFailure(Exception error) => error is IOException or UnauthorizedAccessException or
    InvalidOperationException or OperationCanceledException or Win32Exception or SecurityException or
    JsonException or FormatException or ArgumentException or NotSupportedException;
