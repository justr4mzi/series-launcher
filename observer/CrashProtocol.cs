using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace LeonidaLauncher.Diagnostics;

internal sealed record CrashBuild(
    string LauncherVersion, string Engine, string EngineCommit, string EnginePackageSha256, string GameBuild, int WindowsBuild,
    ushort GpuVendor, ushort GpuDevice, string? DriverVersion, string Upscaler, string FrameGeneration,
    bool Menyoo, bool AsyncPipelines, bool Dred);

internal static class CrashProtocol
{
    public const string DiagnosticFolder = "crash-reports";
    public const string EngineName = "hustler.exe";
    public const string VodkaEngineName = "SeriesLauncher.Vodka.exe";
    public static bool IsTequila(string path) => Path.GetFileName(path).ToLowerInvariant() is "tequila.exe" or "tequila-native.exe";

    public static async System.Threading.Tasks.Task ReadNativeOutput(System.Diagnostics.Process process,string directory)
    {
        try
        {
            while(await process.StandardOutput.ReadLineAsync().ConfigureAwait(false) is string line)
            {
                if(!line.Contains("native: not used:",StringComparison.OrdinalIgnoreCase)) continue;
                try { File.WriteAllText(Path.Combine(directory,"reason.txt"),line); }
                catch(Exception e) when(e is IOException or UnauthorizedAccessException) { }
            }
        }
        catch(Exception e) when(e is IOException or InvalidOperationException) { }
    }
    public const string PipePrefix = "SeriesLauncher.Crash.";
    public const string StartupValue = "Series Launcher - Rapports de crash";
    public const string ObserverResource = "CrashObserver.exe";
    public const string ObserverName = "SeriesLauncher.CrashObserver-v6.3.2.exe";
    public const string Endpoint = "https://exciting-communication-production-45b64b80.up.railway.app/v1/crashes";

    public static string? EnvironmentValue(this IDictionary<string, string?> environment, string name) =>
        environment.TryGetValue(name, out string? value) ? value : null;
}

// LARP appends the fatal message synchronously before TerminateProcess.
// Ignore title output, older sessions and incomplete records.
internal static class GpuJournal
{
    private static readonly Regex Header = new(@"^unix time ([0-9]{1,12}), process ([0-9]{1,10})$",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    public static string? LastFailure(string profile, long since, int pid) =>
        Read(profile, since, pid, DateTimeOffset.UtcNow.ToUnixTimeSeconds())
            .LastOrDefault(s => s.StartsWith("larp: host GPU failure: ", StringComparison.Ordinal))?
            .Replace('\n', ' ');

    public static string[] Read(string profile, long since, int pid, long until)
    {
        try
        {
            string path = Path.Combine(profile, "data", "7952987A", "crashes.log");
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            byte[] tail = new byte[(int)Math.Min(file.Length, 512 * 1024)];
            long start = file.Length - tail.Length;
            file.Position = start;
            file.ReadExactly(tail);
            using var lines = new StringReader(System.Text.Encoding.UTF8.GetString(tail));
            if (start != 0) lines.ReadLine();
            var entries = new Queue<string>();
            bool matching = false;
            var record = new System.Text.StringBuilder();
            void Finish()
            {
                if (record.Length == 0) return;
                if (entries.Count == 6) entries.Dequeue();
                entries.Enqueue(record.ToString());
                record.Clear();
            }
            while (lines.ReadLine() is { } line)
            {
                var match = Header.Match(line);
                if (match.Success)
                {
                    Finish();
                    matching = long.TryParse(match.Groups[1].Value, out long time) && time >= since && time <= until
                        && int.TryParse(match.Groups[2].Value, out int process) && pid > 0 && pid == process;
                    continue;
                }
                if (!matching) continue;
                if (line.Length == 0 || record.Length + line.Length > 16384) { matching = false; continue; }
                if (record.Length != 0) record.Append('\n');
                record.Append(line);
            }
            Finish();
            return entries.ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { return []; }
    }
}
