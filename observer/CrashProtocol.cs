using System.Collections.Generic;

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
    public const string ObserverName = "SeriesLauncher.CrashObserver-v1.2.0.exe";
    public const string Endpoint = "https://exciting-communication-production-45b64b80.up.railway.app/v1/crashes";

    public static string? EnvironmentValue(this IDictionary<string, string?> environment, string name) =>
        environment.TryGetValue(name, out string? value) ? value : null;
}
