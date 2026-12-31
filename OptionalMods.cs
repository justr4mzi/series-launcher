using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace LeonidaLauncher;

public partial class MainWindow
{
    private string? ChooseKziox()
    {
        try { Process.Start(new ProcessStartInfo("https://libertycity.net/files/gta-6/252065-kziox-real-3-2.html"){UseShellExecute=true}); }
        catch(System.ComponentModel.Win32Exception) { }
        var picker=new Microsoft.Win32.OpenFileDialog { Title="Choisir le fichier",Filter="KZIOX Real 3.2 (*.zip)|*.zip" };
        return picker.ShowDialog(this)==true?picker.FileName:null;
    }
}

internal static class OptionalMods
{
    private const string ShopsRoot="ExtendedShops-1.3.5/bin/";
    private const string ShopIni="plugins/ExtendedShops/ExtendedShops.ini";
    private const string KzIni="scripts/.data/kz_real.json";
    private sealed record Component(string Manifest,string Digest,bool Textures);
    private static readonly Component Light=new(".kz-light-3.2","c2fbfeee79c3368c42a01713da0b07fc2cf1edc5894a270d08dd6e7b0a4d8c97",false);
    private static readonly Component Ground=new(".kz-ground-3.2","4c2e9ee56aa23b93a5f73fbd6c7f70a3fba062dd94c6c083dd123e82ed5f503e",true);
    private const string LegacyGround="0826c75128ae168c919c6b4d68ab3c96f2a71c61aea6ac0c6340239bcf9fa342";
    private static readonly EnginePackages Textures=new(Path.Combine(LauncherFiles.Root,"packages"),"textures",
        new("Textures KZIOX 3.2","https://github.com/justr4mzi/series-launcher/releases/download/v6.3.2/KZIOX-Textures-3.2.zip",
            913867051,"d5019274a56d5273e1e7e76805718d9b2b81aa7d7f1859683f69286560bb1f2e"));
    private static readonly ModArchive Shops=new("ExtendedShops 1.3.5",
        "https://github.com/iMex6K/ExtendedShops/releases/download/v1.3.5/ExtendedShops-1.3.5.zip",
        22067708,"5b5e74cbf72d95047fd81b1cf68360b0446c38349c5ffec307a2666959a8b57d");

    private static void Log(string message)
    {
        try
        {
            Directory.CreateDirectory(LauncherFiles.Logs);
            File.AppendAllText(Path.Combine(LauncherFiles.Logs,"mods.log"),$"{DateTime.Now:s} {message}\r\n");
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { }
    }

    private static bool LocalShops(string bin)
    {
        string folder=Safe(LauncherFiles.Root,"mods-locaux/ExtendedShops");
        string manifest=Safe(folder,"empreintes.txt");
        if(!File.Exists(manifest)) return false;
        string[] names=["plugins/ExtendedShops.asi","plugins/ExtendedShops/converter/convert_models.txt",
            "plugins/ExtendedShops/converter/esconvert.exe","plugins/ExtendedShops/logo.png","plugins/ExtendedShops/symbol.png",
            "scripts/ExtendedShops/pause_icon.png","scripts/ExtendedShops_pause_icon.luau"];
        try
        {
            var lines=File.ReadAllLines(manifest);
            if(lines.Length!=names.Length || names.Any(n=>!lines.Contains(HashFile(Safe(folder,n))+"  "+n,StringComparer.OrdinalIgnoreCase)))
                throw new InvalidDataException("Empreintes incorrectes.");
            foreach(string n in names)
            {
                string path=Target(bin,n);
                bool Match(string f)=>lines.Contains(HashFile(f)+"  "+n,StringComparer.OrdinalIgnoreCase);
                if(File.Exists(path) && Match(path)) continue;
                string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
                try
                {
                    File.Copy(Safe(folder,n),tmp);
                    if(!Match(tmp)) throw new InvalidDataException("Empreinte modifiée pendant la copie.");
                    File.Move(tmp,path,true);
                }
                finally { File.Delete(tmp); }
            }
            Log("ExtendedShops : version locale vérifiée.");
        }
        catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Log("ExtendedShops local : "+ex.Message+" Aucun téléchargement officiel.");
        }
        return true;
    }

    [DllImport("shell32.dll",PreserveSig=false)]
    private static extern void SHGetKnownFolderPath(in Guid id,uint flags,IntPtr token,[MarshalAs(UnmanagedType.LPWStr)]out string path);

