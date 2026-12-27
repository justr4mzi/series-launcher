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
    internal const string EngineHash="e7ddb4e04d4749043a15c0beec11ffd7d6a6177d350a8f1d2138ca93d658a8a1";
    private const string BetaEngine="44f355ab9ceb7271e5c8db5cd57fcd0d10f51ad84083c6a39f938c45744af053";
    private const string BuilderHash="3b3b9fd4344ae4d64fe1f336cdcfbd40fd93257b424e86df637b6d11b4b1ae02";
    private const string MakerHash="92ee58372bcc5a63984d3546747165d34e955e9e641c24136fc5820bae8c1420";
    internal static string Cache => Path.Combine(LauncherFiles.Cache,EngineCache.Current(0x1002));
    internal static string Pack(GraphicsCard card) => Path.Combine(Cache,"pack",Key(card.ModelKey),"render-series-3.pack");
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
        if(cacheDrive.AvailableFreeSpace<(6L<<30) || engineDrive.AvailableFreeSpace<(3L<<30) ||
            (cacheDrive.Name==engineDrive.Name && cacheDrive.AvailableFreeSpace<(9L<<30)))
            throw new IOException("Prévois 6 Gio pour le cache et 3 Gio pour le moteur AMD.");
    }

    // Both slots must survive even if the collection process rewrites its own settings.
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
            // Only our builder, packer or disposable collection, never a play session.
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

    internal static ProcessStartInfo Collect(ProcessStartInfo play,string bin,string data,string cache,string original)
    {
        var p=Tool(bin,"hustler.exe");
        p.WorkingDirectory=data;
        var env=p.Environment;
        foreach(var (k,v) in play.Environment)
            if(k.StartsWith("LARP_",StringComparison.OrdinalIgnoreCase)) env[k]=v;
        env["LARP_DATA_DIR"]=data;
        env["LARP_CACHE_DIR"]=cache;
        env["LARP_NO_MODS"]="1";
        env["LARP_DISPLAY_MODE"]="windowed";
        env["LARP_RESOLUTION"]="1280x720";
        env["LARP_PROFILE"]="performance";
        env["LARP_PC_RENDER_PREPARE"]="0";
        env["LARP_PC_RENDER_PACK"]=original;
        env["LARP_PC_RENDER_KEEP_PROGRAMS"]="1";
        env["LARP_PC_RENDER_KEEP_QUIT"]="19000";
        env["LARP_FRAME_GENERATOR"]=env["LARP_FRAME_GENERATION"]="off";
        env["LARP_RENDER_1080P"]="0";
        env["LARP_FSR_PATH"]=Path.Combine(bin,"fsr");
        env["LARP_XESS_PATH"]=Path.Combine(bin,"xess");
        foreach(string k in new[]{"LARP_LAUNCHER_SHADER_PROGRESS","LARP_SERIES_MAXIMUM","LARP_UPSCALER_SCALE","LARP_MAX_GRAPHICS","LARP_DRAW_SCALE","LARP_TEXTURE_DETAIL"})
            env.Remove(k);
        return p;
    }

    internal static ProcessStartInfo Make(string bin,string card,string original,string shaders,string dest)
    {
        if(card is not ("rdna2" or "rdna3" or "rdna4")) card="amd";
        var p=Tool(bin,"make-pack.exe","--card",card,"--over",original,"--choice",Path.Combine(bin,"amd-choice.txt"),shaders,dest);
        p.Environment["LARP_AMD_FAST_FP"]="1";
        if(card=="rdna2") p.Environment["LARP_KILLS_GO_ON"]="all";
        if(card=="rdna3") { p.Environment["LARP_LOOP_FOLD"]="all"; p.Environment["LARP_JOIN_EDGES"]="1"; }
        return p;
    }

    internal static string? Family(string line)
    {
        var m=Regex.Match(line,@"card family (rdna[234])\b");
        return m.Success?m.Groups[1].Value:null;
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

    internal static async Task<string> RunCollection(ProcessStartInfo p,string shaders,Action<int,string,double?> progress,CancellationToken token)
    {
        string card="amd";
        bool complete=false;
        string? failure=null;
        progress(1,"Charge ta partie dans la petite fenêtre. Elle se fermera après la collecte.",null);
        int exit=await Run(p,Path.Combine(LauncherFiles.Logs,"collect.log"),s=>{
            failure=StartFailure(s)??failure;
            card=Family(s)??card;
            var count=Regex.Match(s,@"(\d+) of the game's own programs are kept");
            if(s.Contains("the game ends:") && s.Contains("LARP_PC_RENDER_KEEP_QUIT")) complete=true;
            if(count.Success && int.TryParse(count.Groups[1].Value,out int n))
            {
                complete|=n>=19000;
                progress(1,$"Collecte · {n:N0} / 19 000 programmes",Math.Min(100,n/190d));
            }
        },token);
        token.ThrowIfCancellationRequested();
        if(exit!=0 || !complete || !Has(shaders))
            throw new InvalidOperationException(failure??$"Collecte interrompue ({exit}). Relance et charge ta partie.");
        return card;
    }

    internal async Task<bool> Prepare(CancellationToken token)
    {
        string bin=Path.GetDirectoryName(launch.FileName)!;
        string game=Path.Combine(launch.Environment["LARP_GAME_DIR"]!,LauncherFiles.GameName);
        string pack=Pack(gpu),folder=Path.GetDirectoryName(pack)!,original=Path.Combine(Cache,"base","render.pack");
        string marker=pack+".ready",pipelines=Path.ChangeExtension(pack,"pipelines");
        Directory.CreateDirectory(folder);
        Directory.CreateDirectory(LauncherFiles.Logs);
        using var guard=File.Open(Path.Combine(Cache,"preparation.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        report(1,"Vérification du jeu et copie de secours des deux emplacements…",null);
        string gameHash=await HustlerDownload.Hash(game,token);
        string signature=Key(gameHash+EngineHash+BuilderHash);
        string choice=await HustlerDownload.Hash(Path.Combine(bin,"amd-choice.txt"),token);
        string packKey=Key(gameHash+MakerHash+choice);
        bool ready=Has(pack) && Has(pipelines) && Has(marker) &&
            File.ReadAllText(marker)==$"{packKey}:{new FileInfo(pack).Length}:{new FileInfo(pipelines).Length}";
        if(!ready) CheckSpace(bin);
        Backup(token);
        await Program(bin,game,signature,token);
        if(ready) return true;
        await HustlerDownload.Ensure(Path.GetDirectoryName(original)!,(s,v)=>report(1,s,v),token);
        string collect=Collection(folder,gameHash);
        string shaders=Path.Combine(collect,"pipelines","pc","created-shaders.bin");
        string saved=Path.Combine(collect,"family.txt");
        string card="amd";
        if(Has(saved) && Has(shaders)) card=File.ReadAllText(saved).Trim();
        else
        {
            Directory.CreateDirectory(collect);
            string data=Path.Combine(collect,"data-"+Guid.NewGuid().ToString("N"));
            string clean=LauncherFiles.EnginePath("amd");
            if(clean!=bin) await Program(clean,game,signature,token);
            try
            {
                CopyData(data,token);
                var p=Collect(launch,clean,data,collect,original);
                card=await RunCollection(p,shaders,report,token);
                Write(saved,card);
            }
            finally { if(Directory.Exists(data)) Directory.Delete(data,true); }
        }
        report(2,"Création du paquet "+card.ToUpperInvariant()+"…",null);
        if(await HustlerDownload.Hash(Path.Combine(bin,"make-pack.exe"),token)!=MakerHash)
            throw new InvalidDataException("Outil de préparation AMD endommagé.");
        string tmp=Path.Combine(folder,"new.pack"),side=Path.ChangeExtension(tmp,"pipelines");
        try
        {
            File.Delete(tmp); File.Delete(side);
            int code=await Run(Make(bin,card,original,shaders,tmp),Path.Combine(LauncherFiles.Logs,"make-pack.log"),s=>{
                var m=Regex.Match(s,@"(programs|pairs): (\d+) of (\d+)");
                if(m.Success && int.TryParse(m.Groups[2].Value,out int done) && int.TryParse(m.Groups[3].Value,out int total) && total>0)
                {
                    bool pairs=m.Groups[1].Value=="pairs";
                    report(2,$"{(pairs?"Paires":"Programmes")} · {done:N0} / {total:N0}",(pairs?80:0)+(pairs?20d:80d)*done/total);
                }
            },token);
            token.ThrowIfCancellationRequested();
            if(code!=0 || !Has(tmp) || !Has(side)) throw new IOException("Paquet incomplet.");
            File.Delete(marker);
            File.Move(side,pipelines,true);
            File.Move(tmp,pack,true);
            Write(marker,$"{packKey}:{new FileInfo(pack).Length}:{new FileInfo(pipelines).Length}");
            return true;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            token.ThrowIfCancellationRequested();
            launch.Environment["LARP_PC_RENDER_PACK"]=original;
            return false;
        }
        finally { File.Delete(tmp); File.Delete(side); }
    }

    internal static string Collection(string folder,string gameHash)
    {
        string dest=Path.Combine(folder,"collect-"+Key(gameHash));
        string shaders=Path.Combine("pipelines","pc","created-shaders.bin");
        bool Complete(string dir)
        {
            if(!Directory.Exists(dir)) return false;
            foreach(string sub in new[]{"","pipelines",Path.Combine("pipelines","pc")})
            {
                var d=new DirectoryInfo(Path.Combine(dir,sub));
                if(d.Exists && d.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException("Collecte redirigée.");
            }
            string family=Path.Combine(dir,"family.txt");
            return Has(family) && Has(Path.Combine(dir,shaders)) &&
                File.ReadAllText(family).Trim() is "rdna2" or "rdna3" or "rdna4" or "amd";
        }
        if(Complete(dest)) return dest;
        // Reverse the old naming rule only for known builds of this exact game and GPU.
        foreach(string hash in new[]{BetaEngine,EngineHash})
        {
            string old=Path.Combine(folder,"collect-"+Key(gameHash+hash+BuilderHash));
            if(!Complete(old)) continue;
            Directory.CreateDirectory(Path.Combine(dest,"pipelines","pc"));
            string tmp=Path.Combine(dest,shaders)+"."+Guid.NewGuid().ToString("N");
            try
            {
                File.Copy(Path.Combine(old,shaders),tmp);
                File.Move(tmp,Path.Combine(dest,shaders),true);
                Write(Path.Combine(dest,"family.txt"),File.ReadAllText(Path.Combine(old,"family.txt")));
            }
            finally { File.Delete(tmp); }
            break;
        }
        return dest;
    }
}
