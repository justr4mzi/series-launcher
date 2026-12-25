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
    private static string MutexName => LauncherFiles.IsolatedProfile ? @"Local\LeonidaLauncher.UI.Test" : @"Local\LeonidaLauncher.UI";
    private Mutex? instance;

    protected override async void OnStartup(StartupEventArgs e)
    {
        ShutdownMode=ShutdownMode.OnExplicitShutdown;
        if (LargePagePolicy.Elevated)
        {
            LauncherDialog.ShowPrompt("Relance Series Launcher sans « Exécuter en tant qu’administrateur ».", "Series Launcher");
            Shutdown();
            return;
        }
        string? executable = Environment.ProcessPath;
        (string Source, string Digest)? desktopMove = null;
        if (executable is not null && e.Args is ["--finish-desktop-shortcut", var original, var digest, var parentText] &&
            !LauncherFiles.IsolatedProfile && int.TryParse(parentText, out int launcherPid) && launcherPid > 0 &&
            DesktopShortcut.IsFinishRequest(executable, original, digest))
        {
            try
            {
                await DesktopShortcut.WaitForParent(launcherPid);
                desktopMove = (original, digest);
            }
            catch (Exception ex) when (ex is Win32Exception or OperationCanceledException) { Shutdown(); return; }
        }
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
                LauncherDialog.ShowPrompt("Impossible de terminer la mise à jour. Tu peux rouvrir le lanceur habituel.", "Mise à jour");
            }
            Shutdown();
            return;
        }

        instance = new Mutex(false, MutexName);
        if (!TryAcquire(instance))
        {
            LauncherDialog.ShowPrompt("Le lanceur est déjà ouvert.", "Grand Theft Auto VI");
            Shutdown();
            return;
        }

        base.OnStartup(e);
        if (executable is not null &&
            (Path.GetFileNameWithoutExtension(executable).StartsWith("Mise à jour Grand Theft Auto VI", StringComparison.OrdinalIgnoreCase) ||
             e.Args.Contains("--update", StringComparer.OrdinalIgnoreCase)))
        {
            if (await LauncherUpdate.Run(executable) is { } targetPath)
            {
                instance.ReleaseMutex();
                try { LauncherUpdate.Relaunch(targetPath); }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
                {
                    LauncherDialog.ShowPrompt("Mise à jour installée. Rouvre le lanceur habituel.", "Mise à jour");
                }
            }
            Shutdown();
            return;
        }

        if (executable is not null && !LauncherFiles.IsolatedProfile)
        {
            if (desktopMove is null && await DesktopShortcut.Offer(executable))
            {
                Shutdown();
                return;
            }
            LauncherUpdate.Remember(executable);
        }
        var window = new MainWindow();
        MainWindow=window;
        ShutdownMode=ShutdownMode.OnLastWindowClose;
        if (executable is not null && !LauncherFiles.IsolatedProfile)
        {
            void RegisterAfterRender(object? sender, EventArgs args)
            {
                window.ContentRendered -= RegisterAfterRender;
                LauncherUpdate.RegisterStartMenu(executable);
                CrashMonitor.ResumePending();
            }
            window.ContentRendered += RegisterAfterRender;
        }
        if (executable is not null && desktopMove is { } moved)
        {
            async void FinishMove(object? sender, EventArgs args)
            {
                window.ContentRendered -= FinishMove;
                await DesktopShortcut.Finish(executable, moved.Source, moved.Digest);
            }
            window.ContentRendered += FinishMove;
        }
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
