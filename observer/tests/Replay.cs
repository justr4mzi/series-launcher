using System.Text.Json;
using LeonidaLauncher.Diagnostics;

// Exercise the real parser and on-disk report without uploading or starting a game.
var root = Directory.CreateTempSubdirectory("series-replay-");
try
{
    const string stamp = "2026-01-01T00:00:00Z";
    const string reason = "no list was in flight and no page fault; device removed: erreur interne,\r\narrêt du pilote (0x887A0020)";
    const string failure = "larp: host GPU failure: Present (0x887A0005); " + reason;
    var title = root.CreateSubdirectory(Path.Combine("data", "7952987A"));
    long since = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 10;
    File.WriteAllText(Path.Combine(title.FullName, "crashes.log"),
        $"unix time {since - 1}, process 41\n{failure}\nunix time {since}, process 42\n{failure}\n" +
        $"unix time {since + 1}, process 43\nlarp: unhandled exception\n{failure}\n");
    Require(GpuJournal.LastFailure(root.FullName, since, 41) == null, "Stale PID");
    Require(GpuJournal.LastFailure(root.FullName, since, 43) == null, "Unrelated exception");
    var journal = GpuJournal.LastFailure(root.FullName, since, 42) ?? throw new Exception("Missing failure");
    var fallback = EngineCrashEvidence.WithGpuFailure(new("game_window", ["windows_display_reset"]), journal);
    Require(fallback.DxgiReason == 0x887A0020 && fallback.Signals.Contains("windows_display_reset"), "Lost journal evidence");

    string path = Path.Combine(root.FullName, "engine.log");
    File.WriteAllLines(path, [
        $"{stamp} INFO larp_gpu::pipeline::make: host pipeline workers: started workers=8",
        $"{stamp} INFO larp_gpu::pipeline::make: pipelines: AMD shadow guard enabled",
        $"{stamp} INFO larp_gpu::pipeline::make: pipelines: those of the title's creations in earlier runs are queued",
        $"{stamp} INFO larp_gpu::dlssfg: XeFG: waiting for compatible upscaler inputs output=[2560, 1440]",
        new string('x', 400000),
        $"{stamp} WARN larp_gpu::pipeline::host: host pipeline: refused error=PRIVATE shaders=[compute 0123456789abcdef]",
        $"{stamp} ERROR larp_gpu::host: device removal: make of {new string('a',32)} [compute abcdef0123456789] running for 12 ms",
        $"{stamp} ERROR larp_gpu::host: {reason}",
        $"{stamp} INFO larp_gpu::host: device removed: unrelated (0x887A0006)"
    ]);
    var evidence = EngineCrashEvidence.ReadTail(path, "game_window", 15);
    Require(evidence is { DxgiReason: 0x887A0020, ShaderHash: null, Phase: "shader_compilation",
        Signals: ["dxgi_device_removed"], Gpu: { Dred: "no_active_list", Workers: 8, XeFg: "waiting", Width: 2560,
        ShadowGuard: true, ElapsedSeconds: 15, RefusedCompute: "0123456789abcdef", CompilingCompute: ["abcdef0123456789"] } },
        "Multiline removal or shader context");
    var store = new CrashReports(root.FullName);
    var build = new CrashBuild("1.4.7", "amd", new string('a',40), new string('b',64), "1.0.2.1", 26100,
        0x1002, 0x744c, null, "fsr", "xefg-2x", false, true, true);
    var id = Guid.NewGuid();
    store.ObserveExit(new(id, null, DateTime.UtcNow, build), unchecked((int)0x887A0005), evidence);
    string body = File.ReadAllText(Path.Combine(root.FullName, $"{id:N}.report"));
    using var json = JsonDocument.Parse(body);
    Require(json.RootElement.GetProperty("schema").GetInt32() == 2 && !body.Contains("PRIVATE") &&
        !body.Contains("larp_gpu") && !body.Contains("erreur interne"), "Unexpected report contents");
    Console.WriteLine("Session isolation, multiline DXGI, compilation context and report filtering passed.");
}
finally { root.Delete(true); }

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}
