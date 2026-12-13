using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace LeonidaLauncher.Diagnostics;

internal sealed record CrashBuild(
    string LauncherVersion, string Engine, string EngineCommit, string EnginePackageSha256, string GameBuild, int WindowsBuild,
    ushort GpuVendor, ushort GpuDevice, string? DriverVersion, string Upscaler, string FrameGeneration,
    bool Menyoo, bool AsyncPipelines, bool Dred);

internal static class CrashProtocol
{
    public const string DiagnosticFolder = "crash-reports";
    public const string EngineName = "Grand Theft Auto 6.exe";
    public const string VodkaEngineName = "SeriesLauncher.Vodka.exe";
    public const string PipePrefix = "SeriesLauncher.Crash.";
    public const string StartupValue = "Series Launcher - Rapports de crash";
    public const string ObserverResource = "CrashObserver.exe";
    public const string ObserverName = "SeriesLauncher.CrashObserver-v1.4.7.exe";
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

    public static string? LastFailure(string profile, long since, int? pid = null)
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
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            string? last = null;
            bool continued = false;
            while (lines.ReadLine() is { } line)
            {
                var match = Header.Match(line);
                if (continued && !match.Success && line.Length <= 2048)
                    last += " " + line;
                continued = false;
                if (!match.Success || !long.TryParse(match.Groups[1].Value, out long time) ||
                    time < since || time > now || !int.TryParse(match.Groups[2].Value, out int process) ||
                    process <= 0 || (pid.HasValue && pid.Value != process)) continue;
                string? text = lines.ReadLine();
                last = text?.StartsWith("larp: host GPU failure: ", StringComparison.Ordinal) == true ? text : null;
                // FormatMessage can wrap a localized DXGI reason before its HRESULT.
                int position = last?.LastIndexOf("device removed:", StringComparison.OrdinalIgnoreCase) ?? -1;
                continued = position >= 0 && !last.AsSpan(position).Contains("0x887A", StringComparison.OrdinalIgnoreCase);
            }
            return last;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { return null; }
    }
}
