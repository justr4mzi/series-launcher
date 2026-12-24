using System;
using System.IO;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace LeonidaLauncher;

internal static class MusicRadio
{
    internal const string Conflict="VI Emotes et la radio musicale ne peuvent pas être actifs ensemble.";
    private const string Bundle="VISE-Runner-Bundle-0.9.5-windows-x64";
    private const string Plugin="4808c87be8e43c1f5d5d26f86031739e8bade2496e5fad5dae04a2bbddce6625";
    private static readonly ModArchive Archive=new("VISE 0.9.5",
        $"https://github.com/letilav0/VISE/releases/download/v0.9.5/{Bundle}.zip",
        15_887_554,"d4295e512904354bd1932d01a71ea2cd91a9fd6718635e68794f2c75e584622e");
    private static readonly Dictionary<string,string> Files=new(){
        ["vise_core.dll"]="e6be3dd322d589592863e6fe5fc70bd42a1553fd83cb18dc6ecc103776349cf3",
        ["xinput1_4.dll"]="ccc77abc8a6218f569892cdd03187a24827c39c20e79e6403f654e48fbc9dfdd",
        ["ViceHook.dll"]="4dca0b91e0b6816043ae2f21292849ba566f6afbcfdd2ffd352b56145a00de35",
        ["profiles/1.0.2.1.json"]="4716aff968e8541f5920d983673c901961a6a1db96353110e928ff70d6bdfa22",
        ["profiles/natives.1.0.2.1.json"]="2ae5631f14f1c71ba3309ec6371226841128af288c10c6068c3819b2e24e15fd"
    };
    private const string Settings="""
        [vise]
        tick_hz = 60
        game_tick = frame
        log_level = info
        enable_luau_watch = false
        enable_overlay = false
        frame_gen_compat = safe
        check_updates = false
        enable_save_blob = false
        """;
    private static bool Verified(string path,string hash)
    {
        if(!File.Exists(path))return false;
        using var stream=File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).Equals(hash,StringComparison.OrdinalIgnoreCase);
    }
    private static string? Select(string name)
    {
        if(!name.StartsWith(Bundle+"/",StringComparison.Ordinal))return null;
        string file=name[(Bundle.Length+1)..];
        return Files.ContainsKey(file)||file.StartsWith("licenses/",StringComparison.Ordinal)?file:null;
    }
    internal static async Task PrepareAsync(string bin,string service,IProgress<string>? progress)
    {
        if(service is not ("apple" or "spotify" or "deezer"))throw new InvalidDataException("Service radio inconnu.");
        bool Ready(){
            foreach(var pair in Files)if(!Verified(Path.Combine(bin,pair.Key),pair.Value))return false;
            return Directory.Exists(Path.Combine(bin,"licenses"));
        }
        if(!Ready())await Archive.InstallAsync(bin,Select,progress);
        if(!Ready())throw new InvalidDataException("Échec du contrôle de VISE 0.9.5.");
        string plugins=Path.Combine(bin,"plugins");
        Directory.CreateDirectory(plugins);
        string target=Path.Combine(plugins,"spotify_radio.asi");
        if(!Verified(target,Plugin))
        {
            using var source=typeof(MusicRadio).Assembly.GetManifestResourceStream("spotify_radio.asi")
                ?? throw new InvalidDataException("Plugin radio absent.");
            string stage=target+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                using(var file=File.Create(stage))await source.CopyToAsync(file);
                if(!Verified(stage,Plugin))throw new InvalidDataException("Empreinte du plugin radio incorrecte.");
                File.Move(stage,target,true);
            }finally{File.Delete(stage);}
        }
        string ini=Path.Combine(plugins,"spotify_radio.ini");
        string original=File.Exists(ini)?File.ReadAllText(ini):"";
        var choices=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){{"service",service}};
        if(original.Length==0) choices["direct"]="yes";
        string next=Ini45.Change(original,null,choices);
        if(next!=original)Ini45.Save(ini,next);
        string vise=Path.Combine(bin,"vise.ini");
        if(!File.Exists(vise)||File.ReadAllText(vise)!=Settings)Ini45.Save(vise,Settings);
    }
}
