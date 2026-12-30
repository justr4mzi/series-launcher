using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace LeonidaLauncher;

public partial class MainWindow
{
    bool mediaSuspended;
    Uri? savedTrailer;

    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool SetProcessWorkingSetSize(IntPtr process,IntPtr minimum,IntPtr maximum);

    private async Task SuspendMedia()
    {
        if(mediaSuspended) return;
        mediaSuspended=true;
        inputTimer.Stop();
        savedTrailer=Trailer.Source;
        trailerReady=false;
        Trailer.Stop();
        Trailer.Close();
        Trailer.Source=null;
        Poster.Source=Logo.Source=null;
        LaunchProgress.IsIndeterminate=false;
        // Let WPF release the old composition resources before trimming resident pages.
        await Dispatcher.Yield(DispatcherPriority.Background);
        GC.Collect();
        using var process=Process.GetCurrentProcess();
        SetProcessWorkingSetSize(process.Handle,new IntPtr(-1),new IntPtr(-1));
    }

    private async Task RestoreMedia()
    {
        if(!mediaSuspended || !IsLoaded) return;
        mediaSuspended=false;
        inputTimer.IsEnabled=WindowState!=WindowState.Minimized && InputMode.SelectedItem is InputChoice { Key:"auto" };
        try
        {
            var images=await Task.Run(()=>(ReadImage("poster.jpg"),ReadImage("logo-download.png")));
            var uri=savedTrailer;
            if(uri==null && await LauncherFiles.TrailerPath() is string path) uri=new Uri(path);
            if(!IsLoaded || mediaSuspended) return;
            (Poster.Source,Logo.Source)=images;
            Logo.Visibility=Logo.Source==null?Visibility.Collapsed:Visibility.Visible;
            NeutralLogo.Visibility=Logo.Source==null?Visibility.Visible:Visibility.Collapsed;
            if(uri==null) return;
            Trailer.Source=uri;
            Trailer.Visibility=Visibility.Visible;
            Sound.IsEnabled=trailerReady=true;
            UpdateTrailer();
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            NeutralLogo.Visibility=Visibility.Visible;
        }
    }
}
