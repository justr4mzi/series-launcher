using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace LeonidaLauncher;

internal sealed class Hustler(GraphicsCard gpu, ProcessStartInfo launch, Action<int,string,double?> report)
{
    internal const string EngineHash="a669bb20dbcd0ee8bc1487564015e68a258ca180f9ad23376f9ba0f89cbaa150";
    const string BuilderHash="c123abc8abe5168b69800de8f42879343bbe34a60806fa9611c115830ea6d159";
    const string MakerHash="c55fa1314d9e670b4c58ee15ccc77aeba92ca4274c0166b7c7d455c2c0695933";
    const string ListHash="da6c9400574f547d3b05d5e61c95a7cf2f59b9ac7a33a36a25c7be7b28380d49";
    const string ChoiceHash="35f46513a821a952520f3c84e75f1a0cde6407dfd76718f58dc23dd80e6cafb9";
    internal static string Cache => Path.Combine(LauncherFiles.Cache,EngineCache.Current(0x1002));
    internal static string Pack(GraphicsCard card) => Path.Combine(Cache,"pack",Key(card.ModelKey),"render-hustler11-1.pack");
    static string Key(string value)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)))[..32];
    static bool Has(string path)=>new FileInfo(path) is {Exists:true,Length:>0} f && !f.Attributes.HasFlag(FileAttributes.ReparsePoint);
    static void Write(string path,string text)
    {
        string tmp=path+"."+Guid.NewGuid().ToString("N");
        try { File.WriteAllText(tmp,text); File.Move(tmp,path,true); }
        finally { File.Delete(tmp); }
    }

    internal static void CheckSpace(string engine)
    {
        var cacheDrive=new DriveInfo(Path.GetPathRoot(Cache)!);
        var engineDrive=new DriveInfo(Path.GetPathRoot(engine)!);
        if(cacheDrive.AvailableFreeSpace<(7L<<30) || engineDrive.AvailableFreeSpace<(3L<<30) ||
            (cacheDrive.Name==engineDrive.Name && cacheDrive.AvailableFreeSpace<(10L<<30)))
            throw new IOException("Prévois 7 Gio pour le cache et 3 Gio pour le moteur AMD.");
    }

    // Keep both save slots in the backup.
    internal static void CopyData(string target,CancellationToken token)
    {
        if(LauncherFiles.GameRunning()) throw new InvalidOperationException("Ferme le jeu avant la copie.");
        var source=new DirectoryInfo(LauncherFiles.TitleData);
        if(Directory.Exists(target)) throw new IOException("La copie de données existe déjà.");
        Directory.CreateDirectory(target);
        if(!source.Exists) return;
        Copy(source,Path.Combine(target,source.Name),0);
        void Copy(DirectoryInfo dir,string dest,int depth)
        {
            token.ThrowIfCancellationRequested();
            if(depth>32 || dir.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException("Données redirigées.");
            Directory.CreateDirectory(dest);
            foreach(var entry in dir.EnumerateFileSystemInfos())
            {
                token.ThrowIfCancellationRequested();
                if(depth==0 && entry.Name is not ("saves" or "saves-slot2" or "settings.ini" or "storage")) continue;
                if(entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException("Sauvegarde redirigée.");
                string path=Path.Combine(dest,entry.Name);
                if(entry is DirectoryInfo child) Copy(child,path,depth+1);
                else File.Copy(entry.FullName,path);
            }
        }
    }

    internal static void Backup(CancellationToken token,string name="avant-hustler")
    {
        string target=Path.Combine(LauncherFiles.Root,"auto-backups",name);
        if(Directory.Exists(target)) return;
        string tmp=target+"-"+Guid.NewGuid().ToString("N");
        try { CopyData(tmp,token); token.ThrowIfCancellationRequested(); Directory.Move(tmp,target); }
        finally { if(Directory.Exists(tmp)) Directory.Delete(tmp,true); }
    }

    private static ProcessStartInfo Tool(string bin,string name,params string[] args)
    {
        var p=new ProcessStartInfo(Path.Combine(bin,name)) {UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=bin};
        foreach(var k in p.Environment.Keys.Where(k=>k.StartsWith("LARP_",StringComparison.OrdinalIgnoreCase) ||
            k.StartsWith("HUSTLER_",StringComparison.OrdinalIgnoreCase) || k.StartsWith("SERIES_",StringComparison.OrdinalIgnoreCase)).ToArray())
            p.Environment.Remove(k);
        foreach(string arg in args) p.ArgumentList.Add(arg);
        return p;
    }

    static async Task<int> Run(ProcessStartInfo info,string log,Action<string>? line,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if(LauncherFiles.GameRunning()) throw new InvalidOperationException("Un jeu est déjà en cours.");
        info.RedirectStandardError=info.RedirectStandardOutput=true;
        using var output=new StreamWriter(log,false);
        using var process=Process.Start(info) ?? throw new IOException("Démarrage impossible : "+Path.GetFileName(info.FileName));
        async Task Drain(StreamReader stream)
        {
            while(await stream.ReadLineAsync().ConfigureAwait(false) is string s)
                lock(output) { output.WriteLine(s); line?.Invoke(s); }
        }
        Task logs=Task.WhenAll(Drain(process.StandardOutput),Drain(process.StandardError));
        try { await process.WaitForExitAsync(token); }
        catch(OperationCanceledException)
        {
            // Only preparation tools run here.
            if(!process.HasExited) process.Kill(true);
            await process.WaitForExitAsync();
            throw;
        }
        finally { await logs; }
        return process.ExitCode;
    }

    static async Task Program(string bin,string game,string signature,CancellationToken token)
    {
        string exe=Path.Combine(bin,"hustler.exe"),stamp=exe+".sha256";
        if(await HustlerDownload.Hash(Path.Combine(bin,"hustler_game.dll"),token)!=EngineHash ||
            await HustlerDownload.Hash(Path.Combine(bin,"hustler_builder.exe"),token)!=BuilderHash)
            throw new InvalidDataException("Moteur ou constructeur AMD endommagé.");
        if(Has(exe) && Has(stamp) && File.ReadAllText(stamp)==signature+":"+await HustlerDownload.Hash(exe,token)) return;
        string tmp=Path.Combine(bin,Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try
        {
            string staged=Path.Combine(tmp,"hustler.exe");
            var build=Tool(bin,"hustler_builder.exe","pc-program",game,staged,"d137");
            int exit=await Run(build,Path.Combine(LauncherFiles.Logs,"hustler-builder.log"),null,token);
            if(exit!=0 || !Has(staged)) throw new IOException($"Création de Hustler impossible ({exit}). Vérifie la version Xbox 1.0.2.1.");
            string hash=await HustlerDownload.Hash(staged,token);
            File.Move(staged,exe,true);
            Write(stamp,signature+":"+hash);
        }
        finally { Directory.Delete(tmp,true); }
    }

    internal static ProcessStartInfo Make(string bin,string card,string game,string dest)
    {
        if(Family(card)==null) throw new InvalidDataException("Famille AMD inconnue.");
        var p=Tool(bin,"make-pack.exe","--card",card,"--choice",Path.Combine(bin,"amd-choice.txt"),
            "--game",game,"--list",Path.Combine(bin,"pipelines.bin"),dest);
        p.Environment["LARP_AMD_FAST_FP"]="1";
        if(card=="rdna2") p.Environment["LARP_KILLS_GO_ON"]="all";
        if(card is "rdna2" or "rdna3") { p.Environment["LARP_LOOP_FOLD"]="all"; p.Environment["LARP_JOIN_EDGES"]="1"; }
        return p;
    }

    internal static string? Family(string line)
    {
        string card=line.Trim();
        return card is "rdna2" or "rdna3" or "rdna4" or "amd" ? card : null;
    }

    internal static string? StartFailure(string line)
    {
        const string prefix="the game cannot start:";
        int at=line.IndexOf(prefix,StringComparison.OrdinalIgnoreCase);
        if(at<0) return null;
        string reason=Regex.Replace(line[(at+prefix.Length)..],@"\x1b\[[0-9;]*m","").Trim();
        if(reason.Length==0) return null;
        if(!reason.Contains("Resizable BAR",StringComparison.OrdinalIgnoreCase)) return reason;
        return reason.Contains("Developer Mode",StringComparison.OrdinalIgnoreCase)
            ? "Mets Windows 11 à jour (24H2 ou plus récent), ou active le Mode développeur de Windows, puis relance. Vérifie aussi que Resizable BAR est activé dans le BIOS."
            : "Resizable BAR est désactivé sur ce PC. Active-le dans le BIOS (Above 4G Decoding + Re-Size BAR), puis relance.";
    }

    internal static async Task<string?> ReadFailure(StreamReader reader)
    {
        string? reason=null;
        try
        {
            while(await reader.ReadLineAsync().ConfigureAwait(false) is string line)
                reason=StartFailure(line)??reason;
        }
        catch(IOException) { }
        catch(ObjectDisposedException) { }
        return reason;
    }

    internal static async Task<string?> LaunchFailure(GameLaunchResult result)
    {
        if(result.DirectFailure!=null) return await result.DirectFailure;
        if(result.LogPath==null) return null;
        // Only this launch's log. The observer closes its writer after draining stderr.
        for(int i=0;i<45;i++)
        {
            try
            {
                using var reader=new StreamReader(new FileStream(result.LogPath,FileMode.Open,FileAccess.Read,FileShare.Read,65536,true));
                return await ReadFailure(reader);
            }
            catch(IOException) { await Task.Delay(50); }
            catch(UnauthorizedAccessException) { break; }
        }
        return null;
    }

    internal static string Options(ProcessStartInfo tool) => Key(tool.ArgumentList[1]+"\n"+
        string.Join("\n",tool.Environment.Where(e=>e.Key.StartsWith("LARP_",StringComparison.Ordinal))
            .OrderBy(e=>e.Key,StringComparer.Ordinal).Select(e=>e.Key+"="+e.Value)));

    internal static bool Progress(string line,Action<int,string,double?> show)
    {
        var m=Regex.Match(line,@"(the game's shaders|programs|pairs|pipelines):\s*(\d+) of (\d+)");
        if(!m.Success || !int.TryParse(m.Groups[2].Value,out int n) || !int.TryParse(m.Groups[3].Value,out int total)
            || total==0 || n>total || (m.Groups[1].Value=="programs" && total<1000)) return false;
        var (stage,label)=m.Groups[1].Value switch {
            "programs"=>(1,"Programmes"),"pairs"=>(2,"Paires"),"pipelines"=>(3,"Pipelines"),_=>(0,"Shaders du jeu") };
        show(2,$"{label} · {n:N0} / {total:N0}",25*(stage+(double)n/total));
        return true;
    }

    internal async Task<bool> Prepare(CancellationToken token)
    {
        string bin=Path.GetDirectoryName(launch.FileName)!;
        string gameDir=launch.Environment["LARP_GAME_DIR"]!;
        string game=Path.Combine(gameDir,LauncherFiles.GameName);
        string pack=Pack(gpu),folder=Path.GetDirectoryName(pack)!;
        launch.Environment["LARP_PC_RENDER_PACK"]=pack;
        string marker=pack+".ready",pipelines=Path.ChangeExtension(pack,"pipelines");
        Directory.CreateDirectory(folder);
        Directory.CreateDirectory(LauncherFiles.Logs);
        using var guard=File.Open(Path.Combine(Cache,"preparation.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        report(1,"Vérification du jeu et copie de secours des deux emplacements…",null);
        string gameHash=await HustlerDownload.Hash(game,token);
        string signature=Key(gameHash+EngineHash+BuilderHash);
        foreach(var (name,expected) in new[]{("make-pack.exe",MakerHash),("amd-choice.txt",ChoiceHash),("pipelines.bin",ListHash)})
            if(await HustlerDownload.Hash(Path.Combine(bin,name),token)!=expected)
                throw new InvalidDataException($"Fichier AMD endommagé : {name}.");
        string? card=null,last=null;
        int detected=await Run(Tool(bin,"make-pack.exe","--which-card"),Path.Combine(LauncherFiles.Logs,"which-card.log"),
            s=>{ last=s; card=Family(s)??card; },token);
        if(detected!=0 || card==null) throw new IOException($"Détection AMD impossible ({detected}). {last}");
        string tmp=Path.Combine(folder,"new.pack"),side=Path.ChangeExtension(tmp,"pipelines");
        var make=Make(bin,card,gameDir,tmp);
        string packKey=Key(gameHash+MakerHash+ChoiceHash+ListHash+Options(make));
        bool ready=Has(pack) && Has(pipelines) && Has(marker) &&
            File.ReadAllText(marker)==$"{packKey}:{new FileInfo(pack).Length}:{new FileInfo(pipelines).Length}";
        if(!ready) CheckSpace(bin);
        Backup(token,"avant-hustler11");
        await Program(bin,game,signature,token);
        if(ready) return true;
        report(2,"Création du paquet "+card.ToUpperInvariant()+"…",null);
        last=null;
        try
        {
            File.Delete(tmp); File.Delete(side);
            int code=await Run(make,Path.Combine(LauncherFiles.Logs,"make-pack.log"),s=>{
                if(!Progress(s,report) && !string.IsNullOrWhiteSpace(s)) last=s;
            },token);
            token.ThrowIfCancellationRequested();
            if(code!=0 || !Has(tmp) || !Has(side))
                throw new IOException($"Création du paquet AMD impossible (code {code}). {last}\nConsulte make-pack.log.");
            File.Delete(marker);
            File.Move(side,pipelines,true);
            File.Move(tmp,pack,true);
            Write(marker,$"{packKey}:{new FileInfo(pack).Length}:{new FileInfo(pipelines).Length}");
            return true;
        }
        finally { File.Delete(tmp); File.Delete(side); }
    }
}
