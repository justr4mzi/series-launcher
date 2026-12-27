using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Reflection;
using System.Security;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using LeonidaLauncher.Diagnostics;
using Microsoft.Win32;

namespace LeonidaLauncher;

internal sealed record GameLaunchResult(Process? Process, int ExitCode = 0,string? LogPath=null,Task<string?>? DirectFailure=null);

internal static class CrashMonitor
{
    private const string StartupKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string DisplayDrivers = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
    private static readonly Regex VersionNumber = new(@"^[0-9]+(?:\.[0-9]+){1,3}$", RegexOptions.CultureInvariant);
    private static string ObserverPath => Path.Combine(LauncherFiles.Root, CrashProtocol.DiagnosticFolder, CrashProtocol.ObserverName);

    public static void ResumePending()
    {
        if (LauncherFiles.IsolatedProfile || !File.Exists(ObserverPath)) return;
        try { using var worker = Process.Start(ObserverStart(ObserverPath, "--recover")); }
        catch (Exception ex) when (LocalFailure(ex)) { }
    }

    public static async Task<GameLaunchResult> StartGameAsync(ProcessStartInfo game, GraphicsCard gpu, Preferences config)
    {
        var metadata = await Task.Run(() => Prepare(game, gpu, config));
        if (LauncherFiles.GameRunning()) throw new InvalidOperationException("Un jeu est déjà en cours.");
        if (metadata is null) return StartDirect(game);
        Guid launchId = Guid.NewGuid();
        string logPath=Path.Combine(LauncherFiles.Logs,CrashProtocol.DiagnosticFolder,launchId.ToString("N")+".log");
        using var pipe = new NamedPipeServerStream(CrashProtocol.PipePrefix + launchId.ToString("N"),
            PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var start = ObserverStart(ObserverPath, "--launch");
        start.WorkingDirectory = game.WorkingDirectory;
        start.ArgumentList.Add(launchId.ToString("N"));
        start.ArgumentList.Add(game.FileName);
        start.ArgumentList.Add(metadata);
        foreach (string arg in game.ArgumentList) start.ArgumentList.Add(arg);
        start.Environment.Clear();
        foreach (var pair in game.Environment) start.Environment[pair.Key] = pair.Value;
        if (LauncherFiles.IsolatedProfile)
            start.Environment["LEONIDA_LAUNCHER_PROFILE"] = LauncherFiles.Root;

        Process? observer;
        try { observer = Process.Start(start); }
        catch (Exception ex) when (LocalFailure(ex)) { return StartDirect(game); }
        using (observer)
        {
            if (observer is null) return StartDirect(game);
            using (var handshake = new CancellationTokenSource(TimeSpan.FromSeconds(8)))
            {
                try { await pipe.WaitForConnectionAsync(handshake.Token); }
                catch (Exception ex) when (ex is IOException or OperationCanceledException) { return StartDirect(game); }
            }
            // Until this byte is sent, the observer cannot have launched the game.
            if (LauncherFiles.GameRunning()) throw new InvalidOperationException("Un jeu est déjà en cours.");
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(18));
            await pipe.WriteAsync(new byte[] { 1 }, timeout.Token);
            var buffer = new byte[sizeof(int)];
            await pipe.ReadExactlyAsync(buffer, timeout.Token);
            int pid = BitConverter.ToInt32(buffer);
            if (pid <= 0) throw new InvalidOperationException("Le moteur n’a pas démarré.");
            try
            {
                var process=Process.GetProcessById(pid);
                // Retain a handle so Windows keeps the exit code available after the observer exits.
                try { _=process.Handle; return new(process,LogPath:logPath); }
                catch { process.Dispose(); throw; }
            }
            catch (Exception e) when(e is ArgumentException or InvalidOperationException or Win32Exception)
            {
                // Fast exits can reach the observer before the UI opens the process handle.
                await pipe.ReadExactlyAsync(buffer, timeout.Token);
                return new(null, BitConverter.ToInt32(buffer),logPath);
            }
        }
    }

    private static GameLaunchResult StartDirect(ProcessStartInfo game)
    {
        string? embed=game.Environment.EnvironmentValue("TEQUILA_NATIVE_EMBED_DIR");
        game.RedirectStandardOutput=CrashProtocol.IsTequila(game.FileName) && embed!=null;
        game.RedirectStandardError=Path.GetFileName(game.FileName).Equals(CrashProtocol.EngineName,StringComparison.OrdinalIgnoreCase);
        var process=Process.Start(game) ?? throw new InvalidOperationException("Le moteur n’a pas démarré.");
        if(game.RedirectStandardOutput) _=CrashProtocol.ReadNativeOutput(process,embed!);
        return new(process,DirectFailure:game.RedirectStandardError?Hustler.ReadFailure(process.StandardError):null);
    }

