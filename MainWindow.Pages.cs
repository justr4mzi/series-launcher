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
        var next = item.Tag is "KeepDistance" ? saved with { KeepDistance = item.IsChecked }
                                             : saved with { RadeonShaders = item.IsChecked };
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

    private async void ToggleLargePages(object sender, RoutedEventArgs e)
    {
        bool enable = ((MenuItem)sender).IsChecked;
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
            var next = saved with { LargePages = enable, LargePagesGrantedSid = owner };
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
