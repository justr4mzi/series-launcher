using System;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace LeonidaLauncher;

public partial class MainWindow
{
    private void ToggleEngineOption(object sender, RoutedEventArgs e)
    {
        if (Gpu.SelectedItem is not GraphicsChoice { Card.Engine: "amd" }) return;
        var item = (MenuItem)sender;
        var next = saved with { RadeonShaders = item.IsChecked };
        try
        {
            LauncherFiles.Save(next);
            saved = next;
            Status.Text = "Réglage Radeon enregistré pour le prochain lancement.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            RefreshMenu(MoreButton.ContextMenu);
            Status.Text = "Impossible d’enregistrer ce réglage.";
        }
    }

    private bool pageOfferPending;

    private void OfferLargePages()
    {
        pageOfferPending = false;
        if (saved.LargePages || saved.LargePagesOfferSeen || !LargePagePolicy.Supported) return;
        saved = saved with { LargePagesOfferSeen = true };
        try { LauncherFiles.Save(saved); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { Status.Text = "Impossible d’enregistrer le choix du rappel mémoire."; }

        if (MessageBox.Show(this,
            "Ton PC dispose d’au moins 32 Go de RAM. Nous te recommandons d’activer les grandes pages mémoire (2 Mo). Elles peuvent améliorer les performances. Si elles sont indisponibles, le jeu utilise les pages standard (4 Ko).\n\nWindows peut demander une autorisation administrateur et une reconnexion à ta session. Tu peux aussi activer cette option plus tard dans Paramètres → Shaders et mémoire.\n\nActiver les grandes pages mémoire ?",
            "Grandes pages mémoire recommandées", MessageBoxButton.YesNo, MessageBoxImage.Question,
            MessageBoxResult.No) == MessageBoxResult.Yes)
            SetLargePages(true);
    }

    private void ToggleLargePages(object sender, RoutedEventArgs e) => SetLargePages(((MenuItem)sender).IsChecked);

    private async void SetLargePages(bool enable)
    {
        if (busy || !LargePagePolicy.Supported || LauncherFiles.IsolatedProfile) { RefreshMenu(MoreButton.ContextMenu); return; }
        const string title = "Grandes pages mémoire (2 Mo)";
        bool Confirm(string message) => MessageBox.Show(this,message,title,MessageBoxButton.YesNo,
            MessageBoxImage.Question,MessageBoxResult.No) == MessageBoxResult.Yes;
        SetBusy(true);
        try
        {
            string owner = saved.LargePagesGrantedSid;
            bool reconnect = false;
            if (enable && !LargePagePolicy.TokenHasRight())
            {
                if (!Confirm("Windows demandera un accord administrateur pour autoriser ton seul compte à verrouiller des pages en mémoire. Ce droit s’applique à tous les programmes de ton compte. Ferme puis rouvre ta session Windows pour l’activer. Continuer ?")) return;
                if (await LargePagePolicy.ChangeAsync(false)) owner = LargePagePolicy.Sid;
                reconnect = true;
            }
            if (!enable && owner == LargePagePolicy.Sid && Confirm("Retirer aussi le droit Windows ajouté par Series Launcher ? Windows demandera un accord administrateur, puis une nouvelle connexion à ta session sera nécessaire."))
            {
                await LargePagePolicy.ChangeAsync(true);
                owner = "";
                reconnect = true;
            }
            var next = saved with { LargePages = enable, LargePagesGrantedSid = owner, LargePagesOfferSeen = true };
            LauncherFiles.Save(next);
            saved = next;
            Status.Text = reconnect ? "Ferme puis rouvre ta session Windows pour appliquer le droit mémoire." :
                enable ? "Grandes pages demandées au prochain lancement." : "Grandes pages désactivées.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
        { Status.Text = "Modification annulée ou impossible. Vérifie les droits Windows."; }
        finally { SetBusy(false); RefreshMenu(MoreButton.ContextMenu); }
    }
}
