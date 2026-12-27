using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace LeonidaLauncher;

public partial class MainWindow
{
    private async Task LaunchHustler(ProcessStartInfo info, GraphicsCard gpu, Preferences config)
    {
        using var cancel = new CancellationTokenSource();
        var title = new TextBlock { FontSize=19, Margin=new Thickness(0,0,0,12) };
        var details = new TextBlock { TextWrapping=TextWrapping.Wrap, MinHeight=50 };
        var bar = new ProgressBar { Height=12, Margin=new Thickness(0,10,0,15) };
        var stop = new Button { Content="Annuler", Width=120, Height=34, HorizontalAlignment=HorizontalAlignment.Right };
        var panel = new StackPanel { Margin=new Thickness(24), Children={title,details,bar,stop} };
        var window = new Window { Owner=this, Title="AMD · Première préparation : 15 à 25 min",
            Width=490, SizeToContent=SizeToContent.Height, Content=panel,
            ResizeMode=ResizeMode.NoResize, WindowStartupLocation=WindowStartupLocation.CenterOwner };
        bool finished=false, playing=false;
        stop.Click+=(_,_)=> { stop.IsEnabled=false; cancel.Cancel(); };
        window.Closing+=(_,e)=> { if(!finished) { e.Cancel=true; if(!playing) cancel.Cancel(); } };
        void ShowStep(int step,string text,double? percent)
        {
            Dispatcher.InvokeAsync(()=>{
                title.Text=step switch {1=>"1/3 · Collecte",2=>"2/3 · Optimisation",_=>"3/3 · Démarrage"};
                details.Text=text;
                bar.IsIndeterminate=!percent.HasValue;
                bar.Value=Math.Clamp(percent??0,0,100);
            });
        }
        string progress=LauncherFiles.ShaderProgress;
        try
        {
            window.Show();
            var preparation=new Hustler(gpu,info,ShowStep);
            if(!await Task.Run(()=>preparation.Prepare(cancel.Token)))
                MessageBox.Show(window,"La création du paquet optimisé a échoué. Le jeu utilisera le paquet de base. La création sera réessayée au prochain lancement.","AMD");
            await Task.Run(SaveImport.BackupActive);
            stop.Content="Annuler la relance";
            stop.Width=175;
            for(int attempt=0;attempt<2;attempt++)
            {
                cancel.Token.ThrowIfCancellationRequested();
                ShowStep(3,attempt==0?"Compilation des pipelines…":"Compilation terminée. Relance du jeu…",null);
                info.Environment["HUSTLER_STARTS_AGAIN"]=attempt==0?"1":"0";
                File.WriteAllText(progress,"");
                var launch=await CrashMonitor.StartGameAsync(info,gpu,config);
                using var process=launch.Process;
                while(process!=null && !process.HasExited)
                {
                    if(!playing)
                    {
                        process.Refresh();
                        if(process.MainWindowHandle!=IntPtr.Zero)
                        {
                            playing=true;
                            window.Hide();
                            Hide();
                        }
                        else
                        {
                            if(cancel.IsCancellationRequested)
                            {
                                ShowStep(3,"Relance annulée. La compilation en cours peut se terminer sans perdre le cache.",null);
                            }
                            else try
                            {
                                using var stream=new FileStream(progress,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);
                                using var reader=new StreamReader(stream);
                                if(reader.ReadLine()?.Split(' ',StringSplitOptions.RemoveEmptyEntries) is [var a,var b,"compile"] &&
                                    int.TryParse(a,out int n) && int.TryParse(b,out int total) && total>0)
                                    ShowStep(3,$"Pipelines : {n:N0} / {total:N0}",100d*n/total);
                            }
                            catch(IOException) { }
                        }
                    }
                    await Task.Delay(playing?1000:350);
                }
                int code=process?.ExitCode??launch.ExitCode;
                cancel.Token.ThrowIfCancellationRequested();
                if(code==75 && attempt==0)
                {
                    if(playing) { playing=false; Show(); window.Show(); }
                    continue;
                }
                if(code==0 && playing)
                {
                    File.WriteAllText(Path.Combine(Hustler.Cache,"series3.started"),Hustler.EngineHash);
                    finished=true;
                    window.Close();
                    busy=false;
                    Close();
                    return;
                }
                string? failure=await Hustler.LaunchFailure(launch);
                throw new InvalidOperationException(failure??$"Hustler s’est arrêté (0x{code:X8}). Consulte les journaux AMD.");
            }
        }
        finally
        {
            if(!finished) { finished=true; window.Close(); if(!IsVisible) Show(); }
            try { File.Delete(progress); } catch(IOException) { }
        }
    }
}
