using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using LeonidaLauncher.Diagnostics;

namespace LeonidaLauncher;

internal static partial class EngineCache
{
    static readonly Regex Package=new(@"\A(?:amd|nvidia|intel)[a-z0-9._-]*?-[0-9]+-(?:sha-)?[a-f0-9]{32}\z",RegexOptions.IgnoreCase);
    static readonly Regex ModZip=new(@"\A(?:Menyoo-DX12-v[\d.]+(?:-Windows-x64)?|VISE-Runner-Bundle-[\d.]+-windows-x64|VI-Emotes-v[\d.]+|Vrais-Logos-Voitures-[\d.]+)\.zip\z",RegexOptions.IgnoreCase);
    static readonly HashSet<string> Keep=new(StringComparer.OrdinalIgnoreCase) {
        $"Menyoo-DX12-v{Menyoo.Version}-Windows-x64.zip",$"Menyoo-DX12-v{Menyoo.Version}.zip",
        $"VISE-Runner-Bundle-{ViEmotes.ViseVersion}-windows-x64.zip",MusicRadio.Bundle+".zip",
        $"VI-Emotes-v{ViEmotes.Version}.zip",$"Vrais-Logos-Voitures-{RealCarLogos.Version}.zip" };
    static string PackageRoot(string kind)=>kind switch {
        "Moteur"=>Path.Combine(LegacyRoot,"series-202"),
        "Paquet AMD"=>Path.Combine(LauncherFiles.Cache,Current(0x1002),"pack"),
        "Rapporteur"=>Path.Combine(LauncherFiles.Root,CrashProtocol.DiagnosticFolder),
        "Téléchargement"=>Path.Combine(LauncherFiles.Root,"updates"),
        _=>throw new IOException() };

