using System.Diagnostics;
using LeonidaLauncher;

using var lab = new Sandbox();
Environment.SetEnvironmentVariable("LEONIDA_LAUNCHER_PROFILE",lab.Root);
LauncherFiles.Cache = Path.Combine(lab.Root, "cache");
LauncherFiles.Root = lab.Root;
string PathIn(string relative) => Path.Combine(LauncherFiles.Cache, relative);
string Write(string relative, int bytes = 7)
{
    string file = PathIn(relative);
    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
    File.WriteAllBytes(file, new byte[bytes]);
    return file;
}
void Check(bool ok, string detail)
{
    if (!ok) throw new Exception(detail);
}
EngineCache.Inventory Scan() => EngineCache.Scan(default);
EngineCache.Result Remove(EngineCache.Inventory preview, CancellationToken token = default) =>
    EngineCache.Remove(preview, new Progress<double>(), token);
Check(Scan().Entries.Count == 0 && !Directory.Exists(LauncherFiles.Cache), "missing cache");
var keep = new[] { "amd-hustler-1.1", "nvidia-vodka-090", "other", "qbittorrent" }
    .Select(x => Write(x + "/dstorage/data.bin")).ToList();
keep.Add(Write("qbittorrent/file.fastresume"));
keep.Add(Write("verified-resume.txt"));
keep.Add(Write("../data/saves/save.bin"));
keep.Add(Write("../updates/archive.zip"));
keep.Add(Write("../engines-v1/mods/carswap.dll"));
Check(EngineCache.Current(0x1002) == "amd-hustler-1.1" &&
    EngineCache.Current(0x10de) == "nvidia-vodka-090", "current paths");
Write("amd-rdna-500/series-500.started");
Write("amd-rdna-500/pipelines/blobs-win-"+new string('b',32)+"/blobs.data");
Write("intel-vodka/pipelines/created.lock");
string root="../engines-v1/series-202/";
string suffix="-123-sha-"+new string('f',32);
var package=LauncherFiles.Packages.Info("amd");
string current="amd-new-"+package.Size+"-sha-"+package.Digest[..32];
string adopted="nvidia-adopt-123-"+new string('b',32);
foreach(string n in new[]{current,current.Replace("new","new-mod"),adopted})
    keep.Add(Write(root+n+"/Grand Theft Auto 6.exe"));
File.WriteAllText(Write(root+"nvidia-new"+suffix+".ref"),adopted);
foreach(string vendor in new[]{"amd","nvidia","intel"}) Write(root+vendor+suffix+"/SeriesLauncher.Vodka.exe");
Write(root+"amd"+suffix+"/mods/carswap/file.dll");
Write(root+"amd"+suffix+"/plugins/spotify_radio.ini");
Check(Scan().Entries.Count==0,"before successful launch");
Write("amd-hustler-beta7/hustler.started");
Check(Scan().Entries.Count==0,"previous launch does not unlock cleanup");
Write("amd-hustler-beta7/series3.started");
Write(root+"amd-hustler-series3-r4"+suffix+"/hustler.exe");
Check(Scan().Entries.Count==0,"6.1 launch cannot unlock cleanup");
keep.Add(Write("amd-hustler-1.1/hustler11.started"));
Check(Scan().Entries.Count==0,"old AMD engine cannot unlock cleanup");
File.WriteAllText(keep.Last(),Hustler.EngineHash);
Check(!Scan().Entries.Any(x=>x.Name.StartsWith("nvidia")),"protect Nvidia before success");
string marker=Write("nvidia-tequila/tequila.started");
keep.Add(marker);
Write(root+"nvidia-old"+suffix+"/native/tequila.exe");
Write(root+"nvidia-old"+suffix+"/SeriesLauncher.Vodka.exe");
keep.Add(Write(root+"nvidia-old"+suffix+"/native/plugins/spotify_radio/session.test"));
Check(!Scan().Entries.Any(x=>x.Name.StartsWith("nvidia")),"old hash");
File.WriteAllText(marker,Tequila.Hash);
Check(Scan().Entries.Count==7,"missing logos");
keep.Add(Write(root+current+"/.carswap-ready"));
Check(Scan().Entries.Count==7,"missing radio");
keep.Add(Write(root+current+"/plugins/spotify_radio.ini"));
Check(Scan().Entries.Count==8,"five engines and three caches");
Write("../updates/opti-f6-old/extra.dll");
Write("../updates/VI-Emotes-v1.0.zip");
keep.Add(Write("../updates/VI-Emotes-v1.1.zip"));
Write("../crash-reports/SeriesLauncher.CrashObserver-v5.5.1.exe");
keep.Add(Write("../crash-reports/"+LeonidaLauncher.Diagnostics.CrashProtocol.ObserverName));
Check(Remove(Scan()).Removed==11 && keep.All(File.Exists),"modern cleanup");
string packs="amd-hustler-beta7/pack/"+new string('A',32)+"/render-";
foreach(var stem in new[]{"beta7","series-2","series-3"})
    foreach(var ext in new[]{".pack",".pipelines"}) Write(packs+stem+ext);