    private static string? Prepare(ProcessStartInfo game, GraphicsCard gpu, Preferences config)
    {
        try
        {
            var assembly = Assembly.GetExecutingAssembly();
            string engine = gpu.Engine;
            using Stream? package = assembly.GetManifestResourceStream(engine + ".zip");
            if (package is null || !InstallObserver(assembly)) return null;
            string packageHash = LauncherFiles.PackageHash(engine, package);
            string gamePath = Path.Combine(config.GameFolder,LauncherFiles.GameName);
            string? gameBuild = FileVersionInfo.GetVersionInfo(gamePath).FileVersion;
            if (!IsVersionNumber(gameBuild))
            {
                using var executable = File.OpenRead(gamePath);
                gameBuild = Convert.ToHexString(SHA256.HashData(executable)).ToLowerInvariant();
            }
            string engineCommit = engine switch
            {
                "amd" => Hustler.EngineHash[..40], // Hustler DLL fingerprint
                "nvidia" when CrashProtocol.IsTequila(game.FileName) => Tequila.Hash[..40],
                _ => LauncherFiles.NvidiaRevision
            };
            string upscaler = game.Environment.EnvironmentValue("LARP_UPSCALER") switch
            {
                "fsr" => "fsr",
                "dlss" => "dlss",
                "xess" => "xess",
                _ => "off"
            };
            string frameGeneration = (game.Environment.EnvironmentValue("LARP_FRAME_GENERATOR"),
                game.Environment.EnvironmentValue("LARP_FRAME_GENERATION")) switch
            {
                ("dlss", "3x") => "dlss-3x",
                ("dlss", "2x") => "dlss-2x",
                ("xefg" or "xess", "3x") => "xefg-3x",
                ("xefg", "2x") when game.Environment.EnvironmentValue("SERIES_NATIVE_X3") == "1" => "xefg-3x",
                ("xefg" or "xess", "2x") => "xefg-2x",
                _ => "off"
            };
            var metadata = new CrashBuild(assembly.GetName().Version!.ToString(3), engine, engineCommit, packageHash,
                gameBuild!, Environment.OSVersion.Version.Build, (ushort)gpu.Vendor, (ushort)gpu.Device, gpu.DriverVersion ?? FindDriver(gpu),
                upscaler, frameGeneration, config.MenyooEnabled, game.Environment.EnvironmentValue("LARP_ASYNC_PIPELINES") == "1",
                game.Environment.EnvironmentValue("LARP_D3D12_DRED") == "1");
            if (!LauncherFiles.IsolatedProfile) RegisterRecovery();
            return Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(metadata));
        }
        catch (Exception ex) when (LocalFailure(ex)) { return null; }
    }

    private static bool InstallObserver(Assembly assembly)
    {
        using Stream? resource = assembly.GetManifestResourceStream(CrashProtocol.ObserverResource);
        if (resource is null) return false;
        string destination = ObserverPath;
        if (File.Exists(destination) && new FileInfo(destination).Length == resource.Length)
        {
            using var current = File.OpenRead(destination);
            if (SHA256.HashData(current).AsSpan().SequenceEqual(SHA256.HashData(resource))) return true;
            resource.Position = 0;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        string staged = destination + $".{Guid.NewGuid():N}.tmp";
        try
        {
            using (var file = File.Create(staged)) resource.CopyTo(file);
            File.Move(staged, destination, overwrite: true);
            return true;
        }
        finally { File.Delete(staged); }
    }

    private static void RegisterRecovery()
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(StartupKey);
            string command = $"\"{ObserverPath}\" --recover";
            if (!Equals(key?.GetValue(CrashProtocol.StartupValue), command))
                key?.SetValue(CrashProtocol.StartupValue, command, RegistryValueKind.String);
        }
        catch (Exception ex) when (LocalFailure(ex)) { }
    }

    private static string? FindDriver(GraphicsCard gpu)
    {
        try
        {
            using var root = Registry.LocalMachine.OpenSubKey(DisplayDrivers);
            if (root is null) return null;
            string device = $@"pci\ven_{gpu.Vendor:x4}&dev_{gpu.Device:x4}";
            string subsystem = $"&subsys_{gpu.Subsystem:x8}";
            var candidates = new System.Collections.Generic.List<(string Version, bool Exact)>();
            foreach (string name in root.GetSubKeyNames())
            {
                if (name.Length != 4 || !name.All(char.IsAsciiDigit)) continue;
                try
                {
                    using var adapter = root.OpenSubKey(name);
                    if (adapter?.GetValue("MatchingDeviceId") is string match &&
                        match.StartsWith(device, StringComparison.OrdinalIgnoreCase) &&
                        adapter.GetValue("DriverVersion") is string driver && IsVersionNumber(driver))
                        candidates.Add((driver, match.Contains(subsystem, StringComparison.OrdinalIgnoreCase)));
                }
                catch (Exception ex) when (LocalFailure(ex)) { }
            }
            string[] exact = candidates.Where(candidate => candidate.Exact).Select(candidate => candidate.Version).Distinct().ToArray();
            if (exact.Length == 1) return exact[0];
            string[] possible = candidates.Select(candidate => candidate.Version).Distinct().ToArray();
            return possible.Length == 1 ? possible[0] : null;
        }
        catch (Exception ex) when (LocalFailure(ex)) { return null; }
    }

    private static bool IsVersionNumber(string? value) => value is { Length: <= 20 } && VersionNumber.IsMatch(value);

    private static ProcessStartInfo ObserverStart(string path, string mode)
    {
        var info = new ProcessStartInfo(path)
        {
            WorkingDirectory = Path.GetDirectoryName(path)!,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        info.ArgumentList.Add(mode);
        return info;
    }

    private static bool LocalFailure(Exception error) => error is IOException or UnauthorizedAccessException or
        InvalidOperationException or Win32Exception or SecurityException or ArgumentException or NotSupportedException;
}
