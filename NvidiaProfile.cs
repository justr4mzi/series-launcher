using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace LeonidaLauncher;

internal static class NvidiaProfile
{
    public static async Task<string?> Ensure(string executable, GraphicsCard gpu)
    {
        int recommended = RecommendedMiB(gpu);
        if (recommended == 0) return null;

        try
        {
            int? current = await ReadMiB(executable);
            if (current is null) return "Impossible de vérifier le profil NVIDIA.";
            if (current >= recommended || LauncherFiles.GameRunning()) return null;

            var info = new ProcessStartInfo(executable)
            {
                WorkingDirectory = Path.GetDirectoryName(executable)!,
                UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden
            };
            foreach (string arg in new[] { "nv-profile", "--only-current", "--mb", recommended.ToString(CultureInfo.InvariantCulture) })
                info.ArgumentList.Add(arg);
            using var process = Process.Start(info);
            if (process is null) return "Impossible d’ouvrir l’outil de profil NVIDIA.";
            await process.WaitForExitAsync();
            return process.ExitCode == 0 && await ReadMiB(executable) >= recommended
                ? null : "Le réglage NVIDIA n’a pas été appliqué. Un profil partagé ou prédéfini est conservé.";
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return "Autorisation Windows refusée : profil NVIDIA inchangé.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception or OperationCanceledException)
        {
            return "Impossible de configurer le profil NVIDIA.";
        }
    }

    internal static int RecommendedMiB(GraphicsCard gpu)
    {
        ulong mib = gpu.DedicatedVideoBytes >> 20;
        if (gpu.Vendor != 0x10de || mib < 8 * 1024) return 0;
        return mib >= 12 * 1024 ? 2048 : 1024;
    }

    private static async Task<int?> ReadMiB(string executable)
    {
        var info = new ProcessStartInfo(executable)
        {
            WorkingDirectory = Path.GetDirectoryName(executable)!, UseShellExecute = false,
            CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        info.ArgumentList.Add("nv-profile");
        info.ArgumentList.Add("--only-current");
        using var process = Process.Start(info);
        if (process is null) return null;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
        try { await Task.WhenAll(stdout, stderr, process.WaitForExitAsync(timeout.Token)); }
        catch (OperationCanceledException) { if (!process.HasExited) process.Kill(); throw; }
        if (process.ExitCode != 0) return null;
        const string marker = ", shader heap ";
        string text = (await stdout).Trim();
        int offset = text.LastIndexOf(marker, StringComparison.Ordinal);
        if (offset < 0) return null;
        string value = text[(offset + marker.Length)..];
        if (value.StartsWith("not set (the driver's 512 MiB)", StringComparison.Ordinal)) return 512;
        int end = value.IndexOf(" MiB", StringComparison.Ordinal);
        return end > 0 && int.TryParse(value[..end], NumberStyles.None, CultureInfo.InvariantCulture, out int size) ? size : null;
    }
}
