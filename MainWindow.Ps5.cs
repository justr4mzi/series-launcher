using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;

namespace LeonidaLauncher;

public partial class MainWindow
{
    private CancellationTokenSource? ps5Import;
    private string? ps5Link;
    private Ps5Import.Target? ps5Confirmed;

    private void ShowCredits(object sender, RoutedEventArgs e) => MessageBox.Show(this,
        "Based on Save Garage by NotHGM (https://github.com/NotHGM/save-garage)\n\n" +
        "Le module PS5 est un port C# modifié de Save Garage v1.55.0, indépendant du projet officiel. " +
        "Il utilise aussi GarlicTransfer (earthonion, GPL-3.0) et la conversion ASAV de gta6-ps5-to-victory (Noamb15, MIT). " +
        "Les notices complètes sont dans les sources de la release GitHub.",
        "Crédits et licences", MessageBoxButton.OK, MessageBoxImage.Information);

    private void OpenSaveGarage(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("https://github.com/NotHGM/save-garage") { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Status.Text = "Impossible d’ouvrir la page Save Garage.";
        }
    }

    private const string Ps5PairingSteps =
        "Association (une seule fois) : sur la PS5, va dans Paramètres › Système › Logiciel système › Transfert de données, " +
        "puis Continuer, et choisis « GTA VI Launcher ». Si la PS5 affiche ensuite une erreur, c’est normal : reviens en arrière.";
    private const string Ps5ImportSteps =
        "À chaque import : laisse la PS5 allumée sur l’écran d’accueil, sur le même réseau que le PC. Quand le lanceur le demande, " +
        "appuie environ 1 seconde sur le bouton d’alimentation de la PS5, jusqu’au bip. La PS5 redémarre à la fin du transfert. " +
        "Tout le reste est automatique.";

    private void ShowPs5Import(object sender, RoutedEventArgs e)
    {
        if (busy) return;
        try { RefreshPs5(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status.Text = "Impossible de lire la sélection de sauvegarde.";
            return;
        }
        Ps5Status.Text = "";
        Ps5Progress.Visibility = Visibility.Collapsed;
        Ps5CodePanel.Visibility = Visibility.Collapsed;
        Ps5Overlay.Visibility = Visibility.Visible;
        MainContent.IsEnabled = false;
        (Ps5Start.IsEnabled ? Ps5Start : Ps5Cancel).Focus();
    }

    private void RefreshPs5()
    {
        bool gameRunning = LauncherFiles.GameRunning();
        var target = Ps5Import.ChooseTarget();
        ps5Confirmed = target;
        var console = Ps5Import.SavedConsole();
        bool paired = Ps5Import.Paired(console);
        Ps5Target.Text = gameRunning ? "Ferme le jeu avant d’importer une sauvegarde."
            : target.First ? $"Aucune sauvegarde sur ce PC : la sauvegarde PS5 ira dans « {target.Name} » et sera activée."
            : target.Replaces ? $"La 2e sauvegarde « {target.Name} » sera remplacée. Une copie de secours sera conservée. Ta première sauvegarde ne change pas."
            : $"La sauvegarde PS5 ira dans la 2e sauvegarde « {target.Name} », qui sera activée. Ta première sauvegarde ne change pas.";
        string account = Ps5Import.GarlicAccount() is { } a
            ? $"Compte GarlicSaves connecté{(a.Username.Length > 0 ? " : " + a.Username : "")}."
            : "Au premier import, connecte ton compte GarlicSaves avec le code affiché (il déchiffre la sauvegarde PS5).";
        Ps5Guide.Text = (paired ? $"Association faite avec « {console!.Name} »." : Ps5PairingSteps) + "\n\n" + Ps5ImportSteps + "\n\n" + account;
        Ps5Start.Content = target.Replaces ? "Remplacer et importer" : "Importer";
        Ps5Start.IsEnabled = !gameRunning;
        Ps5Start.Visibility = Visibility.Visible;
        Ps5Repair.Visibility = paired && !gameRunning ? Visibility.Visible : Visibility.Collapsed;
        Ps5Cancel.Content = "Fermer";
    }

    private void ClosePs5()
    {
        if (ps5Import is not null) return;
        Ps5Overlay.Visibility = Visibility.Collapsed;
        MainContent.IsEnabled = !busy;
        if (!busy) MoreButton.Focus();
        if (updateOfferPending) OpenUpdateOffer();
    }

    private void CancelPs5Import(object sender, RoutedEventArgs e)
    {
        if (ps5Import is { } running)
        {
            running.Cancel();
            Ps5Status.Text = "Annulation…";
            Ps5Cancel.IsEnabled = false;
            return;
        }
        ClosePs5();
    }

    private void Ps5KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        CancelPs5Import(sender, e);
        e.Handled = true;
    }

