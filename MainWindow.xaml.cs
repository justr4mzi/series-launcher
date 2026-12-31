using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.ComponentModel;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace LeonidaLauncher;

public partial class MainWindow : Window
{
    private static readonly int[] TorrentConnectionLimits = { 100, 200, 300, 500 };
    private Preferences saved = LauncherFiles.Load();
    private string gameFolder = "";
    private bool ready;
    private bool busy;
    private bool trailerReady;
    private bool launchInProgress;
    private string? importPath;
    private bool importIsZip;
    private SaveSlots? creatingSecondSave;
    private string? importTarget;
    private LauncherUpdate.Release? availableUpdate;
    private bool updateOfferPending;
    private bool checkingNvidia;
    private GameInstall? gameInstaller;
    private string installDestination = "";
    private CancellationTokenSource? gameDownload;
    private bool closeAfterDownload;
    private readonly DispatcherTimer inputTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool checkingInput;

    public MainWindow()
    {
        InitializeComponent();
        foreach (var toggle in new[] { XeOff, XeDouble, FramePlus, DlssOff, DlssDouble, DlssTriple, Limit20Fps, Limit25Fps, Limit30Fps })
            toggle.Checked += (_, _) => RefreshCapLabel();
        FramePlus.Checked += (_, _) => preferTriple = true;
        XeDouble.Checked += (_, _) => preferTriple = false;
        try
        {
            if (LauncherFiles.MediaPath("gta.ico") is { } icon)
            {
                Icon = BitmapFrame.Create(new Uri(icon), BitmapCreateOptions.IgnoreImageCache, BitmapCacheOption.OnLoad);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // Windows can still use the icon embedded in the EXE.
        }
        UpdateTrailer();
        var area = SystemParameters.WorkArea;
        Width = Math.Min(Width, area.Width - 24);
        Height = Math.Min(Height, area.Height - 24);
        Left = area.Left + (area.Width - Width) / 2;
        Top = area.Top + (area.Height - Height) / 2;
        Loaded += Initialize;
        Activated += (_, _) => TryOfferCache();
        StateChanged += (_, _) =>
        {
            UpdateTrailer();
            inputTimer.IsEnabled = !mediaSuspended && WindowState != WindowState.Minimized && InputMode.SelectedItem is InputChoice { Key: "auto" };
        };
        inputTimer.Tick += (_, _) => RefreshAutomaticInput();
        Closed += (_, _) => { inputTimer.Stop(); cacheScanCancel?.Cancel(); };
        Closing += (_, e) =>
        {
            if (busy)
            {
                closeAfterDownload = gameDownload is not null;
                PauseGameInstall();
                e.Cancel = true;
            }
        };
    }

    private async void Initialize(object sender, RoutedEventArgs e)
    {
        Loaded -= Initialize;
        MainContent.IsEnabled = false;
        try
        {
            var hardware = Task.Run(() => (Hardware.Cards(), Hardware.Memory(), ReadDisplays()));
            var images = Task.Run(() => (ReadImage("poster.jpg"), ReadImage("logo-download.png")));
            gameFolder = saved.GameFolder;
            Fullscreen.IsChecked = saved.Fullscreen;
            preferTriple = saved.FramePlus;
            (saved.NativeFps switch { 20 => Limit20Fps, 25 => Limit25Fps, _ => Limit30Fps }).IsChecked = true;
            (saved.SeriesX ? SeriesX : SeriesS).IsChecked = true;
            (saved.MaximumQuality ? MaximumQuality : saved.MaxGraphics ? MaxGraphics : NativeGraphics).IsChecked = true;
            MouseSensitivity.Value = saved.MouseSensitivity;
            AimSensitivity.Value = saved.AimSensitivity;
            InvertMouseY.IsChecked = saved.InvertMouseY;
            InvertWheel.IsChecked = saved.InvertWheel;
            (!saved.NvidiaXeFg && !saved.LegacyNvidia ? DlssOff : saved.DlssTriple ? DlssTriple : DlssDouble).IsChecked = true;
            Native1080p.IsChecked = saved.Native1080p;
            Native1440p.IsChecked = saved.Native1440p;
            InputMode.ItemsSource = LauncherFiles.InputChoices;
            InputMode.SelectedItem = LauncherFiles.InputChoices.FirstOrDefault(choice => choice.Key == saved.Input) ?? LauncherFiles.InputChoices[0];

            var (cards, ram, screens) = await hardware;
            if (!IsLoaded) return;
            if (ram is { Warn: true, MaxPageMiB: ulong page } memory)
            {
                MemoryAdvice.Text = $"RAM + fichier d’échange : {(memory.RamMiB + page) / 1024.0:0.#} Gio. " +
                    "Sous 56 Gio, le chargement peut échouer. Dans Avancé → Mémoire virtuelle, active la gestion automatique.";
                MemoryWarning.Visibility = Visibility.Visible;
            }
            var choices = cards.Select(card => new GraphicsChoice(
                cards.Count(c => c.Vendor == card.Vendor) > 1 ? $"{card.Name} (GPU {card.Index})" : card.Brand, card)).ToList();
            if (choices.Count == 0) choices.Add(new GraphicsChoice("Aucun GPU détecté", null));
            Gpu.ItemsSource = choices;
            Gpu.SelectedItem = choices.FirstOrDefault(c => c.Card?.Key == saved.Gpu) ??
                               choices.FirstOrDefault(c => c.Card is { } card &&
                                   (saved.Gpu == card.ModelKey || saved.Gpu?.StartsWith(card.ModelKey + "|dxgi=", StringComparison.Ordinal) == true)) ??
                               choices.FirstOrDefault(c => c.Card?.Brand.Equals(saved.Gpu, StringComparison.OrdinalIgnoreCase) == true) ??
                               choices.FirstOrDefault(c => c.Card?.Vendor is 0x1002 or 0x10de) ?? choices[0];
            Monitor.ItemsSource = screens;
            Monitor.SelectedItem = SelectDisplay(screens, saved.DisplayTarget);
            PopulateResolutions(saved.Resolution);
            ready = true;
            MainContent.IsEnabled = true;
            RefreshGraphicsOptions();

            if (!HasGame())
            {
                ShowMissingGame();
            }
            if (cards.Count == 0) Status.Text = "Aucune carte AMD ou NVIDIA détectée.";

            var updates = CheckUpdates();
            _ = CheckNvidia();
            _ = ScanAfterStartup(updates);
            var (poster, logo) = await images;
            if (!IsLoaded || mediaSuspended) return;
            Poster.Source = poster;
            Logo.Source = logo;
            if (Logo.Source is not null)
            {
                Logo.Visibility = Visibility.Visible;
                NeutralLogo.Visibility = Visibility.Collapsed;
            }
            string? trailerPath = await LauncherFiles.TrailerPath();
            if (!IsLoaded || mediaSuspended) return;
            if (trailerPath is null)
            {
                Sound.Visibility = Visibility.Collapsed;
                return;
            }
            Trailer.Source = new Uri(trailerPath);
            trailerReady = true;
            UpdateTrailer();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            if (!ready) MainContent.IsEnabled = true;
            Status.Text = "Le lanceur n’a pas pu préparer ses fichiers locaux.";
        }
    }

    private async Task ScanAfterStartup(Task updates)
    {
        await Task.Delay(1500);
        await updates;
        if (!IsLoaded) return;
        OfferModSecurity();
        RefreshPageStatus();
        pageOfferPending = NvidiaSelected && !LauncherFiles.IsolatedProfile &&
            LargePagePolicy.Recommend(LargePagePolicy.InstalledMiB(), saved.LargePages, saved.LargePagesOfferSeen);
        if (pageOfferPending) TryOfferCache();
        if (!IsLoaded || cachePreview != null || cacheScanCancel != null || busy ||
            CacheOverlay.Visibility == Visibility.Visible) return;
        if(Gpu.SelectedItem is GraphicsChoice {Card:{} gpu}) await AutoClean(gpu);
    }

    private Task cleanupTask=Task.CompletedTask;
    private async Task AutoClean(GraphicsCard gpu)
    {
        using var cancel=new System.Threading.CancellationTokenSource();
        cacheScanCancel=cancel;
        try { await (cleanupTask=Task.Run(()=>EngineCache.Automatic(gpu.Engine,cancel.Token))); }
        finally { if(cacheScanCancel==cancel) cacheScanCancel=null; }
    }

    private static BitmapImage? ReadImage(string file)
    {
        string? path = LauncherFiles.MediaPath(file);
        if (path is null) return null;
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.UriSource = new Uri(path);
        image.EndInit();
        image.Freeze();
        return image;
    }

    private async Task CheckUpdates()
    {
        if (LauncherFiles.IsolatedProfile) return;
        if (Environment.ProcessPath is not { } executable) return;
        try
        {
            availableUpdate = await LauncherUpdate.Check(executable);
            if (IsLoaded && availableUpdate is { } update)
            {
                ShowUpdate.Content = $"Mise à jour {update.Version.ToString(3)} disponible";
                ShowUpdate.Visibility = Visibility.Visible;
                updateOfferPending = true;
                OpenUpdateOffer();
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or IOException or InvalidOperationException or KeyNotFoundException)
        {
            // Offline and unavailable releases leave the launcher usable.
        }
    }

    private void OpenUpdateOffer()
    {
        if (busy || checkingNvidia || SettingsOverlay.Visibility == Visibility.Visible || CacheOffer.Visibility == Visibility.Visible || CacheOverlay.Visibility == Visibility.Visible || GameInstallOverlay.Visibility == Visibility.Visible ||
            ImportOverlay.Visibility == Visibility.Visible || SaveSlotsOverlay.Visibility == Visibility.Visible ||
            availableUpdate is not { } update) return;
        updateOfferPending = false;
        UpdateDescription.Text = $"La version {update.Version.ToString(3)} est disponible sur GitHub. Installe-la pour mettre à jour le lanceur et le rouvrir automatiquement.";
        UpdateProgress.Visibility = Visibility.Collapsed;
        UpdateOverlay.Visibility = Visibility.Visible;
        MainContent.IsEnabled = false;
        InstallUpdate.Focus();
    }

    private void ShowUpdateOffer(object sender, RoutedEventArgs e) => OpenUpdateOffer();

    private void DismissUpdate(object sender, RoutedEventArgs e)
    {
        if (busy) return;
        UpdateOverlay.Visibility = Visibility.Collapsed;
        MainContent.IsEnabled = true;
        ShowUpdate.Focus();
        TryOfferCache();
    }

    private void UpdateKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || busy) return;
        DismissUpdate(sender, e);
        e.Handled = true;
    }

