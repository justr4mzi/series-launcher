using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace LeonidaLauncher;

public partial class MainWindow
{
    private bool NvidiaSelected => Gpu.SelectedItem is GraphicsChoice { Card.Vendor: 0x10de };
    private bool pageOfferPending;
    private const string RestartNeeded="Redémarrage du PC nécessaire";
    private void RefreshPageStatus()
    {
        bool pending=NvidiaSelected && saved.LargePages && !LargePagePolicy.TokenHasRight();
        PageStatus.Text=pending?RestartNeeded:"";
        PageStatus.Visibility=pending?Visibility.Visible:Visibility.Collapsed;
    }

    private void OfferLargePages()
    {
        pageOfferPending=false;
        if(!NvidiaSelected || saved.LargePages || saved.LargePagesOfferSeen || !LargePagePolicy.Supported) return;
        SetLargePages(true);
    }

    private void ToggleLargePages(object sender,RoutedEventArgs e)=>SetLargePages(((MenuItem)sender).IsChecked);

    // Both the recommendation and the switch use this decision path. The
    // privilege belongs to Windows; a declined elevation must leave pages off.
    internal static async Task<string> EnablePages(bool hasRight,Func<bool> ask,Func<Task<bool>> grant)
    {
        if(!ask()) return "later";
        if(hasRight) return "ready";
        try { return await grant()?"granted":"pending"; }
        catch(Exception ex) when(ex is Win32Exception or InvalidOperationException or UnauthorizedAccessException)
        { return "refused"; }
    }

    private async void SetLargePages(bool enable)
    {
        if(!NvidiaSelected) return;
        if(busy || LauncherFiles.IsolatedProfile || !LargePagePolicy.Supported) { RefreshMenu(MoreButton.ContextMenu); return; }
        SetBusy(true);
        try
        {
            string owner=saved.LargePagesGrantedSid;
            bool restart=false;
            string status;
            if(enable)
            {
                bool right=LargePagePolicy.TokenHasRight();
                string result=await EnablePages(right,
                    ()=>LauncherDialog.Memory(false,false,right,LargePagePolicy.InstalledMiB()>=32768).Ask(this),
                    ()=>LargePagePolicy.ChangeAsync(false));
                enable=result is "ready" or "pending" or "granted";
                if(result=="granted") owner=LargePagePolicy.Sid;
                restart=enable && !right;
                status=result switch {
                    "refused"=>"Autorisation refusée ou indisponible. Les grandes pages restent désactivées.",
                    "later"=>"Grandes pages désactivées. Tu pourras les activer plus tard.",
                    "ready"=>"Grandes pages activées pour le prochain lancement.",
                    _=>RestartNeeded };
            }
            else
            {
                status="Grandes pages désactivées.";
                if(owner==LargePagePolicy.Sid && LauncherDialog.ShowPrompt(this,
                    "Retirer aussi le droit Windows ajouté par Series Launcher ? Windows demandera une autorisation, puis un redémarrage.",
                    "Grandes pages mémoire",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)
                {
                    try {
                        restart=await LargePagePolicy.ChangeAsync(true);
                        owner="";
                        if(restart)status+=" "+RestartNeeded+".";
                    } catch(Exception ex) when(ex is Win32Exception or InvalidOperationException or UnauthorizedAccessException)
                    { status+=" Le droit Windows n’a pas été retiré."; }
                }
            }
            var next=saved with {LargePages=enable,LargePagesGrantedSid=owner,LargePagesOfferSeen=true};
            LauncherFiles.Save(next);
            saved=next;
            RefreshPageStatus();
            Status.Text=status;
            bool Safe()=>gameDownload==null && !LauncherFiles.GameRunning();
            if(restart && LauncherDialog.Memory(true,!enable,false,false).Ask(this,Safe) && Safe())
                Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"shutdown.exe"),"/r /t 0")
                    {UseShellExecute=false,CreateNoWindow=true})?.Dispose();
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
        { Status.Text="Modification ou redémarrage impossible. Vérifie les droits Windows."; }
        finally
        {
            SetBusy(false);
            RefreshMenu(MoreButton.ContextMenu);
            if(SettingsOverlay.Visibility==Visibility.Visible) SelectSettingsTab(1);
        }
    }
}
