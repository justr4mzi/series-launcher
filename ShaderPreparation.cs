using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace LeonidaLauncher;

internal static class ShaderPreparation
{
    internal static ProcessStartInfo Command(ProcessStartInfo launch, uint vendor, string folder, bool seriesX, bool index)
    {
        var cmd = new ProcessStartInfo(launch.FileName) { WorkingDirectory=launch.WorkingDirectory,
            UseShellExecute=false, CreateNoWindow=true, RedirectStandardOutput=true, RedirectStandardError=true };
        cmd.Environment.Clear();
        foreach (var pair in launch.Environment) cmd.Environment[pair.Key]=pair.Value;
        cmd.Environment.Remove("LARP_LAUNCHER_SHADER_PROGRESS");
        cmd.Environment.Remove("LARP_LOG_FILE");
        if (index)
        {
            if (vendor!=0x1002) throw new InvalidOperationException();
            cmd.ArgumentList.Add("index-pipelines");
            cmd.ArgumentList.Add(folder);
            return cmd;
        }
        cmd.ArgumentList.Add("prepare-shaders");
        cmd.ArgumentList.Add("--pipelines");
        cmd.ArgumentList.Add("--jobs");
        cmd.ArgumentList.Add(Environment.ProcessorCount.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (vendor==0x10de)
        {
            cmd.ArgumentList.Add("--console");
            cmd.ArgumentList.Add(seriesX?"series-x":"series-s");
        }
        cmd.ArgumentList.Add(Path.Combine(folder,"shaders.rpf"));
        cmd.ArgumentList.Add(Path.Combine(folder,LauncherFiles.GameName));
        return cmd;
    }

    internal static async Task<string> Run(ProcessStartInfo launch, GraphicsCard gpu, Preferences config,
        bool force, Action<string,double?> report)
    {
        string cache=launch.Environment["LARP_CACHE_DIR"]!;
        string folder=config.GameFolder;
        bool amd=gpu.Vendor==0x1002;
        var archive=new FileInfo(Path.Combine(folder,"shaders.rpf"));
        var game=new FileInfo(Path.Combine(folder,LauncherFiles.GameName));
        if (!archive.Exists || !game.Exists) throw new IOException("Fichiers du jeu incomplets.");
        string catalog=Path.Combine(launch.WorkingDirectory,"pipelines-list","created-pipelines.bin");
        if (amd && !File.Exists(catalog)) throw new IOException("Catalogue de pipelines manquant.");
        string marker=Path.Combine(cache,"series-prepared-v2.txt");
        string identity=string.Join("|",gpu.ModelKey,gpu.DriverVersion,config.SeriesX,config.MaximumQuality,
            config.MaxGraphics,config.Native1080p,config.Native1440p,config.Resolution,config.DrawDistance150,
            archive.Length,archive.LastWriteTimeUtc.Ticks,game.Length,game.LastWriteTimeUtc.Ticks,
            new FileInfo(launch.FileName).Length,amd?new FileInfo(catalog).Length:0);
        string key=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
        string shaders=Path.Combine(cache,"shaders");
        var pipelines=Path.Combine(cache,"pipelines");
        bool HasCache()=>Directory.Exists(shaders) && Directory.EnumerateFileSystemEntries(shaders).Any() &&
            (!amd || new FileInfo(Path.Combine(pipelines,"created-pipelines.bin")) is { Exists:true, Length:>8 }
             && new FileInfo(Path.Combine(pipelines,"created-shaders.bin")) is { Exists:true, Length:>8 }
             && new FileInfo(Path.Combine(shaders,"shaders.data")) is { Exists:true, Length:>0 }
             && Directory.EnumerateDirectories(pipelines,"blobs-*").Any());
        if (!force && File.Exists(marker) && await File.ReadAllTextAsync(marker)==key && HasCache()) return "";
        var drive=new DriveInfo(Path.GetPathRoot(cache)!);
        if (drive.AvailableFreeSpace < 20L<<30) throw new IOException("Prévois 20 Gio libres pour préparer les shaders.");
        Directory.CreateDirectory(cache);
        string? temporary=null;
        string? result=null, replay=null, incomplete=null;
        var timer=Stopwatch.StartNew();
        async Task Execute(bool index)
        {
            if (LauncherFiles.GameRunning()) throw new InvalidOperationException("Ferme le jeu avant de préparer les shaders.");
            var cmd=Command(launch,gpu.Vendor,folder,config.SeriesX,index);
            if (temporary!=null) cmd.Environment["LARP_DATA_DIR"]=temporary;
            using var process=Process.Start(cmd) ?? throw new IOException("Préparation indisponible.");
            var errors=process.StandardError.BaseStream.CopyToAsync(Stream.Null);
            while (await process.StandardOutput.ReadLineAsync() is string line)
            {
                if (line.StartsWith("prepared ")) result=line.Split(' ',StringSplitOptions.RemoveEmptyEntries)[1];
                if (line.StartsWith("replayed ")) replay=line.Split(' ',StringSplitOptions.RemoveEmptyEntries)[1];
                if (line.StartsWith("PIPELINE_UNAVAILABLE ")) incomplete=line["PIPELINE_UNAVAILABLE ".Length..].Trim();
                if (!line.StartsWith("PROGRESS ") && !line.StartsWith("PIPELINE_PROGRESS ")) continue;
                var parts=line.Split(' ','/');
                if (parts.Length!=3 || !int.TryParse(parts[1],out int done) || !int.TryParse(parts[2],out int total) || total<=0) continue;
                if (timer.ElapsedMilliseconds<180 && done!=total) continue;
                timer.Restart();
                report($"{(parts[0]=="PROGRESS"?"Shaders":"Pipelines")} · {done:N0} / {total:N0}",100d*done/total);
            }
            await process.WaitForExitAsync();
            await errors;
            if (process.ExitCode!=0) throw new IOException($"Préparation interrompue (code {process.ExitCode}).");
            // Offline commands use the runtime's process name. Windows may still enumerate
            // the exited process briefly; require a clear guard before continuing.
            process.Dispose();
            for (int i=0; i<20 && LauncherFiles.GameRunning(); i++) await Task.Delay(100);
            if (LauncherFiles.GameRunning()) throw new InvalidOperationException("Un moteur est encore en cours.");
        }
        try
        {
            if (amd)
            {
                // A fresh profile has no settings.ini. Replay uses defaults in an isolated data directory.
                if (!File.Exists(Path.Combine(LauncherFiles.TitleData,"settings.ini")))
                {
                    temporary=Path.Combine(cache,"defaults-"+Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(Path.Combine(temporary,"7952987A"));
                    await File.WriteAllTextAsync(Path.Combine(temporary,"7952987A","settings.ini"),"; defaults\n");
                }
                report("Indexation des shaders et des pipelines…",null);
                await Execute(true);
            }
            report("Analyse des shaders du jeu…",null);
            await Execute(false);
            if (result==null || result.StartsWith("0/") || (amd && (replay is null or "0" ||
                incomplete is not (null or "process-specific-samplers"))))
                throw new IOException("Préparation partielle. Les résultats disponibles sont conservés.");
            if (HasCache()) await File.WriteAllTextAsync(marker,key);
            return $"Shaders : {result}"+(amd?$" · Pipelines réutilisables : {replay}":" · Préparation terminée");
        }
        finally
        {
            if (temporary!=null && Directory.Exists(temporary)) Directory.Delete(temporary,true);
        }
    }
}
