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
    static readonly Regex ModZip=new(@"\A(?:ExtendedShops-[\d.]+|Menyoo-DX12-v[\d.]+(?:-Windows-x64)?|VISE-Runner-Bundle-[\d.]+-windows-x64|VI-Emotes-v[\d.]+|Vrais-Logos-Voitures-[\d.]+)\.zip\z",RegexOptions.IgnoreCase);
    static readonly HashSet<string> Keep=new(StringComparer.OrdinalIgnoreCase) {
        $"Menyoo-DX12-v{Menyoo.Version}-Windows-x64.zip",$"Menyoo-DX12-v{Menyoo.Version}.zip",
        $"VISE-Runner-Bundle-{ViEmotes.ViseVersion}-windows-x64.zip",MusicRadio.Bundle+".zip",
        "ExtendedShops-1.3.5.zip",$"VI-Emotes-v{ViEmotes.Version}.zip",$"Vrais-Logos-Voitures-{RealCarLogos.Version}.zip" };
    static string PackageRoot(string kind)=>kind switch {
        "Moteur"=>Path.Combine(LegacyRoot,"series-202"),
        "Archive moteur"=>Path.Combine(LauncherFiles.Root,"packages"),
        "Rapporteur"=>Path.Combine(LauncherFiles.Root,CrashProtocol.DiagnosticFolder),
        "Téléchargement"=>Path.Combine(LauncherFiles.Root,"updates"),
        "Mise à jour"=>LauncherFiles.InstallFolder,
        _=>throw new IOException() };

    static IEnumerable<string> Candidates(string kind)
    {
        string root=PackageRoot(kind);
        if(!Directory.Exists(root) || !Allowed("shared")) yield break;
        if(kind=="Mise à jour" && (File.Exists(Path.Combine(root,"game_scarlett_master.exe")) ||
            !File.Exists(Path.Combine(root,"Grand Theft Auto VI.exe")))) yield break;
        var locks=new Stack<SafeFileHandle>();
        try
        {
            for(var d=new DirectoryInfo(root);d!=null;d=d.Parent) locks.Push(Pin(d));
            var items=new DirectoryInfo(root).GetFileSystemInfos().Where(x=>!x.Attributes.HasFlag(FileAttributes.ReparsePoint)).ToArray();
            if(kind!="Moteur")
            {
                foreach(var item in items)
                {
                    string n=item.Name;
                    if(kind=="Archive moteur")
                    {
                        var match=Regex.Match(n,@"\A(amd|nvidia)-([a-f0-9]{32})\.zip(?:\.part)?\z");
                        if(item is not FileInfo || !match.Success) continue;
                        string vendor=match.Groups[1].Value;
                        if(Allowed(vendor) && (Other(vendor) || match.Groups[2].Value!=LauncherFiles.Packages.Info(vendor).Digest[..32]))
                            yield return n;
                    }
                    else if(kind=="Mise à jour")
                    {
                        if(item is FileInfo && item.LastWriteTimeUtc<DateTime.UtcNow.AddDays(-1) &&
                           Regex.IsMatch(n,@"\A(?:Grand Theft Auto VI\.exe~RF[^\\/]*\.TMP|\.series-update-[^\\/]+\.part)\z",RegexOptions.IgnoreCase))
                            yield return n;
                    }
                    else if(kind=="Rapporteur")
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
                var package=LauncherFiles.Packages.Info(engine);
                string digest=package.Digest[..32];
                suffixes.Add($"-{package.Size}-sha-{digest}");
                suffixes.Add($"-{package.Size}-{digest}");
            }
            bool CurrentName(string n)=>suffixes.Any(s=>n.EndsWith(s,StringComparison.OrdinalIgnoreCase));
            var dirs=items.OfType<DirectoryInfo>().Where(x=>Package.IsMatch(x.Name)).Select(x=>x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var active=dirs.Where(n=>CurrentName(n) && !Other(n)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach(var file in items.OfType<FileInfo>())
            {
                string n=file.Name;
                bool adoption=n.EndsWith(".ref",StringComparison.OrdinalIgnoreCase);
                if(file.Length>1024 || !(adoption?Package.IsMatch(n[..^4]):Regex.IsMatch(n,@"\A(?:amd|intel|nvidia)[\w.-]*\.txt\z",RegexOptions.IgnoreCase))) continue;
                string target=File.ReadAllText(file.FullName).Trim();
                if(Other(n) && Allowed(n) && (target=="" || Package.IsMatch(target))) yield return n;
                else if(dirs.Contains(target)) { if(adoption) active.Add(target); }
                else if(Allowed(n) && (Package.IsMatch(target) || target=="")) yield return n;
            }
            var config=LauncherFiles.Load();
            bool logos=config.CarLogosEnabled && !active.Any(n=>File.Exists(Path.Combine(root,n,".carswap-ready")));
            bool radio=!string.IsNullOrEmpty(config.MusicRadio) && !active.Any(n=>File.Exists(Path.Combine(root,n,"plugins","spotify_radio.ini")));
            foreach(var d in items.OfType<DirectoryInfo>())
            {
                if(Guid.TryParseExact(d.Name,"N",out _) && Allowed(d.Name) && d.LastWriteTimeUtc<DateTime.UtcNow.AddDays(-1)) { yield return d.Name; continue; }
                if(!dirs.Contains(d.Name) || active.Contains(d.Name) || !Allowed(d.Name)) continue;
                if(!Other(d.Name) && logos && Directory.Exists(Path.Combine(d.FullName,"mods","carswap"))) continue;
                if(!Other(d.Name) && radio && File.Exists(Path.Combine(d.FullName,"plugins","spotify_radio.ini"))) continue;
                if(new[]{"Grand Theft Auto 6.exe","SeriesLauncher.Vodka.exe","hustler.exe","hustler_game.dll","tequila.exe","vodka.exe","larp.exe"}.Any(n=>File.Exists(Path.Combine(d.FullName,n)))) yield return d.Name;
            }
        }
        finally { foreach(var handle in locks) handle.Dispose(); }
    }

    static void ScanPackages(List<Entry> found,CancellationToken cancel)
    {
        foreach(string kind in new[]{"Moteur","Archive moteur","Rapporteur","Téléchargement","Mise à jour"})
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
