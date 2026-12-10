using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace LeonidaLauncher;

internal static class NvidiaProfile
{
    public static async Task<string?> Ensure(string executable)
    {
        try
        {
            int result = await Run(executable, elevated: false);
            if (result is 0 or 3) return null;
            if (result != 2) return "Impossible de vérifier le profil NVIDIA.";
            if (LauncherFiles.GameRunning()) return null;

            return await Run(executable, elevated: true) == 0
                ? null : "Le réglage NVIDIA n’a pas été appliqué.";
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

    private static async Task<int> Run(string executable, bool elevated)
    {
        var info = new ProcessStartInfo(executable)
        {
            WorkingDirectory = Path.GetDirectoryName(executable)!, UseShellExecute = elevated,
            CreateNoWindow = !elevated, WindowStyle = ProcessWindowStyle.Hidden
        };
        if (elevated) info.Verb = "runas";
        info.ArgumentList.Add("nvprofile");
        using var process = Process.Start(info) ?? throw new IOException("Impossible d’ouvrir l’outil de profil NVIDIA.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try { await process.WaitForExitAsync(elevated ? CancellationToken.None : timeout.Token); }
        catch (OperationCanceledException) { if (!process.HasExited) process.Kill(); throw; }
        return process.ExitCode;
    }
}