    private void OpenPs5Link(object sender, RoutedEventArgs e)
    {
        if (ps5Link is null) return;
        try { Process.Start(new ProcessStartInfo(ps5Link) { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    private void RepairPs5(object sender, RoutedEventArgs e) => _ = RunPs5(pairOnly: true);

    private void StartPs5Import(object sender, RoutedEventArgs e) => _ = RunPs5(pairOnly: false);

    private void Ps5Report(string message, bool power = false, long received = 0, long total = 0)
    {
        Ps5Status.Text = message;
        Ps5Status.FontWeight = power ? FontWeights.SemiBold : FontWeights.Normal;
        Ps5Progress.IsIndeterminate = total <= 0;
        if (total > 0) Ps5Progress.Value = Math.Min(100, received * 100.0 / total);
    }

    private async Task RunPs5(bool pairOnly)
    {
        if (busy || ps5Import is not null || ps5Confirmed is not { } confirmed) return;
        using var cancel = new CancellationTokenSource();
        ps5Import = cancel;
        SetBusy(true);
        Ps5Start.Visibility = Visibility.Collapsed;
        Ps5Repair.Visibility = Visibility.Collapsed;
        Ps5Cancel.Content = "Annuler";
        Ps5Cancel.IsEnabled = true;
        Ps5Progress.Visibility = Visibility.Visible;
        Ps5Progress.IsIndeterminate = true;
        Ps5Cancel.Focus();
        var ui = SynchronizationContext.Current!;
        void Say(string message) => ui.Post(_ => Ps5Report(message), null);
        Ps5Console? console = null;
        try
        {
            if (Ps5Import.GarlicAccount() is null)
            {
                Ps5Report("Connexion à GarlicSaves : connecte-toi sur la page qui s’ouvre et saisis le code ci-dessous.");
                await Ps5Import.SignIn((code, link) => ui.Post(_ =>
                {
                    ps5Link = link;
                    Ps5Code.Text = code;
                    Ps5CodePanel.Visibility = Visibility.Visible;
                    if (!LauncherFiles.IsolatedProfile) OpenPs5Link(this, new RoutedEventArgs());
                }, null), cancel.Token);
                Ps5CodePanel.Visibility = Visibility.Collapsed;
            }
            console = await Ps5Import.FindConsole(Say, cancel.Token);
            if (pairOnly || !Ps5Import.Paired(console))
            {
                Ps5Report("Association : " + Ps5PairingSteps);
                await Ps5Import.Pair(console, m => ui.Post(_ => Ps5Report("Association : " + m), null), cancel.Token);
                if (pairOnly)
                {
                    Ps5Report($"Association faite avec « {console.Name} ». Tu peux maintenant importer ta sauvegarde.");
                    return;
                }
                Ps5Report("Association faite. Reviens à l’écran d’accueil de la PS5 : l’import commence.");
                await Task.Delay(TimeSpan.FromSeconds(8), cancel.Token);
            }
            var target = Ps5Import.ChooseTarget();
            if (target != confirmed) throw new InvalidOperationException("Les sauvegardes ont changé pendant l’opération. Vérifie la destination puis recommence.");
            var outcome = await Ps5Import.Import(console, target, p => ui.Post(_ => Ps5Report(p.Message, p.NeedPower, p.Received, p.Total), null), cancel.Token);
            string done = $"Sauvegarde PS5 importée dans « {outcome.Target.Name} » ({outcome.Slots.Count} emplacement{(outcome.Slots.Count > 1 ? "s" : "")})"
                + (outcome.Activated ? " et activée." : ". Active-la dans ⋯ › Gérer les sauvegardes.")
                + (outcome.BackupKept ? " Copie de secours de l’ancienne conservée." : "");
            Ps5Report(done);
            Status.Text = done;
        }
        catch (OperationCanceledException) { Ps5Report("Import annulé. Aucune sauvegarde n’a été modifiée."); }
        catch (Ps5PairingExpiredException ex)
        {
            if (console is not null) Ps5Import.ForgetPairing(console);
            Ps5Report(ex.Message + " Aucune sauvegarde n’a été modifiée.");
        }
        catch (Exception ex) when (ex is GarlicException or IOException or InvalidDataException or InvalidOperationException or
                                       SocketException or TimeoutException or HttpRequestException or UnauthorizedAccessException)
        {
            string message = ex is SocketException ? "La connexion avec la PS5 a été perdue." : ex.Message;
            Ps5Report(message + (message.EndsWith('.') ? " " : ". ") + "Aucune sauvegarde n’a été modifiée.");
        }
        finally
        {
            ps5Import = null;
            Ps5Progress.Visibility = Visibility.Collapsed;
            Ps5CodePanel.Visibility = Visibility.Collapsed;
            Ps5Cancel.IsEnabled = true;
            SetBusy(false);
            MainContent.IsEnabled = false;
            string last = Ps5Status.Text;
            try { RefreshPs5(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            Ps5Status.Text = last;
            Ps5Cancel.Focus();
        }
    }
}
