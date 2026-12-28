using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace LeonidaLauncher;

internal static class Tequila
{
    internal const string Hash="087c9eeb555efa7946ff39fbde4ee7cfaebb8d36f36f6ab1b1016cb82030b23e";
    internal static bool Use(GraphicsCard card,Preferences p) =>
        card.Engine=="nvidia" && !p.LegacyNvidia && !FramePlusModule.UseX3(card,p);
    internal static bool DlssFg(GraphicsCard card) => card.IsRtx50 ||
        Regex.IsMatch(card.Name,@"\bRTX\s+40\d\d\b",RegexOptions.IgnoreCase);

    internal static Preferences Defaults(GraphicsCard card,Preferences p,ulong ramMiB,bool portable)
    {
        if(p.TequilaConfigured || !Use(card,p)) return p;
        bool low=card.DedicatedVideoBytes<(9UL<<30) || ramMiB<=16384 || portable ||
            Regex.IsMatch(card.Name,@"Laptop|Max-Q|Mobile",RegexOptions.IgnoreCase);
        bool high=!low && card.DedicatedVideoBytes>(14UL<<30);
        return p with { TequilaConfigured=true,SeriesX=high,MaximumQuality=high && p.MaximumQuality,
            MaxGraphics=high && p.MaxGraphics,NvidiaScale=p.NvidiaScaleChosen?p.NvidiaScale:low?"0.5":"0.67",NvidiaXeFg=!low && DlssFg(card),
            FramePlus=false,DlssTriple=false };
    }

    internal static void Configure(ProcessStartInfo info,GraphicsCard card,Preferences p,string cache)
    {
        var env=info.Environment;
        foreach(string key in env.Keys.Where(k=>k!="LARP_SERIES_MAXIMUM" &&
            Regex.IsMatch(k,@"^LARP_(SERIES|THIN|DEFER|ALIAS)_",RegexOptions.IgnoreCase)).ToArray()) env.Remove(key);
        env.Remove("LARP_HEAT_HAZE");
        env.Remove("LARP_XESS_FG");
        env["LARP_ENGINE"]="native";
        env["SERIES_NATIVE_ONLY"]="76";
        string id=Guid.NewGuid().ToString("N");
        env["TEQUILA_NATIVE_EMBED_DIR"]=Path.Combine(LauncherFiles.Root,"temp","tequila-"+id);
        env["LARP_LOG_FILE"]=Path.Combine(LauncherFiles.Logs,"tequila-"+id+".log");
        env["LARP_CVV"]="1";
        env["LARP_XINPUT_RUMBLE_PERCENT"]="45";
        env["LARP_DSTORAGE_CACHE_GB"]=new DriveInfo(Path.GetPathRoot(cache)!).AvailableFreeSpace>(40L<<30)?"15":"2";
        env["LARP_UPSCALER"]=card.Name.Contains("RTX",StringComparison.OrdinalIgnoreCase)?"dlss":"fsr";
        env["LARP_UPSCALER_SCALE"]=p.NvidiaScale is "0.5" or "0.67"?p.NvidiaScale:"1";
        env["LARP_RENDER_1080P"]=env["LARP_UPSCALER_SCALE"]=="1" && env["LARP_RESOLUTION"]=="1920x1080"?"1":"0";
        bool dlss=DlssFg(card);
        env["LARP_FRAME_GENERATOR"]=!p.NvidiaXeFg?"off":dlss?"dlss":"xess";
        env["LARP_FRAME_GENERATION"]=!p.NvidiaXeFg?"off":card.IsRtx50 && p.DlssTriple?"3x":"2x";
        env["LARP_REFLEX"]=dlss && p.NvidiaXeFg?"on":"off";
        if(p.NvidiaXeFg && !dlss) env["LARP_XESS_FG"]="2";
    }

