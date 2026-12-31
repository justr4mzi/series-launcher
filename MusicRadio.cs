using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace LeonidaLauncher;

internal static class MusicRadio
{
    internal const string Conflict="VI Emotes est incompatible avec la radio musicale, ExtendedShops et KZIOX Real. Le choix précédent a été désactivé.";
    internal const string Bundle="VISE-Runner-Bundle-1.2.2-windows-x64";
    private const string Plugin="f6d0018555ce42b6ef77d310601e8e54aaa96f5e1a58135fa182f45f89b4227b";
    private const long PluginSize=3_638_784;
    private const string Ambiance="a2c5498b688b5a7338ea542e1d3e7443674c712be627d18f41fed6dbe3eb0568";
    private const string PreviousAmbiance="7aa7c79ccaf18519c63f13e828d1a53a01b7ff716b42adecfaeee10b169fd2ea";
    private static readonly HashSet<string> PreviousPlugins=new(StringComparer.OrdinalIgnoreCase)
    {
        "a2816e7ce82e305f279d06c2a11da11e6b03bb6392ed6ddfb5b099489f2f009e",
        "4627520c7b333dd4b42d1c54bc710dd83a9d316221190835a1362833ef64e016",
        "75e1ca86d10860e994cf9330bf6b642144771536bec61937aee4cfc3a7c29ac5",
        "cbb2a6d53fc6b96fcb63355901225c722a95385e39ca171737673db30453ce3e",
        "623a6517dd64b68cb0c02bb27e9b189de9b4e121c594021ab56520b9beef5e20",
        "965c7286c20bbb10079af7cdd5abe197efd881ef817a622fdf1aaf581d534085",
        "dbac107c89b1b29a8a02491d512eefbaef5f1b1c3fcead47752ed31c410d72af",
        "4808c87be8e43c1f5d5d26f86031739e8bade2496e5fad5dae04a2bbddce6625",
        "d0add66db053c8a12e7193f29c1893ced039e5d4d376769a01aa59b6c8c95a61",
        "3a92de640472b68e8b0b5af8f2538e9fb9509cf727af3d1bef0a2eeaa3a954aa",
        "57596688d01853dd4a9a96a92048b8145a34b161be2e8239ef188c0066d0671d",
        "8009f3c1c60c019e34e2f92e697e8e510ea8fd66417d98183beba33185eecb36"
    };

    // Engine packages get a new directory. Keep the original profile untouched.
    internal static void CopySettings(string previous, string staged)
    {
        if(File.Exists(Path.Combine(staged,"plugins","spotify_radio.ini")) ||
           File.GetAttributes(previous).HasFlag(FileAttributes.ReparsePoint)) return;
        foreach(var folder in new[]{previous,Path.Combine(previous,"native")}
            .OrderByDescending(p=>File.GetLastWriteTimeUtc(Path.Combine(p,"plugins","spotify_radio.ini"))))
        {
            CopyFrom(folder,staged);
            if(File.Exists(Path.Combine(staged,"plugins","spotify_radio.ini"))) break;
        }
    }

    private static void CopyFrom(string previous,string staged)
    {
        string plugins=Path.Combine(previous,"plugins");
        string ini=Path.Combine(plugins,"spotify_radio.ini");
        string asi=Path.Combine(plugins,"spotify_radio.asi");
        if (!File.Exists(ini) || !File.Exists(asi)) return;
        foreach (var path in new[]{previous,plugins,ini,asi})
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) return;
        using var stream=File.OpenRead(asi);
        string sha=Convert.ToHexString(SHA256.HashData(stream));
        if (!PreviousPlugins.Contains(sha) && !sha.Equals(Plugin,StringComparison.OrdinalIgnoreCase)) return;
        string dest=Directory.CreateDirectory(Path.Combine(staged,"plugins")).FullName;
        File.Copy(ini,Path.Combine(dest,"spotify_radio.ini"));
        string data=Path.Combine(plugins,"spotify_radio");
        if (Directory.Exists(data) && !File.GetAttributes(data).HasFlag(FileAttributes.ReparsePoint))
            CopyData(new DirectoryInfo(data),Path.Combine(dest,"spotify_radio"));