    static IEnumerable<string> Candidates(string kind)
    {
        string root=PackageRoot(kind);
        if(!Directory.Exists(root)) yield break;
        var locks=new Stack<SafeFileHandle>();
        try
        {
            for(var d=new DirectoryInfo(root);d!=null;d=d.Parent) locks.Push(Pin(d));
            var items=new DirectoryInfo(root).GetFileSystemInfos().Where(x=>!x.Attributes.HasFlag(FileAttributes.ReparsePoint)).ToArray();
            if(kind=="Paquet AMD")
            {
                if(!Allowed("amd")) yield break;
                foreach(var dir in items.OfType<DirectoryInfo>().Where(d=>Regex.IsMatch(d.Name,@"\A[A-F0-9]{32}\z")))
                {
                    using var pin=Pin(dir);
                    var files=dir.GetFiles().Where(f=>!f.Attributes.HasFlag(FileAttributes.ReparsePoint)).ToDictionary(f=>f.Name);
                    if(!files.TryGetValue("render-series-3.pack",out var pack) || pack.Length==0 ||
                       !files.TryGetValue("render-series-3.pipelines",out var pipes) || pipes.Length==0 ||
                       !files.TryGetValue("render-series-3.pack.ready",out var ready) || ready.Length>128 ||
                       !Regex.IsMatch(File.ReadAllText(ready.FullName),@"\A[A-F0-9]{32}:"+pack.Length+":"+pipes.Length+@"\z")) continue;
                    foreach(var f in files.Values)
                        if(Regex.IsMatch(f.Name,@"\Arender-(beta7|series-2)\.(pack(\.ready)?|pipelines)\z"))
                            yield return Path.Combine(dir.Name,f.Name);
                }
                yield break;
            }
            if(kind!="Moteur")
            {
                foreach(var item in items)
                {
                    string n=item.Name;
                    if(kind=="Rapporteur")
                    {
                        var m=Regex.Match(n,@"\ASeriesLauncher\.CrashObserver-v(\d+\.\d+\.\d+)\.exe\z",RegexOptions.IgnoreCase);
                        if(item is FileInfo && m.Success && Version.TryParse(m.Groups[1].Value,out var v) &&
                            v<Version.Parse(CrashProtocol.ObserverName.Split("-v")[1][..^4])) yield return n;
                    }
                    else if(Regex.IsMatch(n,@"\Aopti-f6-[\w.-]+\z",RegexOptions.IgnoreCase) ||
                        (item is FileInfo && ModZip.IsMatch(n) && !Keep.Contains(n))) yield return n;
                }
                yield break;
            }
            var suffixes=new List<string>();
            foreach(string engine in new[]{"amd","nvidia"})
            {
                using var zip=typeof(LauncherFiles).Assembly.GetManifestResourceStream(engine+".zip");
                if(zip==null) yield break;
                string digest=LauncherFiles.PackageHash(engine,zip)[..32];
                suffixes.Add($"-{zip.Length}-sha-{digest}");
                suffixes.Add($"-{zip.Length}-{digest}");
            }
            bool CurrentName(string n)=>suffixes.Any(s=>n.EndsWith(s,StringComparison.OrdinalIgnoreCase));
            var dirs=items.OfType<DirectoryInfo>().Where(x=>Package.IsMatch(x.Name)).Select(x=>x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var active=dirs.Where(CurrentName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach(var file in items.OfType<FileInfo>())
            {
                string n=file.Name;
                bool adoption=n.EndsWith(".ref",StringComparison.OrdinalIgnoreCase);
                if(file.Length>1024 || !(adoption?Package.IsMatch(n[..^4]):Regex.IsMatch(n,@"\A(?:amd|intel|nvidia)[\w.-]*\.txt\z",RegexOptions.IgnoreCase))) continue;
                string target=File.ReadAllText(file.FullName).Trim();
                if(dirs.Contains(target)) { if(adoption) active.Add(target); }
                else if(Allowed(n) && (Package.IsMatch(target) || target=="")) yield return n;
            }
            var config=LauncherFiles.Load();
            bool logos=config.CarLogosEnabled && !active.Any(n=>File.Exists(Path.Combine(root,n,".carswap-ready")));
            bool radio=!string.IsNullOrEmpty(config.MusicRadio) && !active.Any(n=>File.Exists(Path.Combine(root,n,"plugins","spotify_radio.ini")));
            foreach(var d in items.OfType<DirectoryInfo>())
            {
                if(Directory.Exists(Path.Combine(d.FullName,"native"))) continue;
                if(Guid.TryParseExact(d.Name,"N",out _) && Allowed(d.Name) && d.LastWriteTimeUtc<DateTime.UtcNow.AddDays(-1)) { yield return d.Name; continue; }
                if(!dirs.Contains(d.Name) || active.Contains(d.Name) || !Allowed(d.Name)) continue;
                if(logos && Directory.Exists(Path.Combine(d.FullName,"mods","carswap"))) continue;
                if(radio && File.Exists(Path.Combine(d.FullName,"plugins","spotify_radio.ini"))) continue;
                if(new[]{"Grand Theft Auto 6.exe","SeriesLauncher.Vodka.exe","hustler.exe","vodka.exe","larp.exe"}.Any(n=>File.Exists(Path.Combine(d.FullName,n)))) yield return d.Name;
            }
        }
        finally { foreach(var handle in locks) handle.Dispose(); }
    }

    static void ScanPackages(List<Entry> found,CancellationToken cancel)
    {
        foreach(string kind in new[]{"Moteur","Paquet AMD","Rapporteur","Téléchargement"})
        foreach(string name in Candidates(kind))
        {
            cancel.ThrowIfCancellationRequested();
            try { found.Add(InspectEngine(name,cancel,null,kind)); }
            catch(Exception e) when(Unavailable(e)) { }
        }
    }
    static void InspectPackage(string name,string kind,CancellationToken cancel,Entry approved)
    {
        foreach(string candidate in Candidates(kind))
            if(candidate==name) { InspectEngine(name,cancel,approved,kind); return; }
        throw new IOException();
    }
}