    static bool Plain(string path)=>!File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);
    static bool Has(string path)=>File.Exists(path) && Plain(path) && new FileInfo(path).Length>0;
    internal static string PrepareFolder(string bin,bool radio)
    {
        string native=Path.Combine(bin,"native");
        if(!Plain(bin) || !Plain(Directory.CreateDirectory(native).FullName)) throw new IOException("Dossier NVIDIA redirigé.");
        string[] names=["render.pack","render.pipelines"];
        bool Complete(string dir)=>names.All(n=>Has(Path.Combine(dir,n)));
        if(!Complete(native))
        {
            if(new DriveInfo(Path.GetPathRoot(bin)!).AvailableFreeSpace<(11L<<30))
                throw new IOException("Prévois 11 Gio libres pour la première préparation NVIDIA.");
            var source=Directory.EnumerateDirectories(Directory.GetParent(bin)!.FullName,"nvidia-*")
                .Where(Plain).Select(d=>Path.Combine(d,"native"))
                .Where(d=>Directory.Exists(d) && Plain(d) && Complete(d))
                .OrderByDescending(d=>File.GetLastWriteTimeUtc(Path.Combine(d,"render.pack"))).FirstOrDefault();
            if(source!=null)
            {
                foreach(string n in names)
                {
                    string dest=Path.Combine(native,n);
                    if(File.Exists(dest)) continue;
                    string tmp=dest+"."+Guid.NewGuid().ToString("N");
                    try { File.Copy(Path.Combine(source,n),tmp); File.Move(tmp,dest); }
                    finally { File.Delete(tmp); }
                }
            }
        }
        if(radio) MusicRadio.CopySettings(bin,native);
        return native;
    }

    internal sealed record Progress(string Step,string Count,string Doing,double Percent,bool Indeterminate,bool CanPlayNow);
    internal static Progress? Read(string folder)
    {
        try
        {
            using var json=JsonDocument.Parse(File.ReadAllText(Path.Combine(folder,"state.json")));
            var root=json.RootElement;
            string Text(string key)=>root.GetProperty(key).GetString()??"";
            bool Flag(string key)=>root.GetProperty(key).GetBoolean();
            return new(French(Text("stepLine")),French(Text("countLine")),French(Text("doingLine")),
                root.GetProperty("percent").TryGetDouble(out var v)?Math.Clamp(v,0,100):0,
                Flag("indeterminate"),Flag("canPlayNow"));
        }
        catch(Exception ex) when(ex is IOException or JsonException or InvalidOperationException or System.Collections.Generic.KeyNotFoundException)
        { return null; }
    }
    static string French(string s)
    {
        string text=s.Replace("Getting started","Démarrage").Replace("Counting","Comptage en cours").Replace("Done","Terminé")
            .Replace("Reading what is already made","Vérification des fichiers existants")
            .Replace("Converting the game's shaders","Conversion des shaders du jeu")
            .Replace("Building pipelines","Construction des pipelines")
            .Replace("Next: building pipelines. You can leave those for later and play.","Tu peux jouer maintenant et terminer les pipelines plus tard.")
            .Replace("Making pipelines. A slow one can take seconds.","Création des pipelines. Certains prennent plusieurs secondes.")
            .Replace("Still working: no new count for","En cours : compteur inchangé depuis")
            .Replace("Large pipelines take a while.","Les gros pipelines prennent du temps.")
            .Replace("The game is starting","Démarrage du jeu").Replace("in this step","dans cette étape")
            .Replace("about a minute left","environ une minute restante").Replace("about ","environ ")
            .Replace("min left","min restantes").Replace("Step ","Étape ").Replace(" of "," sur ");
        return text;
    }
    internal static bool Action(string folder,bool play)
    {
        if(play && Read(folder)?.CanPlayNow!=true) return false;
        string tmp=Path.Combine(folder,"action.tmp");
        File.WriteAllText(tmp,play?"play":"quit");
        if(!play) File.WriteAllText(Path.Combine(folder,"cancelled"),"quit");
        File.Move(tmp,Path.Combine(folder,"action.txt"),true);
        return true;
    }
    internal static async Task<string> Fallback(string folder,string log)
    {
        string path=Path.Combine(folder,"reason.txt");
        for(int i=0;i<20 && !File.Exists(path);i++) await Task.Delay(50);
        string reason=File.Exists(path)?File.ReadAllText(path):"";
        if(reason.Length>0) File.AppendAllText(log,Environment.NewLine+reason+Environment.NewLine);
        return "Ancien moteur utilisé sur ce PC"+(Regex.IsMatch(reason,"memory|Resizable BAR",RegexOptions.IgnoreCase)
            ? ". Pour essayer le nouveau moteur, active Resizable BAR dans le BIOS.":".");
    }
}
