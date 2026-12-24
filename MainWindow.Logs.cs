using System;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace LeonidaLauncher;

public partial class MainWindow
{
    private async void SendLogs(object sender, RoutedEventArgs e)
    {
        if (busy) return;
        if (LauncherFiles.GameRunning()) { Status.Text = "Ferme le jeu pour partager les journaux complets."; return; }
        SetBusy(true);
        try
        {
            Status.Text = "Préparation des journaux sur ce PC…";
            var logs = await Task.Run(() => SessionLogs.Capture(LauncherFiles.Logs));
            if (!IsLoaded) return;
            Status.Text = "Aucun journal envoyé.";
            ReviewLogs(logs);
        }
        catch (InvalidDataException ex) { Status.Text = ex.Message; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        { Status.Text = "Impossible de lire les journaux. Aucun envoi."; }
        finally { SetBusy(false); }
    }

    private void ReviewLogs(SessionLogs logs)
    {
        var page = new Window {
            Owner = this, Title = "Partager les journaux", Width = 530,
            Height = Math.Min(445, SystemParameters.WorkArea.Height - 30),
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = new SolidColorBrush(Color.FromRgb(32,20,33)), Foreground = Brushes.White,
            FontSize = 14, MinWidth = 475, ShowInTaskbar = false
        };
        var panel = new StackPanel { Margin = new Thickness(22) };
        page.Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        TextBlock Line(string text)
        {
            var line = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,0,0,9) };
            panel.Children.Add(line);
            return line;
        }
        Line(logs.Labels.Count == 1 ? "Dernière partie disponible" : $"{logs.Labels.Count} dernières parties disponibles").FontSize = 20;
        foreach (var label in logs.Labels) Line(label);
        Line($"Archive ZIP : {logs.Zip.Length / 1024d:N1} Kio").Foreground = Brushes.LightPink;
        Line("Ces fichiers complets et non masqués peuvent contenir ton nom Windows, des chemins privés ou d’autres informations sensibles. Vérifie le ZIP avant l’envoi.");
        Line("Destinataire : équipe de Series Launcher, via Railway aux États-Unis. Accès réservé aux administrateurs pendant 7 jours. Aucun envoi automatique de ces fichiers.");
        var state = Line("");
        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        panel.Children.Add(bar);
        Button ActionButton(string caption)
        {
            var button = new Button { Content = caption, Padding = new Thickness(12,6,12,6), Margin = new Thickness(6,0,0,0) };
            bar.Children.Add(button);
            return button;
        }
        var save = ActionButton("Enregistrer le ZIP…");
        var cancel = ActionButton("Annuler");
        var send = ActionButton("Envoyer les logs");
        send.Background = Brushes.LightPink;
        cancel.IsCancel = true;
        cancel.IsDefault = true;
        save.Click += (_,_) => {
            var dialog = new Microsoft.Win32.SaveFileDialog { FileName = "Series-logs.zip", Filter = "Archive ZIP|*.zip", DefaultExt = ".zip" };
            if (dialog.ShowDialog(page) != true) return;
            try { File.WriteAllBytes(dialog.FileName, logs.Zip); state.Text = "ZIP enregistré sur ce PC. Aucun envoi."; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { state.Text = "Impossible d’enregistrer ce fichier."; }
        };
        using var cts = new CancellationTokenSource();
        bool pending = false;
        page.Closed += (_,_) => {
            if (pending) { cts.Cancel(); Status.Text = "Envoi interrompu. Réception non confirmée."; }
        };
        send.Click += async (_,_) => {
            if (pending || LauncherFiles.IsolatedProfile) { state.Text = "Envoi désactivé pour ce profil."; return; }
            pending = true;
            save.IsEnabled = send.IsEnabled = false;
            state.Text = "Envoi en cours…";
            try
            {
                var endpoint = new Uri(new Uri(Diagnostics.CrashProtocol.Endpoint), "/v1/session-logs");
                string code = await logs.UploadAsync(endpoint, cts.Token);
                if (!page.IsVisible) return;
                state.Text = Status.Text = $"Journaux reçus. Code à communiquer : {code}";
                bar.Children.Clear();
                ActionButton("Copier le code").Click += (_,_) => {
                    try { Clipboard.SetText(code); }
                    catch (System.Runtime.InteropServices.COMException) { state.Text = $"Copie impossible. Code : {code}"; }
                };
                var close = ActionButton("Fermer");
                close.IsCancel = close.IsDefault = true;
                close.Click += (_,_) => page.Close();
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or InvalidDataException)
            {
                if (!page.IsVisible) return;
                state.Text = Status.Text = "Réception non confirmée. Tu peux conserver le ZIP ou réessayer.";
                save.IsEnabled = send.IsEnabled = true;
            }
            finally { pending = false; }
        };
        page.ShowDialog();
    }
}