Check(!Scan().Entries.Any(x=>x.Kind=="Paquet AMD"),"incomplete pack");
File.WriteAllText(Write(packs+"series-3.pack.ready"),new string('A',32)+":7:7");
keep.Add(Write("../installed/Grand Theft Auto VI.exe"));
keep.Add(Write("../installed/.series-update-new.part"));
keep.Add(Write("../updates/ExtendedShops-1.3.5.zip"));
keep.Add(Write("../updates/VISE-Runner-Bundle-1.2.2-windows-x64.zip"));
keep.Add(Write("../updates/VISE-Runner-Bundle-0.6.2-windows-x64.zip"));
keep.Add(Write("../data/bindings.ini"));
keep.Add(Write("../auto-backups/test.zip"));
keep.Add(Write("../launcher.json"));
keep.Add(Write("nvidia-vodka-092/dstorage/index.bin"));
string[] obsolete={Write("../installed/Grand Theft Auto VI.exe~RF1.TMP"),Write("../installed/.series-update-test.part"),Write("../updates/VISE-Runner-Bundle-0.9.5-windows-x64.zip"),Write("../updates/ExtendedShops-1.2.0.zip"),PathIn(packs+"series-3.pack")};
foreach(var file in obsolete) File.SetLastWriteTimeUtc(file,DateTime.UtcNow.AddDays(-2));
string archive="../packages/amd-"+package.Digest[..32]+".zip";
keep.Add(Write(archive));
keep.Add(Write(archive+".part"));
keep.Add(Write("../packages/note.txt"));
string discard=Write("../packages/nvidia-"+new string('b',32)+".zip",123);
int previousLog=File.ReadAllLines(Path.Combine(LauncherFiles.Logs,"nettoyage.log")).Length;
var copies=keep.Select(File.ReadAllBytes).ToArray();
LauncherFiles.Running=true;
EngineCache.Automatic("amd",default);
Check(obsolete.All(File.Exists) && File.Exists(discard),"automatic guard");
LauncherFiles.Running=false;
EngineCache.Automatic("amd",default);
Check(!obsolete.Any(File.Exists) && keep.Select((p,i)=>File.ReadAllBytes(p).SequenceEqual(copies[i])).All(x=>x),"automatic cleanup");
var log=File.ReadAllLines(Path.Combine(LauncherFiles.Logs,"nettoyage.log"));
Check(!File.Exists(discard) && log.Length==previousLog+6 && log.Any(l=>l.Contains("123 octets")),"package cleanup log");
string blobs = "pipelines/blobs-windows-v1-" + new string('a',64) + "-002000005235714b-plain/";
string[] legacy = { "amd", "amd-before-200", "nvidia-vodka" };
foreach (string folder in legacy)
{
    foreach (string entry in new[] { "dstorage/data.bin", "dstorage/index.bin", "dstorage/series-ranges-v1.bin",
        "images/larp-image-2d3fbea0ca5034e7.dll", "pipelines/created-pipelines.bin", "pipelines/created-shaders.bin",
        "pipelines/drawn-pipelines.txt", "pipelines/quad-pipelines.txt", blobs + "warm-manifest-v1.bin",
        blobs + "01/" + new string('c',30), "shaders/89/" + new string('f',62) }) Write(folder + "/" + entry);
}
Directory.CreateDirectory(PathIn("nvidia"));
var plan = Scan();
Check(plan.Entries.Count == 4 && plan.Bytes == 3 * 11 * 7 && plan.Skipped == 0, "inventory");
LauncherFiles.Running = true;
Check(Scan().Running && Remove(plan).Running, "game guard");
LauncherFiles.Running = false;
Check(Remove(plan, new CancellationToken(true)).Removed == 0 && Scan().Bytes == plan.Bytes, "cancel");
var result = Remove(plan);
Check(result.Removed == 4 && result.Bytes == plan.Bytes && Scan().Entries.Count == 0 &&
    legacy.All(x => !Directory.Exists(PathIn(x))) && !Directory.Exists(PathIn("nvidia")), "clean and rescan");