    private async void InstallUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (busy || checkingNvidia || availableUpdate is not { } update || Environment.ProcessPath is not { } executable) return;
        bool restarting = false;
        SetBusy(true);
        try
        {
            UpdateProgress.Value = 0;
            UpdateProgress.Visibility = Visibility.Visible;
            UpdateDescription.Text = "Téléchargement depuis GitHub…";
            await LauncherUpdate.DownloadAndStart(update, executable, new Progress<(long Bytes, long Total, double Rate)>(sample =>
            {
                if (!busy) return;
                UpdateProgress.Value = 100d * sample.Bytes / sample.Total;
                string kind = sample.Total < update.Size ? "Mise à jour différentielle" : "Téléchargement complet";
                UpdateDescription.Text = sample.Bytes == sample.Total ? "Vérification et préparation de la mise à jour…" :
                    $"{kind} · {DownloadMeter.Percent(sample.Bytes,sample.Total)}\n{DownloadMeter.Details(sample.Bytes,sample.Total,sample.Rate)}";
            }));
            restarting = true;
            busy = false;
            System.Windows.Application.Current.Shutdown();
        }
        catch (InvalidOperationException ex) { UpdateDescription.Text = ex.Message; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or HttpRequestException or OperationCanceledException or UnauthorizedAccessException or Win32Exception)
        {
            UpdateDescription.Text = "Mise à jour interrompue. Tu peux réessayer ou continuer avec la version actuelle.";
        }
        finally
        {
            if (!restarting)
            {
                UpdateProgress.Visibility = Visibility.Collapsed;
                SetBusy(false);
            }
        }
    }

    private async Task CheckNvidia()
    {
        if (busy || checkingNvidia || Gpu.SelectedItem is not GraphicsChoice { Card: { } gpu } ||
            gpu.Vendor != 0x10de || LauncherFiles.IsolatedProfile || LauncherFiles.GameRunning()) return;
        checkingNvidia = true;
        Play.IsEnabled = false;
        try
        {
            var config = saved;
            bool plus = FramePlusModule.UseX3(gpu, config);
            // On a multi-GPU PC the initial selection may only be a default.
            if (Gpu.Items.OfType<GraphicsChoice>().Any(c => c.Card?.Engine == "amd") &&
                !LauncherFiles.EngineReady(gpu.Engine, config.MenyooEnabled, config.ViEmotesEnabled, plus,
                    config.CarLogosEnabled, config.MusicRadio, config.NeedsVise)) return;
            string? bin = await PrepareEngine(gpu, config, plus, config.NeedsVise);
            if (bin == null) return;
            if (!IsLoaded || (Gpu.SelectedItem as GraphicsChoice)?.Card != gpu) return;
            await EnsureNvidiaProfile(bin);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
        {
            if (IsLoaded) SettingsError.Text = "Impossible de préparer le profil NVIDIA.";
        }
        finally
        {
            checkingNvidia = false;
            Play.IsEnabled = true;
            if (IsLoaded && (Gpu.SelectedItem as GraphicsChoice)?.Card != gpu) _ = CheckNvidia();
            if (IsLoaded && updateOfferPending) OpenUpdateOffer();
            TryOfferCache();
        }
    }

    private bool HasGame() => !string.IsNullOrWhiteSpace(gameFolder) &&
        File.Exists(Path.Combine(gameFolder, LauncherFiles.GameName));

    private void ShowMissingGame()
    {
        MissingGame.Visibility = Visibility.Visible;
        LoadInstaller();
        ShowGameInstall.Visibility = gameInstaller is null ? Visibility.Collapsed : Visibility.Visible;
        ChooseGame.Content = gameInstaller is null ? "Choisir le dossier du jeu…" : "J’ai déjà le jeu / Reprendre…";
    }

    private void LoadInstaller()
    {
        try { gameInstaller ??= GameInstall.Load(); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException)
        {
            GameFolderError.Text = "La source d’installation est indisponible sur ce lanceur.";
        }
    }

    private void ShowInstaller(object sender, RoutedEventArgs e) => OpenInstaller();

    private void OpenInstaller()
    {
        if (busy || gameInstaller is null) return;
        if (string.IsNullOrWhiteSpace(installDestination))
            installDestination = !string.IsNullOrWhiteSpace(saved.InstallDestination) && Path.IsPathFullyQualified(saved.InstallDestination)
                ? GameInstall.RestoreDestination(saved.InstallDestination) : gameInstaller.DefaultDestination();
        TorrentIncomingConnections.IsChecked = saved.TorrentIncomingConnections;
        TorrentTcpOnly.IsChecked = saved.TorrentTcpOnly;
        TorrentConnectionLimit.ItemsSource = TorrentConnectionLimits;
        TorrentConnectionLimit.SelectedItem = TorrentConnectionLimits.Contains(saved.TorrentConnectionLimit)
            ? saved.TorrentConnectionLimit : Preferences.DefaultTorrentConnectionLimit;
        RefreshInstallDestination();
        GameInstallOverlay.Visibility = Visibility.Visible;
        MainContent.IsEnabled = false;
        StartGameInstall.Focus();
    }

    private void RefreshInstallDestination()
    {
        if (gameInstaller is null) return;
        InstallFolder.Text = installDestination;
        GameInstallProgress.Visibility = Visibility.Collapsed;
        TransferStats.Visibility = Visibility.Collapsed;
        StartGameInstall.IsEnabled = true;
        StartGameInstall.Content = "Installer";
        try
        {
            long free = gameInstaller.FreeSpace(installDestination);
            bool resume = GameInstall.HasStagedDownload(installDestination);
            if (resume) StartGameInstall.Content = "Reprendre";
            string volume = $"{GameInstall.FormatSize(gameInstaller.Size)} au total · {GameInstall.FormatSize(free)} libres sur {Path.GetPathRoot(installDestination)}";
            GameInstallStatus.Text = resume ? $"Téléchargement retrouvé. Les fichiers existants seront réutilisés.\n{volume}" : volume;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            StartGameInstall.IsEnabled = false;
            GameInstallStatus.Text = "Choisis un disque local disponible qui accepte les fichiers de plus de 4 Go.";
        }
    }

    private void BrowseInstallFolder(object sender, RoutedEventArgs e)
    {
        if (busy) return;
        var picker = new Microsoft.Win32.OpenFolderDialog { Title = "Choisis un dossier d’installation ou un dossier .download à reprendre" };
        if (picker.ShowDialog(this) != true) return;
        installDestination = GameInstall.DestinationFromSelection(picker.FolderName);
        RefreshInstallDestination();
    }

    private void InstallerKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || busy || gameDownload is not null || TorrentConnectionLimit.IsDropDownOpen) return;
        DismissInstaller(sender, e);
        e.Handled = true;
    }

    private void DismissInstaller(object sender, RoutedEventArgs e)
    {
        if (gameDownload is not null)
        {
            PauseGameInstall();
            return;
        }
        GameInstallOverlay.Visibility = Visibility.Collapsed;
        SetBusy(false);
    }

    private void PauseGameInstall()
    {
        if (gameDownload is not { IsCancellationRequested: false } download) return;
        CloseGameInstall.IsEnabled = false;
        GameInstallProgress.IsIndeterminate = true;
        GameInstallStatus.Text = "Mise en pause… Enregistrement de la progression.";
        download.Cancel();
    }

    private void ShowTransfer(GameInstall.Progress sample, long size)
    {
        bool pending = sample.Message != null && sample.Bytes == 0 && sample.TorrentSources == null;
        GameInstallProgress.IsIndeterminate = pending;
        GameInstallProgress.Value = 100d * sample.Bytes / size;
        TransferStats.Visibility = pending ? Visibility.Collapsed : Visibility.Visible;
        TransferPercent.Text = DownloadMeter.Percent(sample.Bytes, size);
        TransferRate.Text = DownloadMeter.Details(sample.Bytes,size,sample.BytesPerSecond);
        string volume = $"{GameInstall.FormatSize(sample.Bytes)} / {GameInstall.FormatSize(size)}";
        string? status = sample.Message ?? sample.TorrentSources;
        GameInstallStatus.Text = pending ? sample.Message : status == null ? volume : $"{volume}\n{status}";
    }

    private async void InstallGame(object sender, RoutedEventArgs e)
    {
        if (busy || gameInstaller is null) return;
        GameInstall installer = gameInstaller;
        string destination = GameInstall.NormalizeDestination(installDestination);
        using var cancellation = new CancellationTokenSource();
        gameDownload = cancellation;
        SetBusy(true);
        ChangeInstallFolder.IsEnabled = StartGameInstall.IsEnabled = false;
        TorrentIncomingConnections.IsEnabled = TorrentTcpOnly.IsEnabled = TorrentConnectionLimit.IsEnabled = false;
        CloseGameInstall.Content = "Mettre en pause";
        GameInstallStatus.Text = "Vérification de l’espace disponible…";
        GameInstallProgress.Value = 0;
        TransferStats.Visibility = Visibility.Collapsed;
        GameInstallProgress.IsIndeterminate = true;
        GameInstallProgress.Visibility = Visibility.Visible;
        try
        {
            bool allowIncomingConnections = TorrentIncomingConnections.IsChecked == true;
            bool tcpOnly = TorrentTcpOnly.IsChecked == true;
            int connectionLimit = (int)TorrentConnectionLimit.SelectedItem;
            var preference = saved with
            {
                InstallDestination = destination,
                TorrentIncomingConnections = allowIncomingConnections,
                TorrentTcpOnly = tcpOnly,
                TorrentConnectionLimit = connectionLimit
            };
            LauncherFiles.Save(preference);
            saved = preference;
            var progress = new Progress<GameInstall.Progress>(sample =>
            {
                if (gameDownload != cancellation || cancellation.IsCancellationRequested) return;
                ShowTransfer(sample, installer.Size);
            });
            string installed = await Task.Run(() => installer.Download(destination, progress, cancellation.Token,
                allowIncomingConnections, tcpOnly, connectionLimit));
            UseGameFolder(installed);
            GameInstallOverlay.Visibility = Visibility.Collapsed;
            Status.Text = "Installation terminée. Le jeu est prêt.";
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            GameInstallStatus.Text = "Téléchargement en pause. Les pièces vérifiées sont conservées.";
        }
        catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or IOException)
        { GameInstallStatus.Text = ex.Message; }
        catch (Exception ex) when (ex is HttpRequestException or UnauthorizedAccessException or Win32Exception or
            JsonException or OperationCanceledException or MonoTorrent.TorrentException)
        { GameInstallStatus.Text = "Installation interrompue. Vérifie le disque et la connexion, puis clique sur Reprendre. Les fichiers déjà écrits sont conservés."; }
        finally
        {
            gameDownload = null;
            TransferRate.Text = "";
            GameInstallProgress.IsIndeterminate = false;
            StartGameInstall.Content = GameInstall.HasStagedDownload(destination) ? "Reprendre" : "Installer";
            ChangeInstallFolder.IsEnabled = StartGameInstall.IsEnabled = true;
            TorrentIncomingConnections.IsEnabled = TorrentTcpOnly.IsEnabled = TorrentConnectionLimit.IsEnabled = true;
            CloseGameInstall.Content = "Retour";
            CloseGameInstall.IsEnabled = true;
            SetBusy(false);
            if (closeAfterDownload) Close();
        }
    }

    private static Display[] ReadDisplays()
    {
        var names = Hardware.MonitorNames(out var ids);
        return Forms.Screen.AllScreens.OrderByDescending(s => s.Primary)
            .Select(s => new Display(s, names.GetValueOrDefault(s.DeviceName))
                { DeviceId = ids.GetValueOrDefault(s.DeviceName) ?? "" }).ToArray();
    }

    private static Display? SelectDisplay(Display[] screens, string? target)
    {
        if (!string.IsNullOrEmpty(target))
        {
            var selected = screens.FirstOrDefault(s => string.Equals(s.Preference, target, StringComparison.OrdinalIgnoreCase));
            if (selected != null) return selected;
        }
        return screens.FirstOrDefault(s => s.IsPrimary) ?? screens.FirstOrDefault();
    }

    private void PopulateResolutions(string preferred)
    {
        if (Monitor.SelectedItem is not Display display) return;
        var modes = new[] { new SizeChoice(1920, 1080), new SizeChoice(2560, 1440), new SizeChoice(3840, 2160) };
        Resolution.ItemsSource = modes;
        Resolution.SelectedItem = modes.FirstOrDefault(s => s.Key == preferred) ??
                                  modes.LastOrDefault(s => s.Width <= display.Width && s.Height <= display.Height) ?? modes[0];
    }

    private void ResolutionChanged(object sender, SelectionChangedEventArgs e)
    {
        bool scaleChoice=NvidiaSelected && !saved.LegacyNvidia && (FramePlus.IsChecked!=true || DlssOptions.Visibility==Visibility.Visible);
        Native1080p.Visibility = !scaleChoice && Resolution.SelectedItem is SizeChoice { Is1080p: true }
            ? Visibility.Visible
            : Visibility.Collapsed;
        Native1440p.Visibility = !scaleChoice && Resolution.SelectedItem is SizeChoice { Is1440p: true }
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    // Keep the preferred multiplier when generation is disabled or the GPU changes.
    private bool preferTriple;
    private void RefreshCapLabel()
    {
        bool dlss = (Gpu.SelectedItem as GraphicsChoice)?.Card?.IsRtx50 == true;
        bool generated = dlss ? saved.LegacyNvidia || DlssOff.IsChecked!=true : XeOff.IsChecked != true;
        bool triple = dlss ? DlssTriple.IsChecked == true : FramePlusModule.Native && FramePlus.IsChecked == true;
        int target = (Limit20Fps.IsChecked == true ? 20 : Limit25Fps.IsChecked == true ? 25 : 30) * (generated ? (triple ? 3 : 2) : 1);
        FpsTarget.Text = $"Cible : {target} FPS";
        int hz = (Monitor.SelectedItem as Display)?.RefreshHz ?? 0;
        ScreenLabel.Text = hz > 1 && hz + 1 < target
            ? $"Écran · {hz} Hz" : "Écran";
        ScreenLabel.ToolTip = hz > 1 && hz + 1 < target
            ? $"Choisis un écran à {target} Hz ou plus pour afficher toutes les images." : null;
    }

    private void RefreshGraphicsOptions()
    {
        ResolutionChanged(this,null!);
        RefreshCapLabel();
        var choice = Gpu.SelectedItem as GraphicsChoice;
        bool rtx50 = choice?.Card?.IsRtx50 == true;
        DlssOff.Visibility=saved.LegacyNvidia?Visibility.Collapsed:Visibility.Visible;
        if(rtx50 && saved.LegacyNvidia && DlssOff.IsChecked==true) DlssDouble.IsChecked=true;
        GenerationLabel.Text=choice?.Card is {Vendor:0x10de} nv && !saved.LegacyNvidia && Tequila.DlssFg(nv) ? "DLSS 2× / XeFG 3×":"XeFG";
        DlssOptions.Visibility = rtx50 ? Visibility.Visible : Visibility.Collapsed;
        XeFg.Visibility = rtx50 ? Visibility.Collapsed : Visibility.Visible;
        bool supportsX3 = FramePlusModule.Native && choice?.Card is not null && !rtx50;
        FramePlus.Visibility = supportsX3
            ? Visibility.Visible : Visibility.Collapsed;
        SettingsError.Text = choice?.Card is null ? "Aucune carte de cette marque détectée sur ce PC." : "";
    }

    private void MonitorChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ready)
        {
            PopulateResolutions("");
            RefreshCapLabel();
        }
    }

    private void GpuChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ready && e.RemovedItems.Count != 0 && e.RemovedItems[0] is GraphicsChoice { Card: { } previous })
            saved = saved.WithXeFg(previous, previous.IsRtx50?DlssOff.IsChecked!=true:XeOff.IsChecked != true);
        if (Gpu.SelectedItem is GraphicsChoice { Card: { IsRtx50: false } current })
            (!saved.XeFgFor(current) ? XeOff : preferTriple && FramePlusModule.Native ? FramePlus : XeDouble).IsChecked = true;
        if (ready)
        {
            RefreshGraphicsOptions();
            RefreshPageStatus();
            _ = CheckNvidia();
        }
    }

    private void InputChanged(object sender, SelectionChangedEventArgs e)
    {
        var choice = InputMode.SelectedItem as InputChoice;
        bool automatic = choice?.Key == "auto";
        AutoInputStatus.Visibility = automatic ? Visibility.Visible : Visibility.Collapsed;
        inputTimer.IsEnabled = !mediaSuspended && automatic && WindowState != WindowState.Minimized;
        if (automatic)
        {
            AutoInputStatus.Text = "Détection des commandes…";
            RefreshAutomaticInput();
        }
        bool supportsMouse = choice is { Mode: not "pad" };
        MouseOptionsButton.Visibility = supportsMouse ? Visibility.Visible : Visibility.Collapsed;
        PadOptionsButton.Visibility = choice is { Mode: "pad" } ? Visibility.Visible : Visibility.Collapsed;
        if (!supportsMouse) ShowMouseOptions(false);
        if (!ready || choice is null || saved.Input == choice.Key) return;
        try
        {
            var config = saved with { Input = choice.Key };
            LauncherFiles.Save(config);
            saved = config;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status.Text = "Le mode de commandes n’a pas pu être mémorisé.";
        }
    }

    private async void RefreshAutomaticInput()
    {
        if (checkingInput || InputMode.SelectedItem is not InputChoice { Key: "auto" }) return;
        checkingInput = true;
        try
        {
            var detected = await Task.Run(LauncherFiles.DetectAutomaticInput);
            if (IsLoaded && InputMode.SelectedItem is InputChoice { Key: "auto" })
                AutoInputStatus.Text = $"Détecté : {detected.Label}";
        }
        finally { checkingInput = false; }
    }

    private void ToggleMouseOptions(object sender, RoutedEventArgs e)
    {
        bool show = MouseOptions.Visibility != Visibility.Visible;
        ShowMouseOptions(show);
        if (show) MouseSensitivity.Focus();
        else MouseOptionsButton.Focus();
    }

    private void ShowMouseOptions(bool show)
    {
        GeneralOptions.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        MouseOptions.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ResetMouseOptions(object sender, RoutedEventArgs e)
    {
        var defaults = new Preferences();
        MouseSensitivity.Value = defaults.MouseSensitivity;
        AimSensitivity.Value = defaults.AimSensitivity;
        InvertMouseY.IsChecked = defaults.InvertMouseY;
        InvertWheel.IsChecked = defaults.InvertWheel;
    }

    private void BrowseGame(object sender, RoutedEventArgs e)
    {
        var picker = new Microsoft.Win32.OpenFolderDialog { Title = "Choisis le dossier du jeu ou un dossier .download à reprendre" };
        if (picker.ShowDialog(this) != true) return;
        SelectGameFolder(picker.FolderName);
    }

    private void SelectGameFolder(string folder)
    {
        string selected = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        string destination = GameInstall.NormalizeDestination(selected);
        if (selected == destination && File.Exists(Path.Combine(selected, LauncherFiles.GameName)))
        {
            UseGameFolder(selected);
            return;
        }
        if (selected != destination || GameInstall.HasStagedDownload(destination) ||
            GameInstall.HasStagedDownload(GameInstall.Destination(destination)))
        {
            LoadInstaller();
            if (gameInstaller is not null)
            {
                installDestination = GameInstall.DestinationFromSelection(selected);
                OpenInstaller();
                return;
            }
        }
        GameFolderError.Text = $"Le fichier {LauncherFiles.GameName} est absent de ce dossier.";
        ShowMissingGame();
    }

    private void UseGameFolder(string folder)
    {
        gameFolder = folder;
        try
        {
            var config = saved with { GameFolder = gameFolder };
            LauncherFiles.Save(config);
            saved = config;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status.Text = "Le dossier choisi n’a pas pu être mémorisé.";
        }
        GameFolderError.Text = "";
        MissingGame.Visibility = Visibility.Collapsed;
        SettingsError.Text = "";
        Dispatcher.InvokeAsync(OfferModSecurity);
    }

    private bool securityOpen;
    private void OfferModSecurity()
    {
        if(saved.AntivirusOfferSeen || !HasGame() || LauncherFiles.IsolatedProfile || !IsLoaded ||
           !IsActive || !MainContent.IsEnabled || updateOfferPending || checkingNvidia ||
           MoreButton.ContextMenu.IsOpen || OwnedWindows.Count!=0 || MouseOptions.Visibility==Visibility.Visible) return;
        try
        {
            using var status=Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows Defender");
            if(status==null || status.GetValue("PassiveMode") is int mode && mode!=0 ||
               status.GetValue("DisableAntiSpyware") is int disabled && disabled!=0) return;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return; }
        ShowModSecurity(this,new RoutedEventArgs());
    }

    private void ShowModSecurity(object sender,RoutedEventArgs args)
    {
        if(securityOpen || busy || LauncherFiles.GameRunning()) return;
        securityOpen=true;
        try
        {
            bool open=LauncherDialog.SecurityNotice().Ask(this);
            saved=saved with {AntivirusOfferSeen=true};
            LauncherFiles.Save(saved);
            if(open) Process.Start(new ProcessStartInfo("windowsdefender:"){UseShellExecute=true});
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or Win32Exception or InvalidOperationException)
        { Status.Text="Sécurité des mods : "+ex.Message; }
        finally { securityOpen=false; }
    }

    private void ShowFolders(object sender, RoutedEventArgs e)
    {
        if (busy) return;
        RefreshMenu(MoreButton.ContextMenu);
        MainContent.IsEnabled = false;
        SettingsOverlay.Visibility = Visibility.Visible;
        SelectSettingsTab(0);
        CloseSettings.Focus();
    }

    private void MoreMenuOpening(object sender, ContextMenuEventArgs e)
    {
        e.Handled = true;
        ShowFolders(sender,e);
    }

    private void RefreshMenu(ContextMenu menu)
    {
        foreach (var item in menu.Items.OfType<MenuItem>())
        {
            if (item.Tag is "MusicRadio")
                foreach (var service in item.Items.OfType<MenuItem>()) service.IsChecked = (string)service.Tag == saved.MusicRadio;
            if (!item.IsCheckable) continue;
            if (item.Tag is "LargePages")
            {
                bool available = NvidiaSelected && LargePagePolicy.Supported;
                item.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
                item.IsChecked = available && saved.LargePages;
            }
            else if (item.Tag is "ViceNeon" or "ViceNights" or "ViceHybrid")
            {
                item.IsChecked = item.Tag switch {
                    "ViceHybrid"=>saved.ViceHybrid,
                    "ViceNights"=>!saved.ViceHybrid && saved.ViceNights,
                    _=>!saved.ViceHybrid && !saved.ViceNights && saved.ViceNeon };
            }
            else if (item.Tag is "Distance")
            {
                bool forced = MaximumQuality.IsChecked == true || MaxGraphics.IsChecked == true;
                item.IsChecked = forced || saved.DrawDistance150;
                item.IsEnabled = !forced;
                item.Header = MaximumQuality.IsChecked == true ? "Distance d’affichage 150 % (Maximal)" :
                    forced ? "Distance d’affichage 150 % (PS5 Pro)" : "Distance d’affichage 150 %";
            }
            else item.IsChecked = item.Tag switch
            {
                "VintagePack" => saved.OwnsVintageViceCity,
                "UltimatePack" => saved.OwnsUltimateUpgrade,
                "ViEmotes" => saved.ViEmotesEnabled,
                "Menyoo" => saved.MenyooEnabled,
                "CarLogos" => saved.CarLogosEnabled, "ExtendedShops"=>saved.ExtendedShops, "Kziox"=>saved.Kziox,
                "KzTextures"=>saved.KzTextures,
                _ => false
            };
        }
    }

    private void ToggleVivid(object sender, RoutedEventArgs e)
    {
        var item = (MenuItem)sender;
        bool kz=item.Tag is "Kziox" && item.IsChecked;
        bool conflict=kz && saved.ViEmotesEnabled;
        var config = saved with { Kziox=kz, ViEmotesEnabled=!kz && saved.ViEmotesEnabled, ViceHybrid = item.Tag is "ViceHybrid" && item.IsChecked,
            ViceNeon = item.Tag is "ViceNeon" && item.IsChecked,
            ViceNights = item.Tag is "ViceNights" && item.IsChecked };
        try
        {
            LauncherFiles.Save(config);
            saved = config;
            RefreshMenu(MoreButton.ContextMenu);
            Status.Text = conflict ? MusicRadio.Conflict : kz ? "KZIOX Real au prochain lancement." : config.ViEmotesEnabled && item.IsChecked ? EmotesColourNotice :
                config.ViceHybrid ? "Vice Hybride au prochain lancement." :
                config.ViceNights ? "Vice Nights au prochain lancement." :
                config.ViceNeon ? "Vice City Neon au prochain lancement." :
                "Couleurs d’origine au prochain lancement.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            RefreshMenu(MoreButton.ContextMenu);
            Status.Text = "Impossible d'enregistrer le mode de couleurs.";
        }
    }

    private void ToggleDistance(object sender, RoutedEventArgs e)
    {
        if (MaximumQuality.IsChecked == true || MaxGraphics.IsChecked == true) return;
        var item = (MenuItem)sender;
        var config = saved with { DrawDistance150 = item.IsChecked };
        try
        {
            LauncherFiles.Save(config);
            saved = config;
            Status.Text = item.IsChecked ? "Distance d’affichage à 150 % au prochain lancement."
                : "Distance d’affichage personnalisée désactivée.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            item.IsChecked = saved.DrawDistance150;
            Status.Text = "Impossible d’enregistrer la distance d’affichage.";
        }
    }

    private void ToggleOwnedPack(object sender, RoutedEventArgs e)
    {
        var item = (MenuItem)sender;
        bool vintage = item.Tag is "VintagePack";
        string name = vintage ? "Vintage Vice City" : "Édition Ultimate";
        var config = vintage ? saved with { OwnsVintageViceCity = item.IsChecked }
                             : saved with { OwnsUltimateUpgrade = item.IsChecked };
        try
        {
            LauncherFiles.Save(config);
            saved = config;
            Status.Text = item.IsChecked ? $"{name} : déclaré au prochain lancement. Voir Pause → Boutique."
                                         : $"{name} : désactivé au prochain lancement.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            item.IsChecked = vintage ? saved.OwnsVintageViceCity : saved.OwnsUltimateUpgrade;
            Status.Text = $"Impossible d’enregistrer le réglage de {name}.";
        }
    }

    private void SelectRadio(object sender, RoutedEventArgs e)
    {
        var item=(MenuItem)sender;
        string service=(string)item.Tag;
        bool conflict=service!="" && saved.ViEmotesEnabled;
        var next=saved with { MusicRadio=service, ViEmotesEnabled=saved.ViEmotesEnabled && service=="" };
        try {
            LauncherFiles.Save(next);
            saved=next;
            Status.Text=conflict ? MusicRadio.Conflict : $"Radio musicale : {item.Header}";
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {Status.Text=ex.Message;}
        RefreshMenu(MoreButton.ContextMenu);
    }

    private void ToggleMod(object sender, RoutedEventArgs e)
    {
        var item = (MenuItem)sender;
        string tag = item.Tag as string ?? "";
        string mod = tag switch { "KzTextures"=>"Textures au sol KZIOX", "ExtendedShops"=>"ExtendedShops", "ViEmotes" => "VI Emotes et VISE", "CarLogos" => "Real Car Logos", _ => "Menyoo DX12" };
        bool conflict=item.IsChecked && (tag=="ViEmotes" && (saved.MusicRadio!="" || saved.Kziox || saved.KzTextures || saved.ExtendedShops) || (tag is "ExtendedShops" or "KzTextures") && saved.ViEmotesEnabled);
        var config = tag switch
        {
            "ViEmotes" => saved with { ViEmotesEnabled = item.IsChecked, KzTextures=!item.IsChecked && saved.KzTextures, ExtendedShops=!item.IsChecked && saved.ExtendedShops, Kziox=!item.IsChecked && saved.Kziox, MusicRadio=item.IsChecked?"":saved.MusicRadio },
            "KzTextures"=>saved with {KzTextures=item.IsChecked,ViEmotesEnabled=!item.IsChecked && saved.ViEmotesEnabled},
            "ExtendedShops"=>saved with {ExtendedShops=item.IsChecked,ViEmotesEnabled=!item.IsChecked && saved.ViEmotesEnabled},
            "CarLogos" => saved with { CarLogosEnabled = item.IsChecked },
            _ => saved with { MenyooEnabled = item.IsChecked }
        };
        try
        {
            LauncherFiles.Save(config);
            saved = config;
            Status.Text = !item.IsChecked ? $"{mod} désactivé pour le prochain lancement."
                : tag switch
                {
                    "ViEmotes" => "VI Emotes et VISE au prochain lancement (507 Mo). Maintiens B ou la croix gauche.",
                    "ExtendedShops"=>"ExtendedShops sera préparé au prochain lancement après sauvegarde de la partie.",
                    "KzTextures"=>"Textures au sol KZIOX au prochain lancement.",
                    "CarLogos" => "Real Car Logos sera vérifié au prochain lancement. Première installation : 328 Mo à télécharger.",
                    _ => "Menyoo DX12 sera préparé au prochain lancement. Touche en jeu : F7."
                };
            if(conflict)Status.Text=MusicRadio.Conflict;
            RefreshMenu(MoreButton.ContextMenu);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            RefreshMenu(MoreButton.ContextMenu);
            Status.Text = $"Impossible d’enregistrer le réglage de {mod}.";
        }
    }

    private void OpenCacheFolder(object sender, RoutedEventArgs e) => OpenDataFolder(LauncherFiles.Cache);

    private void OpenSaveFolder(object sender, RoutedEventArgs e)
    {
        try { OpenDataFolder(SaveSlots.Load().ActivePath); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status.Text = "Impossible d’ouvrir le dossier de la sauvegarde active.";
        }
    }

    private void OpenMemorySettings(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "SystemPropertiesPerformance.exe"))
                { UseShellExecute = true })?.Dispose();
        }
        catch (Win32Exception) { Status.Text = "Ouvre les paramètres système avancés de Windows, puis Performances."; }
    }

    private void OpenLogsFolder(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!LauncherFiles.ExportCrashLog(gameFolder)) Status.Text = "Aucun journal de crash enregistré.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status.Text = "Impossible de copier le journal de crash.";
        }
        OpenDataFolder(LauncherFiles.Logs);
    }

    private void OpenDataFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            using var explorer = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception)
        {
            Status.Text = "Impossible d’ouvrir ce dossier.";
        }
    }

    private bool StoreSettings(bool requireGame = false)
    {
        string? error = null;
        if (requireGame && !HasGame())
        {
            ShowMissingGame();
            GameFolderError.Text = "Sélectionne le dossier contenant game_scarlett_master.exe pour jouer.";
            ChooseGame.Focus();
            return false;
        }
        else if (Gpu.SelectedItem is not GraphicsChoice { Card: not null }) error = "Choisis une carte graphique détectée sur ce PC.";
        else if (Monitor.SelectedItem is not Display || Resolution.SelectedItem is not SizeChoice)
            error = "Choisis l’écran et sa définition de sortie.";

        if (error is null && Gpu.SelectedItem is GraphicsChoice { Card: { } gpu } && Monitor.SelectedItem is Display monitor && Resolution.SelectedItem is SizeChoice size)
        {
            var config = saved.WithXeFg(gpu, gpu.IsRtx50?DlssOff.IsChecked!=true:XeOff.IsChecked != true) with
            {
                GameFolder = gameFolder, Gpu = gpu.Key, Screen = monitor.Key, DisplayTarget = monitor.Preference, Resolution = size.Key,
                Fullscreen = Fullscreen.IsChecked == true,
                SeriesX = SeriesX.IsChecked == true,
                MaxGraphics = MaxGraphics.IsChecked == true,
                MaximumQuality = MaximumQuality.IsChecked == true,
                Native1080p = Native1080p.IsChecked == true,
                Native1440p = Native1440p.IsChecked == true,
                FramePlus = preferTriple,
                Limit20Fps = Limit20Fps.IsChecked == true,
                Limit25Fps = Limit25Fps.IsChecked == true,
                DlssTriple = DlssTriple.IsChecked == true,
                Input = ((InputChoice)InputMode.SelectedItem).Key,
                MouseSensitivity = Math.Round(MouseSensitivity.Value, 2),
                AimSensitivity = Math.Round(AimSensitivity.Value, 2),
                InvertMouseY = InvertMouseY.IsChecked == true,
                InvertWheel = InvertWheel.IsChecked == true
            };
            try
            {
                LauncherFiles.Save(config);
                saved = config;
                SettingsError.Text = "";
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                error = "Impossible d’enregistrer les réglages sur ce compte Windows.";
            }
        }
        SettingsError.Text = error;
        return false;
    }

    private void SaveSettings(object sender, RoutedEventArgs e)
    {
        if (!StoreSettings()) return;
        ShowMouseOptions(false);
        Status.Text = "Réglages enregistrés.";
    }

    private void ToggleSound(object sender, RoutedEventArgs e)
    {
        saved = saved with { Muted = !saved.Muted };
        UpdateTrailer();
        try { LauncherFiles.Save(saved); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status.Text = "Le réglage du son n’a pas pu être mémorisé.";
        }
    }

    private void TrailerViewportChanged(object sender, SizeChangedEventArgs e)
    {
        const double aspect = 16.0 / 9;
        double width = Math.Max(e.NewSize.Width, e.NewSize.Height * aspect);
        double height = width / aspect;
        TrailerFrame.Width = width;
        TrailerFrame.Height = height;
        Canvas.SetLeft(TrailerFrame, (e.NewSize.Width - width) / 2);
        Canvas.SetTop(TrailerFrame, (e.NewSize.Height - height) / 2);
    }

    private void UpdateTrailer()
    {
        Trailer.IsMuted = saved.Muted;
        SoundWaves.Visibility = saved.Muted ? Visibility.Collapsed : Visibility.Visible;
        SoundCross.Visibility = saved.Muted ? Visibility.Visible : Visibility.Collapsed;
        Sound.ToolTip = saved.Muted ? "Réactiver le son du trailer" : "Couper le son du trailer";
        AutomationProperties.SetName(Sound, (string)Sound.ToolTip);
        if (mediaSuspended || !trailerReady) return;
        if (launchInProgress) Trailer.Stop();
        else if (WindowState == WindowState.Minimized) Trailer.Pause();
        else Trailer.Play();
    }

    private void TrailerEnded(object sender, RoutedEventArgs e)
    {
        if(mediaSuspended) return;
        Trailer.Position = TimeSpan.Zero;
        UpdateTrailer();
    }

    private void TrailerFailed(object sender, ExceptionRoutedEventArgs e)
    {
        if(mediaSuspended) return;
        trailerReady = false;
        Trailer.Visibility = Visibility.Hidden;
        Sound.IsEnabled = false;
        Sound.ToolTip = "La lecture vidéo est indisponible sur ce PC.";
    }

    private void SetBusy(bool value)
    {
        busy = value;
        MainContent.IsEnabled = !value && ImportOverlay.Visibility != Visibility.Visible && UpdateOverlay.Visibility != Visibility.Visible &&
            GameInstallOverlay.Visibility != Visibility.Visible && SaveSlotsOverlay.Visibility != Visibility.Visible &&
            CacheOverlay.Visibility != Visibility.Visible && CacheOffer.Visibility != Visibility.Visible && SettingsOverlay.Visibility != Visibility.Visible;
        SettingsOverlay.IsEnabled = !value;
        InstallUpdate.IsEnabled = !value;
        LaterUpdate.IsEnabled = !value;
        UpdateTrailer();
        if (!value && updateOfferPending) OpenUpdateOffer();
    }

    private async void PlayGame(object sender, RoutedEventArgs e) => await LaunchOrPrepare(false);
    private async void PrepareOnly() => await LaunchOrPrepare(true);

    private async Task LaunchOrPrepare(bool prepareOnly)
    {
        if (busy || checkingNvidia || !StoreSettings(requireGame: true)) return;
        if (LauncherFiles.GameRunning()) { Status.Text = "Un jeu est déjà en cours. Ferme-le avant de relancer."; return; }
        var gpu = ((GraphicsChoice)Gpu.SelectedItem).Card!;
        if (gpu.Engine=="amd" && (prepareOnly || !System.Runtime.Intrinsics.X86.Avx2.IsSupported))
        {
            Status.Text=prepareOnly ? "Sur AMD, utilise Jouer pour préparer les shaders." : "Hustler nécessite un processeur compatible AVX2.";
            return;
        }
        var monitor = (Display)Monitor.SelectedItem;
        var size = (SizeChoice)Resolution.SelectedItem;
        launchInProgress = true;
        cacheScanCancel?.Cancel();
        SetBusy(true);
        await cleanupTask;
        LaunchProgress.IsIndeterminate = true;
        LaunchProgress.Visibility = Visibility.Visible;
        Status.Text = "Préparation du premier lancement…\nLes shaders et le cache peuvent prendre plusieurs minutes.";
        string? progressPath = null;
        try
        {
            var original=saved;
            var config=original;
            if(Tequila.Use(gpu,config) && !config.TequilaConfigured)
            {
                bool portable=System.Windows.Forms.SystemInformation.PowerStatus.BatteryChargeStatus is not
                    (System.Windows.Forms.BatteryChargeStatus.NoSystemBattery or System.Windows.Forms.BatteryChargeStatus.Unknown);
                config=Tequila.Defaults(gpu,config,Hardware.Memory()?.RamMiB??0,portable);
                LauncherFiles.Save(config);
                saved=config;
                preferTriple=false;
                (config.SeriesX?SeriesX:SeriesS).IsChecked=true;
                (config.MaximumQuality?MaximumQuality:config.MaxGraphics?MaxGraphics:NativeGraphics).IsChecked=true;
                (config.NvidiaXeFg?XeDouble:XeOff).IsChecked=true;
                (config.NvidiaXeFg?DlssDouble:DlssOff).IsChecked=true;
                string scale=config.NvidiaScale switch { "0.5"=>"Performance","0.67"=>"Qualité",_=>"Natif" };
                MessageBox.Show(this,$"Réglages NVIDIA adaptés à ton PC : Series {(config.SeriesX?"X":"S")}, rendu {scale}, génération {(config.NvidiaXeFg?"2×":"désactivée")}.","Premier lancement");
            }
            for(;;)
            {
            bool native=Tequila.Use(gpu,config);
            bool plus = FramePlusModule.UseX3(gpu, config);
            ColourStatus.Visibility=Visibility.Collapsed;
            string? engineDir=await PrepareEngine(gpu,config,plus,config.NeedsVise);
            if(engineDir==null) return;
            if(gpu.Engine=="nvidia" && !LauncherFiles.IsolatedProfile) await EnsureNvidiaProfile(engineDir);
            string bin=native?await Task.Run(()=>Tequila.PrepareFolder(engineDir,config.MusicRadio!="")):engineDir;
            if (!prepareOnly)
            {
                string notice=config.ViEmotesEnabled && (config.ViceHybrid || config.ViceNights || config.ViceNeon)
                    ? EmotesColourNotice : "";
                try
                {
                    var progress=new Progress<string>(text=>Status.Text=text);
                    await Task.Run(()=>OptionalMods.Prepare(bin,config,progress,()=>Dispatcher.Invoke(ChooseKziox)));
                }
                catch(Exception ex) when(ex is HttpRequestException or OperationCanceledException or IOException or InvalidDataException or UnauthorizedAccessException)
                {
                    if(config.MusicRadio!="" || config.ColourMode is 0 or 4 || config.ExtendedShops || config.KzTextures)
                    {
                        Status.Text=$"Préparation des mods impossible : {ex.Message}\nRéessaie ou désactive le mod dans les paramètres.";
                        return;
                    }
                    // A partially installed VISE must not be loaded on fallback.
                    engineDir=await PrepareEngine(gpu,config,plus,false);
                    if(engineDir==null) return;
                    bin=native?await Task.Run(()=>Tequila.PrepareFolder(engineDir,false)):engineDir;
                    notice="VISE ou le mode de couleurs est indisponible. Lancement avec les couleurs d’origine.";
                }
                ColourStatus.Text=notice;
                ColourStatus.Visibility=notice=="" ? Visibility.Collapsed : Visibility.Visible;
            }
            if (plus) await Task.Run(() => FramePlusModule.Install(bin, gpu.Engine == "nvidia"));
            if (prepareOnly)
            {
                if(native) { Status.Text="Clique sur Jouer pour la préparation NVIDIA."; return; }
                var offline=LauncherFiles.GameStart(bin,gpu,monitor,size,config);
                Status.Text=await ShaderPreparation.Run(offline,gpu,config,true,ShowPreparation);
                return;
            }
            if (config.MenyooEnabled || config.ViEmotesEnabled)
            {
                string mod = "Menyoo DX12";
                try
                {
                    if (config.MenyooEnabled)
                    {
                        Status.Text = "Préparation de Menyoo DX12 (F7)…";
                        var progress = new Progress<string>(text => Status.Text = text);
                        await Task.Run(() => Menyoo.PrepareWithProgress(bin,progress));
                    }
                    if (config.ViEmotesEnabled)
                    {
                        mod = "VI Emotes et VISE";
                        Status.Text = "Préparation de VI Emotes et VISE…";
                        var progress = new Progress<string>(text => Status.Text = text);
                        await Task.Run(() => ViEmotes.PrepareAsync(bin, progress));
                    }
                }
                catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or InvalidDataException or UnauthorizedAccessException)
                {
                    Status.Text = $"Impossible de préparer {mod} : {ex.Message}\nTu peux réessayer ou désactiver le mod dans Paramètres → Mods.";
                    return;
                }
            }
            if (config.CarLogosEnabled)
            {
                try
                {
                    Status.Text = "Préparation de Real Car Logos…";
                    var progress = new Progress<string>(text => Status.Text = text);
                    await Task.Run(() => RealCarLogos.PrepareAsync(bin, config.GameFolder, progress));
                }
                catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or InvalidDataException or UnauthorizedAccessException)
                {
                    Status.Text = $"Impossible de préparer Real Car Logos : {ex.Message}\nTu peux réessayer ou désactiver le mod dans Paramètres → Mods.";
                    return;
                }
            }
            Status.Text = "Préparation du lancement…\nLes shaders et le cache peuvent prendre plusieurs minutes.";
            ProcessStartInfo info = LauncherFiles.GameStart(engineDir, gpu, monitor, size, config);
            if(native)
            {
                if(!await LaunchTequila(info,gpu,config)) return;
                config=original with { LegacyNvidia=true };
                continue;
            }
            if(gpu.Engine=="amd")
            {
                await LaunchHustler(info,gpu,config);
                return;
            }
            try
            {
                await ShaderPreparation.Run(info,gpu,config,false,ShowPreparation);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception)
            {
                if (LauncherDialog.ShowPrompt(this,ex.Message+"\nContinuer avec le cache disponible ?","Préparation des shaders",
                    MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)
                { Status.Text="Lancement annulé."; return; }
            }
            LaunchProgress.IsIndeterminate=true;
            Status.Text = "Copie de secours de la partie active…";
            try { await Task.Run(SaveImport.BackupActive); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                if (LauncherDialog.ShowPrompt(this, "La copie automatique a échoué. Lancer quand même le jeu sans nouvelle copie ?",
                    "Sauvegarde de secours", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                {
                    Status.Text = "Lancement annulé. Vérifie la sauvegarde et l’espace disponible.";
                    return;
                }
            }
            Status.Text = "Préparation des shaders et des pipelines…";
            progressPath = LauncherFiles.ShaderProgress;
            using (File.Create(progressPath)) { }
            if (LauncherFiles.GameRunning()) throw new InvalidOperationException("Un jeu est déjà en cours.");
            var launch = await CrashMonitor.StartGameAsync(info, gpu, config);
            using var process = launch.Process;
            if (process is null)
            {
                Status.Text = $"Le moteur s’est arrêté avant d’ouvrir le jeu (code 0x{launch.ExitCode:X8}).";
                return;
            }
            while (!process.HasExited)
            {
                process.Refresh();
                if (process.MainWindowHandle != IntPtr.Zero)
                {
                    busy = false;
                    Close();
                    return;
                }
                RefreshLaunchProgress(progressPath);
                await Task.Delay(350);
            }
            Status.Text = $"Le moteur s’est arrêté avant d’ouvrir le jeu (code 0x{process.ExitCode:X8}).";
            return;
            }
        }
        catch (OperationCanceledException) { Status.Text="Préparation arrêtée. Clique sur Jouer pour reprendre."; }
        catch (Exception ex) when(gpu.Engine=="amd" && ex is IOException or InvalidDataException or HttpRequestException or UnauthorizedAccessException or Win32Exception)
        { Status.Text="Préparation AMD : "+ex.Message; }
        catch (InvalidOperationException ex) { Status.Text = ex.Message; }
        catch (IOException ex) when (prepareOnly) { Status.Text = ex.Message; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or Win32Exception or OperationCanceledException)
        {
            Status.Text = "Impossible de préparer ou de lancer le moteur : "+ex.Message;
        }
        finally
        {
            launchInProgress = false;
            LaunchProgress.Visibility = Visibility.Collapsed;
            if (progressPath is not null)
            {
                try { File.Delete(progressPath); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            if (IsLoaded) SetBusy(false);
        }
    }

    private const string EmotesColourNotice="VI Emotes est actif. Le jeu utilisera les couleurs d’origine.";
    private void ShowPreparation(string text, double? percent)
    {
        Status.Text=text;
        LaunchProgress.IsIndeterminate=percent==null;
        if (percent.HasValue) LaunchProgress.Value=percent.Value;
    }

    private void RefreshLaunchProgress(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            string[] fields = reader.ReadToEnd().Split(' ');
            if (fields is not [var prepared, var queued, var stage] ||
                !long.TryParse(prepared, out long done) || !long.TryParse(queued, out long total) ||
                total <= 0 || done < 0 || done > total) return;
            LaunchProgress.IsIndeterminate = false;
            LaunchProgress.Value = done * 100.0 / total;
            string label = stage == "cache" ? "Chargement du cache shaders" : "Préparation des shaders";
            Status.Text = $"{label}…\n{done:N0} / {total:N0} pipelines";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private void ShowSaveSlots(object sender, RoutedEventArgs e)
    {
        if (busy) return;
        try
        {
            RefreshSaveSlots(SaveSlots.Load());
            SaveSlotsOverlay.Visibility = Visibility.Visible;
            MainContent.IsEnabled = false;
            FirstSaveName.Focus();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status.Text = "Impossible de lire la sélection de sauvegarde.";
        }
    }

    private void RefreshSaveSlots(SaveSlots slots)
    {
        bool configured = slots.SecondName is not null;
        FirstSaveName.Text = slots.FirstName;
        SecondSaveName.Text = slots.SecondName ?? "";
        UseFirstSave.Content = slots.UseSecond ? "Utiliser" : "Active";
        UseSecondSave.Content = slots.UseSecond ? "Active" : "Utiliser";
        UseFirstSave.IsEnabled = slots.UseSecond;
        UseSecondSave.IsEnabled = !slots.UseSecond;
        UseSecondSave.Visibility = configured ? Visibility.Visible : Visibility.Collapsed;
        CreateSaveChoices.Visibility = configured ? Visibility.Collapsed : Visibility.Visible;
        CreateEmptySave.Content = Directory.Exists(SaveSlots.SecondPath) ? "Conserver la 2e sauvegarde" : "Créer une nouvelle partie";
        SaveSlotsDescription.Text = configured
            ? $"Sauvegarde active : {slots.ActiveName}. Tu peux changer de sauvegarde quand le jeu est fermé."
            : "Ta première sauvegarde reste en place. Donne un nom à la deuxième pour démarrer une partie ou en importer une.";
        bool running = LauncherFiles.GameRunning();
        CreateSaveChoices.IsEnabled = !running;
        if (running)
        {
            UseFirstSave.IsEnabled = UseSecondSave.IsEnabled = false;
            SaveSlotsDescription.Text = $"Sauvegarde active : {slots.ActiveName}. Ferme le jeu puis rouvre ce menu pour changer, créer ou importer une sauvegarde.";
        }
        SaveSlotsError.Text = "";
        BackupList.ItemsSource = null;
        try { BackupList.ItemsSource = SaveImport.Backups(slots); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        { SaveSlotsError.Text = "Copies automatiques inaccessibles."; }
        BackupList.SelectedIndex = 0;
        BackupRow.Visibility = BackupList.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        BackupRow.IsEnabled = !running;
    }

    private SaveImport.Snapshot? restoring;
    private void RestoreBackup(object sender, RoutedEventArgs e)
    {
        if (busy || BackupList.SelectedItem is not SaveImport.Snapshot copy || LauncherFiles.GameRunning()) return;
        try
        {
            var slots = SaveSlots.Load();
            if (!SaveImport.Backups(slots).Contains(copy))
            {
                RefreshSaveSlots(slots);
                SaveSlotsError.Text = "La sélection a changé. Vérifie la copie à restaurer.";
                return;
            }
            SaveSlotsOverlay.Visibility = Visibility.Collapsed;
            OpenImport(slots.ActivePath);
            if (ImportChoices.Visibility != Visibility.Visible) return;
            restoring = copy;
            SelectImport(copy.Path, true);
            ImportTitle.Text = "Restaurer une copie";
            ImportDescription.Text = $"Remplacer « {slots.ActiveName} » ? La partie actuelle sera conservée en secours.";
            ImportSource.Text = copy.ToString();
            ConfirmImport.Content = "Restaurer";
            CancelImport.Focus();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        { SaveSlotsError.Text = "Impossible de lire la copie de secours."; }
        catch (InvalidOperationException ex) { SaveSlotsError.Text = ex.Message; }
    }

    private void CloseSaveSlots()
    {
        SaveSlotsOverlay.Visibility = Visibility.Collapsed;
        MainContent.IsEnabled = !busy;
        if (!busy) MoreButton.Focus();
        if (updateOfferPending) OpenUpdateOffer();
    }

    private void DismissSaveSlots(object sender, RoutedEventArgs e) => CloseSaveSlots();

    private void SaveSlotsKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        CloseSaveSlots();
        e.Handled = true;
    }

    private void RenameSaves(object sender, RoutedEventArgs e) => ChangeSaveSlots(null);
    private void SelectFirstSave(object sender, RoutedEventArgs e) => ChangeSaveSlots(false);
    private void SelectSecondSave(object sender, RoutedEventArgs e) => ChangeSaveSlots(true);
    private void CreateSecondSave(object sender, RoutedEventArgs e) => ChangeSaveSlots(true, create: true);
    private void ImportSecondSave(object sender, RoutedEventArgs e) => ChangeSaveSlots(true, create: true, import: true);

    private void ChangeSaveSlots(bool? useSecond, bool create = false, bool import = false)
    {
        if (busy) return;
        try
        {
            if (useSecond.HasValue && LauncherFiles.GameRunning())
                throw new InvalidOperationException("Ferme le jeu avant de changer de sauvegarde.");
            var current = SaveSlots.Load();
            if (useSecond == true && !create && current.SecondName is null)
                throw new InvalidOperationException("Crée ou importe d’abord la deuxième sauvegarde.");
            var slots = current.WithNames(FirstSaveName.Text, create || current.SecondName is not null ? SecondSaveName.Text : null)
                with { UseSecond = useSecond ?? current.UseSecond };
            if (import)
            {
                SaveSlotsOverlay.Visibility = Visibility.Collapsed;
                OpenImport(SaveSlots.SecondPath, slots);
                return;
            }
            slots.Save();
            RefreshSaveSlots(slots);
            Status.Text = $"Sauvegarde active : {slots.ActiveName}.";
        }
        catch (InvalidOperationException ex) { SaveSlotsError.Text = ex.Message; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SaveSlotsError.Text = "Impossible d’enregistrer les sauvegardes.";
        }
    }

    private void ShowImport(object sender, RoutedEventArgs e)
    {
        if (busy) return;
        try { OpenImport(SaveSlots.Load().ActivePath); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status.Text = "Impossible de lire la sélection de sauvegarde.";
        }
    }

    private void OpenImport(string target, SaveSlots? newSlot = null)
    {
        bool gameRunning = LauncherFiles.GameRunning();
        importTarget = target;
        restoring = null;
        ConfirmImport.Content = "Importer";
        ImportTitle.Text = "Importer une sauvegarde";
        creatingSecondSave = newSlot;
        importPath = null;
        ImportDescription.Text = gameRunning ? "Ferme le jeu avant d’importer une sauvegarde."
            : newSlot is null ? "Choisis un ZIP ou un dossier de sauvegarde Xbox LARP."
            : $"Choisis un ZIP ou un dossier à importer dans « {newSlot.SecondName} ».";
        ImportChoices.Visibility = gameRunning ? Visibility.Collapsed : Visibility.Visible;
        ImportSource.Visibility = Visibility.Collapsed;
        ConfirmImport.Visibility = Visibility.Collapsed;
        CancelImport.Content = gameRunning ? "Fermer" : "Annuler";
        ImportOverlay.Visibility = Visibility.Visible;
        MainContent.IsEnabled = false;
        (gameRunning ? CancelImport : ImportZip).Focus();
    }

    private void BrowseSaveZip(object sender, RoutedEventArgs e)
    {
        var picker = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Choisir une sauvegarde Xbox LARP",
            Filter = "Sauvegarde ZIP (*.zip)|*.zip",
            CheckFileExists = true
        };
        if (picker.ShowDialog(this) == true) SelectImport(picker.FileName, true);
    }

    private void BrowseSaveFolder(object sender, RoutedEventArgs e)
    {
        var picker = new Microsoft.Win32.OpenFolderDialog { Title = "Choisir le dossier de sauvegarde Xbox LARP" };
        if (picker.ShowDialog(this) == true) SelectImport(picker.FolderName, false);
    }

    private void SelectImport(string path, bool isZip)
    {
        importPath = path;
        importIsZip = isZip;
        ImportDescription.Text = "La sauvegarde en place, s’il y en a une, sera conservée en secours.";
        ImportChoices.Visibility = Visibility.Collapsed;
        ImportSource.Text = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        ImportSource.ToolTip = path;
        ImportSource.Visibility = Visibility.Visible;
        ConfirmImport.Visibility = Visibility.Visible;
        ConfirmImport.Focus();
    }

    private void CloseImport()
    {
        ImportOverlay.Visibility = Visibility.Collapsed;
        if (!busy && (creatingSecondSave is not null || restoring is not null))
        {
            creatingSecondSave = null;
            SaveSlotsOverlay.Visibility = Visibility.Visible;
            SecondSaveName.Focus();
            return;
        }
        MainContent.IsEnabled = !busy;
        if (!busy) MoreButton.Focus();
        if (updateOfferPending) OpenUpdateOffer();
    }

    private void CancelSaveImport(object sender, RoutedEventArgs e) => CloseImport();

    private void ImportKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            CloseImport();
            e.Handled = true;
        }
    }

    private async void InstallSave(object sender, RoutedEventArgs e)
    {
        if (busy || importPath is not string path || importTarget is not string target) return;
        bool isZip = importIsZip;
        var snapshot = restoring;
        var newSlot = creatingSecondSave;
        creatingSecondSave = null;
        SetBusy(true);
        CloseImport();
        Status.Text = "Vérification de la sauvegarde…";
        try
        {
            bool backup = await Task.Run(() =>
            {
                bool replaced = snapshot == null ? SaveImport.Install(path, isZip, target) : SaveImport.Restore(snapshot, target);
                newSlot?.Save();
                return replaced;
            });
            Status.Text = snapshot != null ? (backup ? "Partie restaurée. Ancienne partie conservée en secours." : "Partie restaurée.")
                : newSlot is not null ? $"Sauvegarde importée et activée : {newSlot.ActiveName}."
                : backup ? "Sauvegarde importée. Copie de secours conservée." : "Sauvegarde importée.";
        }
        catch (InvalidDataException ex) { Status.Text = ex.Message; }
        catch (InvalidOperationException ex) { Status.Text = ex.Message; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status.Text = "Impossible d’importer la sauvegarde. Vérifie le dossier ou le ZIP sélectionné.";
        }
        finally { SetBusy(false); }
    }

    private void Minimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void CloseWindow(object sender, RoutedEventArgs e) => Close();

}