    private static string Safe(string root,string relative)
    {
        string path=Path.GetFullPath(Path.Combine(root,relative));
        if(!path.StartsWith(Path.GetFullPath(root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
            throw new IOException("Chemin de mod invalide.");
        for(FileSystemInfo? item=new FileInfo(path);item!=null;item=item is FileInfo f?f.Directory:((DirectoryInfo)item).Parent)
            if(item.LinkTarget!=null || item.Exists && item.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new IOException("Dossier de mod redirigé.");
        return path;
    }
    private static string Target(string bin,string name)
    {
        string path=Safe(bin,name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return path;
    }
    private static string Hash(Stream stream)=>Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    private static string HashFile(string path) { using var f=File.OpenRead(path); return Hash(f); }
    private static string HashText(string text)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    private static FileStream? OpenZip(string? file)
    {
        if(file==null || !File.Exists(file) || new FileInfo(file).Length!=847811714) return null;
        var input=File.OpenRead(file);
        try
        {
            if(Hash(input)=="47bae6d576b771ecd1a5c77678bb7dd27ea95c2e1fadc4d4e69840ff60838130")
            { input.Position=0; return input; }
        }
        catch { input.Dispose(); throw; }
        input.Dispose();
        return null;
    }
    internal static FileStream FindZip(string downloads,Func<string?> choose)
    {
        if(Directory.Exists(downloads))
            foreach(string path in Directory.EnumerateFiles(downloads,"kziox-real-3-2*.zip"))
                if(OpenZip(path) is {} stream) return stream;
        return OpenZip(choose()) ?? throw new InvalidDataException("Archive KZIOX Real 3.2 absente ou incorrecte.");
    }
    // Only a manifest matching the verified author's archive may supply paths.
    private static string[] Names(string bin,Component part)
    {
        string path=Safe(bin,part.Manifest);
        if(!File.Exists(path)) return [];
        string text=File.ReadAllText(path);
        if(part.Textures && HashText(text)==LegacyGround)
            text=string.Join("\n",text.Split('\n').Where(l=>!l.StartsWith("plugins/kz-texfix.asi:",StringComparison.Ordinal)));
        if(HashText(text)!=part.Digest) throw new InvalidDataException("Liste de fichiers KZIOX incorrecte.");
        return text.Split('\n');
    }
    private static async Task InstallKz(string bin,string[] profiles,Component part,Func<ZipArchive> open,IProgress<string>? progress)
    {
        foreach(string source in profiles.Prepend(bin))
        {
            var lines=Names(source,part);
            if(lines.Length==0 || !lines.All(l=>File.Exists(Safe(source,l[..^65])) && HashFile(Safe(source,l[..^65]))==l[^64..])) continue;
            if(source==bin) return;
            Ini45.Save(Target(bin,part.Manifest),string.Join("\n",lines));
            foreach(string line in lines)
            {
                string n=line[..^65];
                File.Move(Safe(source,n),Target(bin,n),true);
            }
            File.Delete(Safe(source,part.Manifest));
            return;
        }
        if(part.Textures)
        {
            var meter=new DownloadMeter();
            await Textures.EnsureAsync("textures",new Progress<(long Done,long Total)>(s=>{
                if(meter.Sample(s.Done,s.Total,out double rate))
                    progress?.Report($"Textures KZIOX · {DownloadMeter.Percent(s.Done,s.Total)}\n{DownloadMeter.Details(s.Done,s.Total,rate)}");
            }),default);
            if(new DriveInfo(Path.GetPathRoot(bin)!).AvailableFreeSpace<(1536L<<20))
                throw new IOException("Prévois 1,5 Go libres pour extraire les textures KZIOX.");
        }
        using var pack=part.Textures?new ZipArchive(Textures.Open("textures") ?? throw new InvalidDataException("Archive de textures incorrecte."),ZipArchiveMode.Read):null;
        var files=(pack??open()).Entries.Where(e=>!part.Textures?e.FullName.StartsWith("scripts/",StringComparison.Ordinal):
            e.FullName.StartsWith("mods/textures/kz_",StringComparison.Ordinal) && e.FullName.EndsWith(".dgtex")).ToArray();
        string manifest=string.Join("\n",files.Select(e=>{
            using var stream=e.Open();
            return e.FullName+":"+Hash(stream);
        }).Order(StringComparer.Ordinal));
        if(HashText(manifest)!=part.Digest || part.Textures && files.Length!=440)
            throw new InvalidDataException("Fichiers KZIOX incorrects.");
        Ini45.Save(Target(bin,part.Manifest),manifest);
        foreach(var entry in files)
        {
            string path=Target(bin,entry.FullName), tmp=path+"."+Guid.NewGuid().ToString("N");
            try { entry.ExtractToFile(tmp); File.Move(tmp,path,true); }
            finally { File.Delete(tmp); }
        }
    }
    private static void Remove(string bin,string name)
    {
        string file=Safe(bin,name);
        if(File.Exists(file)) File.Delete(file);
    }
    private static void Sync(string from,string bin,string name)
    {
        string path=Safe(from,name);
        if(Directory.Exists(path))
        {
            foreach(string f in Directory.EnumerateFileSystemEntries(path)) Sync(from,bin,Path.Combine(name,Path.GetFileName(f)));
        }
        else if(File.Exists(path) && File.GetLastWriteTimeUtc(path)>File.GetLastWriteTimeUtc(Safe(bin,name)))
            File.Copy(path,Target(bin,name),true);
    }
    internal static async Task Prepare(string bin,Preferences config,IProgress<string>? progress,Func<string?> choose)
    {
        bool shops=config.ExtendedShops,kz=config.ColourMode==4,textures=config.KzTextures;
        if(config.ViEmotesEnabled && (shops || config.Kziox || textures)) throw new InvalidOperationException(MusicRadio.Conflict);
        string root=Path.Combine(LauncherFiles.Root,"engines-v1","series-202");
        var profiles=Directory.EnumerateDirectories(root,"*-vise-1.2.2-*")
            .Where(d=>!File.GetAttributes(d).HasFlag(FileAttributes.ReparsePoint))
            .SelectMany(d=>new[]{d,Path.Combine(d,"native")})
            .Where(d=>Directory.Exists(d) && !File.GetAttributes(d).HasFlag(FileAttributes.ReparsePoint))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var previous=profiles.Where(d=>!d.Equals(bin,StringComparison.OrdinalIgnoreCase)).ToArray();
        if(shops || kz)
        {
            foreach(var old in previous)
            {
                if(shops) { Sync(old,bin,ShopIni); Sync(old,bin,"plugins/ExtendedShops/data"); }
                if(kz) Sync(old,bin,"scripts/.data");
            }
        }
        if(kz || textures)
        {
            progress?.Report("Vérification de KZIOX Real…");
            ZipArchive? zip=null;
            ZipArchive Open()
            {
                if(zip!=null) return zip;
                SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"),0,IntPtr.Zero,out string downloads);
                return zip=new ZipArchive(FindZip(downloads,choose),ZipArchiveMode.Read);
            }
            try
            {
                if(textures)
                {
                    Log("KZIOX : kz-texfix.asi non fourni (absent ou bloqué). Textures chargées par VISE.");
                    await InstallKz(bin,previous,Ground,Open,progress);
                }
                if(kz) await InstallKz(bin,previous,Light,Open,progress);
            }
            finally { zip?.Dispose(); }
            if(kz && !File.Exists(Safe(bin,KzIni))) Ini45.Save(Target(bin,KzIni),"""{"ai":0,"far":0}""");
        }
        foreach(string d in profiles)
        {
            bool active=d.Equals(bin,StringComparison.OrdinalIgnoreCase);
            if(!shops)
                foreach(string n in new[]{"plugins/ExtendedShops.asi","scripts/ExtendedShops_pause_icon.luau","scripts/ExtendedShops/pause_icon.png"}) Remove(d,n);
            foreach(var part in new[]{Ground,Light})
            {
                if(active && (part.Textures?textures:kz)) continue;
                foreach(string line in Names(d,part)) Remove(d,line[..^65]);
                Remove(d,part.Manifest);
                if(part.Textures) Remove(d,"plugins/vise-textures.asi");
            }
            string vise=Safe(d,"vise.ini");
            if(!active || !shops)
            {
                if(File.Exists(vise) && File.ReadAllText(vise).Contains("enable_save_blob = true"))
                    Ini45.Save(vise,File.ReadAllText(vise).Replace("enable_save_blob = true","enable_save_blob = false"));
            }
            if(!active || !(shops || kz))
            {
                Remove(d,"plugins/vise-luau.asi");
                if(File.Exists(vise) && File.ReadAllText(vise).Contains("enable_luau_watch = true"))
                    Ini45.Save(vise,File.ReadAllText(vise).Replace("enable_luau_watch = true","enable_luau_watch = false"));
            }
        }
        if(config.ViEmotesEnabled || !(config.NeedsVise || config.MusicRadio!="")) return;
        await MusicRadio.Configure(bin,config.MusicRadio,progress,config.ColourMode,shops,textures);
        if(!shops) return;
        if(!File.Exists(Safe(bin,"plugins/ExtendedShops.asi"))) SaveImport.BackupActive();
        if(!LocalShops(bin)) await Shops.InstallAsync(bin,n=>n.StartsWith(ShopsRoot,StringComparison.Ordinal) &&
            (n.StartsWith(ShopsRoot+"plugins/") || n.StartsWith(ShopsRoot+"scripts/")) ? n[ShopsRoot.Length..] : null,progress);
        string ini=Target(bin,ShopIni);
        string text=File.Exists(ini)?File.ReadAllText(ini):"[ExtendedShops]\r\ncheck_updates=0\r\nauto_update=0\r\n";
        if(Path.IsPathFullyQualified(config.GameFolder) && File.Exists(Path.Combine(config.GameFolder,"packs.rpf")))
            text=Ini45.Change(text,"Convert",new(StringComparer.OrdinalIgnoreCase){{"game_folder",config.GameFolder}});
        Ini45.Save(ini,Ini45.Change(text,"ExtendedShops",new(StringComparer.OrdinalIgnoreCase){{"check_updates","0"},{"auto_update","0"}}));
        try
        {
            if(!LauncherFiles.GameRunning())
            {
                string path=Safe(bin,"plugins/ExtendedShops/data/KeptStyles.txt");
                Safe(bin,"plugins/ExtendedShops/data/KeptStyles.avant-reparation.txt");
                Safe(bin,"plugins/ExtendedShops/data/KeptStyles.txt.tmp");
                int count=KeptOutfit.Repair(path).Count;
                if(count>0) Log($"ExtendedShops : tenues réparées pour {count} personnage(s).");
            }
        }
        catch(Exception ex) { Log("ExtendedShops : réparation impossible. "+ex.Message); }
    }
}