Console.WriteLine("Sizes, current paths, game guard, cancel, empty folders, deletion and rescan OK");

string known = Write("amd/dstorage/data.bin");
var before = Scan();
File.AppendAllText(known, "changed");
Check(Remove(before).Removed == 0 && File.Exists(known), "changed file");
using (File.Open(known, FileMode.Open, FileAccess.Read, FileShare.None))
    Check(Remove(Scan()).Skipped == 1 && File.Exists(known), "locked file");
var fresh = Scan();
keep.Add(Write("amd/notes.txt"));
keep.Add(known);
keep.Add(Write("amd-before-200/dstorage/verified-resume.txt"));
keep.Add(Write("nvidia/shaders/ff/file.fastresume"));
Check(Remove(fresh).Skipped == 1 && Scan() is { Skipped: 3, Entries.Count: 0 }, "mixed or changed folder");
Console.WriteLine("Changed, locked, unknown and protected files OK");

void Junction(string link, string target, string kind = "/J")
{
    Directory.CreateDirectory(Path.GetDirectoryName(link)!);
    var psi = new ProcessStartInfo("cmd.exe") { UseShellExecute = false, RedirectStandardOutput = true };
    psi.ArgumentList.Add("/c"); psi.ArgumentList.Add("mklink"); psi.ArgumentList.Add(kind);
    psi.ArgumentList.Add(Path.GetFullPath(link)); psi.ArgumentList.Add(Path.GetFullPath(target));
    using var p = Process.Start(psi)!;
    p.WaitForExit();
    Check(p.ExitCode == 0, "test junction");
}
string target = PathIn("amd-hustler-1.1");
string candidate = PathIn("nvidia-vodka");
Write("nvidia-vodka/dstorage/data.bin");
var initial = Scan();
Directory.Move(candidate, PathIn("before-swap"));
Junction(candidate, target);
Check(Remove(initial).Removed == 0 && Scan().Skipped == 4, "swapped junction");
Directory.Delete(candidate);
Junction(Path.Combine(candidate, "dstorage"), Path.Combine(target, "dstorage"));
Check(Scan().Skipped == 4, "nested junction");
Directory.Delete(Path.Combine(candidate, "dstorage"));
string real = LauncherFiles.Cache;
LauncherFiles.Cache = Path.Combine(lab.Root, "redirect");
Junction(LauncherFiles.Cache, real);
Check(Scan().Entries.Count == 0 && Scan().Skipped>0, "root junction");
Directory.Delete(LauncherFiles.Cache);
Check(keep.All(File.Exists), "preserve controls");
Console.WriteLine("Junctions before/after scan, active caches, saves, updates and downloads preserved OK");

LauncherFiles.Cache = real;
Directory.Delete(candidate, false); // Empty parent left by the junction test.
string Engine(string name)
{
    string path = "../engines-v1/" + name + "/";
    for (int i=0; i<85; i++) Write(path + $"shader-replace/{i:x16}.compute.dxil");
    Write(path + "xess/LICENSE.txt");
    return Write(path + "SDL3.dll");
}
foreach (string name in new[]{"series-202/amd-131-149004823","amd-131-menyoo-3.3.4-149004823",
    "amd-lab202-session","nvidia-vodka-090-180920427","intel-vodka-075-180920427","amd-131-native-x3-v2-149004823"})
    keep.Add(Engine(name));
keep.Add(Engine("amd-100862893"));
keep.Add(Write("../engines-v1/amd-100862893/custom.ini"));
keep.Add(Write("../engines-v1/amd-131.txt"));
var amd = Engine("amd-131-149004823");
var nv = Engine("nvidia-vodka-075-180920427");
var engines = Scan();
Check(engines.Entries.Count==2 && engines.Bytes==2*87*7 && engines.Entries.All(e=>e.Engine),"engine inventory");
LauncherFiles.Running = true;
Check(Remove(engines).Running, "engine game guard");
LauncherFiles.Running = false;
Check(Remove(engines,new CancellationToken(true)).Removed==0,"engine cancel");
File.AppendAllText(amd,"changed");
using(File.Open(nv,FileMode.Open,FileAccess.Read,FileShare.None))
    Check(Remove(engines).Removed==0 && File.Exists(amd),"changed and locked engines");
