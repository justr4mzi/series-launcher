using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace LeonidaLauncher;

public partial class MainWindow
{
    static bool NativeWindow(string bin)
    {
        foreach(string name in new[]{"tequila","tequila-native"})
        {
            bool found=false;
            foreach(var p in Process.GetProcessesByName(name))
            using(p)
            {
                try
                {
                    if(p.MainWindowHandle!=IntPtr.Zero && p.MainModule?.FileName is string path &&
                       string.Equals(Path.GetDirectoryName(path),Path.Combine(bin,"native"),StringComparison.OrdinalIgnoreCase))
                        found=true;
                }
                catch(Exception ex) when(ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
            if(found) return true;
        }
        return false;
    }

    // True only when the wrapper requests a fresh launch through the legacy path.
    private async Task<bool> LaunchTequila(ProcessStartInfo info,GraphicsCard gpu,Preferences config)
    {
        string folder=info.Environment["TEQUILA_NATIVE_EMBED_DIR"]!;
        Directory.CreateDirectory(folder);
        Directory.CreateDirectory(LauncherFiles.Logs);
        await Task.Run(()=>{ Hustler.Backup(default,"avant-tequila"); SaveImport.BackupActive(); });
        if(await HustlerDownload.Hash(info.FileName,default)!=Tequila.Hash) throw new InvalidDataException("Moteur NVIDIA endommagé.");
        var title=new TextBlock { FontSize=18,TextWrapping=TextWrapping.Wrap };
        var details=new TextBlock { TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,12,0,12) };
        var bar=new ProgressBar { Height=12,Margin=new Thickness(0,0,0,14) };
        var stop=new Button { Content="Annuler",Width=110,Height=34 };
        var play=new Button { Content="Jouer maintenant",Width=170,Height=34,Margin=new Thickness(0,0,10,0),Visibility=Visibility.Collapsed };
        var actions=new StackPanel { Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Children={play,stop} };
        var window=new Window { Owner=this,Title="NVIDIA · Première préparation, une seule fois",Width=510,
            SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            ResizeMode=ResizeMode.NoResize,Content=new StackPanel { Margin=new Thickness(24),Children={title,details,bar,actions} } };
        bool cancelled=false,playing=false,done=false;
        void Send(bool now)
        {
            if(cancelled || playing) return;
            try
            {
                if(!Tequila.Action(folder,now)) return;
                cancelled=!now;
                play.IsEnabled=stop.IsEnabled=false;
                details.Text=now?"Démarrage…":"Arrêt en cours. Tu pourras reprendre la préparation.";
            }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException) { details.Text=e.Message; }
        }
        play.Click+=(_,_)=>Send(true);
        stop.Click+=(_,_)=>Send(false);
        window.Closing+=(_,e)=>{ if(!done) { e.Cancel=true; Send(false); } };
        try
        {
            var launch=await CrashMonitor.StartGameAsync(info,gpu,config);
            using var process=launch.Process;
            while(process!=null && !process.HasExited)
            {
                if(!playing)
                {
                    process.Refresh();
                    if(process.MainWindowHandle!=IntPtr.Zero || NativeWindow(info.WorkingDirectory))
                    {
                        playing=true;
                        bar.IsIndeterminate=false;
                        window.Hide();
                        Hide();
                        await SuspendMedia();
                    }
                    else if(Tequila.Read(folder) is {} state)
                    {
                        title.Text=state.Step;
                        if(stop.IsEnabled) details.Text=state.Count+"\n"+state.Doing+(state.CanPlayNow?"\nTu peux jouer maintenant, le reste se préparera quand tu fermeras le jeu.":"");
                        bar.IsIndeterminate=state.Indeterminate;
                        bar.Value=state.Percent;
                        play.Visibility=state.CanPlayNow?Visibility.Visible:Visibility.Collapsed;
                        if(!window.IsVisible) window.Show();
                    }
                    else if(window.IsVisible && !File.Exists(Path.Combine(folder,"state.json")))
                    {
                        window.Hide();
                        Status.Text="Démarrage du jeu…";
                    }
                }
                await Task.Delay(playing?900:300);
            }
            int code=process?.ExitCode??launch.ExitCode;
            done=true;
            window.Close();
            if(cancelled) throw new OperationCanceledException();
            if(code==76)
            {
                await RestoreMedia();
                if(!IsVisible) Show();
                string message=await Tequila.Fallback(folder,info.Environment["LARP_LOG_FILE"]!);
                MessageBox.Show(this,message,"NVIDIA");
                return true;
            }
            if(code==0 && playing)
            {
                File.WriteAllText(Path.Combine(info.Environment["LARP_CACHE_DIR"]!,"tequila.started"),Tequila.Hash);
                await AutoClean(gpu);
                busy=false;
                Close();
            }
            else Status.Text=code==0?"Préparation terminée.":"Le moteur NVIDIA s’est arrêté (0x"+code.ToString("X8")+"). Consulte le journal.";
            return false;
        }
        finally
        {
            if(!done) { done=true; window.Close(); }
            if(IsLoaded && !IsVisible) { await RestoreMedia(); Show(); }
        }
    }
}