        static void CopyData(DirectoryInfo source,string target)
        {
            Directory.CreateDirectory(target);
            foreach (var item in source.EnumerateFileSystemInfos())
            {
                if (item.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                string path=Path.Combine(target,item.Name);
                if (item is DirectoryInfo child) CopyData(child,path);
                else File.Copy(item.FullName,path);
            }
        }
    }
    private static readonly ModArchive Archive=new("VISE 1.2.2",
        $"https://github.com/letilav0/VISE/releases/download/v1.2.2/{Bundle}.zip",
        19_569_618,"06f92c6684e45f3eb51930889db33a2e8033fbecb0dd18bd5c2ab4086c249cdd");
    private static readonly Dictionary<string,string> Files=new(){
        ["vise_core.dll"]="a6651556d28a47e885c646d39a0126f80bf26df468030cbd034b14ec56a455a9",
        ["xinput1_4.dll"]="f8a26120ae1c9b181015f38b3100db9c3caef97576c24a3360761a4e44a3a9e6",
        ["ViceHook.dll"]="2a006c2fb1532a7d496fd7c6753493864ba6a39e03c024c3022d40cc6000497a",
        ["profiles/1.0.2.1.json"]="4f13109f83f8010214a173d26952297ba84e72fde2ea01d2e1ecb859873f2be4",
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
    private static string? Select(string name,Dictionary<string,string> files)
    {
        if(!name.StartsWith(Bundle+"/",StringComparison.Ordinal))return null;
        string file=name[(Bundle.Length+1)..];
        return files.ContainsKey(file)||file.StartsWith("licenses/",StringComparison.Ordinal)?file:null;
    }
    private static async Task PrepareVise(string bin,IProgress<string>? progress,bool luau,bool textures,bool shops)
    {
        var files=new Dictionary<string,string>(Files);
        if(luau) files["plugins/vise-luau.asi"]="ef5f02fe979e9c710a0e7053baea1f783dfbf9b8a508637ea6a77ac6a59354c3";
        if(textures) files["plugins/vise-textures.asi"]="a9ae49e05d2fb6021badfab1dd6d779444023d4b58d41bb3caa7931f04ce5f08";
        bool Ready(){
            foreach(var pair in files)if(!Verified(Path.Combine(bin,pair.Key),pair.Value))return false;
            return Directory.Exists(Path.Combine(bin,"licenses"));
        }
        if(!Ready())await Archive.InstallAsync(bin,n=>Select(n,files),progress);
        if(!Ready())throw new InvalidDataException("Échec du contrôle de VISE 1.2.2.");
        string vise=Path.Combine(bin,"vise.ini");
        string settings=luau?Settings.Replace("enable_luau_watch = false","enable_luau_watch = true"):Settings;
        if(shops) settings=settings.Replace("enable_save_blob = false","enable_save_blob = true");
        if(!File.Exists(vise)||File.ReadAllText(vise)!=settings)Ini45.Save(vise,settings);
    }

    private static async Task InstallPlugin(string plugins,string name,long size,string hash)
    {
        Directory.CreateDirectory(plugins);
        string target=Path.Combine(plugins,name);
        if(!File.Exists(target) || new FileInfo(target).Length!=size || !Verified(target,hash))
        {
            using var source=typeof(MusicRadio).Assembly.GetManifestResourceStream(name)
                ?? throw new InvalidDataException($"Plugin absent : {name}.");
            string stage=target+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                using(var file=File.Create(stage))await source.CopyToAsync(file);
                if(new FileInfo(stage).Length!=size || !Verified(stage,hash))throw new InvalidDataException($"Empreinte incorrecte : {name}.");
                File.Move(stage,target,true);
            }finally{File.Delete(stage);}
        }
    }
    internal static Task PrepareAsync(string bin,string service,IProgress<string>? progress,int mode=0) =>
        Configure(bin,service,progress,mode,false,false);
    internal static async Task Configure(string bin,string service,IProgress<string>? progress,int mode,bool shops,bool textures)
    {
        if(service is not ("" or "apple" or "spotify" or "deezer") || mode is <0 or >4)
            throw new InvalidDataException("Choix de radio ou de couleurs inconnu.");
        string plugins=Path.Combine(bin,"plugins");
        string colourIni=Path.Combine(plugins,"ambiance_vice_city.ini");
        bool kz=mode==4;
        if(mode!=0 || service!="" || shops || textures || File.Exists(Path.Combine(bin,"vise.ini")))
            await PrepareVise(bin,progress,shops || kz,textures,shops);
        if(kz) File.Delete(Path.Combine(Directory.CreateDirectory(plugins).FullName,"ambiance_vice_city.asi"));
        else
        {
        if(mode!=0 || Verified(Path.Combine(plugins,"ambiance_vice_city.asi"),PreviousAmbiance))
            await InstallPlugin(plugins,"ambiance_vice_city.asi",165_888,Ambiance);
        if(mode!=0 || File.Exists(colourIni)) Ini45.Save(colourIni,$"mode={mode}\r\n");
        }
        if(service=="") return; // Dedicated colour profile never receives the radio ASI.
        await InstallPlugin(plugins,"spotify_radio.asi",PluginSize,Plugin);
        string ini=Path.Combine(plugins,"spotify_radio.ini");
        string original=File.Exists(ini)?File.ReadAllText(ini):"";
        var choices=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){{"service",service}};
        if(original.Length==0) choices["direct"]="yes";
        string next=Ini45.Change(original,null,choices);
        if(next!=original)Ini45.Save(ini,next);
    }
}
