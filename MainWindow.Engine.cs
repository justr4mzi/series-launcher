using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace LeonidaLauncher;

public partial class MainWindow
{
    private bool nvidiaChecked;
    private async Task EnsureNvidiaProfile(string bin)
    {
        if (nvidiaChecked) return;
        string executable = Path.Combine(bin, "tequila.exe");
        if (await HustlerDownload.Hash(executable, default) != Tequila.Hash)
            throw new InvalidDataException("Moteur NVIDIA endommagé.");
        string? result = await NvidiaProfile.Ensure(executable);
        nvidiaChecked = true;
        if (IsLoaded && result != null) SettingsError.Text = result;
    }

    private async Task<string?> PrepareEngine(GraphicsCard gpu, Preferences config, bool plus, bool colours)
    {
        string engine = gpu.Engine;
        bool ready = LauncherFiles.EngineReady(engine, config.MenyooEnabled, config.ViEmotesEnabled,
            plus, config.CarLogosEnabled, config.MusicRadio, colours);
        if (!ready && !await DownloadEngine(engine)) return null;
        return await Task.Run(() => LauncherFiles.EnginePath(engine, config.MenyooEnabled, config.ViEmotesEnabled,
            plus, config.CarLogosEnabled, config.MusicRadio, colours));
    }

    private async Task<bool> DownloadEngine(string engine)
    {
        var package = LauncherFiles.Packages.Info(engine);
        string label = $"Moteur {engine.ToUpperInvariant()} · {package.Size / 1e6:N0} Mo";
        var title = new TextBlock { Text = label, FontSize = 19 };
        var bar = new ProgressBar { Height = 12, Margin = new Thickness(0, 18, 0, 12), Maximum = package.Size };
        var details = new TextBlock { TextWrapping = TextWrapping.Wrap, MinHeight = 52 };
        var retry = new Button { Content = "Réessayer", Width = 120, Height = 34, Margin = new Thickness(0,0,10,0) };
        var stop = new Button { Content = "Annuler", Width = 120, Height = 34 };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Children = { retry, stop } };
        var window = new Window { Owner = this, Title = label, Width = 490, SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel { Margin = new Thickness(24), Children = { title, bar, details, buttons } } };
        bool wasBusy = busy, wasEnabled = Play.IsEnabled, closing = false;
        CancellationTokenSource? active = null;
        TaskCompletionSource<bool>? choice = null;
        void Cancel()
        {
            if (choice != null) choice.TrySetResult(false);
            else active?.Cancel();
        }
        stop.Click += (_, _) => Cancel();
        retry.Click += (_, _) => choice?.TrySetResult(true);
        window.Closing += (_, e) => { if (!closing) { e.Cancel = true; Cancel(); } };
        Play.IsEnabled = false;
        if (!wasBusy) SetBusy(true);
        try
        {
            cacheScanCancel?.Cancel();
            await cleanupTask;
            for (;;)
            {
                using var cancel = new CancellationTokenSource();
                active = cancel;
                choice = null;
                retry.Visibility = Visibility.Collapsed;
                stop.Content = "Annuler";
                details.Text = "Vérification du moteur…";
                var meter = new DownloadMeter();
                double rate = 0;
                var progress = new Progress<(long Done, long Total)>(sample =>
                {
                    if (active != cancel || cancel.IsCancellationRequested) return;
                    bar.Value = sample.Done;
                    if (meter.Sample(sample.Done, sample.Total, out double speed)) rate = speed;
                    details.Text = DownloadMeter.Percent(sample.Done, sample.Total) + " · " +
                        (sample.Done == sample.Total ? "Vérification SHA-256…" : DownloadMeter.Details(sample.Done, sample.Total, rate));
                });
                if (!window.IsVisible) window.Show();
                try
                {
                    await LauncherFiles.Packages.EnsureAsync(engine, progress, cancel.Token);
                    cancel.Token.ThrowIfCancellationRequested();
                    return true;
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or
                    UnauthorizedAccessException or OperationCanceledException)
                {
                    active = null;
                    details.Text = ex switch
                    {
                        OperationCanceledException => "Téléchargement annulé. Tu peux reprendre où tu en étais.",
                        HttpRequestException { StatusCode: null } => "Connecte-toi à Internet une fois pour télécharger le moteur de ta carte.",
                        _ => ex.Message
                    };
                    choice = new(TaskCreationOptions.RunContinuationsAsynchronously);
                    stop.Content = "Fermer";
                    retry.Visibility = Visibility.Visible;
                    if (!await choice.Task) { Status.Text = details.Text; return false; }
                }
            }
        }
        finally
        {
            active = null;
            closing = true;
            window.Close();
            Play.IsEnabled = wasEnabled;
            if (!wasBusy) SetBusy(false);
        }
    }
}