var ready=Scan();
var redirect=Path.Combine(Path.GetDirectoryName(amd)!,"source");
Junction(redirect,target);
Check(Remove(ready).Removed==1 && File.Exists(amd) && !File.Exists(nv),"nested junction and clean engine");
Directory.Delete(redirect);
Check(Remove(Scan()).Removed==1 && !File.Exists(amd) && keep.All(File.Exists),"protected profiles");
var linked = Engine("nvidia-156700972");
var stale = Scan();
File.Delete(linked);
Junction(linked, keep[0], "/H");
Check(Remove(stale).Removed==0 && Scan().Entries.Count==0 && File.Exists(linked) && File.Exists(keep[0]),"shared files protected");
Console.WriteLine("Legacy engines, locks, cancellation, changes, redirects and protected profiles OK");

foreach(string engine in new[]{"amd","nvidia"})
{
    using var otherLab=new Sandbox();
    LauncherFiles.Root=otherLab.Root;
    LauncherFiles.Cache=Path.Combine(otherLab.Root,"cache");
    string other=engine=="amd"?"nvidia":"amd";
    var p=LauncherFiles.Packages.Info(other);
    string key=other+"-new-"+p.Size+"-sha-"+p.Digest[..32];
    string cache=other=="amd"?"amd-hustler-1.1":"nvidia-tequila";
    var files=new[]{Write(root+key+"/tequila.exe"),Write(root+other+"-new.txt"),Write(root+key+".ref"),
        Write(cache+"/dstorage/index.bin"),Write("../packages/"+other+"-"+p.Digest[..32]+".zip")};
    File.WriteAllText(files[1],key);File.WriteAllText(files[2],key);
    var safe=new[]{Write(root+key+"/plugins/ExtendedShops/data/KeptStyles.txt"),Write(root+key+"/native/plugins/spotify_radio/session"),
        Write(root+key+"/mods/textures/kz_1.dgtex"),Write("../mods-locaux/ExtendedShops/empreintes.txt")};
    Hardware.Only=engine;
    Check(Scan().Entries.Count==0,"no marker");
    File.WriteAllText(Write(engine=="amd"?"amd-hustler-1.1/hustler11.started":"nvidia-tequila/tequila.started"),engine=="amd"?Hustler.EngineHash:Tequila.Hash);
    var preview=Scan();
    Check(preview.Entries.Count==5 && preview.Bytes==files.Sum(f=>new FileInfo(f).Length),"single GPU sizes "+engine);
    Hardware.Only=null;
    Check(Scan().Entries.Count==0 && Remove(preview).Removed==0,"dual or unknown GPU");
    Hardware.Only=engine;
    LauncherFiles.Running=true;EngineCache.Automatic(engine,default);LauncherFiles.Running=false;
    Check(files.All(File.Exists),"game running");
    if(engine=="amd") EngineCache.Automatic(engine,default); else Remove(Scan());
    Check(!files.Any(File.Exists) && safe.All(File.Exists) && File.ReadAllLines(Path.Combine(LauncherFiles.Logs,"nettoyage.log")).Length==5,"other brand "+engine);
}
Console.WriteLine("Single AMD/NVIDIA, dual or unknown GPU, markers, manual and automatic cleanup OK");

sealed class Sandbox : IDisposable
{
    public string Root { get; } = Directory.CreateTempSubdirectory("cache-test-").FullName;
    public void Dispose() => Directory.Delete(Root, recursive: true);
}

namespace LeonidaLauncher
{
    internal static class Hardware { public static string? Only; public static string? OnlyEngine()=>Only; }
    internal static class Hustler { public static readonly string EngineHash=new string('d',64); }
    internal static class Menyoo { public const string Version="3.3.4"; }
    internal static class MusicRadio { public const string Bundle="VISE-Runner-Bundle-1.2.2-windows-x64"; }
    internal static class Tequila { public const string Hash="89765c76de9eadcaa429e88a3cbc96f8b0de6af5f8ef4407d11f88779e2f3bf8"; }
    internal static class RealCarLogos { public const string Version="1.9"; }
    internal static class ViEmotes { public const string Version="1.1",ViseVersion="0.6.2"; }
    internal static class LauncherFiles
    {
        public static (bool CarLogosEnabled,string MusicRadio,bool LegacyNvidia) Load()=>(true,"spotify",true);
        public static string InstallFolder=>Path.Combine(Root,"installed");
        public static string Logs=>Path.Combine(Root,"logs");
        public static string Root = "";
        static readonly Lazy<EnginePackages> Store = new(() => new(Path.Combine(Root,"packages"),
            typeof(LauncherFiles).Assembly.GetManifestResourceStream("moteurs.json")!));
        public static EnginePackages Packages => Store.Value;
        public static string Cache = "";
        public static bool Running;
        public static bool GameRunning() => Running;
    }
}
