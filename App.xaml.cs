using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;

namespace LeonidaLauncher;

public partial class App : Application
{
    private const string MutexName = @"Local\LeonidaLauncher.UI";
    private Mutex? instance;

    protected override async void OnStartup(StartupEventArgs e)
    {
        string? executable = Environment.ProcessPath;
        if (executable is not null && e.Args is ["--apply-update", var processId, var target] && int.TryParse(processId, out int parentId))
        {
            try
            {
                try
                {
                    using var parent = Process.GetProcessById(parentId);
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                    await parent.WaitForExitAsync(timeout.Token);
                }
                catch (ArgumentException) { }
                using var installMutex = new Mutex(false, MutexName);
                if (!TryAcquire(installMutex)) throw new InvalidOperationException("Le lanceur est déjà ouvert.");
                try { LauncherUpdate.ApplyDownloaded(executable, target); }
                finally { installMutex.ReleaseMutex(); }
                LauncherUpdate.Relaunch(target, executable);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception or InvalidOperationException or OperationCanceledException)
            {
                MessageBox.Show("Impossible de terminer la mise à jour. Tu peux rouvrir le lanceur habituel.", "Mise à jour");
            }
            Shutdown();
            return;
        }

        instance = new Mutex(false, MutexName);
        if (!TryAcquire(instance))
        {
            MessageBox.Show("Le lanceur est déjà ouvert.", "Grand Theft Auto VI");
            Shutdown();
            return;
        }

        base.OnStartup(e);
        if (executable is not null &&
            (Path.GetFileNameWithoutExtension(executable).StartsWith("Mise à jour Grand Theft Auto VI", StringComparison.OrdinalIgnoreCase) ||
             e.Args.Contains("--update", StringComparer.OrdinalIgnoreCase)))
        {
            if (await LauncherUpdate.Run(executable) is { } updated)
            {
                instance.ReleaseMutex();
                try { LauncherUpdate.RelaunchOffline(updated.Target, updated.Backup); }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
                {
                    MessageBox.Show("Mise à jour installée. Rouvre le lanceur habituel.", "Mise à jour");
                }
            }
            Shutdown();
            return;
        }

        if (executable is not null)
        {
            LauncherUpdate.Remember(executable);
            LauncherUpdate.RegisterStartMenu(executable);
        }
        var window = new MainWindow();
        if (executable is not null && e.Args is ["--finish-update", var cleanup])
        {
            LauncherUpdate.RefreshInstalledIcon(executable);
            async void FinishUpdate(object? sender, EventArgs args)
            {
                window.ContentRendered -= FinishUpdate;
                await LauncherUpdate.CleanDownload(cleanup, executable);
            }
            window.ContentRendered += FinishUpdate;
        }
        else if (executable is not null && e.Args is ["--finish-offline-update", var backup])
        {
            void FinishOfflineUpdate(object? sender, EventArgs args)
            {
                window.ContentRendered -= FinishOfflineUpdate;
                LauncherUpdate.CleanOfflineBackup(backup, executable);
            }
            window.ContentRendered += FinishOfflineUpdate;
        }
        window.Show();
    }

    private static bool TryAcquire(Mutex mutex)
    {
        try { return mutex.WaitOne(0); }
        catch (AbandonedMutexException) { return true; }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        instance?.Dispose();
        base.OnExit(e);
    }
}
