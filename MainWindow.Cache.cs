using System;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;

namespace LeonidaLauncher;

public partial class MainWindow
{
    private EngineCache.Inventory? cachePreview;
    private CancellationTokenSource? cacheScanCancel;
    private CancellationTokenSource? cacheRemovalCancel;
    private bool cacheOfferPending;

    private void TryOfferCache()
    {
        if ((!pageOfferPending && !cacheOfferPending) || !IsLoaded || !IsActive || WindowState == WindowState.Minimized ||
            !MainContent.IsEnabled || busy || checkingNvidia || updateOfferPending ||
            MoreButton.ContextMenu.IsOpen || MouseOptions.Visibility == Visibility.Visible ||
            LauncherFiles.GameRunning()) return;
        if (pageOfferPending) { OfferLargePages(); return; }
        if (cachePreview is not { Bytes: > 0 } preview) return;
        PresentCacheOffer(preview.Bytes);
    }

    private void PresentCacheOffer(long bytes)
    {
        cacheOfferPending = false;
        if (bytes <= 0 || !MainContent.IsEnabled || DateTime.UtcNow < saved.CacheReminderUtc) return;
        CacheOfferSize.Text = $"Environ {EngineCache.Format(bytes)}";
        MainContent.IsEnabled = false;
        CacheOffer.Visibility = Visibility.Visible;
        CacheLater.Focus();
    }

    private void DeferCacheOffer(object sender, RoutedEventArgs e)
    {
        if (CacheOffer.Visibility != Visibility.Visible) return;
        CacheOffer.Visibility = Visibility.Collapsed;
        saved = saved with { CacheReminderUtc = DateTime.UtcNow.AddDays(7) };
        try { LauncherFiles.Save(saved); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status.Text = "Impossible d’enregistrer le report du rappel.";
        }
        SetBusy(false);
        if (MainContent.IsEnabled) MoreButton.Focus();
    }

    private void CacheOfferKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        DeferCacheOffer(sender, e);
        e.Handled = true;
    }

    private void ReviewCacheOffer(object sender, RoutedEventArgs e)
    {
        if (CacheOffer.Visibility != Visibility.Visible || busy) return;
        CacheOffer.Visibility = Visibility.Collapsed;
        MainContent.IsEnabled = true;
        ShowCacheCleanup(sender, e);
    }

    private async Task ScanOldCaches()
    {
        if (cacheScanCancel != null || busy) return;
        using var cancel = new CancellationTokenSource();
        cacheScanCancel = cancel;
        cachePreview = null;
        CacheHint.Visibility = CacheConfirm.Visibility = Visibility.Collapsed;
        CacheRows.ItemsSource = null;
        CacheSummary.Text = "Recherche des anciens caches et moteurs…";
        CacheDetails.Text = "Les moteurs actuels et leurs caches sont conservés pour toutes les cartes graphiques.";
        CacheProgress.IsIndeterminate = true;
        CacheProgress.Visibility = Visibility.Visible;
        try
        {
            var scan = await Task.Run(() => EngineCache.Scan(cancel.Token));
            if (cancel.IsCancellationRequested) return;
            if (scan.Running)
            {
                CacheSummary.Text = "Ferme le jeu avant le nettoyage.";
                return;
            }
            if (scan.Entries.Count == 0)
            {
                CacheSummary.Text = "Aucun ancien cache ou moteur à supprimer.";
            }
            else
            {
                cachePreview = scan;
                CacheRows.ItemsSource = scan.Entries;
                int engines = scan.Entries.FindAll(item => item.Engine).Count;
                CacheSummary.Text = scan.Bytes == 0 ? "Anciens dossiers vides" :
                    $"Environ {EngineCache.Format(scan.Bytes)} à libérer\nCaches : {scan.Entries.Count - engines} · Moteurs : {engines}";
                CacheHint.Content = scan.Bytes == 0 ? "Anciens caches" : $"Libérer ≈ {EngineCache.Format(scan.Bytes)}";
                CacheHint.Visibility = CacheConfirm.Visibility = Visibility.Visible;
                CacheDetails.Text = "Supprimer définitivement les dossiers listés ? Les anciennes versions pourront devoir les recréer. Les moteurs et caches actuels, les mods, les sauvegardes et les téléchargements sont conservés.";
            }
            if (scan.Skipped > 0) CacheDetails.Text += "\nCertains dossiers contiennent des éléments inconnus ou inaccessibles. Ils sont conservés.";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            CacheSummary.Text = "Vérification indisponible. Réessaie plus tard.";
        }
        finally
        {
            cacheScanCancel = null;
            CacheProgress.Visibility = Visibility.Collapsed;
        }
    }

    private void ShowCacheCleanup(object sender, RoutedEventArgs e)
    {
        if (busy || !MainContent.IsEnabled) return;
        cacheOfferPending = false;
        MainContent.IsEnabled = false;
        CacheOverlay.Visibility = Visibility.Visible;
        CacheBack.Focus();
        // The footer opens the existing estimate. The menu also allows a fresh
        // scan. Removal always revalidates the preview before touching a file.
        if (sender != CacheHint || cachePreview == null) _ = ScanOldCaches();
    }

    private async void DeleteOldCaches(object sender, RoutedEventArgs e)
    {
        if (busy || CacheOverlay.Visibility != Visibility.Visible || cachePreview is not { } preview) return;
        using var cancel = new CancellationTokenSource();
        cacheRemovalCancel = cancel;
        cachePreview = null;
        SetBusy(true);
        CacheConfirm.Visibility = CacheHint.Visibility = Visibility.Collapsed;
        CacheBack.Content = "Arrêter";
        CacheBack.Focus();
        CacheSummary.Text = "Nettoyage en cours…";
        CacheDetails.Text = "Tu peux arrêter le nettoyage. Les fichiers déjà supprimés ne seront pas restaurés.";
        CacheProgress.Value = 0;
        CacheProgress.IsIndeterminate = false;
        CacheProgress.Visibility = Visibility.Visible;
        try
        {
            var progress = new Progress<double>(value => CacheProgress.Value = value * 100);
            var result = await Task.Run(() => EngineCache.Remove(preview, progress, cancel.Token));
            CacheSummary.Text = result.Running ? "Nettoyage suspendu : jeu en cours." :
                cancel.IsCancellationRequested ? "Nettoyage arrêté." : result.Skipped > 0 ? "Nettoyage incomplet." : "Nettoyage terminé.";
            CacheDetails.Text = $"Dossiers supprimés : {result.Removed} sur {preview.Entries.Count}. Volume supprimé : {EngineCache.Format(result.Bytes)}.";
            if (result.Skipped > 0) CacheDetails.Text += "\nFerme le jeu et les dossiers ouverts, puis relance l’analyse pour vérifier les fichiers restants.";
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            CacheSummary.Text = "Nettoyage interrompu.";
            CacheDetails.Text = "Rouvre le nettoyage pour vérifier les fichiers restants.";
        }
        finally
        {
            cacheRemovalCancel = null;
            CacheProgress.Visibility = Visibility.Collapsed;
            CacheRows.ItemsSource = null;
            CacheBack.IsEnabled = true;
            CacheBack.Content = "Fermer";
            SetBusy(false);
        }
    }

    private void DismissCache(object sender, RoutedEventArgs e)
    {
        if (cacheRemovalCancel is { } cancel)
        {
            cancel.Cancel();
            CacheBack.IsEnabled = false;
            return;
        }
        CacheOverlay.Visibility = Visibility.Collapsed;
        SetBusy(false);
        MoreButton.Focus();
    }

    private void CacheKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        DismissCache(sender, e);
        e.Handled = true;
    }
}
